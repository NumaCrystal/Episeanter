using System.Collections.Generic;
using Episeanter.Content.Client.Maps;
using Episeanter.Content.Shared.Events;
using Episeanter.Content.Shared.Maps.Events;
using Episeanter.Content.Shared.Maps.Grids;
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

        // Изменилась форма, положение или набор статичных гридов.
        private static bool _shoreDirty = true;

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
        private bool _isGrid;
        private bool _dirty;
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
            _isGrid = TryGetComponent(out GridRenderer _);
            EventBus.Subscribe<GridMeshRebuiltEvent>(OnMeshRebuilt);
            RefreshRenderers();
            Active.Add(this);
            _shoreDirty |= IsShore;
        }

        private void OnDisable()
        {
            EventBus.Unsubscribe<GridMeshRebuiltEvent>(OnMeshRebuilt);
            Active.Remove(this);
            _shoreDirty |= IsShore;
        }

        // Только помечаем: сколько бы событий ни пришло, пересчёт будет один, в ближайшем обновлении воды.
        private void OnMeshRebuilt(GridMeshRebuiltEvent e)
        {
            if (_isGrid && GridSystem.IsGridEqual(this, e.GridNetId, out _))
                _dirty = true;
        }

        /// <summary>Был ли изменён берег с прошлого вызова.</summary>
        internal static bool ConsumeShoreDirty()
        {
            bool dirty = _shoreDirty;
            _shoreDirty = false;
            return dirty;
        }

        internal void Track(float deltaTime)
        {
            // Грид сам сообщает о переменах, остальные объекты проверяем изредка.
            if (_dirty)
            {
                _dirty = false;
                _shoreDirty |= IsShore;
                RefreshRenderers();
            }
            else if (!_isGrid && Time.time >= _nextRefresh)
            {
                RefreshRenderers();
            }

            Vector3 position = transform.position;
            float yaw = transform.eulerAngles.y;
            Vector3 travel = position - _lastPosition;
            if (IsShore && (travel != Vector3.zero || yaw != _lastYaw))
                _shoreDirty = true;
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
