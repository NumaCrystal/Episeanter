using Episeanter.Content.Shared.Water;
using UnityEngine;

namespace SailingSandbox.Gameplay
{
    /// <summary>Возит объект по эллипсу носом вперёд и качает на волнах. Нужен только тестовой сцене воды.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class WaterTestMover : MonoBehaviour
    {
        [SerializeField] private Vector2 center;
        [SerializeField] private Vector2 radius = new(5f, 5f);
        [SerializeField] private float speed = 3f;
        [SerializeField] private float startAngle;
        [Tooltip("Разгон с места. Если резче, чем держит трение, груз съедет с палубы.")]
        [SerializeField] private float acceleration = 1.5f;
        [SerializeField] private Vector2 hullSize = new(2f, 4f);
        [SerializeField] private WaterBuoyancy buoyancy = new();

        private Rigidbody _body;
        private float _angle;
        private float _currentSpeed;
        private float _baseHeight;

        private void OnEnable()
        {
            _body = GetComponent<Rigidbody>();
            _angle = startAngle * Mathf.Deg2Rad;
            _baseHeight = transform.position.y;
            _currentSpeed = 0f;
            buoyancy.Begin(0f, Quaternion.identity, Quaternion.identity);
        }

        private void FixedUpdate()
        {
            var tangent = new Vector3(-Mathf.Sin(_angle) * radius.x, 0f, Mathf.Cos(_angle) * radius.y);
            _currentSpeed = Mathf.MoveTowards(_currentSpeed, speed, acceleration * Time.fixedDeltaTime);
            _angle += _currentSpeed * Time.fixedDeltaTime / Mathf.Max(tangent.magnitude, 0.01f);

            var position = new Vector3(
                center.x + Mathf.Cos(_angle) * radius.x,
                _baseHeight,
                center.y + Mathf.Sin(_angle) * radius.y);
            Quaternion rotation = Quaternion.LookRotation(tangent);

            WaterWaves water = WaterWaves.Active;
            if (water != null)
            {
                buoyancy.Step(water, position, rotation, hullSize, Time.fixedDeltaTime);
                position.y += buoyancy.Height;
                rotation = buoyancy.Tilt * rotation;
            }

            // Именно Move: так у палубы есть скорость и она везёт груз.
            _body.MovePosition(position);
            _body.MoveRotation(rotation);
        }
    }
}
