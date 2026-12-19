using System;
using Clonos.AR;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>Right sidebar: opens panels and toggles interaction and the placement lock.</summary>
    sealed class SidebarController : IDisposable
    {
        readonly Button mode, rotate, zoom, interact, reset, placementLock;
        readonly ClonosIcon lockIcon;
        readonly Label lockLabel;
        readonly VisualElement visualizationPanel, rotateZoomPanel, resetMenu;
        readonly RotateZoomTab tab = new RotateZoomTab();
        bool hasModel, locked, interaction = true;

        public SidebarController(VisualElement root)
        {
            mode = root.Q<Button>("mode-button");
            rotate = root.Q<Button>("rotate-button");
            zoom = root.Q<Button>("zoom-button");
            interact = root.Q<Button>("interact-button");
            reset = root.Q<Button>("reset-button");
            placementLock = root.Q<Button>("lock-button");
            lockIcon = root.Q<ClonosIcon>("lock-icon");
            lockLabel = root.Q<Label>("lock-label");
            visualizationPanel = root.Q("visualization-panel");
            rotateZoomPanel = root.Q("rotate-zoom-panel");
            resetMenu = root.Q("reset-menu");

            mode.clicked += () => { visualizationPanel.ToggleInClassList("hidden"); Refresh(); };
            rotate.clicked += () => OpenRotateZoom(false);
            zoom.clicked += () => OpenRotateZoom(true);
            interact.clicked += () => ClonosEvents.InteractionRequested.Raise(!interaction);
            reset.clicked += () => ShowResetMenu(resetMenu.ClassListContains("hidden"));
            placementLock.clicked += () => ClonosEvents.PlacementLockRequested.Raise(!locked);
            BindReset(root, "reset-rotation-item", ResetKind.Rotation);
            BindReset(root, "reset-zoom-item", ResetKind.Zoom);
            BindReset(root, "reset-view-item", ResetKind.View);
            BindReset(root, "reset-placement-item", ResetKind.Placement);

            ClonosEvents.ModelPlaced.Subscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Subscribe(OnRemoved);
            ClonosEvents.PlacementLockChanged.Subscribe(OnLock);
            ClonosEvents.InteractionChanged.Subscribe(OnInteraction);
            RotateZoomTab.Changed.Subscribe(OnTab);
            Refresh();
        }

        public void Dispose()
        {
            ClonosEvents.ModelPlaced.Unsubscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Unsubscribe(OnRemoved);
            ClonosEvents.PlacementLockChanged.Unsubscribe(OnLock);
            ClonosEvents.InteractionChanged.Unsubscribe(OnInteraction);
            RotateZoomTab.Changed.Unsubscribe(OnTab);
        }

        void BindReset(VisualElement root, string name, ResetKind kind) => root.Q<Button>(name).clicked += () =>
        {
            ShowResetMenu(false);
            ClonosEvents.ResetRequested.Raise(kind);
        };

        void ShowResetMenu(bool show)
        {
            resetMenu.EnableInClassList("hidden", !show);
            ClonosEvents.PanelVisibilityChanged.Raise(show);
            Refresh();
        }

        // Pressing the button of the open tab closes the panel again.
        void OpenRotateZoom(bool wantZoom)
        {
            var open = !rotateZoomPanel.ClassListContains("hidden") && tab.Zoom == wantZoom;
            rotateZoomPanel.EnableInClassList("hidden", open);
            tab.Zoom = wantZoom;
            RotateZoomTab.Changed.Raise(wantZoom);
            Refresh();
        }

        void OnTab(bool value) { tab.Zoom = value; Refresh(); }

        void OnPlaced(ClonosModel _)
        {
            hasModel = true;
            rotateZoomPanel.RemoveFromClassList("hidden");
            Refresh();
        }

        void OnRemoved(bool _)
        {
            hasModel = false;
            rotateZoomPanel.AddToClassList("hidden");
            resetMenu.AddToClassList("hidden");
            Refresh();
        }

        void OnLock(bool value)
        {
            locked = value;
            if (value) resetMenu.AddToClassList("hidden");
            Refresh();
        }

        void OnInteraction(bool value) { interaction = value; Refresh(); }

        void Refresh()
        {
            var controlsOpen = !rotateZoomPanel.ClassListContains("hidden");
            mode.EnableInClassList("active", !visualizationPanel.ClassListContains("hidden"));
            rotate.EnableInClassList("active", controlsOpen && !tab.Zoom);
            zoom.EnableInClassList("active", controlsOpen && tab.Zoom);
            interact.EnableInClassList("active", interaction);
            reset.EnableInClassList("active", !resetMenu.ClassListContains("hidden"));
            placementLock.EnableInClassList("active", locked);
            lockIcon.Icon = locked ? "lock" : "unlock";
            lockLabel.text = locked ? "Locked" : "Lock";
            rotate.SetEnabled(hasModel && !locked);
            zoom.SetEnabled(hasModel && !locked);
            reset.SetEnabled(hasModel && !locked);
            placementLock.SetEnabled(hasModel);
        }
    }

    /// <summary>Which tab of the rotate and zoom panel is showing; shared by the sidebar and the panel.</summary>
    sealed class RotateZoomTab
    {
        public static readonly Signal<bool> Changed = new Signal<bool>();
        public bool Zoom;
    }
}
