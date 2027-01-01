using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Карты для цвета воды: сколько юнитов до статичного грида и где под водой лежат тайлы.
    /// Первая достаёт на сотни тайлов, вторая мельче и только вокруг камеры. Пересчитываются, только когда изменился берег, сдвинулась камера или настройки.
    /// </summary>
    internal sealed class WaterFarShore : IDisposable
    {
        private const float TexelStep = 0.25f;
        private const int SnapTexels = 16;

        private const int TilesPass = 4;
        private const int SeedPass = 5;
        private const int JumpPass = 6;
        private const int ResolvePass = 7;
        private const int RoundingPass = 8;
        // У дальнего цвета полосы шире, поэтому и скругляются они сильнее.
        private const float FarRounding = 3f;
        private const float ClearRounding = 0.4f;

        private static readonly int AreaId = Shader.PropertyToID("_WakeArea");
        private static readonly int HullId = Shader.PropertyToID("_WakeHull");
        private static readonly int TilesId = Shader.PropertyToID("_WaterFarTiles");
        private static readonly int SeedsId = Shader.PropertyToID("_WaterFarSeeds");
        private static readonly int JumpId = Shader.PropertyToID("_WaterFarJump");
        private static readonly int DataId = Shader.PropertyToID("_WaterFarData");
        private static readonly int SourceId = Shader.PropertyToID("_WaterFarSource");
        private static readonly int BlurId = Shader.PropertyToID("_WaterFarBlur");
        private static readonly int RoundingId = Shader.PropertyToID("_ShoreRounding");
        private static readonly int ShoreAmountId = Shader.PropertyToID("_ShoreColorAmount");
        private static readonly int ShoreDistanceId = Shader.PropertyToID("_ShoreColorDistance");
        private static readonly int ShallowAmountId = Shader.PropertyToID("_ShallowAmount");
        private static readonly int ShallowDistanceId = Shader.PropertyToID("_ShallowDistance");
        private static readonly int ClearAmountId = Shader.PropertyToID("_ClearAmount");
        private static readonly int ClearDistanceId = Shader.PropertyToID("_ClearDistance");
        private static readonly int ClearDepthId = Shader.PropertyToID("_ClearDepth");

        private readonly Material _material;
        private readonly Renderer _water;
        private readonly Layer _shore = new("_WaterFarShore", "_WaterFarRect");
        private readonly Layer _near = new("_WaterNearShore", "_WaterNearRect") { PassesPerFrame = 3 };

        public WaterFarShore(Material material, Renderer water)
        {
            _material = material;
            _water = water;
        }

        public void Dispose()
        {
            _shore.Dispose();
            _near.Dispose();
        }

        /// <summary>Берег изменился, карты нужно пересчитать.</summary>
        public void MarkDirty()
        {
            _shore.Dirty = true;
            _near.Dirty = true;
        }

        /// <param name="viewSize">Сторона видимого квадрата, за его край карта выходит на дальность эффектов.</param>
        public void Draw(CommandBuffer commands, Vector2 center, float viewSize, float waterLevel)
        {
            Material water = _water != null ? _water.sharedMaterial : null;
            float shore = Read(water, ShoreAmountId) > 0f ? Read(water, ShoreDistanceId) : 0f;
            // Ноль дальности - это прозрачная вода ровно над тайлом, карта нужна и ей.
            float clear = Read(water, ClearAmountId) > 0f ? Mathf.Max(Read(water, ClearDistanceId), 0.01f) : 0f;
            float depth = Mathf.Max(Read(water, ClearDepthId), 0.01f);
            float shallow = Read(water, ShallowAmountId) > 0f ? Read(water, ShallowDistanceId) : 0f;
            float rounding = Read(water, RoundingId);
            _shore.Rounding = rounding * FarRounding;
            _near.Rounding = rounding;
            _near.ClearRounding = rounding * ClearRounding;
            DrawLayer(commands, _shore, center, viewSize, waterLevel, shore, clear, depth);
            DrawLayer(commands, _near, center, viewSize, waterLevel, Mathf.Max(shallow, clear), clear, depth);
        }

        private void DrawLayer(
            CommandBuffer commands, Layer layer, Vector2 center, float viewSize, float waterLevel,
            float reach, float clear, float depth)
        {
            if (reach <= 0f)
            {
                layer.Rect = Vector4.zero;
                layer.Step = 0;
                commands.SetGlobalVector(layer.RectId, layer.Rect);
                return;
            }

            float span = viewSize + reach * 2f;
            int size = span > 256f ? 1024 : 512;
            // Клетки кратны четверти тайла и стоят в мире на месте, поэтому при движении камеры ничего не дрожит.
            float texel = Mathf.Ceil(span / (size - SnapTexels) / TexelStep) * TexelStep;
            float snap = texel * SnapTexels;
            float worldSize = texel * size;
            var rect = new Vector4(
                Mathf.Round((center.x - worldSize * 0.5f) / snap) * snap,
                Mathf.Round((center.y - worldSize * 0.5f) / snap) * snap,
                1f / worldSize,
                1f);
            var data = new Vector4(texel, Mathf.Max(clear, 0.01f), depth, reach);

            var look = new Vector3(waterLevel, layer.Rounding, layer.ClearRounding);
            if (layer.Step == 0)
            {
                if (rect == layer.Rect && data == layer.Data && look == layer.Look && !layer.Dirty)
                    return;

                layer.NextRect = rect;
                layer.Data = data;
                layer.Look = look;
                // Если берег изменится во время счёта, флаг встанет снова, и карта посчитается ещё раз.
                layer.Dirty = false;
                layer.CreateTextures(size);
            }

            // По нескольку проходов за вызов, чтобы не было рывка. Пока новая карта готовится, видна старая.
            // Сразу считаем только самую первую.
            int passes = layer.Rect.w < 0.5f ? int.MaxValue : layer.PassesPerFrame;
            do
            {
                Advance(commands, layer, waterLevel);
            }
            while (--passes > 0 && layer.Step != 0);
        }

        private void Advance(CommandBuffer commands, Layer layer, float waterLevel)
        {
            int size = layer.Tiles.width;
            commands.SetGlobalVector(DataId, layer.Data);
            commands.SetGlobalTexture(TilesId, layer.Tiles);
            commands.SetGlobalTexture(SeedsId, layer.Seeds[0]);
            switch (layer.Step)
            {
                case 0:
                    DrawTiles(commands, layer, layer.Data.x * size, waterLevel);
                    layer.Step = 1;
                    return;
                case 1:
                    Blit(commands, layer.Seeds[0], SeedPass);
                    layer.Jump = Mathf.NextPowerOfTwo(Mathf.CeilToInt(layer.Data.w / layer.Data.x));
                    layer.Step = 2;
                    return;
                case 2:
                    commands.SetGlobalVector(JumpId, new Vector4(layer.Jump, size, 0f, 0f));
                    Blit(commands, layer.Seeds[1], JumpPass);
                    (layer.Seeds[0], layer.Seeds[1]) = (layer.Seeds[1], layer.Seeds[0]);
                    layer.Jump /= 2;
                    if (layer.Jump == 0)
                        layer.Step = 3;
                    return;
                case 3:
                    Blit(commands, layer.Maps[1], ResolvePass);
                    layer.Step = 4;
                    return;
                case 4:
                    Round(commands, layer, layer.Maps[1], layer.Blur, new Vector2(1f / size, 0f));
                    layer.Step = 5;
                    return;
                default:
                    Round(commands, layer, layer.Blur, layer.Maps[1], new Vector2(0f, 1f / size));
                    (layer.Maps[0], layer.Maps[1]) = (layer.Maps[1], layer.Maps[0]);
                    layer.Rect = layer.NextRect;
                    layer.Step = 0;
                    commands.SetGlobalTexture(layer.MapId, layer.Maps[0]);
                    commands.SetGlobalVector(layer.RectId, layer.Rect);
                    return;
            }
        }

        private void DrawTiles(CommandBuffer commands, Layer layer, float worldSize, float waterLevel)
        {
            commands.SetRenderTarget(layer.Tiles);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.SetGlobalVector(AreaId, new Vector4(layer.NextRect.x, layer.NextRect.y, worldSize, 0f));

            var area = new Bounds(
                new Vector3(layer.NextRect.x + worldSize * 0.5f, waterLevel, layer.NextRect.y + worldSize * 0.5f),
                new Vector3(worldSize, 1000f, worldSize));
            foreach (WaterWakeSource source in WaterWakeSource.Active)
            {
                if (!source.IsShore)
                    continue;

                commands.SetGlobalVector(HullId, new Vector4(waterLevel, source.GetBottom(), 0f, 0f));
                foreach (Renderer target in source.Renderers)
                {
                    if (target == null || !target.enabled || !target.gameObject.activeInHierarchy
                        || !area.Intersects(target.bounds))
                        continue;

                    int subMeshes = target.sharedMaterials.Length;
                    for (int i = 0; i < subMeshes; i++)
                        commands.DrawRenderer(target, _material, i, TilesPass);
                }
            }
        }

        private void Round(CommandBuffer commands, Layer layer, RenderTexture source, RenderTexture target, Vector2 step)
        {
            commands.SetGlobalTexture(SourceId, source);
            commands.SetGlobalVector(BlurId, new Vector4(
                step.x, step.y, layer.Rounding / layer.Data.x, layer.ClearRounding / layer.Data.x));
            Blit(commands, target, RoundingPass);
        }

        private void Blit(CommandBuffer commands, RenderTexture target, int pass)
        {
            commands.SetRenderTarget(target);
            commands.DrawProcedural(Matrix4x4.identity, _material, pass, MeshTopology.Triangles, 3);
        }

        private static float Read(Material material, int id)
            => material != null && material.HasFloat(id) ? material.GetFloat(id) : 0f;

        private sealed class Layer : IDisposable
        {
            public readonly int MapId;
            public readonly int RectId;
            public readonly RenderTexture[] Seeds = new RenderTexture[2];
            public RenderTexture Tiles;
            public RenderTexture Blur;
            // В юнитах.
            public float Rounding;
            public float ClearRounding;
            // 0 - готовая, 1 - следующая.
            public readonly RenderTexture[] Maps = new RenderTexture[2];
            public Vector4 Rect;
            public Vector4 NextRect;
            public Vector4 Data;
            public Vector3 Look;
            public bool Dirty;
            // У ближней больше: перемены у самого берега заметнее всего.
            public int PassesPerFrame = 1;
            public int Step;
            public int Jump;

            public Layer(string map, string rect)
            {
                MapId = Shader.PropertyToID(map);
                RectId = Shader.PropertyToID(rect);
            }

            public void Dispose()
            {
                Rect = Vector4.zero;
                Step = 0;
                Shader.SetGlobalVector(RectId, Vector4.zero);
                Release(ref Tiles);
                Release(ref Blur);
                Release(ref Seeds[0]);
                Release(ref Seeds[1]);
                Release(ref Maps[0]);
                Release(ref Maps[1]);
            }

            public void CreateTextures(int size)
            {
                if (Tiles != null && Tiles.width == size)
                    return;

                Dispose();
                Tiles = CreateTexture("Water Far Tiles", size, RenderTextureFormat.ARGB32);
                Seeds[0] = CreateTexture("Water Far Seeds", size, RenderTextureFormat.ARGBHalf);
                Seeds[1] = CreateTexture("Water Far Seeds", size, RenderTextureFormat.ARGBHalf);
                Blur = CreateTexture("Water Far Blur", size, RenderTextureFormat.RGHalf);
                Maps[0] = CreateTexture("Water Far Shore", size, RenderTextureFormat.RGHalf);
                Maps[1] = CreateTexture("Water Far Shore", size, RenderTextureFormat.RGHalf);
            }

            private static RenderTexture CreateTexture(string name, int size, RenderTextureFormat format)
            {
                var texture = new RenderTexture(size, size, 0, format, RenderTextureReadWrite.Linear)
                {
                    name = name,
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                texture.Create();
                return texture;
            }

            private static void Release(ref RenderTexture texture)
            {
                if (texture == null)
                    return;

                texture.Release();
                Object.Destroy(texture);
                texture = null;
            }
        }
    }
}
