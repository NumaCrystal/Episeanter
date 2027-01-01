using System.Collections.Generic;
using Episeanter.Content.Shared.Events;
using Episeanter.Content.Shared.Maps.Events;
using Episeanter.Content.Shared.Maps.Grids;
using Mirror;
using UnityEngine;

namespace Episeanter.Content.Server.Maps
{
    /// <summary>
    /// Коллайдеры грида для серверной физики, и у островов, и у кораблей.
    /// Клиентский GridRenderer строит свои по мешу, но на выделенном сервере мешей нет.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ServerGridSystem))]
    [DefaultExecutionOrder(-100)]
    public sealed class ServerGridColliders : NetworkBehaviour
    {
        private ServerGridSystem gridSystem;
        private GridData data;
        private readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        private readonly HashSet<Vector2Int> dirtyChunks = new HashSet<Vector2Int>();
        private bool running;

        /// <summary>Габариты всех тайлов в координатах грида.</summary>
        public Bounds Hull { get; private set; }

        /// <summary>Меняется при каждой перестройке.</summary>
        public int Version { get; private set; }

        private void Awake()
        {
            gridSystem = GetComponent<ServerGridSystem>();
        }

        public override void OnStartServer()
        {
            running = true;
            Refresh();
        }

        public override void OnStopServer()
        {
            running = false;
            Unbind();
        }

        // До шага физики, иначе груз успеет провалиться сквозь только что созданный грид.
        private void FixedUpdate() => Refresh();

        private void LateUpdate() => Refresh();

        private void Refresh()
        {
            if (!running)
                return;

            if (data == null)
            {
                if (gridSystem.Data == null)
                    return;

                Bind(gridSystem.Data);
            }

            if (dirtyChunks.Count == 0)
                return;

            foreach (Vector2Int position in dirtyChunks)
            {
                if (!chunks.TryGetValue(position, out Chunk chunk))
                {
                    chunk = new Chunk();
                    chunks.Add(position, chunk);
                }

                RebuildChunk(position, chunk);
            }

            dirtyChunks.Clear();
            RefreshHull();
        }

        private void RefreshHull()
        {
            Bounds hull = default;
            foreach (Chunk chunk in chunks.Values)
            {
                Vector3 origin = chunk.GameObject.transform.localPosition;
                foreach (BoxCollider box in chunk.Colliders)
                {
                    var bounds = new Bounds(origin + box.center, box.size);
                    if (hull.size == Vector3.zero)
                        hull = bounds;
                    else
                        hull.Encapsulate(bounds);
                }
            }

            Hull = hull;
            Version++;
        }

        private void Bind(GridData gridData)
        {
            data = gridData;
            EventBus.Subscribe<PlaceTileEvent>(OnTileChanged);
            EventBus.Subscribe<RemoveTileEvent>(OnTileChanged);
            foreach (Vector2Int position in data.ChunkPositions)
                dirtyChunks.Add(position);
        }

        private void Unbind()
        {
            if (data != null)
            {
                EventBus.Unsubscribe<PlaceTileEvent>(OnTileChanged);
                EventBus.Unsubscribe<RemoveTileEvent>(OnTileChanged);
            }

            data = null;
            foreach (Chunk chunk in chunks.Values)
                DestroyUnityObject(chunk.GameObject);

            chunks.Clear();
            dirtyChunks.Clear();
        }

        private void OnTileChanged(Vector3Int position, uint tileId)
        {
            dirtyChunks.Add(data.GetChunkPosition(position));
        }
        private void OnTileChanged(PlaceTileEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            OnTileChanged(e.Position, e.TileId);
        }
        private void OnTileChanged(RemoveTileEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            OnTileChanged(e.Position, 0);
        }

        private void RebuildChunk(Vector2Int position, Chunk chunk)
        {
            if (!data.TryGetChunkTiles(position, out Dictionary<Vector3Int, uint> tiles)
                || (tiles.Count == 0 && data.ExportFoundation(position) == null))
            {
                chunks.Remove(position);
                DestroyUnityObject(chunk.GameObject);
                return;
            }

            int chunkSize = data.ChunkSize;
            // Ярус 0 здесь - основа, обычные тайлы на один выше.
            uint[] foundation = data.ExportFoundation(position);
            int heightLimit = data.HeightLimit + 1;
            bool[,,] occupied = new bool[chunkSize, heightLimit, chunkSize];
            foreach (Vector3Int tile in tiles.Keys)
                occupied[tile.x, tile.y + 1, tile.z] = true;
            for (int i = 0; foundation != null && i < foundation.Length; i++)
                occupied[i % chunkSize, 0, i / chunkSize] = foundation[i] != 0;

            if (chunk.GameObject == null)
            {
                chunk.GameObject = new GameObject($"Grid Collider Chunk ({position.x}, {position.y})");
                chunk.GameObject.transform.SetParent(transform, false);
                chunk.GameObject.transform.localPosition = new Vector3(
                    (float)position.x * chunkSize,
                    0,
                    (float)position.y * chunkSize);
                chunks[position] = chunk;
            }

            int colliderIndex = 0;
            for (int y = 0; y < heightLimit; y++)
            {
                for (int z = 0; z < chunkSize; z++)
                {
                    for (int x = 0; x < chunkSize; x++)
                    {
                        if (!occupied[x, y, z])
                            continue;

                        int width = 1;
                        while (x + width < chunkSize && occupied[x + width, y, z])
                            width++;

                        int depth = 1;
                        while (z + depth < chunkSize && CanExpandDepth(occupied, x, y, z + depth, width))
                            depth++;

                        int height = 1;
                        while (y + height < heightLimit
                            && CanExpandHeight(occupied, x, y + height, z, width, depth))
                        {
                            height++;
                        }

                        SetCollider(
                            chunk,
                            colliderIndex++,
                            new Vector3(x + width * 0.5f, y - 1 + height * 0.5f, z + depth * 0.5f),
                            new Vector3(width, height, depth));

                        for (int coveredY = y; coveredY < y + height; coveredY++)
                        {
                            for (int coveredZ = z; coveredZ < z + depth; coveredZ++)
                            {
                                for (int coveredX = x; coveredX < x + width; coveredX++)
                                    occupied[coveredX, coveredY, coveredZ] = false;
                            }
                        }
                    }
                }
            }

            while (chunk.Colliders.Count > colliderIndex)
            {
                int lastIndex = chunk.Colliders.Count - 1;
                DestroyUnityObject(chunk.Colliders[lastIndex]);
                chunk.Colliders.RemoveAt(lastIndex);
            }
        }

        private static bool CanExpandDepth(bool[,,] occupied, int x, int y, int z, int width)
        {
            for (int offsetX = 0; offsetX < width; offsetX++)
            {
                if (!occupied[x + offsetX, y, z])
                    return false;
            }

            return true;
        }

        private static bool CanExpandHeight(bool[,,] occupied, int x, int y, int z, int width, int depth)
        {
            for (int offsetZ = 0; offsetZ < depth; offsetZ++)
            {
                for (int offsetX = 0; offsetX < width; offsetX++)
                {
                    if (!occupied[x + offsetX, y, z + offsetZ])
                        return false;
                }
            }

            return true;
        }

        private static void SetCollider(Chunk chunk, int index, Vector3 center, Vector3 size)
        {
            BoxCollider collider;
            if (index == chunk.Colliders.Count)
            {
                collider = chunk.GameObject.AddComponent<BoxCollider>();
                chunk.Colliders.Add(collider);
            }
            else
            {
                collider = chunk.Colliders[index];
            }

            collider.center = center;
            collider.size = size;
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private static void DestroyUnityObject(Object target)
        {
            if (target == null)
                return;

            // Destroy срабатывает только в конце кадра, а физика до него ещё может сделать шаг.
            if (target is GameObject chunkObject)
                chunkObject.SetActive(false);
            else if (target is Collider collider)
                collider.enabled = false;

            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private sealed class Chunk
        {
            public readonly List<BoxCollider> Colliders = new List<BoxCollider>();
            public GameObject GameObject;
        }
    }
}
