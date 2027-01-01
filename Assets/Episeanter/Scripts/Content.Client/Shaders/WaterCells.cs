using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Episeanter.Content.Client.Shaders
{
    /// <summary>
    /// Ускоряет воду: цвет каждой клетки мировой сетки считается один раз в текстуру, а пиксели экрана его читают.
    /// Картинка та же самая. Вешается на объект воды, без компонента вода просто дороже.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    public sealed class WaterCells : MonoBehaviour
    {
        // Запас на сдвиг клеток волнами, в юнитах. Если волна уйдёт дальше, пиксель посчитает цвет сам.
        private const float Margin = 1.5f;
        // Размер текстуры кратен этому числу, чтобы она не пересоздавалась от каждого движения камеры.
        private const int SizeStep = 32;
        private const int MaxSize = 2048;

        private static readonly int RectId = Shader.PropertyToID("_WaterCellsRect");
        private static readonly int DensityId = Shader.PropertyToID("_PixelDensity");

        private Renderer _renderer;
        private CellsPass _pass;

        private void OnEnable()
        {
            _renderer = GetComponent<Renderer>();
            _pass = new CellsPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Shader.SetGlobalVector(RectId, Vector4.zero);
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera view)
        {
            // Камеры рисуются по очереди, и у каждой свои клетки. Чужие ей не подходят.
            Shader.SetGlobalVector(RectId, Vector4.zero);

            bool supported = view.cameraType == CameraType.Game || view.cameraType == CameraType.SceneView;
            Material material = _renderer.sharedMaterial;
            if (!supported || !_renderer.enabled || material == null || !material.HasFloat(DensityId)
                || (view.cullingMask & (1 << gameObject.layer)) == 0
                || view.transform.position.y <= transform.position.y)
                return;

            int pass = material.FindPass("WaterCells");
            if (pass < 0 || !TryGetCells(view, Mathf.Max(material.GetFloat(DensityId), 0.01f), out Vector4 rect))
                return;

            Shader.SetGlobalVector(RectId, rect);
            _pass.Setup(_renderer, material, pass, rect);
            view.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        // Клетки воды, которые видит камера: первая клетка и размер.
        private bool TryGetCells(Camera view, float density, out Vector4 rect)
        {
            rect = default;
            Bounds water = _renderer.bounds;
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var surface = new Plane(Vector3.up, transform.position);
            for (int i = 0; i < 4; i++)
            {
                Ray ray = view.ViewportPointToRay(new Vector3(i & 1, i >> 1, 0f));
                // Луч ушёл за горизонт: берём всю воду.
                if (!surface.Raycast(ray, out float distance))
                {
                    min = new Vector2(water.min.x, water.min.z);
                    max = new Vector2(water.max.x, water.max.z);
                    break;
                }

                Vector3 point = ray.GetPoint(distance);
                min = Vector2.Min(min, new Vector2(point.x, point.z));
                max = Vector2.Max(max, new Vector2(point.x, point.z));
            }

            min = Vector2.Max(min - Vector2.one * Margin, new Vector2(water.min.x, water.min.z));
            max = Vector2.Min(max + Vector2.one * Margin, new Vector2(water.max.x, water.max.z));
            if (min.x >= max.x || min.y >= max.y)
                return false;

            float x = Mathf.Floor(min.x * density);
            float y = Mathf.Floor(min.y * density);
            int width = RoundUp(max.x * density - x);
            int height = RoundUp(max.y * density - y);
            rect = new Vector4(x, y, width, height);

            // Издалека клетка меньше пикселя, и заранее считать её нет смысла.
            return width <= MaxSize && height <= MaxSize
                && (long)width * height < (long)view.pixelWidth * view.pixelHeight;
        }

        private static int RoundUp(float cells) => Mathf.CeilToInt(cells / SizeStep) * SizeStep;

        private sealed class CellsPass : ScriptableRenderPass
        {
            private static readonly int CellsId = Shader.PropertyToID("_WaterCells");
            private static readonly int TargetId = Shader.PropertyToID("_WaterCellsTarget");

            private Renderer _water;
            private Material _material;
            private int _shaderPass;
            private Vector4 _rect;

            public void Setup(Renderer water, Material material, int shaderPass, Vector4 rect)
            {
                _water = water;
                _material = material;
                _shaderPass = shaderPass;
                _rect = rect;
                Shader.SetGlobalVector(TargetId, rect);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                using IRasterRenderGraphBuilder builder =
                    renderGraph.AddRasterRenderPass("Water Cells", out PassData data);

                data.Water = _water;
                data.Material = _material;
                data.ShaderPass = _shaderPass;

                // Альфа нужна: 0 значит, что клетка не посчитана.
                TextureHandle cells = renderGraph.CreateTexture(new TextureDesc((int)_rect.z, (int)_rect.w)
                {
                    name = "Water Cells",
                    format = GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Point,
                    clearBuffer = true,
                    clearColor = Color.clear
                });
                builder.SetRenderAttachment(cells, 0);
                builder.SetGlobalTextureAfterPass(cells, CellsId);
                // Вода читает глубину, картинку сцены, тени и карты берега.
                builder.UseAllGlobalTextures(true);
                builder.AllowPassCulling(false);
                // Через рендерер, чтобы подхватить параметры, которые ставит EnvironmentController.
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                    context.cmd.DrawRenderer(pass.Water, pass.Material, 0, pass.ShaderPass));
            }

            private sealed class PassData
            {
                public Renderer Water;
                public Material Material;
                public int ShaderPass;
            }
        }
    }
}
