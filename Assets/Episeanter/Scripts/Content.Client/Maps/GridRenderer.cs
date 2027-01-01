using System;
using System.Collections.Generic;
using Episeanter.Content.Shared.Maps.Grids;
using Episeanter.Content.Shared.Maps.Tiles;
using Episeanter.Content.Shared.Maps.Events;
using Episeanter.Content.Shared.Events;
using UnityEngine;
using UnityEngine.Rendering;

namespace Episeanter.Content.Client.Maps
{
    [DisallowMultipleComponent]
    public sealed class GridRenderer : MonoBehaviour
    {
        [SerializeField] private bool generateMeshColliders = true;
        [Header("Abyss")]
        [Tooltip("Материал стены под основой острова. Пусто - стены нет.")]
        [SerializeField] private Material abyssMaterial;
        [Tooltip("На сколько тайлов стена уходит вниз. Только картинка, столкновений у неё нет.")]
        [SerializeField, Range(0f, 64f)] private float abyssDepth = 8f;
        private Material damageLayerMaterial;

        private static readonly Vector3Int[] NeighborOffsets =
        {
            new Vector3Int(1, 0, 0),
            new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0),
            new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1),
            new Vector3Int(0, 0, -1)
        };

        private static readonly Vector3[][] FaceVertices =
        {
            new[] { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
            new[] { new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(0, 1, 0), new Vector3(0, 0, 0) },
            new[] { new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0), new Vector3(0, 1, 0) },
            new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1) },
            new[] { new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1), new Vector3(0, 0, 1) },
            new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) }
        };

        private const float AtlasCellCount = 4f;
        // Отступ от края четвертинки в текселях, чтобы не зацепить соседнюю. Больше нельзя: рисунок сожмётся.
        private const float AtlasInset = 0.05f;

        // Края в атласе нарисованы по внешним границам клетки, поэтому клетка ложится на тайл как есть,
        // а соседи вокруг угла записаны в маску с противоположной стороны.
        // Индекс = эта маска:
        //   bit0 = (u-, v-) нижний левый, bit1 = (u+, v-) нижний правый,
        //   bit2 = (u-, v+) верхний левый, bit3 = (u+, v+) верхний правый.
        // Значение = atlasRow * 4 + atlasColumn (ряд 0 = нижний ряд текстуры).
        // Построено по debug_dualgrid_1.png: закрашенный квадрант клетки = тайл есть.
        private static readonly int[] MaskToCellTable =
        {
            0,  // нет
            8,  // BL
            4,  // BR
            12, // BL+BR
            2,  // TL
            10, // TL+BL
            6,  // TL+BR
            14, // TL+BL+BR
            1,  // TR
            9,  // TR+BL
            5,  // TR+BR
            13, // TR+BL+BR
            3,  // TL+TR
            11, // TL+TR+BL
            7,  // TL+TR+BR
            15  // все
        };

        private readonly Dictionary<Vector2Int, ChunkView> views = new Dictionary<Vector2Int, ChunkView>();
        private readonly HashSet<Vector2Int> dirtyChunks = new HashSet<Vector2Int>();
        private readonly HashSet<uint> missingVisuals = new HashSet<uint>();

        private static readonly Vector3[] Patch = new Vector3[4];

        // Тайлы чанка, который сейчас строится, вместе с основой и каймой в один тайл вокруг.
        private uint[] solid = Array.Empty<uint>();
        private bool shapeChanged;
        private GridData data;
        private Rigidbody body;
        private int damageStageCount = 1;
        private float damageLayerHalfTexelU;
        private bool damageOverlayReady;

        public GridData Data => data;

        private bool HasAbyss => data.HasFoundation && abyssMaterial != null && abyssDepth > 0f;

        private bool UseMeshCollider => generateMeshColliders && (body == null || body.isKinematic);

        public Vector3 CellToWorld(Vector3Int position)
            => transform.TransformPoint(position);

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
        }

        public void Bind(GridData gridData)
        {
            Unbind();

            damageLayerMaterial = TileVisuals.Instance.DamageLayerMaterial;

            EventBus.Subscribe<PlaceTileEvent>(OnTilePlaced);
            EventBus.Subscribe<RemoveTileEvent>(OnTileRemoved);
            EventBus.Subscribe<TileHealthChangedEvent>(OnHealthChanged);
            EventBus.Subscribe<ChunkLoadedEvent>(OnChunkLoaded);

            data = gridData ?? throw new ArgumentNullException(nameof(gridData));
            RefreshDamageOverlay();

            foreach (Vector2Int chunkPosition in data.ChunkPositions)
                MarkChunkAndNeighborsDirty(chunkPosition);
        }

        public void Unbind()
        {
            if (data != null)
            {
                EventBus.Unsubscribe<PlaceTileEvent>(OnTilePlaced);
                EventBus.Unsubscribe<RemoveTileEvent>(OnTileRemoved);
                EventBus.Unsubscribe<TileHealthChangedEvent>(OnHealthChanged);
                EventBus.Unsubscribe<ChunkLoadedEvent>(OnChunkLoaded);
                data = null;
            }

            foreach (ChunkView view in views.Values)
                DestroyView(view);

            views.Clear();
            dirtyChunks.Clear();
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void OnValidate()
        {
            if (Application.isPlaying && isActiveAndEnabled && data != null)
                RefreshDamageOverlay();
        }

        private void OnTileChanged(Vector3Int position, uint tileId)
        {
            shapeChanged = true;
            MarkAffectedChunksDirty(position);
        }
        private void OnTilePlaced(PlaceTileEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            // На хосте то же событие раньше приходит от серверных данных, а клиентские ещё старые.
            if (data.GetTileId(e.Position) == e.TileId)
                OnTileChanged(e.Position, e.TileId);
        }
        private void OnTileRemoved(RemoveTileEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            if (data.GetTileId(e.Position) == 0)
                OnTileChanged(e.Position, 0);
        }

        private void OnHealthChanged(TileHealthChangedEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            dirtyChunks.Add(data.GetChunkPosition(e.Position));
        }

        private void OnChunkLoaded(ChunkLoadedEvent e)
        {
            if(!GridSystem.IsGridEqual(this, e.GridNetId, out _))
                return;

            MarkChunkAndNeighborsDirty(e.ChunkPosition);
        }

        private void MarkChunkAndNeighborsDirty(Vector2Int chunkPosition)
        {
            shapeChanged = true;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                    dirtyChunks.Add(new Vector2Int(chunkPosition.x + x, chunkPosition.y + z));
            }
        }

        private void MarkAffectedChunksDirty(Vector3Int position)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (TryGetNeighborPosition(position, new Vector3Int(x, 0, z), out Vector3Int neighbor))
                        dirtyChunks.Add(data.GetChunkPosition(neighbor));
                }
            }
        }

        private void LateUpdate()
        {
            if (data == null || dirtyChunks.Count == 0)
                return;

            foreach (Vector2Int chunkPosition in dirtyChunks)
                RebuildChunk(chunkPosition);

            dirtyChunks.Clear();
            if (!shapeChanged)
                return;

            shapeChanged = false;
            EventBus.Publish(new GridMeshRebuiltEvent { GridNetId = data.GridNetId });
        }

        private void RebuildChunk(Vector2Int position)
        {
            if (!data.TryGetChunkTiles(position, out Dictionary<Vector3Int, uint> tiles)
                || (tiles.Count == 0 && data.ExportFoundation(position) == null))
            {
                if (views.TryGetValue(position, out ChunkView oldView))
                {
                    views.Remove(position);
                    DestroyView(oldView);
                }

                return;
            }

            if (!views.TryGetValue(position, out ChunkView chunk))
            {
                chunk = CreateView(position);
                views.Add(position, chunk);
            }

            List<Vector3> vertices = chunk.Vertices;
            List<Vector2> uv = chunk.Uv;
            List<Material> materials = chunk.Materials;
            List<List<int>> trianglesByMaterial = chunk.TrianglesByMaterial;
            Mesh mesh = chunk.MeshFilter.sharedMesh;
            chunk.MeshCollider.sharedMesh = null;
            vertices.Clear();
            uv.Clear();
            materials.Clear();
            chunk.MaterialIndices.Clear();
            chunk.AtlasInsets.Clear();
            for (int i = 0; i < trianglesByMaterial.Count; i++)
                trianglesByMaterial[i].Clear();

            FillSolid(position, tiles);
            foreach (KeyValuePair<Vector3Int, uint> tileEntry in tiles)
            {
                if (!TileVisuals.Instance.TryGetMaterials(tileEntry.Value, out Material topMaterial, out Material sideMaterial))
                {
                    if (missingVisuals.Add(tileEntry.Value))
                        Debug.LogWarning($"No visuals registered in TileVisuals for tile ID {tileEntry.Value}.", this);
                    continue;
                }

                for (int face = 0; face < NeighborOffsets.Length; face++)
                {
                    if (face == 3)
                        continue;

                    if (GetSolid(tileEntry.Key + NeighborOffsets[face]) != 0)
                        continue;

                    AddChunkFace(chunk, tileEntry.Key, face, tileEntry.Value,
                        face == 2 ? topMaterial : sideMaterial);
                }
            }

            AddFoundationFaces(position, chunk);

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = materials.Count;
            for (int i = 0; i < materials.Count; i++)
                mesh.SetTriangles(trianglesByMaterial[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            bool meshCollider = UseMeshCollider;
            chunk.MeshCollider.enabled = meshCollider;
            chunk.MeshCollider.sharedMesh = meshCollider && materials.Count > 0 ? mesh : null;
            if (!chunk.HasSameMaterials(materials))
            {
                chunk.RendererMaterials = materials.ToArray();
                chunk.MeshRenderer.sharedMaterials = chunk.RendererMaterials;
            }

            RebuildDamageMesh(position, chunk, tiles);
            RebuildAbyss(position, chunk);
        }

        // Соседей спрашиваем по многу раз на тайл, поэтому один раз раскладываем их в плоский массив.
        private void FillSolid(Vector2Int chunkPosition, Dictionary<Vector3Int, uint> tiles)
        {
            int side = data.ChunkSize + 2;
            int length = side * side * (data.HeightLimit + 1);
            if (solid.Length == length)
                Array.Clear(solid, 0, length);
            else
                solid = new uint[length];

            foreach (KeyValuePair<Vector3Int, uint> tile in tiles)
                solid[GetSolidIndex(tile.Key)] = tile.Value;

            uint[] foundation = data.ExportFoundation(chunkPosition);
            for (int i = 0; foundation != null && i < foundation.Length; i++)
                solid[GetSolidIndex(new Vector3Int(i % data.ChunkSize, -1, i / data.ChunkSize))] = foundation[i];

            Vector3Int origin = data.GetGlobalPosition(chunkPosition, Vector3Int.zero);
            for (int z = -1; z <= data.ChunkSize; z++)
            {
                bool edge = z < 0 || z == data.ChunkSize;
                for (int x = -1; x <= data.ChunkSize; x += edge ? 1 : data.ChunkSize + 1)
                {
                    for (int y = -1; y < data.HeightLimit; y++)
                    {
                        var local = new Vector3Int(x, y, z);
                        if (TryGetNeighborPosition(origin, local, out Vector3Int neighbor)
                            && data.TryGetSolidId(neighbor, out uint tileId))
                            solid[GetSolidIndex(local)] = tileId;
                    }
                }
            }
        }

        private int GetSolidIndex(Vector3Int local)
        {
            int side = data.ChunkSize + 2;
            return ((local.y + 1) * side + local.z + 1) * side + local.x + 1;
        }

        // Тайл или основа в координатах чанка, не дальше одного тайла за его краем.
        private uint GetSolid(Vector3Int local)
            => local.y < -1 || local.y >= data.HeightLimit ? 0 : solid[GetSolidIndex(local)];

        private void AddChunkFace(ChunkView chunk, Vector3Int localPosition, int face, uint tileId, Material material)
        {
            if (!chunk.MaterialIndices.TryGetValue(material, out int materialIndex))
            {
                materialIndex = chunk.Materials.Count;
                chunk.MaterialIndices.Add(material, materialIndex);
                chunk.Materials.Add(material);
                Texture atlas = GetMaterialAtlas(material);
                chunk.AtlasInsets.Add(atlas != null
                    ? new Vector2(AtlasInset * AtlasCellCount / atlas.width, AtlasInset * AtlasCellCount / atlas.height)
                    : Vector2.zero);
                if (materialIndex == chunk.TrianglesByMaterial.Count)
                    chunk.TrianglesByMaterial.Add(new List<int>());
                else
                    chunk.TrianglesByMaterial[materialIndex].Clear();
            }

            AddDualGridFace(
                localPosition,
                face,
                tileId,
                chunk.AtlasInsets[materialIndex],
                chunk.Vertices,
                chunk.Uv,
                chunk.TrianglesByMaterial[materialIndex]);
        }

        // Основу видно сверху только там, где над ней выбили тайл.
        private void AddFoundationFaces(Vector2Int chunkPosition, ChunkView chunk)
        {
            uint[] foundation = data.ExportFoundation(chunkPosition);
            if (foundation == null)
                return;

            for (int i = 0; i < foundation.Length; i++)
            {
                if (foundation[i] == 0)
                    continue;

                var local = new Vector3Int(i % data.ChunkSize, -1, i / data.ChunkSize);
                if (GetSolid(local + Vector3Int.up) != 0
                    || !TileVisuals.Instance.TryGetMaterials(foundation[i], out Material topMaterial, out _))
                    continue;

                AddChunkFace(chunk, local, 2, foundation[i], topMaterial);
            }
        }

        private void RebuildAbyss(Vector2Int position, ChunkView chunk)
        {
            if (HasAbyss)
            {
                chunk.Abyss ??= new GridAbyssMesher(chunk.GameObject.transform);
                chunk.Abyss.Rebuild(data, position, abyssMaterial, abyssDepth);
                return;
            }

            chunk.Abyss?.Dispose();
            chunk.Abyss = null;
        }

        private ChunkView CreateView(Vector2Int position)
        {
            var chunkObject = new GameObject($"Chunk ({position.x}, {position.y})");
            chunkObject.transform.SetParent(transform, false);
            chunkObject.transform.localPosition = new Vector3(
                (float)position.x * data.ChunkSize,
                0,
                (float)position.y * data.ChunkSize);

            var view = new ChunkView(chunkObject);
            view.MeshFilter.sharedMesh = new Mesh
            {
                name = chunkObject.name,
                indexFormat = IndexFormat.UInt32
            };
            view.MeshFilter.sharedMesh.MarkDynamic();
            return view;
        }

        private static void DestroyView(ChunkView view)
        {
            view.Abyss?.Dispose();
            // Destroy сработает только в конце кадра, а GridMeshRebuiltEvent придёт раньше.
            view.GameObject.SetActive(false);
            DestroyUnityObject(view.MeshFilter.sharedMesh);
            DestroyUnityObject(view.DamageMeshFilter.sharedMesh);
            DestroyUnityObject(view.GameObject);
        }

        private void RefreshDamageOverlay()
        {
            damageOverlayReady = false;
            damageStageCount = 1;
            damageLayerHalfTexelU = 0f;

            if (damageLayerMaterial != null)
            {
                Texture texture = damageLayerMaterial.HasProperty("_BaseMap")
                    ? damageLayerMaterial.GetTexture("_BaseMap")
                    : null;
                if (texture == null && damageLayerMaterial.HasProperty("_MainTex"))
                    texture = damageLayerMaterial.GetTexture("_MainTex");

                if (texture == null)
                {
                    Debug.LogError(
                        $"Damage layer material '{damageLayerMaterial.name}' must have a texture assigned to _BaseMap or _MainTex.",
                        this);
                }
                else if (texture.height <= 0 || texture.width % texture.height != 0)
                {
                    Debug.LogError(
                        $"Damage layer material '{damageLayerMaterial.name}' has a {texture.width}x{texture.height} texture. " +
                        "Its horizontal damage frames must be square and fill the texture height.",
                        this);
                }
                else
                {
                    damageStageCount = texture.width / texture.height;
                    damageLayerHalfTexelU = 0.5f / texture.width;
                    damageOverlayReady = true;
                }
            }

            foreach (Vector2Int chunkPosition in views.Keys)
                dirtyChunks.Add(chunkPosition);
        }

        private int GetDamageStage(float health, float maxHealth)
        {
            if (health >= maxHealth)
                return -1;

            float damageFraction = 1f - health / maxHealth;
            return Mathf.Clamp(Mathf.FloorToInt(damageFraction * damageStageCount), 0, damageStageCount - 1);
        }

        private void RebuildDamageMesh(Vector2Int chunkPosition, ChunkView chunk, Dictionary<Vector3Int, uint> tiles)
        {
            Mesh mesh = chunk.DamageMeshFilter.sharedMesh;
            mesh.Clear();
            chunk.DamageVertices.Clear();
            chunk.DamageUv.Clear();
            chunk.DamageTriangles.Clear();

            if (!damageOverlayReady)
            {
                chunk.DamageMeshRenderer.enabled = false;
                return;
            }

            TileRegistry registry = TileRegistry.Instance;
            foreach (KeyValuePair<Vector3Int, uint> tileEntry in tiles)
            {
                Vector3Int globalPosition = data.GetGlobalPosition(chunkPosition, tileEntry.Key);
                if (!data.TryGetHealth(globalPosition, out float health)
                    || !registry.TryGetDefinition(tileEntry.Value, out TileDefinition definition))
                    continue;

                int stage = GetDamageStage(health, definition.MaxHealth);
                if (stage < 0)
                    continue;

                for (int face = 0; face < NeighborOffsets.Length; face++)
                {
                    if (face == 3)
                        continue;

                    if (TryGetNeighborPosition(globalPosition, NeighborOffsets[face], out Vector3Int neighbor)
                        && data.TryGetTileId(neighbor, out _))
                        continue;

                    AddDamageFace(
                        tileEntry.Key,
                        face,
                        stage,
                        chunk.DamageVertices,
                        chunk.DamageUv,
                        chunk.DamageTriangles);
                }
            }

            if (chunk.DamageTriangles.Count == 0)
            {
                chunk.DamageMeshRenderer.enabled = false;
                return;
            }

            mesh.SetVertices(chunk.DamageVertices);
            mesh.SetUVs(0, chunk.DamageUv);
            mesh.SetTriangles(chunk.DamageTriangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            chunk.DamageMeshRenderer.sharedMaterial = damageLayerMaterial;
            chunk.DamageMeshRenderer.enabled = true;
        }

        private void AddDamageFace(
            Vector3Int tilePosition,
            int faceIndex,
            int stage,
            List<Vector3> vertices,
            List<Vector2> uv,
            List<int> triangles)
        {
            Vector3[] face = FaceVertices[faceIndex];
            Vector3 offset = (Vector3)NeighborOffsets[faceIndex] * 0.001f;
            GetFaceTangentAxes(faceIndex, out int uAxis, out int vAxis);
            int firstVertex = vertices.Count;

            float stageStart = (float)stage / damageStageCount;
            float stageWidth = 1f / damageStageCount;
            for (int i = 0; i < face.Length; i++)
            {
                Vector3 corner = face[i];
                vertices.Add(tilePosition + corner + offset);
                uv.Add(new Vector2(
                    stageStart + damageLayerHalfTexelU
                        + GetAxisValue(corner, uAxis) * (stageWidth - 2f * damageLayerHalfTexelU),
                    GetAxisValue(corner, vAxis)));
            }

            triangles.Add(firstVertex);
            triangles.Add(firstVertex + 1);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex);
            triangles.Add(firstVertex + 2);
            triangles.Add(firstVertex + 3);
        }

        private void AddDualGridFace(
            Vector3Int tilePosition,
            int faceIndex,
            uint tileId,
            Vector2 atlasInset,
            List<Vector3> vertices,
            List<Vector2> uv,
            List<int> triangles)
        {
            Vector3[] face = FaceVertices[faceIndex];
            GetFaceTangentAxes(faceIndex, out int uAxis, out int vAxis);
            Vector3[] patch = Patch;

            for (int cornerIndex = 0; cornerIndex < face.Length; cornerIndex++)
            {
                Vector3 corner = face[cornerIndex];
                Vector3 next = face[(cornerIndex + 1) % face.Length];
                Vector3 previous = face[(cornerIndex + face.Length - 1) % face.Length];
                Vector3 center = (corner + next + previous + face[(cornerIndex + 2) % face.Length]) * 0.25f;
                patch[0] = corner;
                patch[1] = (corner + next) * 0.5f;
                patch[2] = center;
                patch[3] = (previous + corner) * 0.5f;

                int mask = GetDualGridMask(tilePosition, corner, uAxis, vAxis, tileId);
                MaskToAtlasCell(mask, out int atlasColumn, out int atlasRow);

                int firstVertex = vertices.Count;
                for (int i = 0; i < patch.Length; i++)
                {
                    vertices.Add(tilePosition + patch[i]);
                    float cellU = InsetAtlasQuadrant(
                        GetAxisValue(patch[i], uAxis), GetAxisValue(corner, uAxis), atlasInset.x);
                    float cellV = InsetAtlasQuadrant(
                        GetAxisValue(patch[i], vAxis), GetAxisValue(corner, vAxis), atlasInset.y);
                    uv.Add(new Vector2(
                        (atlasColumn + cellU) / AtlasCellCount,
                        (atlasRow + cellV) / AtlasCellCount));
                }

                triangles.Add(firstVertex);
                triangles.Add(firstVertex + 1);
                triangles.Add(firstVertex + 2);
                triangles.Add(firstVertex);
                triangles.Add(firstVertex + 2);
                triangles.Add(firstVertex + 3);
            }
        }

        private static void MaskToAtlasCell(int mask, out int column, out int row)
        {
            int cell = MaskToCellTable[mask & 15];
            column = cell & 3;
            row = cell >> 2;
        }

        internal static Texture GetMaterialAtlas(Material material)
        {
            if (material.HasProperty("_BaseMap"))
                return material.GetTexture("_BaseMap");

            return material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        }

        private int GetDualGridMask(
            Vector3Int tilePosition,
            Vector3 corner,
            int uAxis,
            int vAxis,
            uint tileId)
        {
            int mask = 0;
            int cornerU = Mathf.RoundToInt(GetAxisValue(corner, uAxis));
            int cornerV = Mathf.RoundToInt(GetAxisValue(corner, vAxis));
            for (int bit = 0; bit < 4; bit++)
            {
                int directionU = (bit & 1) == 0 ? -1 : 1;
                int directionV = (bit & 2) == 0 ? -1 : 1;
                var offset = new Vector3Int();
                SetAxisValue(ref offset, uAxis, GetCornerOffset(cornerU, directionU));
                SetAxisValue(ref offset, vAxis, GetCornerOffset(cornerV, directionV));

                if (GetSolid(tilePosition + offset) == tileId)
                    mask |= 1 << (3 - bit);
            }

            return mask;
        }

        private static float InsetAtlasQuadrant(float value, float corner, float inset)
        {
            float start = corner * 0.5f;
            return Mathf.Clamp(value, start + inset, start + 0.5f - inset);
        }

        private static int GetCornerOffset(int cornerCoordinate, int direction)
        {
            if (cornerCoordinate == 0)
                return direction < 0 ? -1 : 0;

            return direction < 0 ? 0 : 1;
        }

        private static void GetFaceTangentAxes(int faceIndex, out int uAxis, out int vAxis)
        {
            if (faceIndex < 2)
            {
                uAxis = 2;
                vAxis = 1;
            }
            else if (faceIndex < 4)
            {
                uAxis = 0;
                vAxis = 2;
            }
            else
            {
                uAxis = 0;
                vAxis = 1;
            }
        }

        private static float GetAxisValue(Vector3 value, int axis)
        {
            switch (axis)
            {
                case 0: return value.x;
                case 1: return value.y;
                default: return value.z;
            }
        }

        private static void SetAxisValue(ref Vector3Int value, int axis, int component)
        {
            switch (axis)
            {
                case 0: value.x = component; break;
                case 1: value.y = component; break;
                default: value.z = component; break;
            }
        }

        private static bool TryGetNeighborPosition(
            Vector3Int position,
            Vector3Int offset,
            out Vector3Int neighbor)
        {
            long x = (long)position.x + offset.x;
            long y = (long)position.y + offset.y;
            long z = (long)position.z + offset.z;
            if (x < int.MinValue || x > int.MaxValue
                || y < -1 || y > int.MaxValue
                || z < int.MinValue || z > int.MaxValue)
            {
                neighbor = default;
                return false;
            }

            neighbor = new Vector3Int((int)x, (int)y, (int)z);
            return true;
        }

        private static void DestroyUnityObject(UnityEngine.Object target)
        {
            if (target == null)
                return;

            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private sealed class ChunkView
        {
            public readonly GameObject GameObject;
            public readonly MeshFilter MeshFilter;
            public readonly MeshRenderer MeshRenderer;
            public readonly MeshCollider MeshCollider;
            public readonly GameObject DamageGameObject;
            public readonly MeshFilter DamageMeshFilter;
            public readonly MeshRenderer DamageMeshRenderer;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            public readonly List<Vector3> DamageVertices = new List<Vector3>();
            public readonly List<Vector2> DamageUv = new List<Vector2>();
            public readonly List<int> DamageTriangles = new List<int>();
            public readonly List<Material> Materials = new List<Material>();
            public readonly Dictionary<Material, int> MaterialIndices = new Dictionary<Material, int>();
            public readonly List<Vector2> AtlasInsets = new List<Vector2>();
            public readonly List<List<int>> TrianglesByMaterial = new List<List<int>>();
            public Material[] RendererMaterials = Array.Empty<Material>();
            public GridAbyssMesher Abyss;

            public ChunkView(GameObject gameObject)
            {
                GameObject = gameObject;
                MeshFilter = gameObject.AddComponent<MeshFilter>();
                MeshRenderer = gameObject.AddComponent<MeshRenderer>();
                MeshCollider = gameObject.AddComponent<MeshCollider>();

                DamageGameObject = new GameObject($"{gameObject.name} Damage Layer");
                DamageGameObject.transform.SetParent(gameObject.transform, false);
                DamageMeshFilter = DamageGameObject.AddComponent<MeshFilter>();
                DamageMeshRenderer = DamageGameObject.AddComponent<MeshRenderer>();
                DamageMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                DamageMeshRenderer.receiveShadows = false;
                DamageMeshFilter.sharedMesh = new Mesh
                {
                    name = $"{gameObject.name} Damage Layer",
                    indexFormat = IndexFormat.UInt32
                };
                DamageMeshFilter.sharedMesh.MarkDynamic();
            }

            public bool HasSameMaterials(List<Material> materials)
            {
                if (RendererMaterials.Length != materials.Count)
                    return false;

                for (int i = 0; i < RendererMaterials.Length; i++)
                {
                    if (RendererMaterials[i] != materials[i])
                        return false;
                }

                return true;
            }
        }
    }
}