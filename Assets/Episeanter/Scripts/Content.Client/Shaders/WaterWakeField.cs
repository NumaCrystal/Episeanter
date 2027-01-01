using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Считает волны, пену и линии следа от всех <see cref="WaterWakeSource"/> в квадрате вокруг камеры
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
        private static readonly int FoamPrevId = Shader.PropertyToID("_WakeFoamPrev");
        private static readonly int FootprintId = Shader.PropertyToID("_WakeFootprint");
        private static readonly int FootprintPrevId = Shader.PropertyToID("_WakeFootprintPrev");
        private static readonly int ScrollId = Shader.PropertyToID("_WakeScroll");
        private static readonly int StepId = Shader.PropertyToID("_WakeStep");
        private static readonly int SpeedsId = Shader.PropertyToID("_WakeSpeeds");
        private static readonly int WavesId = Shader.PropertyToID("_WaterWakeWaves");
        private static readonly int FoamId = Shader.PropertyToID("_WaterWakeFoam");
        private static readonly int TrailId = Shader.PropertyToID("_WaterWakeTrail");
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

        [Header("Trail Lines")]
        [Tooltip("Сколько секунд видны линии за мелкими и крупными объектами.")]
        [SerializeField] private Vector2 trailLifetime = new(2.6f, 4.2f);
        [Tooltip("Толщина линий у борта мелких и крупных объектов, в юнитах.")]
        [SerializeField] private Vector2 trailWidth = new(0.2f, 0.3f);
        [Tooltip("Скорость, с которой линии появляются, и скорость полной яркости.")]
        [SerializeField] private Vector2 trailSpeed = new(0.5f, 2.5f);
        [Tooltip("Как быстро линии расходятся в стороны, юнитов в секунду.")]
        [SerializeField, Range(0f, 2f)] private float trailSpread = 0.3f;
        [SerializeField, Range(0f, 2f)] private float trailBend = 0.45f;
        [Tooltip("Пикселей маски на юнит. Лучше всего совпадает с Pixels Per Unit материала воды.")]
        [SerializeField, Range(4, 32)] private int trailDensity = 16;

        private readonly List<Vector3> _trailVertices = new();
        private readonly List<Vector2> _trailUvs = new();
        private readonly List<int> _trailTriangles = new();
        private readonly RenderTexture[] _waves = new RenderTexture[2];
        private readonly RenderTexture[] _foam = new RenderTexture[2];
        private readonly RenderTexture[] _footprints = new RenderTexture[2];
        private readonly RenderTargetIdentifier[] _targets = new RenderTargetIdentifier[2];
        private RenderTexture _trail;
        private Mesh _trailMesh;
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

            int trailResolution = Mathf.Clamp(Mathf.RoundToInt(areaSize * trailDensity), 64, 4096);
            _trail = CreateTexture("Water Wake Trail", RenderTextureFormat.R8, 4, trailResolution);
            _trailMesh = new Mesh
            {
                name = "Water Wake Trail",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt32
            };
            _trailMesh.MarkDynamic();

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

            Release(ref _trail);
            if (_trailMesh != null)
                Destroy(_trailMesh);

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

            DrawTrails();
            _commands.SetGlobalTexture(TrailId, _trail);
            _commands.SetGlobalTexture(WavesId, _waves[_current]);
            _commands.SetGlobalTexture(FoamId, _foam[_current]);
            _commands.SetGlobalVector(RectId, new Vector4(_origin.x, _origin.y, 1f / areaSize, texel));
            Graphics.ExecuteCommandBuffer(_commands);
        }

        private void DrawFootprints(float deltaTime)
        {
            _commands.SetRenderTarget(_footprints[_currentFootprint]);
            _commands.ClearRenderTarget(false, true, Color.clear);
            _commands.SetGlobalVector(AreaId, new Vector4(_origin.x, _origin.y, areaSize, 0f));

            var area = new Bounds(
                new Vector3(_origin.x + areaSize * 0.5f, transform.position.y, _origin.y + areaSize * 0.5f),
                new Vector3(areaSize, 10f, areaSize));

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
                        _commands.DrawRenderer(target, _material, i, 0);
                }
            }
        }

        private void DrawTrails()
        {
            _trailVertices.Clear();
            _trailUvs.Clear();
            _trailTriangles.Clear();
            foreach (WaterWakeSource source in WaterWakeSource.Active)
            {
                float size = Mathf.InverseLerp(objectSize.x, objectSize.y, source.Size);
                var settings = new WaterWakeTrail.Settings
                {
                    Lifetime = Mathf.Max(0.1f, Mathf.Lerp(trailLifetime.x, trailLifetime.y, size)),
                    Width = Mathf.Lerp(trailWidth.x, trailWidth.y, size),
                    Spread = trailSpread,
                    Bend = trailBend,
                    Speed = trailSpeed
                };
                source.BuildTrail(transform.position.y, settings, _trailVertices, _trailUvs, _trailTriangles);
            }

            _trailMesh.Clear();
            _trailMesh.SetVertices(_trailVertices);
            _trailMesh.SetUVs(0, _trailUvs);
            _trailMesh.SetTriangles(_trailTriangles, 0, false);

            _commands.SetRenderTarget(_trail);
            _commands.ClearRenderTarget(false, true, Color.clear);
            if (_trailTriangles.Count > 0)
                _commands.DrawMesh(_trailMesh, Matrix4x4.identity, _material, 0, 2);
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

        private RenderTexture CreateTexture(string textureName, RenderTextureFormat format, int samples, int size = 0)
        {
            if (size == 0)
                size = resolution;
            var texture = new RenderTexture(size, size, 0, format, RenderTextureReadWrite.Linear)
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
