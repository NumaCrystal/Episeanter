using System;
using UnityEngine;

namespace Episeanter.Content.Shared.Environment
{
    /// <summary>Готовый набор параметров для EnvironmentController. Можно крутить прямо в Play.</summary>
    [CreateAssetMenu(fileName = "NewEnvironment", menuName = "Episeanter/Environment Preset")]
    public sealed class EnvironmentPreset : ScriptableObject
    {
        [SerializeField] private EnvironmentState values = new()
        {
            waveHeight = 0.1f,
            waveSteepness = 0.2f,
            waterTint = Color.white,
            rippleAmount = 0.7f,
            glintAmount = 0.35f,
            waveShade = 0.12f,
            sunColor = Color.white,
            sunIntensity = 2f,
            sunHeight = 50f,
            sunDirection = 330f,
            shadowStrength = 1f,
            ambientTint = Color.white
        };

        public EnvironmentState Values => values;

        /// <summary>Значения поменяли в инспекторе.</summary>
        public static event Action<EnvironmentPreset> Edited;

        private void OnValidate() => Edited?.Invoke(this);
    }
}
