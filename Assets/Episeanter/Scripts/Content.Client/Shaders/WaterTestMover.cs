using UnityEngine;

namespace SailingSandbox.Gameplay
{
    /// <summary>Возит объект по эллипсу носом вперёд. Нужен только тестовой сцене воды.</summary>
    public sealed class WaterTestMover : MonoBehaviour
    {
        [SerializeField] private Vector2 center;
        [SerializeField] private Vector2 radius = new(5f, 5f);
        [SerializeField] private float speed = 3f;
        [SerializeField] private float startAngle;

        private float _angle;

        private void OnEnable()
        {
            _angle = startAngle * Mathf.Deg2Rad;
        }

        private void Update()
        {
            var tangent = new Vector3(-Mathf.Sin(_angle) * radius.x, 0f, Mathf.Cos(_angle) * radius.y);
            _angle += speed * Time.deltaTime / Mathf.Max(tangent.magnitude, 0.01f);
            transform.SetPositionAndRotation(
                new Vector3(
                    center.x + Mathf.Cos(_angle) * radius.x,
                    transform.position.y,
                    center.y + Mathf.Sin(_angle) * radius.y),
                Quaternion.LookRotation(tangent));
        }
    }
}
