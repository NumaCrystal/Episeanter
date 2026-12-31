using System.Collections;
using Episeanter.Content.Shared.Transforms;
using Episeanter.Content.Shared.Water;
using Mirror;
using UnityEngine;

namespace Episeanter.Content.Server.Maps
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ServerGridSystem), typeof(ServerGridColliders), typeof(Rigidbody))]
    public sealed class DynamicGridMotor : NetworkBehaviour
    {
        [SerializeField] 
        private float rotationX;
        [SerializeField] 
        private float rotationZ;
        [SerializeField]
        private float positionY;

        [SerializeField, Tooltip("Работает, если в сцене есть WaterWaves. Без воды корабль стоит на positionY.")]
        private WaterBuoyancy buoyancy = new WaterBuoyancy();

        [SerializeField, Range(3f, 20f), Tooltip("Насколько упруго вода держит корпус. Меньше - мягче и сильнее проседает под грузом.")]
        private float stiffness = 14f;
        [SerializeField, Min(0f), Tooltip("Как быстро вода гасит разворот. За скорость хода отвечает Linear Damping у Rigidbody.")]
        private float turnDrag = 1f;

        private const float Gravity = 9.81f;
        private const float MaxLift = 100f;
        private const float MaxHeldSpeed = 1f;
        private static readonly WaitForFixedUpdate AfterPhysics = new WaitForFixedUpdate();

        private ServerGridSystem gridSystem;
        private Rigidbody body;
        private ServerGridColliders colliders;
        private bool driving;
        private bool originalUseGravity;
        private Bounds hull;
        private bool floating;
        private int hullVersion;
        private Pose settled;
        private bool hasSettled;
        private Coroutine tracking;

        private void Awake()
        {
            gridSystem = GetComponent<ServerGridSystem>();
            body = GetComponent<Rigidbody>();
            colliders = GetComponent<ServerGridColliders>();
        }

        public override void OnStartServer()
        {
            driving = true;
            originalUseGravity = body.useGravity;
            body.useGravity = false;
            StartTracking();
        }

        public override void OnStopServer()
        {
            driving = false;
            StopTracking();
            if (body != null)
                body.useGravity = originalUseGravity;
        }

        private void OnEnable()
        {
            if (driving)
                StartTracking();
        }

        private void OnDisable() => StopTracking();

        private void StartTracking()
        {
            StopTracking();
            tracking = StartCoroutine(TrackPose());
        }

        private void StopTracking()
        {
            if (tracking != null)
                StopCoroutine(tracking);

            tracking = null;
            hasSettled = false;
        }

        // Поза сразу после шага физики. Всё, что изменилось до следующего шага, сделала не физика.
        private IEnumerator TrackPose()
        {
            while (true)
            {
                yield return AfterPhysics;
                settled = new Pose(transform.position, transform.rotation);
                hasSettled = true;
            }
        }

        // Грид перетащили в редакторе или переставили через transform: груз едет следом.
        private void CarryCargo()
        {
            if (!hasSettled)
                return;

            var current = new Pose(transform.position, transform.rotation);
            if (current.position == settled.position && current.rotation == settled.rotation)
                return;

            body.position = current.position;
            body.rotation = current.rotation;

            // Ход сохраняется и поворачивается вместе с корпусом. А быстрое падение срезаем:
            // иначе корабль, который держат в воздухе мышью, копит скорость и бьёт по грузу.
            // Обычную качку не трогаем, иначе вода не сможет держать корпус.
            Quaternion turn = current.rotation * Quaternion.Inverse(settled.rotation);
            Vector3 velocity = turn * body.linearVelocity;
            float fallSpeed = velocity.y - Mathf.Clamp(velocity.y, -MaxHeldSpeed, MaxHeldSpeed);
            velocity.y -= fallSpeed;
            body.linearVelocity = velocity;
            body.angularVelocity = turn * body.angularVelocity;

            GridPassenger.MoveWithGrid(gridSystem, settled, current, fallSpeed);
            settled = current;
        }

        [Server]
        public void SetRotation(float x, float z)
        {
            rotationX = x;
            rotationZ = z;
        }

        private void FixedUpdate()
        {
            if (!driving || body == null || body.isKinematic)
                return;

            CarryCargo();
            hull = colliders.Hull;

            // Курс и место в плоскости воды принадлежат физике. Отсюда только высота и крен.
            Quaternion heading = GetHeading();
            Quaternion rotation = heading * Quaternion.Euler(rotationX, 0f, rotationZ);

            float height = positionY;
            float heightSpeed = 0f;
            WaterWaves water = WaterWaves.Active;
            if (water != null && hull.size != Vector3.zero)
            {
                height = Float(water, heading, ref rotation);
                heightSpeed = buoyancy.HeightSpeed;
            }
            else
            {
                floating = false;
            }

            Lift(height, heightSpeed, rotation);
            Level(rotation);
        }

        // Куда смотрит нос, без учёта крена.
        private Quaternion GetHeading()
        {
            Vector3 forward = body.rotation * Vector3.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
        }

        private float Float(WaterWaves water, Quaternion heading, ref Quaternion rotation)
        {
            // Качаемся вокруг середины корпуса, а не вокруг угла, где лежит начало грида.
            Vector3 waterline = hull.center;
            waterline.y = hull.min.y + buoyancy.Draft;
            waterline = Vector3.Scale(waterline, transform.lossyScale);

            float current = body.position.y + (body.rotation * waterline).y - water.Level;
            if (!floating)
                buoyancy.Begin(current, body.rotation * Quaternion.Inverse(rotation), heading);
            else if (hullVersion != colliders.Version)
                buoyancy.Recenter(current);

            floating = true;
            hullVersion = colliders.Version;

            buoyancy.Step(
                water,
                body.position + body.rotation * waterline,
                heading,
                new Vector2(hull.size.x, hull.size.z),
                Time.fixedDeltaTime);

            rotation = buoyancy.Tilt * rotation;
            return water.Level + buoyancy.Height - (rotation * waterline).y;
        }

        // Вода держит корпус пружиной. Скорость не переписывается, поэтому толчки,
        // столкновения и вес груза работают как у обычного тела.
        private void Lift(float height, float heightSpeed, Quaternion rotation)
        {
            Vector3 center = body.worldCenterOfMass;
            float target = height + (rotation * body.centerOfMass).y;
            float acceleration = (target - center.y) * stiffness * stiffness
                + (heightSpeed - body.linearVelocity.y) * 2f * stiffness;

            // Вниз не быстрее свободного падения: груз не отрывается от палубы.
            acceleration = Mathf.Clamp(acceleration, -Gravity, MaxLift);
            body.AddForce(Vector3.up * acceleration, ForceMode.Acceleration);
        }

        private void Level(Quaternion rotation)
        {
            Quaternion.FromToRotation(body.rotation * Vector3.up, rotation * Vector3.up)
                .ToAngleAxis(out float angle, out Vector3 axis);

            Vector3 spin = body.angularVelocity;
            Vector3 acceleration = axis * (angle * Mathf.Deg2Rad * stiffness * stiffness) - spin * (2f * stiffness);
            acceleration = Vector3.ClampMagnitude(acceleration, MaxLift);
            // Курс никто не держит, вода только тормозит вращение.
            acceleration.y = -spin.y * turnDrag;
            body.AddTorque(acceleration, ForceMode.Acceleration);
        }

        private void Reset()
        {
            positionY = transform.position.y;
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            if (transform == null)
                return;

            Vector3 current = transform.localEulerAngles;
            transform.localRotation = Quaternion.Euler(rotationX, current.y, rotationZ);
        }
    }
}
