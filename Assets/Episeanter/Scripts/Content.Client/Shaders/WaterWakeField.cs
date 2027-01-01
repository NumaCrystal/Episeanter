using System.Collections.Generic;
using Episeanter.Content.Shared.Water;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Считает волны и пену от всех <see cref="WaterWakeSource"/> в квадрате вокруг камеры
    /// и отдаёт результат шейдеру воды. Вешается на объект с <see cref="WaterSurface"/>.
    /// </summary>
    [DefaultExecutionOrder(2000)]
    [DisallowMultipleComponent]
    public sealed class WaterWakeField : MonoBehaviour
    {
        private const float StepTime = 1f / 60f;
        private const int MaxStepsPerFrame = 3;
        // Предел устойчивости схемы, с запасом.
        private const float MaxCourant = 0.65f;

        private static readonly int AreaId = Shader.PropertyToID("_WakeArea");
        private static readonly int SourceDataId = Shader.PropertyToID("_WakeSourceData");
        private static readonly int HullId = Shader.PropertyToID("_WakeHull");
        private static readonly int WavesPrevId = Shader.PropertyToID("_WakeWavesPrev");
        private static readonly int FoamMotionId = Shader.PropertyToID("_WakeFoam");
        private static readonly int TimeId = Shader.PropertyToID("_WakeTime");
        private static readonly int FoamPrevId = Shader.PropertyToID("_WakeFoamPrev");
        private static readonly int FootprintId = Shader.PropertyToID("_WakeFootprint");
        private static readonly int FootprintPrevId = Shader.PropertyToID("_WakeFootprintPrev");
        private static readonly int ScrollId = Shader.PropertyToID("_WakeScroll");
        private static readonly int StepId = Shader.PropertyToID("_WakeStep");
        private static readonly int SpeedsId = Shader.PropertyToID("_WakeSpeeds");
        private static readonly int WavesId = Shader.PropertyToID("_WaterWakeWaves");
        private static readonly int FoamId = Shader.PropertyToID("_WaterWakeFoam");
        private static readonly int ShoreRawId = Shader.PropertyToID("_WakeShoreRaw");
        private static readonly int ShoreSourceId = Shader.PropertyToID("_WakeShoreSource");
        private static readonly int ShoreBlurId = Shader.PropertyToID("_WakeShoreBlur");
        private static readonly int ShoreId = Shader.PropertyToID("_WaterWakeShore");
        private static readonly int RectId = Shader.PropertyToID("_WaterWakeRect");

        [SerializeField] private Shader wakeShader;

        [Header("Area")]
        [SerializeField, Min(8f)] private float areaSize = 64f;
        [SerializeField] private int resolution = 512;

        [Header("Waves")]
        [Tooltip("Скорость волн от самых мелких и самых крупных объектов, юнитов в секунду.")]
        [SerializeField] private Vector2 waveSpeed = new(2f, 4.8f);
        [Tooltip("Какой размер объекта считать мелким и крупным, в юнитах.")]
        [SerializeField] private Vector2 objectSize = new(0.5f, 5f);
        [SerializeField, Range(0f, 3f)] private float waveStrength = 1.8f;
        [SerializeField, Range(0.1f, 5f)] private float waveDamping = 1.1f;

        [Tooltip("Скорость, с которой объект начинает гнать волну, и скорость волны в полную силу.")]
        [SerializeField] private Vector2 waveMotion = new(0.3f, 7f);
        [Tooltip("Доля силы волны у самых мелких объектов. У крупных она всегда полная.")]
        [SerializeField, Range(0f, 1f)] private float smallWaveStrength = 0.3f;

        [Header("Foam")]
        [Tooltip("Сколько секунд живёт пена от мелких и крупных объектов.")]
        [SerializeField] private Vector2 foamLifetime = new(1.2f, 5f);
        [Tooltip("Скорость, с которой след начинает пениться, и скорость полной пены.")]
        [SerializeField] private Vector2 foamSpeed = new(0.5f, 4f);
        [Tooltip("Насколько быстро пена расползается в стороны.")]
        [SerializeField, Range(0f, 0.8f)] private float foamSpread = 0.06f;
        [Tooltip("Скорость завихрений, которые растаскивают пену, юнитов в секунду.")]
        [SerializeField, Range(0f, 3f)] private float foamSwirl;
        [Tooltip("Сколько пены срывается с бортов.")]
        [SerializeField, Range(0f, 1f)] private float foamSides;
        [Tooltip("0 - пена исчезает ровно, 1 - долго редеет, пока занимает всё большую площадь.")]
        [SerializeField, Range(0f, 1f)] private float foamThinning;

        private readonly RenderTexture[] _waves = new RenderTexture[2];
        private readonly RenderTexture[] _foam = new RenderTexture[2];
        private readonly RenderTexture[] _footprints = new RenderTexture[2];
        private readonly RenderTargetIdentifier[] _targets = new RenderTargetIdentifier[2];
        // 0 - отпечаток статичных гридов, 1 - размытый по горизонтали, 2 - готовая зона затишья.
        private readonly RenderTexture[] _shore = new RenderTexture[3];
        private WaterFarShore _farShore;
        private Material _material;
        private CommandBuffer _commands;
        private Vector2 _origin;
        private float _accumulator;
        private int _current;
        private int _currentFootprint;

        private void Reset()
        {
            wakeShader = Shader.Find("Hidden/Episeanter/Water Wake");
        }

        private void OnEnable()
        {
            if (wakeShader == null || !wakeShader.isSupported)
            {
                Debug.LogWarning("WaterWakeField: wake shader is missing or not supported, wakes are disabled.", this);
                enabled = false;
                return;
            }

            resolution = Mathf.Clamp(resolution, 64, 2048);
            _material = new Material(wakeShader) { hideFlags = HideFlags.HideAndDontSave };
            _commands = new CommandBuffer { name = "Water Wake" };
            for (int i = 0; i < 2; i++)
            {
                _waves[i] = CreateTexture("Water Wake Waves", RenderTextureFormat.ARGBHalf, 1);
                _foam[i] = CreateTexture("Water Wake Foam", RenderTextureFormat.RGHalf, 1);
                _footprints[i] = CreateTexture("Water Wake Footprint", RenderTextureFormat.ARGBHalf, 4);
            }

            for (int i = 0; i < _shore.Length; i++)
                _shore[i] = CreateTexture("Water Wake Shore", RenderTextureFormat.R8, 1);
            _farShore = new WaterFarShore(_material, GetComponent<Renderer>());

            _accumulator = 0f;
            _origin = GetOrigin();
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            for (int i = 0; i < 2; i++)
            {
                Release(ref _waves[i]);
                Release(ref _foam[i]);
                Release(ref _footprints[i]);
            }

            for (int i = 0; i < _shore.Length; i++)
                Release(ref _shore[i]);
            _farShore?.Dispose();
            _farShore = null;

            _commands?.Release();
            _commands = null;
            if (_material != null)
                Destroy(_material);
        }

        private void LateUpdate()
        {
            _accumulator = Mathf.Min(_accumulator + Time.deltaTime, StepTime * MaxStepsPerFrame);
            int steps = Mathf.FloorToInt(_accumulator / StepTime + 0.001f);
            if (steps == 0)
                return;

            _accumulator = Mathf.Max(0f, _accumulator - steps * StepTime);
            Simulate(steps);
        }

        private void Simulate(int steps)
        {
            Vector2 origin = GetOrigin();
            Vector2 scroll = (origin - _origin) / areaSize;
            _origin = origin;

            int previousFootprint = _currentFootprint;
            _currentFootprint = 1 - _currentFootprint;

            _commands.Clear();
            DrawFootprints(steps * StepTime);
            DrawShore();
            if (WaterWakeSource.ConsumeShoreDirty())
                _farShore.MarkDirty();
            _farShore.Draw(_commands, _origin + Vector2.one * (areaSize * 0.5f), areaSize, transform.position.y);

            float texel = areaSize / resolution;
            float maxSpeed = MaxCourant * texel / StepTime;
            Vector2 speed = Vector2.Min(waveSpeed, Vector2.one * maxSpeed) / texel;
            _commands.SetGlobalVector(SpeedsId, new Vector4(
                speed.x * speed.x * StepTime,
                speed.y * speed.y * StepTime,
                Mathf.Max(0.05f, foamLifetime.x),
                Mathf.Max(0.05f, foamLifetime.y)));
            _commands.SetGlobalVector(StepId, new Vector4(
                StepTime,
                waveStrength / steps,
                1f / resolution,
                Mathf.Exp(-waveDamping * StepTime)));
            _commands.SetGlobalTexture(FootprintId, _footprints[_currentFootprint]);
            _commands.SetGlobalTexture(FootprintPrevId, _footprints[previousFootprint]);

            _commands.SetGlobalVector(FoamMotionId, new Vector4(foamSpread, foamSwirl, foamSides, foamThinning));
            _commands.SetGlobalFloat(TimeId, Time.time);

            for (int i = 0; i < steps; i++)
            {
                int next = 1 - _current;
                // Волны сдвигаем один раз, прошлый отпечаток - на каждом шаге.
                Vector2 waveScroll = i == 0 ? scroll : Vector2.zero;
                _commands.SetGlobalVector(ScrollId, new Vector4(waveScroll.x, waveScroll.y, scroll.x, scroll.y));
                _commands.SetGlobalTexture(WavesPrevId, _waves[_current]);
                _commands.SetGlobalTexture(FoamPrevId, _foam[_current]);
                _targets[0] = _waves[next];
                _targets[1] = _foam[next];
                _commands.SetRenderTarget(_targets, _waves[next]);
                _commands.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 3);
                _current = next;
            }

            _commands.SetGlobalTexture(WavesId, _waves[_current]);
            _commands.SetGlobalTexture(FoamId, _foam[_current]);
            _commands.SetGlobalTexture(ShoreId, _shore[2]);
            _commands.SetGlobalVector(RectId, new Vector4(_origin.x, _origin.y, 1f / areaSize, texel));
            Graphics.ExecuteCommandBuffer(_commands);
        }

        private void DrawFootprints(float deltaTime)
        {
            _commands.SetRenderTarget(_footprints[_currentFootprint]);
            _commands.ClearRenderTarget(false, true, Color.clear);
            _commands.SetGlobalVector(AreaId, new Vector4(_origin.x, _origin.y, areaSize, 0f));

            Bounds area = GetArea();
            foreach (WaterWakeSource source in WaterWakeSource.Active)
            {
                source.Track(deltaTime);
                float size = Mathf.InverseLerp(objectSize.x, objectSize.y, source.Size);
                float foam = Mathf.InverseLerp(foamSpeed.x, foamSpeed.y, source.Speed);
                // Рябь соразмерна объекту: стоящий её не создаёт, мелкий и медленный почти не тревожит воду.
                float wave = source.WaveStrength
                             * Mathf.InverseLerp(waveMotion.x, waveMotion.y, source.Speed)
                             * Mathf.Lerp(smallWaveStrength, 1f, size);
                _commands.SetGlobalVector(SourceDataId, new Vector4(size, foam, wave, source.FoamStrength));

                DrawSource(source, area, 0);
            }
        }

        // Где стоят статичные гриды и вода рядом с ними, в которой волны должны стихнуть.
        private void DrawShore()
        {
            _commands.SetRenderTarget(_shore[0]);
            _commands.ClearRenderTarget(false, true, Color.clear);

            Bounds area = GetArea();
            foreach (WaterWakeSource source in WaterWakeSource.Active)
            {
                if (source.IsShore)
                    DrawSource(source, area, 2);
            }

            // Размытие в два прохода. Половина расстояния - это одна сигма. То же самое считает WaterShore для физики.
            WaterWaves water = WaterWaves.Active;
            float shoreDistance = water != null ? water.ShoreDistance : 0f;
            float step = 1f / _shore[0].width;
            float sigma = shoreDistance * 0.5f / areaSize * _shore[0].width;
            _commands.SetGlobalTexture(ShoreRawId, _shore[0]);
            for (int i = 0; i < 2; i++)
            {
                _commands.SetGlobalTexture(ShoreSourceId, _shore[i]);
                _commands.SetGlobalVector(ShoreBlurId, new Vector4(i == 0 ? step : 0f, i == 0 ? 0f : step, i, sigma));
                _commands.SetRenderTarget(_shore[i + 1]);
                _commands.DrawProcedural(Matrix4x4.identity, _material, 3, MeshTopology.Triangles, 3);
            }
        }

        private void DrawSource(WaterWakeSource source, Bounds area, int pass)
        {
            float waterLevel = source.GetWaterLevel(transform.position.y);
            _commands.SetGlobalVector(HullId, new Vector4(
                waterLevel, source.OpenBottom ? source.GetBottom() : 0f, source.OpenBottom ? 1f : 0f, 0f));

            foreach (Renderer target in source.Renderers)
            {
                if (target == null || !target.enabled || !target.gameObject.activeInHierarchy)
                    continue;
                if (!area.Intersects(target.bounds))
                    continue;

                int subMeshes = target.sharedMaterials.Length;
                for (int i = 0; i < subMeshes; i++)
                    _commands.DrawRenderer(target, _material, i, pass);
            }
        }

        private Bounds GetArea()
        {
            return new Bounds(
                new Vector3(_origin.x + areaSize * 0.5f, transform.position.y, _origin.y + areaSize * 0.5f),
                new Vector3(areaSize, 10f, areaSize));
        }

        private Vector2 GetOrigin()
        {
            Vector3 center = transform.position;
            Camera view = Camera.main;
            if (view != null)
                center = WaterSurface.GetFocus(view, center.y);

            // Шаг в целый тексель, иначе след размоется при движении камеры.
            float texel = areaSize / resolution;
            return new Vector2(
                Mathf.Round((center.x - areaSize * 0.5f) / texel) * texel,
                Mathf.Round((center.z - areaSize * 0.5f) / texel) * texel);
        }

        private RenderTexture CreateTexture(string textureName, RenderTextureFormat format, int samples)
        {
            var texture = new RenderTexture(resolution, resolution, 0, format, RenderTextureReadWrite.Linear)
            {
                name = textureName,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = samples
            };
            texture.Create();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;
            return texture;
        }

        private static void Release(ref RenderTexture texture)
        {
            if (texture == null)
                return;

            texture.Release();
            Destroy(texture);
            texture = null;
        }
    }
}
