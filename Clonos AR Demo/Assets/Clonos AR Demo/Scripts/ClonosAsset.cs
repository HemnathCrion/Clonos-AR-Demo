using UnityEngine;

namespace Clonos.AR
{
    /// <summary>One interactive plant asset. Lives on the asset root, above its LOD renderers.</summary>
    [DisallowMultipleComponent]
    public sealed class ClonosAsset : MonoBehaviour
    {
        public string assetName;
        public string assetId;
        [Tooltip("Object name in the source model; use it to map live data.")]
        public string tagName;
        public string assetType;

        [Header("Data (simulated until a backend supplies it)")]
        public string status = "Operational";
        public float temperature = 32f;
        public float pressure = 1.2f;
        [Tooltip("Liquid level in percent.")]
        public float level = 76f;
        public string maintenance = "Normal";
        public bool simulated = true;

        public Renderer[] renderers;
        public Renderer edges;
        [Tooltip("Only tanks with a measurable shell have one.")]
        public Renderer liquid;
        [Tooltip("Where labels and the info panel attach, in this object's space.")]
        public Vector3 labelPoint;

        public bool IsTank => assetType == "Tank";
        public bool HoldsWater => tagName.StartsWith("Fire_Water", System.StringComparison.Ordinal);
        /// <summary>Water tanks report a level too, but only oil tanks have a liquid volume.</summary>
        public bool HasLevel => IsTank && (liquid != null || HoldsWater);
        public Vector3 LabelPosition => transform.TransformPoint(labelPoint);
    }
}
