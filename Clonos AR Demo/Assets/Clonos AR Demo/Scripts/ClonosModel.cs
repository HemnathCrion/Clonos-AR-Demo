using System;
using UnityEngine;

namespace Clonos.AR
{
    /// <summary>
    /// Visualization modes and selection for the optimized plant. Every renderer has one submesh and one shared
    /// material, so switching is a reference swap: no material instances, no allocations, nothing recreated.
    /// </summary>
    public sealed class ClonosModel : MonoBehaviour
    {
        [Serializable]
        public struct Materials
        {
            public Material normal, highlight, xray, blueprint, selectedGhost, line, lineSelected;
        }

        [SerializeField] Materials materials;
        [SerializeField] Renderer[] renderers;
        [SerializeField] Renderer[] edges;
        [SerializeField] ClonosAsset[] assets;

        [Tooltip("Model-space size in metres, filled in when the prefab is built.")]
        public Vector3 size;

        public VisualizationMode Mode { get; private set; }
        public ClonosAsset Selected { get; private set; }
        public ClonosAsset[] Assets => assets;
        public Renderer[] PlantRenderers => renderers;

        public void Setup(Materials set, Renderer[] plant, Renderer[] plantEdges, ClonosAsset[] all)
        {
            materials = set;
            renderers = plant;
            edges = plantEdges;
            assets = all;
        }

        // Tank Flow is the X-ray view plus the liquid volumes.
        Material Surface => Mode == VisualizationMode.Normal ? materials.normal
            : Mode == VisualizationMode.Blueprint ? materials.blueprint : materials.xray;

        public void SetMode(VisualizationMode mode)
        {
            Mode = mode;
            var surface = Surface;
            foreach (var r in renderers) r.sharedMaterial = surface;
            var outlines = mode != VisualizationMode.Normal;
            foreach (var e in edges) { e.enabled = outlines; e.sharedMaterial = materials.line; }
            foreach (var asset in assets) Paint(asset);
        }

        public void Select(ClonosAsset asset)
        {
            var previous = Selected;
            Selected = asset;
            if (previous != null) Paint(previous);
            if (asset != null) Paint(asset);
        }

        void Paint(ClonosAsset asset)
        {
            var selected = asset == Selected;
            var material = selected ? (Mode == VisualizationMode.Normal ? materials.highlight : materials.selectedGhost)
                : Surface;
            foreach (var r in asset.renderers) r.sharedMaterial = material;
            if (asset.edges == null) return;
            asset.edges.enabled = selected || Mode != VisualizationMode.Normal;
            asset.edges.sharedMaterial = selected ? materials.lineSelected : materials.line;
        }

        /// <summary>Nearest asset under the ray. Among overlapping boxes the smallest one wins.</summary>
        public ClonosAsset Pick(Ray ray, RaycastHit[] buffer)
        {
            var count = Physics.RaycastNonAlloc(ray, buffer, 100f);
            ClonosAsset best = null;
            var bestVolume = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var asset = buffer[i].collider.GetComponentInParent<ClonosAsset>();
                if (asset == null || !asset.transform.IsChildOf(transform)) continue;
                var s = buffer[i].collider.bounds.size;
                var volume = s.x * s.y * s.z;
                if (volume >= bestVolume) continue;
                best = asset;
                bestVolume = volume;
            }
            return best;
        }
    }
}
