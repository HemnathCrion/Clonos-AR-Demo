using System;
using Clonos.AR;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>The single floating info panel, kept beside the selected asset and joined to it by a line.</summary>
    sealed class AssetDetailsController : IDisposable
    {
        const float Gap = 46f, Edge = 8f;

        readonly VisualElement root, panel, connector, safeArea, topBar, bottomBar;
        readonly Label title, status, idValue, tagValue, levelKey, levelValue, temperature, pressure, type, maintenance, source;
        readonly Button detailsButton;
        readonly VisualElement[] extra;
        ClonosAsset asset;
        Vector2 lineFrom, lineTo;
        bool lineVisible, expanded;

        public AssetDetailsController(VisualElement root)
        {
            this.root = root;
            panel = root.Q("asset-details-panel");
            connector = root.Q("connector");
            safeArea = root.Q("safe-area");
            topBar = root.Q("top-bar");
            bottomBar = root.Q("bottom-bar");
            title = root.Q<Label>("asset-name");
            status = root.Q<Label>("asset-status");
            idValue = root.Q<Label>("id-value");
            tagValue = root.Q<Label>("tag-value");
            levelKey = root.Q<Label>("level-key");
            levelValue = root.Q<Label>("level-value");
            levelValue.AddToClassList("level");
            temperature = root.Q<Label>("temperature-value");
            pressure = root.Q<Label>("pressure-value");
            type = root.Q<Label>("type-value");
            maintenance = root.Q<Label>("maintenance-value");
            source = root.Q<Label>("data-source");
            detailsButton = root.Q<Button>("details-button");
            extra = new[] { root.Q("type-row"), root.Q("maintenance-row") };
            connector.generateVisualContent += DrawConnector;

            root.Q<Button>("close-button").clicked += Close;
            root.Q<Button>("details-close-button").clicked += Close;
            detailsButton.clicked += () => Expand(!expanded);

            ClonosEvents.AssetSelected.Subscribe(Show);
            ClonosEvents.AssetDeselected.Subscribe(Hide);
            ClonosEvents.AssetDataUpdated.Subscribe(OnData);
            ClonosEvents.PanelVisibilityChanged.Subscribe(OnCovered);
        }

        public void Dispose()
        {
            ClonosEvents.AssetSelected.Unsubscribe(Show);
            ClonosEvents.AssetDeselected.Unsubscribe(Hide);
            ClonosEvents.AssetDataUpdated.Unsubscribe(OnData);
            ClonosEvents.PanelVisibilityChanged.Unsubscribe(OnCovered);
            connector.generateVisualContent -= DrawConnector;
        }

        static void Close() => ClonosEvents.AssetSelectRequested.Raise(null);

        void Show(ClonosAsset selected)
        {
            asset = selected;
            Expand(false);
            Fill();
            panel.RemoveFromClassList("hidden");
        }

        void Hide(bool _)
        {
            asset = null;
            panel.AddToClassList("hidden");
            lineVisible = false;
            connector.MarkDirtyRepaint();
        }

        void OnData(ClonosAsset changed) { if (changed == asset) Fill(); }

        // Settings and the reset menu take the screen while they are open.
        void OnCovered(bool covered)
        {
            panel.EnableInClassList("covered", covered);
            connector.EnableInClassList("covered", covered);
        }

        void Expand(bool value)
        {
            expanded = value;
            foreach (var row in extra) row.EnableInClassList("hidden", !value);
            detailsButton.text = value ? "Less" : "View Details";
        }

        void Fill()
        {
            var water = asset.HoldsWater;
            title.text = Title(asset).ToUpperInvariant();
            status.text = string.IsNullOrEmpty(asset.status) ? "N/A" : asset.status;
            idValue.text = asset.assetId;
            tagValue.text = asset.tagName;
            levelKey.text = water ? "Water Level" : "Oil Level";
            levelValue.text = asset.HasLevel ? $"{asset.level:0}%" : "N/A";
            temperature.text = $"{asset.temperature:0}°C";
            pressure.text = $"{asset.pressure:0.0} bar";
            type.text = asset.assetType;
            maintenance.text = asset.maintenance;
            source.text = asset.simulated ? "Simulated values, not live plant data" : "Live data";
        }

        static string Title(ClonosAsset a)
        {
            // Source names such as "T09_O" say little, so storage tanks are titled by their asset number.
            var coded = a.IsTank && a.tagName.Length > 1 && a.tagName[0] == 'T' && char.IsDigit(a.tagName[1]);
            return coded ? "Storage Tank " + a.assetId.Substring(a.assetId.IndexOf('-') + 2) : a.assetName;
        }

        public void Follow(Camera camera)
        {
            if (asset == null || root.panel == null) return;
            var world = asset.LabelPosition;
            var inFront = camera.WorldToViewportPoint(world).z > 0f;
            panel.style.visibility = inFront ? Visibility.Visible : Visibility.Hidden;
            var size = new Vector2(panel.layout.width, panel.layout.height);
            if (!inFront || float.IsNaN(size.x))
            {
                if (lineVisible) { lineVisible = false; connector.MarkDirtyRepaint(); }
                return;
            }

            var target = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, world, camera);
            var safe = safeArea.worldBound;
            var minY = topBar.worldBound.yMax + 6f;
            var maxY = Mathf.Max(minY, Mathf.Min(bottomBar.worldBound.yMin, safe.yMax) - 6f - size.y);

            // Above the asset when there is room, otherwise beside it; always inside the screen.
            var position = new Vector2(target.x - size.x / 2f, target.y - Gap - size.y);
            if (position.y < minY)
                position = new Vector2(target.x > safe.center.x ? target.x - Gap - size.x : target.x + Gap, target.y - size.y / 2f);
            position.x = Mathf.Clamp(position.x, safe.xMin + Edge, Mathf.Max(safe.xMin + Edge, safe.xMax - Edge - size.x));
            position.y = Mathf.Clamp(position.y, minY, maxY);
            panel.style.translate = new Translate(position.x, position.y);

            // From the nearest point of the panel's border to the asset.
            var from = new Vector2(Mathf.Clamp(target.x, position.x + 16f, position.x + size.x - 16f), Mathf.Clamp(target.y, position.y, position.y + size.y));
            var visible = !new Rect(position, size).Contains(target);
            if (visible == lineVisible && (from - lineFrom).sqrMagnitude < 0.25f && (target - lineTo).sqrMagnitude < 0.25f) return;
            lineVisible = visible;
            lineFrom = from;
            lineTo = target;
            connector.MarkDirtyRepaint();
        }

        void DrawConnector(MeshGenerationContext context)
        {
            if (!lineVisible) return;
            var p = context.painter2D;
            var cyan = new Color(0.12f, 0.87f, 0.94f);
            p.strokeColor = cyan;
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(lineFrom);
            p.LineTo(lineTo);
            p.Stroke();
            p.fillColor = Color.white;
            p.BeginPath();
            p.Arc(lineTo, 3.5f, 0f, 360f);
            p.Fill();
            p.BeginPath();
            p.Arc(lineTo, 7f, 0f, 360f);
            p.Stroke();
        }
    }
}
