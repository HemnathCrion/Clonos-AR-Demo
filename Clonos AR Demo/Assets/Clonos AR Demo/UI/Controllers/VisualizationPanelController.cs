using System;
using Clonos.AR;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>Mode buttons, label toggle and the Tank Flow data notice.</summary>
    sealed class VisualizationPanelController : IDisposable
    {
        readonly Button[] modes;
        readonly Toggle labels;
        readonly VisualElement body, flow;
        readonly Label flowSummary;
        readonly ClonosIcon chevron;
        ClonosModel model;

        public VisualizationPanelController(VisualElement root)
        {
            // Same order as VisualizationMode.
            modes = new[] { root.Q<Button>("normal-mode-button"), root.Q<Button>("blueprint-mode-button"), root.Q<Button>("xray-mode-button"), root.Q<Button>("tankflow-mode-button") };
            for (var i = 0; i < modes.Length; i++)
            {
                var mode = (VisualizationMode)i;
                modes[i].clicked += () => ClonosEvents.VisualizationModeRequested.Raise(mode);
            }
            labels = root.Q<Toggle>("labels-toggle");
            labels.RegisterValueChangedCallback(e => ClonosEvents.LabelVisibilityRequested.Raise(e.newValue));
            body = root.Q("visualization-body");
            flow = root.Q("tank-flow-details");
            flowSummary = root.Q<Label>("tank-flow-summary");
            chevron = root.Q<ClonosIcon>("visualization-chevron");
            chevron.Icon = "down";
            root.Q<Button>("visualization-collapse").clicked += () =>
            {
                body.ToggleInClassList("hidden");
                chevron.Icon = body.ClassListContains("hidden") ? "up" : "down";
            };

            ClonosEvents.VisualizationModeChanged.Subscribe(OnMode);
            ClonosEvents.LabelVisibilityRequested.Subscribe(OnLabels);
            ClonosEvents.ModelPlaced.Subscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Subscribe(OnRemoved);
            OnMode(VisualizationMode.Normal);
        }

        public void Dispose()
        {
            ClonosEvents.VisualizationModeChanged.Unsubscribe(OnMode);
            ClonosEvents.LabelVisibilityRequested.Unsubscribe(OnLabels);
            ClonosEvents.ModelPlaced.Unsubscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Unsubscribe(OnRemoved);
        }

        void OnMode(VisualizationMode mode)
        {
            for (var i = 0; i < modes.Length; i++) modes[i].EnableInClassList("active", i == (int)mode);
            flow.EnableInClassList("hidden", mode != VisualizationMode.TankFlow);
            if (mode != VisualizationMode.TankFlow) return;
            var tanks = 0;
            if (model != null)
                foreach (var asset in model.Assets)
                    if (asset.liquid != null) tanks++;
            flowSummary.text = model == null ? "Place the plant to see tank levels."
                : $"{tanks} tank levels · SIMULATED data, not live plant readings · changes every 5 min";
        }

        void OnLabels(bool value)
        {
            labels.SetValueWithoutNotify(value);
            ClonosEvents.LabelVisibilityChanged.Raise(value);
        }

        void OnPlaced(ClonosModel placed) => model = placed;
        void OnRemoved(bool _) => model = null;
    }
}
