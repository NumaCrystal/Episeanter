using System.Collections.Generic;
using UnityEngine;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Путь одного объекта по воде и четыре тонкие линии вдоль него: две от бортов, две от кормы.
    /// Линии строятся заново каждый кадр: чем старше точка, тем дальше она от оси и тем линия тоньше.
    /// </summary>
    internal sealed class WaterWakeTrail
    {
        private const float PointSpacing = 0.15f;
        // Дольше этого между точками - объект почти стоит, линия прерывается.
        private const float MaxPointInterval = 0.35f;
        private const float TeleportDistance = 4f;
        private const float TailWidth = 0.05f;

        // Сторона, доля полуширины корпуса, доля расстояния до кормы, расхождение, доля времени жизни.
        private static readonly Line[] Lines =
        {
            new(-1f, 1f, 0f, 1f, 1f),
            new(1f, 1f, 0f, 1f, 1f),
            new(-1f, 0.4f, 0.9f, 0.35f, 0.6f),
            new(1f, 0.4f, 0.9f, 0.35f, 0.6f)
        };

        private readonly List<Point> _points = new();
        private float _seed;
        private Vector2 _lastPosition;
        private float _lastTime;
        private float _distance;
        private bool _broken = true;

        public void Reset(Vector2 position)
        {
            _points.Clear();
            _seed = Random.value * 100f;
            _lastPosition = position;
            _lastTime = Time.time;
            _broken = true;
        }

        /// <summary>Запоминает путь. Корпус задан полуразмерами и осями в плоскости воды.</summary>
        public void Track(Vector2 position, Vector2 right, Vector2 extents, bool inWater, in Settings settings)
        {
            float now = Time.time;
            int expired = 0;
            while (expired < _points.Count && now - _points[expired].Time > settings.Lifetime)
                expired++;
            _points.RemoveRange(0, expired);

            Vector2 travel = position - _lastPosition;
            float distance = travel.magnitude;
            float interval = now - _lastTime;
            if (!inWater || distance > TeleportDistance || (distance < PointSpacing && interval > MaxPointInterval))
            {
                _lastPosition = position;
                _lastTime = now;
                _broken = true;
                return;
            }

            if (distance < PointSpacing || interval <= 0f)
                return;

            Vector2 direction = travel / distance;
            float strength = Mathf.InverseLerp(settings.Speed.x, settings.Speed.y, distance / interval);
            if (!_broken)
            {
                // Сглаживание: физика и сеть двигают объекты рывками.
                Point last = _points.Count > 0 ? _points[^1] : default;
                if (_points.Count > 0 && Vector2.Dot(last.Direction, direction) > 0f)
                    direction = (last.Direction + direction).normalized;
                if (_points.Count > 0)
                    strength = Mathf.Lerp(last.Strength, strength, 0.3f);
            }

            // Объект может плыть и боком, поэтому ширина считается поперёк движения, а не по носу.
            var side = new Vector2(direction.y, -direction.x);
            var forward = new Vector2(-right.y, right.x);
            float halfWidth = Mathf.Abs(Vector2.Dot(right, side)) * extents.x + Mathf.Abs(Vector2.Dot(forward, side)) * extents.y;
            float halfLength = Mathf.Abs(Vector2.Dot(right, direction)) * extents.x
                               + Mathf.Abs(Vector2.Dot(forward, direction)) * extents.y;

            _distance += distance;
            _points.Add(new Point
            {
                Position = position,
                Direction = direction,
                HalfWidth = halfWidth,
                HalfLength = halfLength,
                Distance = _distance,
                Time = now,
                Strength = strength,
                Start = _broken
            });
            _lastPosition = position;
            _lastTime = now;
            _broken = false;
        }

        /// <summary>Добавляет линии в общий меш. x вершины uv - яркость, она же свежесть.</summary>
        public void Build(Vector2 position, in Settings settings, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            // Последняя точка едет вместе с объектом, чтобы линия не отставала от борта.
            bool hasHead = !_broken && _points.Count > 0;
            if (hasHead)
            {
                Point head = _points[^1];
                head.Position = position;
                head.Distance += Vector2.Distance(position, _lastPosition);
                head.Time = Time.time;
                head.Start = false;
                _points.Add(head);
            }

            foreach (Line line in Lines)
                BuildLine(line, settings, vertices, uvs, triangles);

            if (hasHead)
                _points.RemoveAt(_points.Count - 1);
        }

        private void BuildLine(in Line line, in Settings settings, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            float lifetime = settings.Lifetime * line.Life;
            for (int i = 0; i < _points.Count; i++)
            {
                bool hasPrevious = i > 0 && !_points[i].Start;
                bool hasNext = i + 1 < _points.Count && !_points[i + 1].Start;
                Vector2 current = GetPosition(i, line, settings);
                Vector2 tangent = (hasNext ? GetPosition(i + 1, line, settings) : current)
                                  - (hasPrevious ? GetPosition(i - 1, line, settings) : current);
                tangent = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : _points[i].Direction;

                float age = Mathf.Clamp01((Time.time - _points[i].Time) / lifetime);
                float fade = _points[i].Strength * (1f - age);
                float half = Mathf.Lerp(settings.Width, TailWidth, age) * 0.5f;
                var normal = new Vector2(tangent.y, -tangent.x) * half;

                int index = vertices.Count;
                vertices.Add(new Vector3(current.x - normal.x, 0f, current.y - normal.y));
                vertices.Add(new Vector3(current.x + normal.x, 0f, current.y + normal.y));
                uvs.Add(new Vector2(fade, 0f));
                uvs.Add(new Vector2(fade, 0f));
                if (!hasPrevious || age >= 1f)
                    continue;

                triangles.Add(index - 2);
                triangles.Add(index - 1);
                triangles.Add(index);
                triangles.Add(index);
                triangles.Add(index - 1);
                triangles.Add(index + 1);
            }
        }

        private Vector2 GetPosition(int index, in Line line, in Settings settings)
        {
            Point point = _points[index];
            float age = Time.time - point.Time;
            var side = new Vector2(point.Direction.y, -point.Direction.x);
            // Изгиб привязан к месту на пути, поэтому линия не дрожит, а только расходится.
            float lane = line.Side * 3.7f + line.Width * 11f + 20f;
            float bend = Mathf.PerlinNoise(point.Distance * 0.6f + _seed, lane) - 0.5f
                         + (Mathf.PerlinNoise(point.Distance * 2.1f + _seed, lane + 50f) - 0.5f) * 0.45f;
            float offset = line.Side * (point.HalfWidth * line.Width + settings.Spread * line.Spread * age)
                           + bend * settings.Bend * Mathf.Clamp01(age);
            return point.Position - point.Direction * (point.HalfLength * line.Back) + side * offset;
        }

        internal struct Settings
        {
            public float Lifetime;
            public float Width;
            public float Spread;
            public float Bend;
            public Vector2 Speed;
        }

        private struct Point
        {
            public Vector2 Position;
            public Vector2 Direction;
            public float HalfWidth;
            public float HalfLength;
            public float Distance;
            public float Time;
            public float Strength;
            public bool Start;
        }

        private readonly struct Line
        {
            public readonly float Side;
            public readonly float Width;
            public readonly float Back;
            public readonly float Spread;
            public readonly float Life;

            public Line(float side, float width, float back, float spread, float life)
            {
                Side = side;
                Width = width;
                Back = back;
                Spread = spread;
                Life = life;
            }
        }
    }
}
