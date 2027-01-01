using Episeanter.Content.Shared.Maps.Grids;
using UnityEngine;

namespace Episeanter.Content.Shared.Water
{
    /// <summary>
    /// Плавучесть физического предмета: ящик всплывает, качается и кренится на тех же волнах, что и корабли.
    /// Работает там, где считается физика. На клиенте тело кинематическое, и компонент молчит.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WaterFloater : MonoBehaviour
    {
        // Предмет, подпрыгнувший на палубе, ещё не за бортом.
        private const float LeaveDeckDelay = 0.3f;
        private const float MinSupportNormal = 0.4f;
        // Выше этого над спокойной водой волны не достают, считать незачем.
        private const float MaxWaveHeight = 4f;

        [Tooltip("Какая доля предмета сидит под водой. Больше 1 - тонет. От массы не зависит.")]
        [SerializeField, Range(0.1f, 2f)] private float density = 0.6f;
        [SerializeField, Range(0f, 10f)] private float verticalDrag = 4f;
        [SerializeField, Range(0f, 10f)] private float horizontalDrag = 1f;
        [Tooltip("Насколько сильно предмет ложится плашмя на волну. При 0 ящик честно плавает углом вверх.")]
        [SerializeField, Range(0f, 60f)] private float stability = 25f;

        private Rigidbody _body;
        private Vector3 _center;
        private Vector3 _extents;
        private float _lastSupport = float.NegativeInfinity;
        private float _lastSurface;
        private bool _wasInWater;

        /// <summary>Лежит на палубе, а не на воде.</summary>
        public bool IsOnDeck => Time.fixedTime - _lastSupport <= LeaveDeckDelay;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            MeasureColliders();
        }

        private void OnCollisionEnter(Collision collision) => TrySupport(collision);

        private void OnCollisionStay(Collision collision) => TrySupport(collision);

        private void TrySupport(Collision collision)
        {
            if (!IsDeck(collision))
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y < MinSupportNormal)
                    continue;

                _lastSupport = Time.fixedTime;
                return;
            }
        }

        // Волна внутри корпуса может быть выше палубы, но груз она там поднимать не должна.
        // Берег и дно палубой не считаются: с них вода предмет снимет.
        private static bool IsDeck(Collision collision)
        {
            if (collision.rigidbody == null)
                return collision.collider.GetComponentInParent<GridSystem>() != null;
            return !collision.rigidbody.TryGetComponent(out WaterFloater below) || below.IsOnDeck;
        }

        private void FixedUpdate()
        {
            if (_body.isKinematic)
                return;

            // Спящее тело не шлёт касаний, но в воде оно не засыпает, значит, на чём-то лежит.
            if (_body.IsSleeping())
            {
                _lastSupport = Time.fixedTime;
                return;
            }

            WaterWaves water = WaterWaves.Active;
            Vector3 center = _body.position + _body.rotation * _center;
            float reach = _extents.magnitude;
            if (water == null || IsOnDeck || center.y - reach > water.Level + MaxWaveHeight)
            {
                _wasInWater = false;
                return;
            }

            Float(water, center, Mathf.Max(reach, 0.1f));
        }

        private void Float(WaterWaves water, Vector3 center, float step)
        {
            // Под предметом поверхность почти плоская, хватает трёх замеров.
            float surface = water.Level + water.GetHeight(new Vector2(center.x, center.z));
            float slopeX = (water.Level + water.GetHeight(new Vector2(center.x + step, center.z)) - surface) / step;
            float slopeZ = (water.Level + water.GetHeight(new Vector2(center.x, center.z + step)) - surface) / step;

            float rise = _wasInWater ? (surface - _lastSurface) / Time.fixedDeltaTime : 0f;
            _lastSurface = surface;
            _wasInWater = true;

            // Восемь частей предмета, каждая всплывает сама. Отсюда и крен по волне.
            Quaternion rotation = _body.rotation;
            float partMass = _body.mass / 8f;
            float partHeight = PartHeight(rotation);
            float lift = -Physics.gravity.y / density;
            float wet = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                Vector3 offset = rotation * Vector3.Scale(corner, _extents);
                Vector3 point = center + offset;
                float level = surface + slopeX * offset.x + slopeZ * offset.z;
                float submerged = Mathf.Clamp01((level - point.y) / partHeight + 0.5f);
                if (submerged <= 0f)
                    continue;

                wet += submerged / 8f;
                Vector3 velocity = _body.GetPointVelocity(point);
                var acceleration = new Vector3(
                    -velocity.x * horizontalDrag,
                    lift - (velocity.y - rise) * verticalDrag,
                    -velocity.z * horizontalDrag);
                _body.AddForceAtPosition(acceleration * (partMass * submerged), point);
            }

            Vector3 normal = new Vector3(-slopeX, 1f, -slopeZ).normalized;
            Vector3 righting = Vector3.Cross(NearestAxis(rotation, normal), normal);
            _body.AddTorque(righting * (stability * wet), ForceMode.Acceleration);
        }

        // Какой бы стороной предмет ни перевернулся, ляжет он на ближайшую грань.
        private static Vector3 NearestAxis(Quaternion rotation, Vector3 normal)
        {
            Vector3 local = Quaternion.Inverse(rotation) * normal;
            int axis = 0;
            for (int i = 1; i < 3; i++)
            {
                if (Mathf.Abs(local[i]) > Mathf.Abs(local[axis]))
                    axis = i;
            }

            Vector3 face = Vector3.zero;
            face[axis] = Mathf.Sign(local[axis]);
            return rotation * face;
        }

        // Высота одной восьмой с учётом поворота.
        private float PartHeight(Quaternion rotation)
        {
            Vector3 up = Quaternion.Inverse(rotation) * Vector3.up;
            return Mathf.Max(
                0.01f,
                Mathf.Abs(up.x) * _extents.x + Mathf.Abs(up.y) * _extents.y + Mathf.Abs(up.z) * _extents.z);
        }

        // Размер в осях тела. Физика считает его без масштаба, поэтому масштаб учтён здесь.
        private void MeasureColliders()
        {
            Matrix4x4 toBody = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse;
            var bounds = new Bounds();
            bool found = false;
            foreach (Collider part in GetComponentsInChildren<Collider>())
            {
                if (part.isTrigger || !TryGetLocalBounds(part, out Bounds local))
                    continue;

                Matrix4x4 matrix = toBody * part.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    Vector3 point = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(corner, local.extents));
                    if (found)
                        bounds.Encapsulate(point);
                    else
                        bounds = new Bounds(point, Vector3.zero);
                    found = true;
                }
            }

            if (!found)
                Debug.LogWarning("WaterFloater found no colliders and will use a 1 m cube.", this);

            _center = bounds.center;
            _extents = found ? bounds.extents : Vector3.one * 0.5f;
        }

        private static bool TryGetLocalBounds(Collider part, out Bounds bounds)
        {
            switch (part)
            {
                case BoxCollider box:
                    bounds = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    bounds = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                    return true;
                case CapsuleCollider capsule:
                    Vector3 size = Vector3.one * (capsule.radius * 2f);
                    size[capsule.direction] = Mathf.Max(capsule.height, size[capsule.direction]);
                    bounds = new Bounds(capsule.center, size);
                    return true;
                case MeshCollider mesh when mesh.sharedMesh != null:
                    bounds = mesh.sharedMesh.bounds;
                    return true;
                default:
                    bounds = default;
                    return false;
            }
        }
    }
}
