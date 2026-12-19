using System;
using Clonos.AR;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>
    /// Root of the interface: creates one controller per panel, applies the safe area and tells the AR side which
    /// touches belong to the UI. Controllers only talk to the rest of the app through <see cref="ClonosEvents"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ClonosUI : MonoBehaviour
    {
        [SerializeField] ClonosARController ar;
        [SerializeField] VisualTreeAsset assetTag;

        VisualElement root, safeArea;
        AssetLabelController labels;
        AssetDetailsController details;
        IDisposable[] controllers;
        Rect appliedSafeArea;
        Vector2 appliedSize;

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            // Template containers would otherwise swallow touches across the whole screen.
            root.pickingMode = PickingMode.Ignore;
            root.Query<TemplateContainer>().ForEach(t => t.pickingMode = PickingMode.Ignore);
            safeArea = root.Q("safe-area");

            labels = new AssetLabelController(root, assetTag);
            details = new AssetDetailsController(root);
            controllers = new IDisposable[]
            {
                new TopBarController(root),
                new SidebarController(root),
                new VisualizationPanelController(root),
                new RotateZoomPanelController(root),
                labels,
                details
            };
            appliedSafeArea = default;
            ClonosEvents.PointerOverUI = IsOverUI;
        }

        void OnDisable()
        {
            ClonosEvents.PointerOverUI = null;
            if (controllers == null) return;
            foreach (var controller in controllers) controller.Dispose();
            controllers = null;
        }

        // Labels and the info panel follow the model, so they update after the camera has moved.
        void LateUpdate()
        {
            ApplySafeArea();
            var camera = ar.ARCamera;
            labels.Follow(camera);
            details.Follow(camera);
        }

        bool IsOverUI(Vector2 screen)
        {
            var panel = root.panel;
            if (panel == null) return false;
            var point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            return panel.Pick(point) != null;
        }

        void ApplySafeArea()
        {
            var safe = Screen.safeArea;
            var size = root.layout.size;
            if (root.panel == null || float.IsNaN(size.x) || (safe == appliedSafeArea && size == appliedSize)) return;
            appliedSafeArea = safe;
            appliedSize = size;
            var topLeft = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(safe.xMin, Screen.height - safe.yMax));
            var bottomRight = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(safe.xMax, Screen.height - safe.yMin));
            safeArea.style.left = Mathf.Max(0f, topLeft.x);
            safeArea.style.top = Mathf.Max(0f, topLeft.y);
            safeArea.style.right = Mathf.Max(0f, size.x - bottomRight.x);
            safeArea.style.bottom = Mathf.Max(0f, size.y - bottomRight.y);
        }
    }
}
