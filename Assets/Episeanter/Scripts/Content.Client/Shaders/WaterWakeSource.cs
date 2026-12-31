using System.Collections.Generic;
using UnityEngine;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Объект, который оставляет на воде волны и пену.
    /// Форма следа берётся из подводной части мешей, размер и скорость считаются сами.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaterWakeSource : MonoBehaviour
    {
        private const float RefreshInterval = 0.5f;

        internal static readonly List<WaterWakeSource> Active = new();

        [SerializeField, Range(0f, 3f)] private float waveStrength = 1f;
        [SerializeField, Range(0f, 2f)] private float foamStrength = 1f;

        private readonly List<Renderer> _renderers = new();
        private readonly List<Renderer> _found = new();
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;
        private float _nextRefresh;

        internal IReadOnlyList<Renderer> Renderers => _renderers;
        internal float WaveStrength => waveStrength;
        internal float FoamStrength => foamStrength;

        /// <summary>Скорость в плоскости воды, с учётом разворота на месте.</summary>
        public float Speed { get; private set; }

        /// <summary>Характерный размер в юнитах: корень из площади сверху.</summary>
        public float Size { get; private set; }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _lastRotation = transform.rotation;
            Speed = 0f;
            RefreshRenderers();
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        internal void Track(float deltaTime)
        {
            // Чанки корабля пересобираются на ходу, поэтому список обновляется.
            if (Time.time >= _nextRefresh)
                RefreshRenderers();

            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            Vector3 travel = position - _lastPosition;
            travel.y = 0f;
            float turn = Quaternion.Angle(rotation, _lastRotation) * Mathf.Deg2Rad * Size * 0.25f;
            float speed = (travel.magnitude + turn) / deltaTime;

            // Сглаживание: сетевые объекты двигаются рывками.
            Speed = Mathf.Lerp(Speed, speed, 1f - Mathf.Exp(-10f * deltaTime));
            _lastPosition = position;
            _lastRotation = rotation;
        }

        private void RefreshRenderers()
        {
            _nextRefresh = Time.time + RefreshInterval;
            GetComponentsInChildren(_found);
            _renderers.Clear();

            Bounds bounds = default;
            foreach (Renderer candidate in _found)
            {
                if (candidate is not (MeshRenderer or SkinnedMeshRenderer))
                    continue;
                // Служебные маски, например от WaterFoamExclusion.
                if (candidate.gameObject.hideFlags != HideFlags.None)
                    continue;

                if (_renderers.Count == 0)
                    bounds = candidate.bounds;
                else
                    bounds.Encapsulate(candidate.bounds);
                _renderers.Add(candidate);
            }

            Size = Mathf.Sqrt(bounds.size.x * bounds.size.z);
        }
    }
}
