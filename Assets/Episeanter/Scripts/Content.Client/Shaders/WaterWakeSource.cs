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

        [Tooltip("У меша нет дна, как у блочных гридов. Тогда каждая его часть считается сплошной до самого низа.")]
        [SerializeField] private bool openBottom;
        [Tooltip("Объект плавает и качается вместе с водой: ватерлиния закреплена на корпусе.")]
        [SerializeField] private bool floating;
        [Tooltip("Высота ватерлинии над началом координат объекта. Для кораблей равна осадке мотора.")]
        [SerializeField] private float waterline = 0.4f;

        private readonly List<Renderer> _renderers = new();
        private readonly List<Renderer> _found = new();
        private Vector3 _lastPosition;
        private float _lastYaw;
        private float _nextRefresh;

        internal IReadOnlyList<Renderer> Renderers => _renderers;
        internal float WaveStrength => waveStrength;
        internal float FoamStrength => foamStrength;
        internal bool OpenBottom => openBottom;

        /// <summary>Статичный грид: стоит на месте, волны на него не заходят.</summary>
        internal bool IsShore => openBottom && !floating;

        internal float GetWaterLevel(float calmLevel)
            => floating ? transform.position.y + waterline : calmLevel;

        /// <summary>
        /// Низ всего объекта. По отдельным мешам нельзя: у чанков в середине грида есть только верхняя грань.
        /// </summary>
        internal float GetBottom()
        {
            float bottom = float.PositiveInfinity;
            foreach (Renderer target in _renderers)
            {
                if (target == null)
                    continue;

                Bounds bounds = target.bounds;
                // Пустые меши, например слой повреждений без повреждений.
                if (bounds.size != Vector3.zero)
                    bottom = Mathf.Min(bottom, bounds.min.y);
            }

            return bottom;
        }

        /// <summary>Скорость в плоскости воды, с учётом разворота на месте.</summary>
        public float Speed { get; private set; }

        /// <summary>Характерный размер в юнитах: корень из площади сверху.</summary>
        public float Size { get; private set; }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _lastYaw = transform.eulerAngles.y;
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
            float yaw = transform.eulerAngles.y;
            Vector3 travel = position - _lastPosition;
            travel.y = 0f;
            // Только разворот: от качки на месте пена не нужна.
            float turn = Mathf.Abs(Mathf.DeltaAngle(yaw, _lastYaw)) * Mathf.Deg2Rad * Size * 0.25f;
            float speed = (travel.magnitude + turn) / deltaTime;

            // Сглаживание: сетевые объекты двигаются рывками.
            Speed = Mathf.Lerp(Speed, speed, 1f - Mathf.Exp(-10f * deltaTime));
            _lastPosition = position;
            _lastYaw = yaw;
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
                if (candidate.gameObject.hideFlags != HideFlags.None || !candidate.enabled)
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
