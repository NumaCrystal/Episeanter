using System;
using Mirror;
using UnityEngine;

namespace Episeanter.Content.Shared.Water
{
    /// <summary>
    /// Высота волн на CPU. Повторяет EvaluateWaves из PixelOcean.shader: правишь одно, правь и другое.
    /// Заодно раздаёт шейдеру общее время, чтобы у сервера и всех клиентов были одни и те же волны.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class WaterWaves : MonoBehaviour
    {
        private const float NoisePeriod = 32f;

        private static readonly float[] Lengths = { 1f, 0.71f, 0.47f, 0.33f, 0.22f, 0.15f };
        private static readonly float[] Angles = { 0f, 0.62f, -0.48f, 1.15f, -1.05f, 0.30f };
        private static readonly float[] Phases = { 0f, 1.7f, 4.1f, 2.6f, 5.3f, 0.9f };
        private const float LengthSum = 2.88f;

        private static readonly int ClockId = Shader.PropertyToID("_WaterClock");
        private static readonly int NoiseId = Shader.PropertyToID("_NoiseTex");
        private static readonly int HeightId = Shader.PropertyToID("_WaveHeight");
        private static readonly int LengthId = Shader.PropertyToID("_WaveLength");
        private static readonly int SteepnessId = Shader.PropertyToID("_WaveSteepness");
        private static readonly int SpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int WindId = Shader.PropertyToID("_WindAngle");
        private static readonly int VariationId = Shader.PropertyToID("_WaveVariation");
        private static readonly int VariationScaleId = Shader.PropertyToID("_WaveVariationScale");
        private static readonly int CurrentScaleId = Shader.PropertyToID("_DeepScale");
        private static readonly int SwirlId = Shader.PropertyToID("_DeepSwirl");
        private static readonly int CurrentSpeedId = Shader.PropertyToID("_DeepSpeed");
        private static readonly int ShoreCalmId = Shader.PropertyToID("_ShoreCalm");
        private static readonly int ShoreDistanceId = Shader.PropertyToID("_ShoreDistance");

        [Tooltip("Тот же материал, что и на поверхности воды.")]
        [SerializeField] private Material material;

        // Сервер без графики не видит параметров шейдера, поэтому их копия лежит здесь.
        // Обновляется сама в редакторе и при сборке.
        [SerializeField, HideInInspector] private Settings settings;

        private readonly float[] _groups = new float[6];
        private readonly Vector2[] _directions = new Vector2[6];
        private ushort[] _noise;
        private Vector2? _override; // высота и крутизна, заданные поверх материала
        private int _noiseSize;

        /// <summary>Вода текущей сцены или null.</summary>
        public static WaterWaves Active { get; private set; }

        /// <summary>Уровень спокойной воды.</summary>
        public float Level => transform.position.y;

        /// <summary>За сколько юнитов до статичного грида волны начинают стихать.</summary>
        public float ShoreDistance => settings.ShoreDistance;

        /// <summary>Время волн. В сети общее, без сети локальное.</summary>
        public static double Clock =>
            NetworkServer.active || NetworkClient.isConnected ? NetworkTime.time : Time.timeAsDouble;

        private void Reset()
        {
            if (TryGetComponent(out Renderer target))
                material = target.sharedMaterial;
        }

        private void OnValidate()
        {
            if (material != null)
                ReadMaterial();
        }

        private void OnEnable()
        {
            if (!ReadNoise() || !ReadMaterial())
            {
                enabled = false;
                return;
            }

            Active = this;
        }

        private void OnDisable()
        {
            if (Active != this)
                return;

            Active = null;
            Shader.SetGlobalVector(ClockId, Vector4.zero);
        }

        private void Update()
        {
            // Материал можно крутить на ходу, поэтому параметры перечитываются.
            ReadMaterial();
            Shader.SetGlobalVector(ClockId, new Vector4((float)Clock, 1f, 0f, 0f));
        }

        /// <summary>Задать высоту и крутизну волн вместо тех, что в материале. Шейдеру их передаёт вызывающий.</summary>
        public void OverrideWaves(float height, float steepness) => _override = new Vector2(height, steepness);

        /// <summary>Вернуться к волнам из материала.</summary>
        public void ClearOverride() => _override = null;

        /// <summary>Высота волны над уровнем воды в точке мира.</summary>
        public float GetHeight(Vector2 positionXZ)
        {
            // Гребни сносит вбок, поэтому сначала ищем, какая точка покоя приехала сюда.
            float time = (float)Clock;
            Vector2 rest = positionXZ;
            Vector3 offset = Evaluate(rest, time);
            for (int i = 0; i < 2; i++)
            {
                rest = positionXZ - new Vector2(offset.x, offset.z);
                offset = Evaluate(rest, time);
            }

            return offset.y;
        }

        /// <summary>Смещение точки покоя волной, с затишьем у статичных гридов.</summary>
        public Vector3 Evaluate(Vector2 p, float time)
        {
            float open = 1f;
            if (settings.ShoreCalm > 0f)
                open -= WaterShore.GetCalm(p, Level, settings.ShoreDistance) * settings.ShoreCalm;
            return open > 0f ? EvaluateOpen(p, time) * open : Vector3.zero;
        }

        // Прямая копия WaveOffset из шейдера.
        private Vector3 EvaluateOpen(Vector2 p, float time)
        {
            float waveHeight = _override?.x ?? settings.Height;
            float steepness = _override?.y ?? settings.Steepness;
            float ka = 2f * Mathf.PI * waveHeight / (settings.Length * LengthSum);
            Vector2 np = p / (settings.Length * settings.VariationScale);
            float drift = time * settings.Speed * 0.04f;

            Vector4 bendNoise = Noise(np + new Vector2(drift, drift));
            Vector2 bend = new Vector2(bendNoise.x - 0.5f, bendNoise.y - 0.5f);
            Vector2 bent = p + bend * (settings.Length * settings.VariationScale * 0.5f * settings.Variation);
            float weather = Mathf.Lerp(1f, Mathf.Lerp(0.8f, 1.35f, CurrentField(p, time)), settings.Variation);

            Vector2 gp = np * 1.3f;
            Vector4 groupsA = Noise(gp + new Vector2(drift, 9.7f));
            Vector4 groupsB = Noise(gp + new Vector2(17.3f, -drift));
            _groups[0] = groupsA.x;
            _groups[1] = groupsA.y;
            _groups[2] = groupsA.z;
            _groups[3] = groupsA.w;
            _groups[4] = groupsB.x;
            _groups[5] = groupsB.y;

            Vector3 offset = Vector3.zero;
            for (int i = 0; i < Lengths.Length; i++)
            {
                float k = 2f * Mathf.PI / (settings.Length * Lengths[i]);
                Vector2 direction = _directions[i];
                float phase = k * Vector2.Dot(direction, bent) - Mathf.Sqrt(9.81f * k) * settings.Speed * time + Phases[i];
                float amplitude = weather
                    * Mathf.Lerp(1f, Mathf.Lerp(0.45f, 1.8f, SmoothStep(0.25f, 0.75f, _groups[i])), settings.Variation);
                float pinch = Mathf.Min(1f, 1.25f / amplitude);
                float s = Mathf.Sin(phase) * amplitude;
                float c = Mathf.Cos(phase) * amplitude;

                float drag = c * pinch * steepness / (k * Lengths.Length);
                offset.x += direction.x * drag;
                offset.y += s * ka / k;
                offset.z += direction.y * drag;
            }

            float flat = Mathf.Clamp01(waveHeight * 10f);
            offset.x *= flat;
            offset.z *= flat;
            return offset;
        }

        private float CurrentField(Vector2 p, float time)
        {
            Vector2 q = p / settings.CurrentScale;
            float t = time * settings.CurrentSpeed * 0.03f;
            Vector4 warp = Noise(q + new Vector2(t, -t));
            var swirl = new Vector2(warp.x - 0.5f, warp.y - 0.5f) * settings.Swirl;
            float field = Noise(q * 1.4f + swirl + new Vector2(11.3f - t, 11.3f + t)).z;
            return SmoothStep(0.2f, 0.8f, field);
        }

        // Билинейная выборка с повтором, как у семплера в шейдере.
        private Vector4 Noise(Vector2 p)
        {
            float x = p.x / NoisePeriod * _noiseSize - 0.5f;
            float y = p.y / NoisePeriod * _noiseSize - 0.5f;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float u = x - x0;
            float v = y - y0;
            return Vector4.LerpUnclamped(
                Vector4.LerpUnclamped(Texel(x0, y0), Texel(x0 + 1, y0), u),
                Vector4.LerpUnclamped(Texel(x0, y0 + 1), Texel(x0 + 1, y0 + 1), u),
                v);
        }

        private Vector4 Texel(int x, int y)
        {
            x = (x % _noiseSize + _noiseSize) % _noiseSize;
            y = (y % _noiseSize + _noiseSize) % _noiseSize;
            int i = (y * _noiseSize + x) * 4;
            return new Vector4(_noise[i], _noise[i + 1], _noise[i + 2], _noise[i + 3]) / 65535f;
        }

        private static float SmoothStep(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private bool ReadMaterial()
        {
            if (material.HasFloat(HeightId))
            {
                settings = new Settings
                {
                    Height = material.GetFloat(HeightId),
                    Length = Mathf.Max(0.01f, material.GetFloat(LengthId)),
                    Steepness = material.GetFloat(SteepnessId),
                    Speed = material.GetFloat(SpeedId),
                    Wind = material.GetFloat(WindId) * Mathf.Deg2Rad,
                    Variation = material.GetFloat(VariationId),
                    VariationScale = Mathf.Max(0.01f, material.GetFloat(VariationScaleId)),
                    CurrentScale = Mathf.Max(0.01f, material.GetFloat(CurrentScaleId)),
                    Swirl = material.GetFloat(SwirlId),
                    CurrentSpeed = material.GetFloat(CurrentSpeedId),
                    // У старого океана затишья нет.
                    ShoreCalm = material.HasFloat(ShoreCalmId) ? material.GetFloat(ShoreCalmId) : 0f,
                    ShoreDistance = material.HasFloat(ShoreDistanceId) ? material.GetFloat(ShoreDistanceId) : 0f
                };
            }
            else if (settings.Length <= 0f)
            {
                Debug.LogError("WaterWaves has no saved wave settings. Resave the object in the editor.", this);
                return false;
            }

            for (int i = 0; i < _directions.Length; i++)
                _directions[i] = new Vector2(Mathf.Cos(settings.Wind + Angles[i]), Mathf.Sin(settings.Wind + Angles[i]));
            return true;
        }

        private bool ReadNoise()
        {
            var texture = material != null ? material.GetTexture(NoiseId) as Texture2D : null;
            if (texture == null || !texture.isReadable || texture.format != TextureFormat.RGBA64)
            {
                Debug.LogError(
                    "WaterWaves needs the ocean material with a readable RGBA64 noise texture. Ships will not float.",
                    this);
                return false;
            }

            _noiseSize = texture.width;
            _noise = texture.GetPixelData<ushort>(0).ToArray();
            return true;
        }

        [Serializable]
        private struct Settings
        {
            public float Height;
            public float Length;
            public float Steepness;
            public float Speed;
            public float Wind;
            public float Variation;
            public float VariationScale;
            public float CurrentScale;
            public float Swirl;
            public float CurrentSpeed;
            public float ShoreCalm;
            public float ShoreDistance;
        }
    }
}
