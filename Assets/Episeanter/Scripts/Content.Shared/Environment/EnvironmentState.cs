using System;
using UnityEngine;

namespace Episeanter.Content.Shared.Environment
{
    /// <summary>Набор параметров окружения. Ходит по сети целиком, поэтому здесь только простые поля.</summary>
    [Serializable]
    public struct EnvironmentState
    {
        [Header("Waves")]
        [Tooltip("Качает и корабли тоже.")]
        [Range(0f, 3f)] public float waveHeight;
        [Range(0f, 1f)] public float waveSteepness;

        [Header("Water")]
        [Tooltip("На этот цвет умножается палитра материала воды. Белый - как в материале.")]
        [ColorUsage(false)] public Color waterTint;
        [Range(0f, 1f)] public float rippleAmount;
        [Range(0f, 1f)] public float glintAmount;
        [Range(0f, 1f)] public float waveShade;

        [Header("Sun")]
        [ColorUsage(false)] public Color sunColor;
        [Min(0f)] public float sunIntensity;
        [Tooltip("Высота над горизонтом, градусы. У самого горизонта солнце гаснет само.")]
        [Range(-10f, 90f)] public float sunHeight;
        [Range(0f, 360f)] public float sunDirection;
        [Range(0f, 1f)] public float shadowStrength;

        [Header("Ambient")]
        [Tooltip("На этот цвет умножается фоновый свет сцены. Белый - как в сцене.")]
        [ColorUsage(false)] public Color ambientTint;

        public static EnvironmentState Lerp(in EnvironmentState a, in EnvironmentState b, float t) => new()
        {
            waveHeight = Mathf.Lerp(a.waveHeight, b.waveHeight, t),
            waveSteepness = Mathf.Lerp(a.waveSteepness, b.waveSteepness, t),
            waterTint = Color.Lerp(a.waterTint, b.waterTint, t),
            rippleAmount = Mathf.Lerp(a.rippleAmount, b.rippleAmount, t),
            glintAmount = Mathf.Lerp(a.glintAmount, b.glintAmount, t),
            waveShade = Mathf.Lerp(a.waveShade, b.waveShade, t),
            sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
            sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
            sunHeight = Mathf.Lerp(a.sunHeight, b.sunHeight, t),
            sunDirection = Mathf.LerpAngle(a.sunDirection, b.sunDirection, t),
            shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),
            ambientTint = Color.Lerp(a.ambientTint, b.ambientTint, t)
        };
    }
}
