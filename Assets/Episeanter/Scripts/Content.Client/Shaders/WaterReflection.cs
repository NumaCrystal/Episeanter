using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SailingSandbox.Gameplay
{
    /// <summary>
    /// Отражения на воде: вторая камера смотрит на сцену из-под поверхности и рисует её в маленькую текстуру.
    /// Вешается на объект воды. Выключенный компонент выключает и отражения, и их цену.
    /// </summary>
    [DefaultExecutionOrder(3000)]
    [DisallowMultipleComponent]
    public sealed class WaterReflection : MonoBehaviour
    {
        private static readonly int TextureId = Shader.PropertyToID("_WaterReflection");
        private static readonly int ViewId = Shader.PropertyToID("_WaterReflectionView");

        [Tooltip("Что отражается. Слои, которых не видит основная камера, не отражаются никогда.")]
        [SerializeField] private LayerMask layers = ~0;
        [Tooltip("Доля разрешения экрана. Вода всё равно пиксельная, половины хватает.")]
        [SerializeField, Range(0.1f, 1f)] private float resolution = 0.5f;
        [Tooltip("Всё, что ниже этой высоты над водой, не отражается.")]
        [SerializeField, Range(0f, 0.5f)] private float clipOffset = 0.02f;

        private Camera _camera;
        private RenderTexture _texture;

        private void OnEnable()
        {
            var holder = new GameObject("Water Reflection Camera") { hideFlags = HideFlags.HideAndDontSave };
            _camera = holder.AddComponent<Camera>();
            _camera.enabled = false;
            UniversalAdditionalCameraData data = _camera.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(ViewId, Vector4.zero);
            if (_camera != null)
            {
                _camera.targetTexture = null;
                Destroy(_camera.gameObject);
            }

            ReleaseTexture();
        }

        // После всех, кто двигает основную камеру.
        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null || view.transform.position.y <= transform.position.y)
            {
                _camera.enabled = false;
                Shader.SetGlobalVector(ViewId, Vector4.zero);
                return;
            }

            UpdateTexture(view);
            UpdateCamera(view);

            // Шейдер сверяет положение камеры, чтобы отражение не легло в чужой кадр, например в окно Scene.
            Vector3 position = view.transform.position;
            Shader.SetGlobalVector(ViewId, new Vector4(position.x, position.y, position.z, 1f));
            Shader.SetGlobalTexture(TextureId, _texture);
        }

        private void UpdateCamera(Camera view)
        {
            float level = transform.position.y;
            Transform source = view.transform;
            Vector3 position = source.position;
            position.y = 2f * level - position.y;

            // Настоящий поворот вместо зеркальной матрицы: картинка выходит перевёрнутой по горизонтали,
            // зато не нужно выворачивать отсечение граней. Обратно её переворачивает шейдер.
            _camera.transform.SetPositionAndRotation(
                position, Quaternion.LookRotation(Mirror(source.forward), Mirror(source.up)));

            _camera.orthographic = view.orthographic;
            _camera.orthographicSize = view.orthographicSize;
            _camera.fieldOfView = view.fieldOfView;
            _camera.nearClipPlane = view.nearClipPlane;
            _camera.farClipPlane = view.farClipPlane;
            _camera.aspect = view.aspect;
            _camera.cullingMask = view.cullingMask & layers;
            _camera.depth = view.depth - 1f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.clear;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.targetTexture = _texture;

            // Ближняя плоскость ложится на воду: подводная часть корпусов в отражение не попадает.
            _camera.ResetProjectionMatrix();
            _camera.ResetCullingMatrix();
            Matrix4x4 culling = _camera.cullingMatrix;
            Matrix4x4 toCamera = _camera.worldToCameraMatrix;
            Vector3 point = toCamera.MultiplyPoint(new Vector3(position.x, level + clipOffset, position.z));
            Vector3 normal = toCamera.MultiplyVector(Vector3.up).normalized;
            _camera.projectionMatrix = _camera.CalculateObliqueMatrix(
                new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(point, normal)));
            _camera.cullingMatrix = culling;
            _camera.enabled = true;
        }

        private static Vector3 Mirror(Vector3 direction)
        {
            return new Vector3(direction.x, -direction.y, direction.z);
        }

        private void UpdateTexture(Camera view)
        {
            int width = Mathf.Max(16, Mathf.RoundToInt(view.pixelWidth * resolution));
            int height = Mathf.Max(16, Mathf.RoundToInt(view.pixelHeight * resolution));
            if (_texture != null && _texture.width == width && _texture.height == height)
                return;

            _camera.targetTexture = null;
            ReleaseTexture();
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Water Reflection",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private void ReleaseTexture()
        {
            if (_texture == null)
                return;

            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }
    }
}
