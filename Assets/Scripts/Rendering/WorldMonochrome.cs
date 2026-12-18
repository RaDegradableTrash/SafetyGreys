using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class WorldMonochrome : MonoBehaviour
    {
        private Material material;
        private void OnEnable()
        {
            var shader = Resources.Load<Shader>("Rendering/WorldMonochrome");
            if (shader != null) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (material != null) Graphics.Blit(source, destination, material);
            else Graphics.Blit(source, destination);
        }
        private void OnDisable()
        {
            if (material == null) return;
            if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
            material = null;
        }
    }
}
