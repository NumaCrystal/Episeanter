using System.Collections.Generic;
using Episeanter.Content.Shared.Maps.Grids;
using Mirror;
using UnityEngine;

namespace Episeanter.Content.Shared.Transforms
{
    /// <summary>
    /// Физический предмет, который может ехать на корабле.
    /// На сервере это обычный Rigidbody: палуба везёт его трением, он скользит, падает и сталкивается.
    /// Клиентам уходит положение относительно корабля, поэтому предмет не дрожит на качке,
    /// а лежащий груз не тратит трафик. Не совмещать с NetworkTransform и NetworkRigidbody.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(500)]
    public sealed class GridPassenger : NetworkBehaviour
    {
        // Подпрыгнувший на волне ящик не считается упавшим за борт.
        private const float DetachDelay = 0.5f;
        private const float MinSupportNormal = 0.4f;
        private const int RepeatsAfterStop = 3;

        [SerializeField, Range(1f, 60f)] private float sendRate = 30f;
        [SerializeField, Min(0f)] private float positionSensitivity = 0.01f;
        [SerializeField, Min(0f)] private float rotationSensitivity = 0.5f;

        private static readonly List<GridPassenger> Active = new();

        private readonly List<Snapshot> _snapshots = new();
        private Rigidbody _body;
        private Snapshot _sent;
        private double _nextSend;
        private int _repeats;
        private float _lastSupport = float.NegativeInfinity;
        private bool _wasKinematic;

        /// <summary>Корабль под предметом или null, если предмет сам по себе.</summary>
        public GridSystem Grid { get; private set; }

        public bool IsOnGrid => Grid != null;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _wasKinematic = _body.isKinematic;
        }

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        /// <summary>
        /// Грид переставили скачком, без скорости: переносим его груз на то же смещение и поворот.
        /// При обычном движении не нужно, там груз везёт трение.
        /// </summary>
        /// <param name="fallSpeed">Лишняя вертикальная скорость, которую у грида срезали при перестановке.</param>
        [Server]
        public static void MoveWithGrid(GridSystem grid, Pose from, Pose to, float fallSpeed)
        {
            Quaternion turn = to.rotation * Quaternion.Inverse(from.rotation);
            foreach (GridPassenger passenger in Active)
            {
                // На одном объекте живут и серверный, и клиентский гриды, поэтому сравниваем объекты.
                if (!passenger.isServer || passenger.Grid == null || passenger.Grid.gameObject != grid.gameObject)
                    continue;

                Rigidbody body = passenger._body;
                Vector3 position = to.position + turn * (body.position - from.position);
                Quaternion rotation = turn * body.rotation;
                passenger.transform.SetPositionAndRotation(position, rotation);
                body.position = position;
                body.rotation = rotation;
                if (body.isKinematic)
                    continue;

                body.linearVelocity = turn * body.linearVelocity - Vector3.up * fallSpeed;
                body.angularVelocity = turn * body.angularVelocity;
            }
        }

        public override void OnStartClient()
        {
            // Физику считает сервер, клиент только показывает.
            if (!isServer)
                _body.isKinematic = true;
        }

        public override void OnStopClient()
        {
            _body.isKinematic = _wasKinematic;
            _snapshots.Clear();
        }

        [ServerCallback]
        private void OnCollisionEnter(Collision collision) => TrySupport(collision);

        [ServerCallback]
        private void OnCollisionStay(Collision collision) => TrySupport(collision);

        private void TrySupport(Collision collision)
        {
            GridSystem grid = FindGrid(collision);
            if (grid == null)
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                // Борт, в который предмет упёрся боком, опорой не считается.
                if (collision.GetContact(i).normal.y < MinSupportNormal)
                    continue;

                Grid = grid;
                _lastSupport = Time.fixedTime;
                return;
            }
        }

        private static GridSystem FindGrid(Collision collision)
        {
            // Ящик на ящике едет на том же корабле.
            if (collision.rigidbody != null && collision.rigidbody.TryGetComponent(out GridPassenger below))
                return below.Grid;
            return collision.collider.GetComponentInParent<GridSystem>();
        }

        private void FixedUpdate()
        {
            if (!isServer)
                return;

            // Уснувшее тело не шлёт событий касания, но с корабля оно никуда не делось.
            if (_body.IsSleeping())
                _lastSupport = Time.fixedTime;
            else if (Time.fixedTime - _lastSupport > DetachDelay)
                Grid = null;
        }

        private void LateUpdate()
        {
            if (isServer)
                SendIfChanged();
            else if (isClient)
                Interpolate();
        }

        private void SendIfChanged()
        {
            double now = NetworkTime.localTime;
            if (now < _nextSend)
                return;

            _nextSend = now + 1.0 / sendRate;
            Snapshot current = Capture(now);
            if (current.IsClose(_sent, positionSensitivity, rotationSensitivity))
            {
                // Канал ненадёжный: последнюю позу повторяем, чтобы она точно дошла.
                if (_repeats <= 0)
                    return;
                _repeats--;
            }
            else
            {
                _sent = current;
                _repeats = RepeatsAfterStop;
            }

            RpcMove(current.GridId, current.Position, current.Rotation, now);
        }

        private Snapshot Capture(double time)
        {
            Transform grid = Grid != null ? Grid.transform : null;
            return new Snapshot
            {
                Time = time,
                GridId = Grid != null ? Grid.netId : 0,
                Position = grid != null ? grid.InverseTransformPoint(transform.position) : transform.position,
                Rotation = grid != null ? Quaternion.Inverse(grid.rotation) * transform.rotation : transform.rotation
            };
        }

        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            if (!initialState)
                return;

            Snapshot current = Capture(NetworkTime.localTime);
            writer.WriteUInt(current.GridId);
            writer.WriteVector3(current.Position);
            writer.WriteQuaternion(current.Rotation);
            writer.WriteDouble(current.Time);
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            if (!initialState)
                return;

            Receive(reader.ReadUInt(), reader.ReadVector3(), reader.ReadQuaternion(), reader.ReadDouble());
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcMove(uint gridId, Vector3 position, Quaternion rotation, double time)
        {
            if (!isServer)
                Receive(gridId, position, rotation, time);
        }

        private void Receive(uint gridId, Vector3 position, Quaternion rotation, double time)
        {
            if (_snapshots.Count > 0)
            {
                Snapshot last = _snapshots[^1];
                // Опоздавшие пакеты не нужны.
                if (time <= last.Time)
                    return;

                // Предмет лежал и поехал: без этой точки он бы плавно полз всё время тишины.
                double interval = 1.0 / sendRate;
                if (time - last.Time > interval * 3.0)
                {
                    last.Time = time - interval;
                    _snapshots.Add(last);
                }
            }

            _snapshots.Add(new Snapshot { Time = time, GridId = gridId, Position = position, Rotation = rotation });
        }

        private void Interpolate()
        {
            if (_snapshots.Count == 0)
                return;

            // Та же шкала времени, что у NetworkRigidbody корабля.
            double now = NetworkTime.time;
            while (_snapshots.Count > 1 && _snapshots[1].Time <= now)
                _snapshots.RemoveAt(0);

            Snapshot from = _snapshots[0];
            if (!from.TryGetWorld(out Vector3 position, out Quaternion rotation))
                return;

            if (_snapshots.Count > 1 && now > from.Time
                && _snapshots[1].TryGetWorld(out Vector3 nextPosition, out Quaternion nextRotation))
            {
                float t = (float)((now - from.Time) / (_snapshots[1].Time - from.Time));
                position = Vector3.Lerp(position, nextPosition, t);
                rotation = Quaternion.Slerp(rotation, nextRotation, t);
            }

            Grid = from.FindGrid();
            transform.SetPositionAndRotation(position, rotation);
        }

        private struct Snapshot
        {
            public double Time;
            public uint GridId;
            public Vector3 Position;
            public Quaternion Rotation;

            public bool IsClose(Snapshot other, float distance, float angle)
                => other.Time > 0.0
                   && GridId == other.GridId
                   && (Position - other.Position).sqrMagnitude <= distance * distance
                   && Quaternion.Angle(Rotation, other.Rotation) <= angle;

            public GridSystem FindGrid()
                => GridId != 0
                   && NetworkClient.spawned.TryGetValue(GridId, out NetworkIdentity identity)
                   && identity != null
                    ? identity.GetComponent<GridSystem>()
                    : null;

            public bool TryGetWorld(out Vector3 position, out Quaternion rotation)
            {
                position = Position;
                rotation = Rotation;
                if (GridId == 0)
                    return true;

                GridSystem grid = FindGrid();
                if (grid == null)
                    return false;

                position = grid.transform.TransformPoint(Position);
                rotation = grid.transform.rotation * Rotation;
                return true;
            }
        }
    }
}
