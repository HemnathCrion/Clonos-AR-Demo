using System;
using Clonos.AR;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>Top bar, settings sheet and placement instructions.</summary>
    sealed class TopBarController : IDisposable
    {
        static readonly string[] StatusText = { "Scanning Surface", "Surface Detected", "Model Placed", "Position Locked", "Tracking Lost" };
        static readonly string[] StatusClass = { "scanning", "surface", "placed", "locked", "lost" };

        readonly VisualElement pill, settings, instructions;
        readonly Label status, instructionTitle, instructionHint;
        readonly Toggle labelsToggle, interactToggle;
        readonly Button replace;
        bool hasSelection, hasModel, locked;

        public TopBarController(VisualElement root)
        {
            pill = root.Q("tracking-pill");
            status = root.Q<Label>("tracking-status");
            settings = root.Q("settings-panel");
            instructions = root.Q("placement-instructions");
            instructionTitle = root.Q<Label>("instruction-title");
            instructionHint = root.Q<Label>("instruction-hint");
            labelsToggle = root.Q<Toggle>("settings-labels-toggle");
            interactToggle = root.Q<Toggle>("settings-interact-toggle");
            replace = root.Q<Button>("settings-replace-button");

            root.Q<Button>("back-button").clicked += Back;
            root.Q<Button>("settings-button").clicked += () => ShowSettings(settings.ClassListContains("hidden"));
            root.Q<Button>("settings-close-button").clicked += () => ShowSettings(false);
            labelsToggle.RegisterValueChangedCallback(e => ClonosEvents.LabelVisibilityRequested.Raise(e.newValue));
            interactToggle.RegisterValueChangedCallback(e => ClonosEvents.InteractionRequested.Raise(e.newValue));
            replace.clicked += () => { ShowSettings(false); ClonosEvents.ResetRequested.Raise(ResetKind.Placement); };
            replace.SetEnabled(false);

            ClonosEvents.ARTrackingStateChanged.Subscribe(OnStatus);
            ClonosEvents.SurfaceHintChanged.Subscribe(OnHint);
            ClonosEvents.LabelVisibilityRequested.Subscribe(OnLabels);
            ClonosEvents.InteractionChanged.Subscribe(OnInteraction);
            ClonosEvents.ModelPlaced.Subscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Subscribe(OnRemoved);
            ClonosEvents.PlacementLockChanged.Subscribe(OnLock);
            ClonosEvents.AssetSelected.Subscribe(OnSelected);
            ClonosEvents.AssetDeselected.Subscribe(OnDeselected);
        }

        public void Dispose()
        {
            ClonosEvents.ARTrackingStateChanged.Unsubscribe(OnStatus);
            ClonosEvents.SurfaceHintChanged.Unsubscribe(OnHint);
            ClonosEvents.LabelVisibilityRequested.Unsubscribe(OnLabels);
            ClonosEvents.InteractionChanged.Unsubscribe(OnInteraction);
            ClonosEvents.ModelPlaced.Unsubscribe(OnPlaced);
            ClonosEvents.ModelRemoved.Unsubscribe(OnRemoved);
            ClonosEvents.PlacementLockChanged.Unsubscribe(OnLock);
            ClonosEvents.AssetSelected.Unsubscribe(OnSelected);
            ClonosEvents.AssetDeselected.Unsubscribe(OnDeselected);
        }

        // Back closes whatever is open; with nothing open it leaves the app, as Android users expect.
        void Back()
        {
            if (!settings.ClassListContains("hidden")) ShowSettings(false);
            else if (hasSelection) ClonosEvents.AssetSelectRequested.Raise(null);
            else Application.Quit();
        }

        void ShowSettings(bool show)
        {
            settings.EnableInClassList("hidden", !show);
            ClonosEvents.PanelVisibilityChanged.Raise(show);
        }

        void OnStatus(TrackingStatus value)
        {
            status.text = StatusText[(int)value];
            foreach (var name in StatusClass) pill.RemoveFromClassList(name);
            pill.AddToClassList(StatusClass[(int)value]);
            if (hasModel) return;
            var found = value == TrackingStatus.SurfaceDetected;
            instructionTitle.text = found ? "Tabletop found" : "Scan a tabletop to place the model";
        }

        void OnHint(string text) => instructionHint.text = text;

        void OnPlaced(ClonosModel _)
        {
            hasModel = true;
            instructions.AddToClassList("hidden");
            replace.SetEnabled(!locked);
        }

        void OnRemoved(bool _)
        {
            hasModel = false;
            hasSelection = false;
            instructions.RemoveFromClassList("hidden");
            replace.SetEnabled(false);
        }

        void OnLock(bool value) { locked = value; replace.SetEnabled(hasModel && !value); }
        void OnLabels(bool value) => labelsToggle.SetValueWithoutNotify(value);
        void OnInteraction(bool value) => interactToggle.SetValueWithoutNotify(value);
        void OnSelected(ClonosAsset _) => hasSelection = true;
        void OnDeselected(bool _) => hasSelection = false;
    }
}
