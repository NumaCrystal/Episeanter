using Episeanter.Content.Shared.Water;
using Mirror;
using UnityEngine;
using UnityEngine.Rendering;

namespace Episeanter.Content.Shared.Environment
{
    /// <summary>
    /// Серверный пульт окружения: волны, вода, солнце и фон. Сам ничего не решает,
    /// только плавно переходит к тому, что ему задали. Переход все считают по общему сетевому времени.
    /// </summary>
    [DisallowMultipleComponent]
    // Раньше WaterWaves: волны этого кадра должны взять уже новые значения.
    [DefaultExecutionOrder(-1100)]
    public sealed class EnvironmentController : NetworkBehaviour
    {
        private const float EditTransition = 0.2f;
        // На скольких градусах над горизонтом солнце начинает гаснуть.
        private const float HorizonFade = 6f;

        private static readonly int WaveHeightId = Shader.PropertyToID("_WaveHeight");
        private static readonly int WaveSteepnessId = Shader.PropertyToID("_WaveSteepness");
        private static readonly int WaveShadeId = Shader.PropertyToID("_HeightShade");
        private static readonly int RippleAmountId = Shader.PropertyToID("_RippleAmount");
        private static readonly int GlintAmountId = Shader.PropertyToID("_GlintAmount");
        private static readonly int[] WaterColorIds =
        {
            Shader.PropertyToID("_Color0"),
            Shader.PropertyToID("_Color1"),
            Shader.PropertyToID("_ShoreColorNear"),
            Shader.PropertyToID("_ShoreColorMiddle"),
            Shader.PropertyToID("_ShallowColor"),
            Shader.PropertyToID("_ClearColor"),
            Shader.PropertyToID("_ShoreRippleColor"),
            Shader.PropertyToID("_ShoreGlintColor"),
            Shader.PropertyToID("_ShoreFoamColor"),
            Shader.PropertyToID("_ShoreEdgeColor"),
            Shader.PropertyToID("_RippleColor"),
            Shader.PropertyToID("_GlintColor"),
            Shader.PropertyToID("_EdgeColor"),
            Shader.PropertyToID("_FoamColor")
        };

        [Tooltip("Пресет на старте. Если сменить его в Play на сервере, начнётся плавный переход.")]
        [SerializeField] private EnvironmentPreset preset;
        [Tooltip("Длительность такого перехода, секунды.")]
        [SerializeField, Min(0f)] private float transitionTime = 5f;
        [Tooltip("Пресеты, которые можно включать по имени.")]
        [SerializeField] private EnvironmentPreset[] presets = System.Array.Empty<EnvironmentPreset>();
        [Tooltip("Если пусто, берётся главный направленный свет сцены.")]
        [SerializeField] private Light sun;

        [SyncVar] private Transition _transition;

        private EnvironmentPreset _applied;
        private SceneDefaults _defaults;
        private bool _hasView;
        private MaterialPropertyBlock _block;
        private Renderer _water;

        /// <summary>Контроллер текущей сцены или null.</summary>
        public static EnvironmentController Active { get; private set; }

        /// <summary>Последний включённый пресет. Известен только серверу.</summary>
        public EnvironmentPreset Preset => _applied;

        /// <summary>Параметры на этот момент, с учётом перехода.</summary>
        public EnvironmentState Current
        {
            get
            {
                Transition transition = _transition;
                if (transition.Duration <= 0f)
                    return transition.To;

                float t = Mathf.Clamp01((float)((WaterWaves.Clock - transition.Start) / transition.Duration));
                return EnvironmentState.Lerp(transition.From, transition.To, t * t * (3f - 2f * t));
            }
        }

        private void OnEnable()
        {
            Active = this;
            EnvironmentPreset.Edited += OnPresetEdited;
        }

        private void OnDisable()
        {
            EnvironmentPreset.Edited -= OnPresetEdited;
            if (Active == this)
                Active = null;
            Restore();
        }

        public override void OnStartServer()
        {
            if (preset != null)
                Apply(preset, 0f);
        }

        public override void OnStopServer()
        {
            _applied = null;
            _transition = default;
            Restore();
        }

        public override void OnStopClient() => Restore();

        /// <summary>Перейти к пресету за столько секунд.</summary>
        [Server]
        public void Apply(EnvironmentPreset target, float seconds)
        {
            if (target == null)
            {
                Debug.LogWarning("EnvironmentController was given an empty preset.", this);
                return;
            }

            Set(target.Values, seconds);
            preset = target;
            _applied = target;
        }

        /// <summary>Перейти к пресету из списка по имени ассета.</summary>
        [Server]
        public bool Apply(string presetName, float seconds)
        {
            foreach (EnvironmentPreset candidate in presets)
            {
                if (candidate == null || candidate.name != presetName)
                    continue;

                Apply(candidate, seconds);
                return true;
            }

            Debug.LogWarning($"EnvironmentController has no preset named '{presetName}'.", this);
            return false;
        }

        /// <summary>Перейти к своим значениям. Удобно взять Current, поменять пару полей и вернуть сюда.</summary>
        [Server]
        public void Set(EnvironmentState target, float seconds)
        {
            bool instant = seconds <= 0f || !_transition.Active;
            _transition = new Transition
            {
                Active = true,
                From = instant ? target : Current,
                To = target,
                Start = WaterWaves.Clock,
                Duration = instant ? 0f : seconds
            };
        }

        private void OnPresetEdited(EnvironmentPreset edited)
        {
            if (isServer && edited == _applied)
                Set(edited.Values, EditTransition);
        }

        private void Update()
        {
            // Пресет сменили в инспекторе.
            if (isServer && preset != null && preset != _applied)
                Apply(preset, transitionTime);

            if ((!isServer && !isClient) || !_transition.Active)
                return;

            EnvironmentState state = Current;
            if (WaterWaves.Active != null)
                WaterWaves.Active.OverrideWaves(state.waveHeight, state.waveSteepness);

            // Серверу без графики красить нечего.
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Show(state);
        }

        private void Show(in EnvironmentState state)
        {
            if (!_hasView)
                Remember();

            if (sun != null)
            {
                float horizon = Mathf.SmoothStep(0f, 1f, state.sunHeight / HorizonFade);
                sun.color = state.sunColor;
                sun.intensity = state.sunIntensity * horizon;
                sun.shadowStrength = state.shadowStrength;
                sun.transform.rotation = Quaternion.Euler(state.sunHeight, state.sunDirection, 0f);
            }

            SphericalHarmonicsL2 probe = _defaults.AmbientProbe;
            Color tint = state.ambientTint.linear;
            for (int channel = 0; channel < 3; channel++)
            {
                for (int i = 0; i < 9; i++)
                    probe[channel, i] *= tint[channel];
            }

            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = probe;
            RenderSettings.reflectionIntensity = _defaults.ReflectionIntensity * tint.maxColorComponent;

            ShowWater(state);
        }

        // Через блок свойств: сам материал не меняется, и его по-прежнему можно крутить в Play.
        private void ShowWater(in EnvironmentState state)
        {
            if (_water == null && (WaterWaves.Active == null || !WaterWaves.Active.TryGetComponent(out _water)))
                return;

            Material material = _water.sharedMaterial;
            if (material == null)
                return;

            _block.Clear();
            foreach (int id in WaterColorIds)
            {
                if (material.HasColor(id))
                    _block.SetColor(id, material.GetColor(id) * state.waterTint);
            }

            _block.SetFloat(WaveHeightId, state.waveHeight);
            _block.SetFloat(WaveSteepnessId, state.waveSteepness);
            _block.SetFloat(WaveShadeId, state.waveShade);
            _block.SetFloat(RippleAmountId, state.rippleAmount);
            _block.SetFloat(GlintAmountId, state.glintAmount);
            _water.SetPropertyBlock(_block);
        }

        // Что было в сцене до нас. Возвращаем, когда сеть остановлена.
        private void Remember()
        {
            if (sun == null)
                sun = FindSun();

            _block ??= new MaterialPropertyBlock();
            _defaults = new SceneDefaults
            {
                AmbientMode = RenderSettings.ambientMode,
                AmbientProbe = RenderSettings.ambientProbe,
                ReflectionIntensity = RenderSettings.reflectionIntensity
            };
            if (sun != null)
            {
                _defaults.SunColor = sun.color;
                _defaults.SunIntensity = sun.intensity;
                _defaults.SunShadow = sun.shadowStrength;
                _defaults.SunRotation = sun.transform.rotation;
            }

            _hasView = true;
        }

        private void Restore()
        {
            if (WaterWaves.Active != null)
                WaterWaves.Active.ClearOverride();
            if (!_hasView)
                return;

            _hasView = false;
            RenderSettings.ambientMode = _defaults.AmbientMode;
            RenderSettings.ambientProbe = _defaults.AmbientProbe;
            RenderSettings.reflectionIntensity = _defaults.ReflectionIntensity;
            if (_water != null)
                _water.SetPropertyBlock(null);
            if (sun == null)
                return;

            sun.color = _defaults.SunColor;
            sun.intensity = _defaults.SunIntensity;
            sun.shadowStrength = _defaults.SunShadow;
            sun.transform.rotation = _defaults.SunRotation;
        }

        private static Light FindSun()
        {
            if (RenderSettings.sun != null)
                return RenderSettings.sun;

            foreach (Light candidate in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (candidate.type == LightType.Directional)
                    return candidate;
            }

            return null;
        }

        // Поля открытые: так их читает и пишет Mirror.
        public struct Transition
        {
            public bool Active;
            public EnvironmentState From;
            public EnvironmentState To;
            public double Start;
            public float Duration;
        }

        private struct SceneDefaults
        {
            public AmbientMode AmbientMode;
            public SphericalHarmonicsL2 AmbientProbe;
            public float ReflectionIntensity;
            public Color SunColor;
            public float SunIntensity;
            public float SunShadow;
            public Quaternion SunRotation;
        }
    }
}
