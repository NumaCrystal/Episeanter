using System;
using UnityEngine;

namespace Episeanter.Content.Shared.Water
{
    /// <summary>
    /// Качка корпуса: подгоняет плоскость под волны по всей площади днища.
    /// Поэтому шлюпка прыгает на каждой волне, а большой корабль их усредняет и почти не качается.
    /// </summary>
    [Serializable]
    public sealed class WaterBuoyancy
    {
        private const float SampleSpacing = 2f;
        private const int MaxSamples = 6;

        [Tooltip("Насколько днище сидит ниже поверхности воды.")]
        [SerializeField, Min(0f)] private float draft = 0.4f;
        [SerializeField, Range(0f, 1.5f)] private float heave = 1f;
        [SerializeField, Range(0f, 1.5f)] private float tilt = 0.8f;
        [SerializeField, Range(0f, 45f)] private float maxTilt = 10f;
        [Tooltip("Инерция корпуса, секунды: у самого маленького и у большого корабля.")]
        [SerializeField] private Vector2 inertia = new(0.08f, 0.35f);

        private Vector3 _state; // высота, уклон вправо, уклон вперёд
        private Vector3 _velocity;

        public float Draft => draft;

        /// <summary>Подъём корпуса относительно спокойной воды.</summary>
        public float Height => _state.x;

        /// <summary>Скорость этого подъёма.</summary>
        public float HeightSpeed => _velocity.x;

        /// <summary>Наклон в мировых осях, его нужно умножить слева на разворот корпуса.</summary>
        public Quaternion Tilt { get; private set; } = Quaternion.identity;

        /// <summary>Начать качку из текущего положения, без рывка.</summary>
        /// <param name="tilt">Уже имеющийся наклон корпуса в мировых осях.</param>
        public void Begin(float height, Quaternion tilt, Quaternion heading)
        {
            Vector3 up = tilt * Vector3.up;
            float steepness = Mathf.Max(0.1f, up.y);
            _state = new Vector3(
                height,
                -Vector3.Dot(up, heading * Vector3.right) / steepness,
                -Vector3.Dot(up, heading * Vector3.forward) / steepness);
            _velocity = Vector3.zero;
            Tilt = tilt;
        }

        /// <summary>Корпус перестроили и его середина сместилась: продолжить с её нынешней высоты.</summary>
        public void Recenter(float height) => _state.x = height;

        public void Step(WaterWaves water, Vector3 center, Quaternion heading, Vector2 size, float deltaTime)
        {
            Vector3 right = heading * Vector3.right;
            Vector3 forward = heading * Vector3.forward;
            int columns = SampleCount(size.x);
            int rows = SampleCount(size.y);

            // Плоскость методом наименьших квадратов по сетке точек.
            float sum = 0f, sumX = 0f, sumZ = 0f, squareX = 0f, squareZ = 0f;
            for (int row = 0; row < rows; row++)
            {
                float z = ((row + 0.5f) / rows - 0.5f) * size.y;
                for (int column = 0; column < columns; column++)
                {
                    float x = ((column + 0.5f) / columns - 0.5f) * size.x;
                    Vector3 point = center + right * x + forward * z;
                    float height = water.GetHeight(new Vector2(point.x, point.z));
                    sum += height;
                    sumX += height * x;
                    sumZ += height * z;
                    squareX += x * x;
                    squareZ += z * z;
                }
            }

            var target = new Vector3(
                sum / (rows * columns) * heave,
                sumX / Mathf.Max(squareX, 0.001f) * tilt,
                sumZ / Mathf.Max(squareZ, 0.001f) * tilt);

            float smoothTime = Mathf.Lerp(inertia.x, inertia.y, Mathf.Sqrt(size.x * size.y) / 12f);
            _state = Vector3.SmoothDamp(
                _state, target, ref _velocity, Mathf.Max(0.01f, smoothTime), Mathf.Infinity, deltaTime);

            Vector3 up = Vector3.up - right * _state.y - forward * _state.z;
            Quaternion.FromToRotation(Vector3.up, up).ToAngleAxis(out float angle, out Vector3 axis);
            // К пределу подходим плавно: резкий упор подбрасывал бы груз.
            Tilt = maxTilt > 0f && angle > 0.0001f
                ? Quaternion.AngleAxis(maxTilt * (float)Math.Tanh(angle / maxTilt), axis)
                : Quaternion.identity;
        }

        private static int SampleCount(float length)
            => Mathf.Clamp(Mathf.CeilToInt(length / SampleSpacing), 2, MaxSamples);
    }
}
