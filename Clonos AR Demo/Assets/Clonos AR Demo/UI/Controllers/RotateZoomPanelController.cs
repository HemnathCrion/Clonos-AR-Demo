using System;
using Clonos.AR;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clonos.UI
{
    /// <summary>One slider row that drives either rotation (0 to 360 degrees) or zoom (50 to 500 percent).</summary>
    sealed class RotateZoomPanelController : IDisposable
    {
        Vector2 limits = new Vector2(0.25f, 10f);

        readonly Slider slider;
        readonly Label value;
        readonly Button rotateTab, zoomTab;
        readonly VisualElement body, fill;
        readonly ClonosIcon chevron, downIcon, upIcon;
        bool zoomMode, locked;
        float yaw, zoom = 1f;

        public RotateZoomPanelController(VisualElement root)
        {
            slider = root.Q<Slider>("value-slider");
            value = root.Q<Label>("value-label");
            rotateTab = root.Q<Button>("rotate-tab");
            zoomTab = root.Q<Button>("zoom-tab");
            body = root.Q("rotate-zoom-body");
            chevron = root.Q<ClonosIcon>("rotate-zoom-chevron");
            chevron.Icon = "down";
            downIcon = root.Q<ClonosIcon>("step-down-icon");
            upIcon = root.Q<ClonosIcon>("step-up-icon");
            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("slider-fill");
            slider.Q(className: "unity-base-slider__tracker").Add(fill);

            rotateTab.clicked += () => RotateZoomTab.Changed.Raise(false);
            zoomTab.clicked += () => RotateZoomTab.Changed.Raise(true);
            slider.RegisterValueChangedCallback(e => Request(e.newValue));
            root.Q<Button>("step-down-button").clicked += () => Step(-1);
            root.Q<Button>("step-up-button").clicked += () => Step(1);
            root.Q<Button>("value-reset-button").clicked += () => ClonosEvents.ResetRequested.Raise(zoomMode ? ResetKind.Zoom : ResetKind.Rotation);
            root.Q<Button>("rotate-zoom-collapse").clicked += () =>
            {
                body.ToggleInClassList("hidden");
                chevron.Icon = body.ClassListContains("hidden") ? "up" : "down";
            };

            RotateZoomTab.Changed.Subscribe(OnTab);
            ClonosEvents.RotationChanged.Subscribe(OnRotation);
            ClonosEvents.ZoomChanged.Subscribe(OnZoom);
            ClonosEvents.ZoomLimitsChanged.Subscribe(OnLimits);
            ClonosEvents.PlacementLockChanged.Subscribe(OnLock);
            OnTab(false);
        }

        public void Dispose()
        {
            RotateZoomTab.Changed.Unsubscribe(OnTab);
            ClonosEvents.RotationChanged.Unsubscribe(OnRotation);
            ClonosEvents.ZoomChanged.Unsubscribe(OnZoom);
            ClonosEvents.ZoomLimitsChanged.Unsubscribe(OnLimits);
            ClonosEvents.PlacementLockChanged.Unsubscribe(OnLock);
        }

        void Request(float sliderValue)
        {
            if (zoomMode) ClonosEvents.ZoomRequested.Raise(limits.x * Mathf.Pow(limits.y / limits.x, sliderValue));
            else ClonosEvents.RotationRequested.Raise(sliderValue);
        }

        void Step(int direction)
        {
            if (zoomMode) ClonosEvents.ZoomRequested.Raise(zoom * (direction > 0 ? 1.25f : 0.8f));
            else ClonosEvents.RotationRequested.Raise(Mathf.Repeat(yaw + direction * 15f, 360f));
        }

        void OnTab(bool value_)
        {
            zoomMode = value_;
            rotateTab.EnableInClassList("active", !zoomMode);
            zoomTab.EnableInClassList("active", zoomMode);
            downIcon.Icon = zoomMode ? "minus" : "ccw";
            upIcon.Icon = zoomMode ? "plus" : "cw";
            slider.lowValue = 0f;
            slider.highValue = zoomMode ? 1f : 360f;
            Show();
        }

        void OnRotation(float degrees) { yaw = degrees; if (!zoomMode) Show(); }
        void OnZoom(float factor) { zoom = factor; if (zoomMode) Show(); }

        void OnLimits(Vector2 value_) { limits = value_; if (zoomMode) Show(); }

        void OnLock(bool value_)
        {
            locked = value_;
            body.SetEnabled(!locked);
            body.EnableInClassList("locked", locked);
        }

        void Show()
        {
            var current = zoomMode ? Mathf.Log(zoom / limits.x) / Mathf.Log(limits.y / limits.x) : yaw;
            slider.SetValueWithoutNotify(current);
            value.text = zoomMode ? $"{zoom * 100f:0}%" : $"{yaw:0}°";
            fill.style.width = Length.Percent(Mathf.InverseLerp(slider.lowValue, slider.highValue, current) * 100f);
        }
    }
}
