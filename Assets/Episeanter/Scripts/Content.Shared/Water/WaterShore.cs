using System;
using System.Collections.Generic;
using Episeanter.Content.Shared.Maps.Grids;
using UnityEngine;

namespace Episeanter.Content.Shared.Water
{
    /// <summary>
    /// Затишье у статичного грида для физики. Повторяет проход Shore Blur из WaterWake.shader:
    /// правишь одно, правь и другое. Считается по тайлам, поэтому работает и на сервере без графики.
    /// </summary>
    public sealed class WaterShore : IDisposable
    {
        // Размытие, как в шейдере: до 2.4 сигмы в обе стороны.
        private const int Taps = 48;
        private const float TapStep = 0.05f;
        // Значения хранятся в узлах через четверть тайла, между ними плавный переход.
        private const int NodesPerTile = 4;
        private const int MaxNodes = 65536;

        private static readonly List<WaterShore> All = new();

        private readonly GridSystem _grid;
        private readonly Dictionary<Vector2Int, float> _nodes = new();
        private readonly List<float> _weightsX = new();
        private readonly List<float> _weightsZ = new();
        private RectInt _bounds;
        private bool _dirty = true;
        private float _distance;

        public WaterShore(GridSystem grid)
        {
            _grid = grid;
            All.Add(this);
        }

        public void Dispose() => All.Remove(this);

        /// <summary>Тайлы изменились, затишье нужно пересчитать.</summary>
        public void Refresh()
        {
            // Берег острова задаёт основа, а она не меняется.
            if (!_grid.Data.HasFoundation)
                _dirty = true;
        }

        /// <summary>Насколько стихли волны в точке: 0 - открытая вода, 1 - полный штиль.</summary>
        public static float GetCalm(Vector2 positionXZ, float level, float distance)
        {
            if (distance <= 0f)
                return 0f;

            float calm = 0f;
            foreach (WaterShore shore in All)
            {
                if (shore._grid != null && shore._grid.Data != null && shore._grid.transform.position.y < level)
                    calm = Mathf.Max(calm, shore.Sample(positionXZ, distance));
            }

            return calm;
        }

        private float Sample(Vector2 positionXZ, float distance)
        {
            if (_dirty || _distance != distance || _nodes.Count > MaxNodes)
                Rebuild(distance);

            Vector3 origin = _grid.transform.position;
            Vector3 local = _grid.transform.InverseTransformPoint(new Vector3(positionXZ.x, origin.y, positionXZ.y));
            float reach = distance * 0.5f * Taps * TapStep + 1f;
            if (local.x < _bounds.xMin - reach || local.x > _bounds.xMax + reach
                || local.z < _bounds.yMin - reach || local.z > _bounds.yMax + reach)
                return 0f;

            float x = local.x * NodesPerTile;
            float z = local.z * NodesPerTile;
            int x0 = Mathf.FloorToInt(x);
            int z0 = Mathf.FloorToInt(z);
            return Mathf.Lerp(
                Mathf.Lerp(GetNode(x0, z0), GetNode(x0 + 1, z0), x - x0),
                Mathf.Lerp(GetNode(x0, z0 + 1), GetNode(x0 + 1, z0 + 1), x - x0),
                z - z0);
        }

        private void Rebuild(float distance)
        {
            _dirty = false;
            _distance = distance;
            _nodes.Clear();

            GridData data = _grid.Data;
            Vector2Int min = Vector2Int.one * int.MaxValue;
            Vector2Int max = Vector2Int.one * int.MinValue;
            foreach (Vector2Int chunk in data.ChunkPositions)
            {
                Vector2Int corner = chunk * data.ChunkSize;
                min = Vector2Int.Min(min, corner);
                max = Vector2Int.Max(max, corner + Vector2Int.one * data.ChunkSize);
            }

            _bounds = min.x <= max.x ? new RectInt(min, max - min) : default;
        }

        private float GetNode(int x, int z)
        {
            var key = new Vector2Int(x, z);
            if (!_nodes.TryGetValue(key, out float calm))
            {
                calm = Measure((float)x / NodesPerTile, (float)z / NodesPerTile);
                _nodes.Add(key, calm);
            }

            return calm;
        }

        private float Measure(float x, float z)
        {
            if (HasTile(Mathf.FloorToInt(x), Mathf.FloorToInt(z)))
                return 1f;

            int startX = CollectWeights(x, _weightsX);
            int startZ = CollectWeights(z, _weightsZ);
            float blur = 0f;
            for (int i = 0; i < _weightsX.Count; i++)
            {
                for (int j = 0; j < _weightsZ.Count; j++)
                {
                    if (HasTile(startX + i, startZ + j))
                        blur += _weightsX[i] * _weightsZ[j];
                }
            }

            float t = Mathf.Clamp01((blur - 0.01f) / 0.21f);
            return t * t * (3f - 2f * t);
        }

        // Какой вес размытия приходится на каждый тайл вдоль одной оси. Возвращает номер первого тайла.
        private int CollectWeights(float center, List<float> weights)
        {
            float step = _distance * 0.5f * TapStep;
            int start = Mathf.FloorToInt(center - Taps * step);
            weights.Clear();

            float total = 0f;
            for (int i = -Taps; i <= Taps; i++)
            {
                int tile = Mathf.FloorToInt(center + i * step) - start;
                while (weights.Count <= tile)
                    weights.Add(0f);

                float weight = Mathf.Exp(-0.5f * i * i * TapStep * TapStep);
                weights[tile] += weight;
                total += weight;
            }

            for (int i = 0; i < weights.Count; i++)
                weights[i] /= total;
            return start;
        }

        // Основа под выбитым тайлом тоже гасит волны, как и на картинке.
        private bool HasTile(int x, int z)
            => _grid.Data.GetFoundationId(x, z) != 0 || _grid.Data.TryGetTileId(new Vector3Int(x, 0, z), out _);
    }
}
