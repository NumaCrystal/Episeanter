using System.Collections.Generic;
using UnityEngine;

namespace SailingSandbox.Gameplay
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterFoamExclusion : MonoBehaviour
    {
        private const string MaskShaderName = "Hidden/Water Foam Exclusion";
        private const string MaskObjectName = "Water Foam Exclusion Mask";

        private const int MaxBoxes = 16;

        private static readonly List<WaterFoamExclusion> Active = new();
        private static readonly Matrix4x4[] Boxes = new Matrix4x4[MaxBoxes];
        private static readonly int BoxesId = Shader.PropertyToID("_WaterFoamExclusionBoxes");
        private static readonly int BoxCountId = Shader.PropertyToID("_WaterFoamExclusionCount");

        private GameObject _maskObject;
        private MeshFilter _filter;

        private void OnEnable()
        {
            _filter = GetComponent<MeshFilter>();
            Active.Add(this);
            CreateMask();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            if (Active.Count == 0)
                Shader.SetGlobalInt(BoxCountId, 0);
            DestroyMask();
        }

        private void LateUpdate()
        {
            // Общий список достаточно отправить один раз за кадр.
            if (Active[0] == this)
                UploadBoxes();
        }

        private static void UploadBoxes()
        {
            int count = 0;
            for (int i = 0; i < Active.Count && count < MaxBoxes; i++)
            {
                Mesh mesh = Active[i]._filter.sharedMesh;
                if (mesh == null)
                    continue;

                // Небольшой запас, чтобы поверхность объекта попадала внутрь.
                Bounds bounds = mesh.bounds;
                Matrix4x4 box = Active[i].transform.localToWorldMatrix
                                * Matrix4x4.TRS(bounds.center, Quaternion.identity, bounds.size + Vector3.one * 0.05f);
                Boxes[count++] = box.inverse;
            }

            Shader.SetGlobalMatrixArray(BoxesId, Boxes);
            Shader.SetGlobalInt(BoxCountId, count);
        }

        private void OnDestroy()
        {
            DestroyMask();
        }

        private void CreateMask()
        {
            if (_maskObject != null)
                return;

            MeshFilter sourceFilter = GetComponent<MeshFilter>();
            MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();
            Shader maskShader = Shader.Find(MaskShaderName);

            if (sourceFilter.sharedMesh == null || sourceRenderer == null || maskShader == null)
                return;

            _maskObject = new GameObject(MaskObjectName);
            _maskObject.transform.SetParent(transform, false);
            _maskObject.hideFlags = HideFlags.HideAndDontSave;

            MeshFilter maskFilter = _maskObject.AddComponent<MeshFilter>();
            maskFilter.sharedMesh = sourceFilter.sharedMesh;

            MeshRenderer maskRenderer = _maskObject.AddComponent<MeshRenderer>();
            maskRenderer.sharedMaterial = new Material(maskShader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            maskRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            maskRenderer.receiveShadows = false;
            maskRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            maskRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        private void DestroyMask()
        {
            if (_maskObject == null)
                return;

            MeshRenderer maskRenderer = _maskObject.GetComponent<MeshRenderer>();
            if (maskRenderer != null && maskRenderer.sharedMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(maskRenderer.sharedMaterial);
                else
                    DestroyImmediate(maskRenderer.sharedMaterial);
            }

            if (Application.isPlaying)
                Destroy(_maskObject);
            else
                DestroyImmediate(_maskObject);

            _maskObject = null;
        }
    }
}
