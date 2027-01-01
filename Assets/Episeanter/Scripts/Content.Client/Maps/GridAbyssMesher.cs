using System;
using System.Collections.Generic;
using Episeanter.Content.Shared.Maps.Grids;
using UnityEngine;
using UnityEngine.Rendering;

namespace Episeanter.Content.Client.Maps
{
    /// <summary>
    /// Стена основы, которая уходит под воду. Строится только по внешнему контуру острова,
    /// а соседние одинаковые тайлы сливаются в одну полосу на всю длину и глубину.
    /// Основа не меняется, поэтому от поломки и постройки тайлов стена не пересобирается.
    /// </summary>
    internal sealed class GridAbyssMesher : IDisposable
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        // Порядок вершин тот же, что у боков в GridRenderer: x - вдоль полосы, y - верх или низ.
        private static readonly Side[] Sides =
        {
            new(new Vector3Int(1, 0, 0), true, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0)),
            new(new Vector3Int(-1, 0, 0), true, new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0)),
            new(new Vector3Int(0, 0, 1), false, new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0)),
            new(new Vector3Int(0, 0, -1), false, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0))
        };

        private static readonly List<Vector3> Vertices = new();
        private static readonly List<Vector3> Normals = new();
        private static readonly List<Vector2> Uv = new();
        private static readonly List<Vector4> Strips = new();
        private static readonly List<Material> SideMaterials = new();
        private static readonly List<List<int>> Triangles = new();

        private readonly Mesh _mesh;
        private readonly GameObject _object;
        private readonly MeshRenderer _renderer;
        private readonly MaterialPropertyBlock _block = new();
        private (int version, Material material, float depth) _built = (-1, null, 0f);

        public GridAbyssMesher(Transform chunk)
        {
            // Скрытый флаг: след на воде считает такие меши служебными и не принимает стену за корпус.
            _object = new GameObject("Abyss") { hideFlags = HideFlags.DontSave, layer = chunk.gameObject.layer };
            _object.transform.SetParent(chunk, false);
            _mesh = new Mesh { name = "Abyss" };
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _object.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Dispose()
        {
            DestroyObject(_mesh);
            DestroyObject(_object);
        }

        public void Rebuild(GridData data, Vector2Int chunk, Material material, float depth)
        {
            var build = (data.FoundationVersion, material, depth);
            if (_built == build)
                return;

            _built = build;
            Vertices.Clear();
            Normals.Clear();
            Uv.Clear();
            Strips.Clear();
            SideMaterials.Clear();
            foreach (List<int> triangles in Triangles)
                triangles.Clear();

            int size = data.ChunkSize;
            foreach (Side side in Sides)
            {
                for (int line = 0; line < size; line++)
                {
                    int start = 0;
                    while (start < size)
                    {
                        uint tile = GetExposed(data, chunk, side, line, start);
                        int end = start + 1;
                        while (tile != 0 && end < size && GetExposed(data, chunk, side, line, end) == tile)
                            end++;

                        if (tile != 0 && TileVisuals.Instance.TryGetMaterials(tile, out _, out Material sideMaterial))
                            AddStrip(data, chunk, side, line, start, end, tile, sideMaterial, depth);
                        start = end;
                    }
                }
            }

            _mesh.Clear();
            _renderer.enabled = Vertices.Count > 0;
            if (Vertices.Count == 0)
                return;

            _mesh.SetVertices(Vertices);
            _mesh.SetNormals(Normals);
            _mesh.SetUVs(0, Uv);
            _mesh.SetUVs(1, Strips);
            _mesh.subMeshCount = SideMaterials.Count;
            var materials = new Material[SideMaterials.Count];
            for (int i = 0; i < materials.Length; i++)
            {
                _mesh.SetTriangles(Triangles[i], i);
                materials[i] = material;
            }

            _mesh.RecalculateBounds();
            _renderer.sharedMaterials = materials;
            for (int i = 0; i < materials.Length; i++)
                SetLook(i, SideMaterials[i]);
        }

        // Внешний вид берём у бока тайла, а сам материал бездны остаётся общим.
        private void SetLook(int index, Material source)
        {
            _block.Clear();
            Texture atlas = GridRenderer.GetMaterialAtlas(source);
            if (atlas != null)
                _block.SetTexture(BaseMapId, atlas);
            if (source.HasColor(BaseColorId))
                _block.SetColor(BaseColorId, source.GetColor(BaseColorId));
            if (source.HasFloat(SmoothnessId))
                _block.SetFloat(SmoothnessId, source.GetFloat(SmoothnessId));
            _renderer.SetPropertyBlock(_block, index);
        }

        // Тайл основы, у которого с этой стороны никого нет, или 0.
        private static uint GetExposed(GridData data, Vector2Int chunk, Side side, int line, int along)
        {
            Vector3Int position = data.GetGlobalPosition(chunk, side.GetCell(line, along));
            uint tile = data.GetFoundationId(position.x, position.z);
            Vector3Int next = position + side.Normal;
            return tile != 0 && data.GetFoundationId(next.x, next.z) == 0 ? tile : 0;
        }

        private static void AddStrip(
            GridData data, Vector2Int chunk, Side side, int line, int start, int end, uint tile, Material material, float depth)
        {
            int subMesh = SideMaterials.IndexOf(material);
            if (subMesh < 0)
            {
                subMesh = SideMaterials.Count;
                SideMaterials.Add(material);
                if (Triangles.Count == subMesh)
                    Triangles.Add(new List<int>());
            }

            // Край рисуется только там, где ряд тайлов кончился, а не на границе чанка.
            Vector3Int before = data.GetGlobalPosition(chunk, side.GetCell(line, start)) - side.Along;
            Vector3Int after = data.GetGlobalPosition(chunk, side.GetCell(line, end - 1)) + side.Along;
            var strip = new Vector4(
                data.GetFoundationId(before.x, before.z) == tile ? 0f : 1f,
                data.GetFoundationId(after.x, after.z) == tile ? 0f : 1f,
                end - start,
                depth);

            int first = Vertices.Count;
            float plane = line + (side.Normal.x + side.Normal.z > 0 ? 1f : 0f);
            foreach (Vector2 corner in side.Corners)
            {
                float along = Mathf.Lerp(start, end, corner.x);
                float height = corner.y > 0.5f ? 0f : -depth;
                Vertices.Add(side.AlongZ ? new Vector3(plane, height, along) : new Vector3(along, height, plane));
                Normals.Add(side.Normal);
                Uv.Add(new Vector2(along - start, height));
                Strips.Add(strip);
            }

            List<int> triangles = Triangles[subMesh];
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        private static void DestroyObject(UnityEngine.Object target)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(target);
            else
                UnityEngine.Object.DestroyImmediate(target);
        }

        private sealed class Side
        {
            public readonly Vector3Int Normal;
            public readonly Vector3Int Along;
            public readonly bool AlongZ;
            public readonly Vector2[] Corners;

            public Side(Vector3Int normal, bool alongZ, params Vector2[] corners)
            {
                Normal = normal;
                AlongZ = alongZ;
                Along = alongZ ? new Vector3Int(0, 0, 1) : new Vector3Int(1, 0, 0);
                Corners = corners;
            }

            public Vector3Int GetCell(int line, int along)
                => AlongZ ? new Vector3Int(line, 0, along) : new Vector3Int(along, 0, line);
        }
    }
}
