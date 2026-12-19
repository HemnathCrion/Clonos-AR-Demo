using UnityEngine;

namespace Clonos.AR
{
    /// <summary>Shows the pre-built liquid volumes in Tank Flow mode and animates each tank to its own level.</summary>
    [RequireComponent(typeof(ClonosModel))]
    public sealed class ClonosTankFlow : MonoBehaviour
    {
        [SerializeField, Range(0.2f, 5f)] float duration = 1.75f;
        [SerializeField] Color oil = new Color(0.93f, 0.57f, 0.06f);
        [SerializeField] Color oilSurface = new Color(1f, 0.78f, 0.22f);

        static readonly int Fill = Shader.PropertyToID("_FillAmount");
        static readonly int LiquidColor = Shader.PropertyToID("_LiquidColor");
        static readonly int SurfaceColor = Shader.PropertyToID("_SurfaceColor");

        ClonosAsset[] tanks;
        float[] shown, from;
        float elapsed;
        bool active, animating;
        MaterialPropertyBlock block;

        void Awake()
        {
            var assets = GetComponent<ClonosModel>().Assets;
            var count = 0;
            foreach (var a in assets) if (a.liquid != null) count++;
            tanks = new ClonosAsset[count];
            var i = 0;
            foreach (var a in assets) if (a.liquid != null) tanks[i++] = a;
            shown = new float[count];
            from = new float[count];
            block = new MaterialPropertyBlock();
        }

        void OnEnable()
        {
            ClonosEvents.VisualizationModeChanged.Subscribe(OnMode);
            ClonosEvents.TankLevelChanged.Subscribe(OnLevel);
        }

        void OnDisable()
        {
            ClonosEvents.VisualizationModeChanged.Unsubscribe(OnMode);
            ClonosEvents.TankLevelChanged.Unsubscribe(OnLevel);
        }

        void OnMode(VisualizationMode mode)
        {
            var enable = mode == VisualizationMode.TankFlow;
            if (enable == active) return;
            active = enable;
            animating = enable;
            elapsed = 0f;
            for (var i = 0; i < tanks.Length; i++)
            {
                shown[i] = from[i] = 0f;
                if (enable) Apply(i);
                tanks[i].liquid.enabled = enable;
            }
        }

        // New data: ease from whatever is on screen to the new level.
        void OnLevel(ClonosAsset asset)
        {
            if (!active) return;
            for (var i = 0; i < tanks.Length; i++) from[i] = shown[i];
            elapsed = 0f;
            animating = true;
        }

        void Update()
        {
            if (!animating) return;
            elapsed += Time.deltaTime;
            var t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            for (var i = 0; i < tanks.Length; i++)
            {
                shown[i] = Mathf.Lerp(from[i], Mathf.Clamp01(tanks[i].level / 100f), t);
                Apply(i);
            }
            animating = elapsed < duration;
        }

        void Apply(int i)
        {
            block.SetFloat(Fill, shown[i]);
            block.SetColor(LiquidColor, oil);
            block.SetColor(SurfaceColor, oilSurface);
            tanks[i].liquid.SetPropertyBlock(block);
        }
    }
}
