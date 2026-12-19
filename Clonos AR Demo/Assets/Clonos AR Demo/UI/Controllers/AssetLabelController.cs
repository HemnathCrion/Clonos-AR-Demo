using System;
using Clonos.AR;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>
    /// Tag labels from a fixed pool. Each frame the visible assets are ranked (selected, then tanks, then nearest)
    /// and labelled until the pool runs out, skipping any label that would overlap one already placed.
    /// </summary>
    sealed class AssetLabelController : IDisposable
    {
        const int PoolSize = 16;
        const float Height = 28f;

        sealed class Tag
        {
            public VisualElement element;
            public Label name, level;
            public ClonosAsset asset;
            public bool selected, visible;
        }

        readonly VisualElement layer;
        readonly Tag[] pool = new Tag[PoolSize];
        readonly Rect[] taken = new Rect[PoolSize];
        readonly VisualElement[] covers;
        ClonosAsset[] assets, order;
        float[] rank;
        ClonosAsset selected;
        bool show = true, flowMode, interaction = true, dirty;

        public AssetLabelController(VisualElement root, VisualTreeAsset template)
        {
            layer = root.Q("label-layer");
            covers = new[] { root.Q("top-bar"), root.Q("sidebar"), root.Q("tank-flow-details"), root.Q("visualization-panel"), root.Q("rotate-zoom-panel"), root.Q("asset-details-panel"), root.Q("settings-panel"), root.Q("reset-menu") };
            for (var i = 0; i < PoolSize; i++)
            {
                var container = template.Instantiate();
                var tag = new Tag { element = container.Q<Button>("asset-tag") };
                tag.name = tag.element.Q<Label>("tag-name");
                tag.level = tag.element.Q<Label>("tag-level");
                container.pickingMode = PickingMode.Ignore;
                container.style.position = Position.Absolute;
                tag.element.style.display = DisplayStyle.None;
                ((Button)tag.element).clicked += () => { if (interaction && tag.asset != null) ClonosEvents.AssetSelectRequested.Raise(tag.asset); };
                layer.Add(container);
                pool[i] = tag;
            }

            ClonosEvents.ModelPlaced.Subscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Subscribe(OnRemoved);
            ClonosEvents.VisualizationModeChanged.Subscribe(OnMode);
            ClonosEvents.LabelVisibilityChanged.Subscribe(OnVisibility);
            ClonosEvents.AssetSelected.Subscribe(OnSelected);
            ClonosEvents.AssetDeselected.Subscribe(OnDeselected);
            ClonosEvents.TankLevelChanged.Subscribe(OnLevel);
            ClonosEvents.InteractionChanged.Subscribe(OnInteraction);
        }

        public void Dispose()
        {
            ClonosEvents.ModelPlaced.Unsubscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Unsubscribe(OnRemoved);
            ClonosEvents.VisualizationModeChanged.Unsubscribe(OnMode);
            ClonosEvents.LabelVisibilityChanged.Unsubscribe(OnVisibility);
            ClonosEvents.AssetSelected.Unsubscribe(OnSelected);
            ClonosEvents.AssetDeselected.Unsubscribe(OnDeselected);
            ClonosEvents.TankLevelChanged.Unsubscribe(OnLevel);
            ClonosEvents.InteractionChanged.Unsubscribe(OnInteraction);
            layer.Clear();
        }

        void OnPlaced(ClonosModel model)
        {
            assets = model.Assets;
            order = new ClonosAsset[assets.Length];
            rank = new float[assets.Length];
            dirty = true;
        }

        void OnRemoved(bool _) { assets = null; selected = null; HideFrom(0); }
        void OnMode(VisualizationMode mode) { flowMode = mode == VisualizationMode.TankFlow; dirty = true; }
        void OnVisibility(bool value) => show = value;
        void OnSelected(ClonosAsset asset) => selected = asset;
        void OnDeselected(bool _) => selected = null;
        void OnLevel(ClonosAsset _) => dirty = true;
        void OnInteraction(bool value) => interaction = value;

        public void Follow(Camera camera)
        {
            if (assets == null || layer.panel == null) return;
            if (!show) { HideFrom(0); return; }

            var eye = camera.transform.position;
            var count = 0;
            foreach (var asset in assets)
            {
                var world = asset.LabelPosition;
                var view = camera.WorldToViewportPoint(world);
                if (view.z <= 0f || view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f) continue;
                order[count] = asset;
                // Distances in AR are a few metres, so the class offsets dominate them.
                rank[count] = (world - eye).magnitude + (asset == selected ? -2000f : asset.IsTank ? -1000f : 0f);
                count++;
            }
            Array.Sort(rank, order, 0, count);

            var used = 0;
            for (var i = 0; i < count && used < PoolSize; i++)
            {
                var asset = order[i];
                var point = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, asset.LabelPosition, camera);
                var width = Mathf.Max(48f, asset.tagName.Length * 6.2f + 16f);
                var height = flowMode && asset.liquid != null ? Height : 18f;
                var rect = new Rect(point.x - width / 2f, point.y - height - 4f, width, height);
                if (Overlaps(rect, used) || Covered(rect)) continue;
                taken[used] = rect;
                Assign(pool[used], asset, rect);
                used++;
            }
            HideFrom(used);
            dirty = false;
        }

        bool Overlaps(Rect rect, int used)
        {
            for (var i = 0; i < used; i++)
                if (taken[i].Overlaps(rect)) return true;
            return false;
        }

        bool Covered(Rect rect)
        {
            foreach (var cover in covers)
                if (cover.resolvedStyle.display != DisplayStyle.None && !cover.ClassListContains("hidden") && cover.worldBound.Overlaps(rect)) return true;
            return false;
        }

        // Text and classes change only when the label is reused or its data changes, so frames do not allocate.
        void Assign(Tag tag, ClonosAsset asset, Rect rect)
        {
            var isSelected = asset == selected;
            if (dirty || tag.asset != asset || !tag.visible || tag.selected != isSelected)
            {
                tag.asset = asset;
                tag.selected = isSelected;
                tag.name.text = asset.tagName;
                var level = flowMode && asset.liquid != null;
                tag.level.style.display = level ? DisplayStyle.Flex : DisplayStyle.None;
                if (level) tag.level.text = $"{asset.level:0}%{(asset.simulated ? " sim" : "")}";
                tag.element.EnableInClassList("selected", isSelected);
                tag.element.style.display = DisplayStyle.Flex;
                tag.visible = true;
            }
            tag.element.style.translate = new Translate(rect.x, rect.y);
        }

        void HideFrom(int index)
        {
            for (var i = index; i < PoolSize; i++)
            {
                if (!pool[i].visible) continue;
                pool[i].visible = false;
                pool[i].element.style.display = DisplayStyle.None;
            }
        }
    }
}
