using System;
using UnityEngine;

namespace Clonos.AR
{
    public enum VisualizationMode { Normal, Blueprint, XRay, TankFlow }
    public enum TrackingStatus { Scanning, SurfaceDetected, ModelPlaced, PositionLocked, TrackingLost }
    public enum ResetKind { Rotation, Zoom, View, Placement }

    /// <summary>A typed event. Subscribing the same handler twice keeps one subscription.</summary>
    public sealed class Signal<T>
    {
        Action<T> handlers;
        public void Subscribe(Action<T> handler) { handlers -= handler; handlers += handler; }
        public void Unsubscribe(Action<T> handler) => handlers -= handler;
        public void Raise(T value) => handlers?.Invoke(value);
        internal void Clear() => handlers = null;
    }

    /// <summary>
    /// The only link between the UI and the AR, visualization and data controllers.
    /// "...Requested" signals go from UI to controllers; the others report what happened.
    /// </summary>
    public static class ClonosEvents
    {
        public static readonly Signal<VisualizationMode> VisualizationModeRequested = new Signal<VisualizationMode>();
        public static readonly Signal<float> RotationRequested = new Signal<float>();
        public static readonly Signal<float> ZoomRequested = new Signal<float>();
        public static readonly Signal<bool> PlacementLockRequested = new Signal<bool>();
        public static readonly Signal<bool> InteractionRequested = new Signal<bool>();
        public static readonly Signal<bool> LabelVisibilityRequested = new Signal<bool>();
        public static readonly Signal<ClonosAsset> AssetSelectRequested = new Signal<ClonosAsset>(); // null clears
        public static readonly Signal<ResetKind> ResetRequested = new Signal<ResetKind>();

        public static readonly Signal<TrackingStatus> ARTrackingStateChanged = new Signal<TrackingStatus>();
        public static readonly Signal<ClonosModel> ModelPlaced = new Signal<ClonosModel>();
        public static readonly Signal<bool> ModelRemoved = new Signal<bool>();
        public static readonly Signal<bool> PlacementLockChanged = new Signal<bool>();
        public static readonly Signal<bool> InteractionChanged = new Signal<bool>();
        public static readonly Signal<VisualizationMode> VisualizationModeChanged = new Signal<VisualizationMode>();
        public static readonly Signal<bool> LabelVisibilityChanged = new Signal<bool>();
        public static readonly Signal<ClonosAsset> AssetSelected = new Signal<ClonosAsset>();
        public static readonly Signal<bool> AssetDeselected = new Signal<bool>();
        public static readonly Signal<ClonosAsset> AssetDataUpdated = new Signal<ClonosAsset>();
        public static readonly Signal<ClonosAsset> TankLevelChanged = new Signal<ClonosAsset>();
        public static readonly Signal<string> SurfaceHintChanged = new Signal<string>(); // what the camera is aimed at
        public static readonly Signal<float> RotationChanged = new Signal<float>();
        public static readonly Signal<float> ZoomChanged = new Signal<float>();
        public static readonly Signal<Vector2> ZoomLimitsChanged = new Signal<Vector2>(); // x min, y max
        public static readonly Signal<bool> PanelVisibilityChanged = new Signal<bool>(); // settings or reset menu

        /// <summary>Set by the UI so that touches on it never reach the AR scene.</summary>
        public static Func<Vector2, bool> PointerOverUI;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            VisualizationModeRequested.Clear(); RotationRequested.Clear(); ZoomRequested.Clear();
            PlacementLockRequested.Clear(); InteractionRequested.Clear(); LabelVisibilityRequested.Clear();
            AssetSelectRequested.Clear(); ResetRequested.Clear(); ARTrackingStateChanged.Clear(); ModelPlaced.Clear();
            ModelRemoved.Clear(); PlacementLockChanged.Clear(); InteractionChanged.Clear(); VisualizationModeChanged.Clear();
            LabelVisibilityChanged.Clear(); AssetSelected.Clear(); AssetDeselected.Clear(); AssetDataUpdated.Clear();
            TankLevelChanged.Clear(); SurfaceHintChanged.Clear(); RotationChanged.Clear(); ZoomChanged.Clear(); ZoomLimitsChanged.Clear(); PanelVisibilityChanged.Clear();
            PointerOverUI = null;
        }
    }
}
