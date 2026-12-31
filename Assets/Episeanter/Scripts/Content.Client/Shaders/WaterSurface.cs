using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Строит плоскую сетку для шейдера воды и возит её за камерой.
    /// Волны считаются по мировым координатам, поэтому переезд сетки незаметен.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterSurface : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float size = 80f;
        [SerializeField, Min(0.1f)] private float cellSize = 0.5f;
        [SerializeField] private bool followCamera = true;

        private Mesh _mesh;
        private bool _dirty;

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnValidate()
        {
            _dirty = true;
        }

        private void OnDisable()
        {
            if (_mesh == null)
                return;

            if (Application.isPlaying)
                Destroy(_mesh);
            else
                DestroyImmediate(_mesh);
            _mesh = null;
        }

        private void LateUpdate()
        {
            if (_dirty)
                Rebuild();

            if (followCamera && Application.isPlaying)
                Follow(Camera.main);
        }

        private void Follow(Camera target)
        {
            if (target == null)
                return;

            Vector3 position = transform.position;
            Vector3 focus = GetFocus(target, position.y);

            // Шаг в целую клетку, чтобы вершины не "плыли" по волне.
            position.x = Mathf.Round(focus.x / cellSize) * cellSize;
            position.z = Mathf.Round(focus.z / cellSize) * cellSize;
            transform.position = position;
        }

        /// <summary>Точка, в которую камера смотрит на уровне воды.</summary>
        internal static Vector3 GetFocus(Camera target, float waterLevel)
        {
            Transform view = target.transform;
            Vector3 focus = view.position;
            if (view.forward.y < -0.1f)
                focus += view.forward * ((waterLevel - focus.y) / view.forward.y);
            return focus;
        }

        private void Rebuild()
        {
            _dirty = false;
            if (_mesh == null)
            {
                _mesh = new Mesh
                {
                    name = "Water Surface",
                    hideFlags = HideFlags.HideAndDontSave,
                    indexFormat = IndexFormat.UInt32
                };
            }

            int cells = Mathf.Clamp(Mathf.CeilToInt(size / cellSize), 1, 1000);
            int side = cells + 1;
            float half = cells * cellSize * 0.5f;
            var vertices = new Vector3[side * side];
            var triangles = new int[cells * cells * 6];

            for (int z = 0, i = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++, i++)
                    vertices[i] = new Vector3(x * cellSize - half, 0f, z * cellSize - half);
            }

            for (int z = 0, t = 0; z < cells; z++)
            {
                for (int x = 0; x < cells; x++)
                {
                    int i = z * side + x;
                    triangles[t++] = i;
                    triangles[t++] = i + side;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + side;
                    triangles[t++] = i + side + 1;
                }
            }

            _mesh.Clear();
            _mesh.vertices = vertices;
            _mesh.triangles = triangles;
            // Запас, чтобы волны не отсекались по границам плоской сетки.
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(half * 2f + 10f, 10f, half * 2f + 10f));
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
    }
}
