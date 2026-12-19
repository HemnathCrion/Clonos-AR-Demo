using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Clonos.AR
{
    /// <summary>
    /// AR side of the app: tap to place and anchor, rotate, zoom, select, lock and reset. It knows nothing about the UI;
    /// it takes requests from <see cref="ClonosEvents"/> and reports back through it.
    /// </summary>
    public sealed class ClonosARController : MonoBehaviour
    {
        [Header("AR")]
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] ARPlaneManager planeManager;
        [SerializeField] ARAnchorManager anchorManager;
        [SerializeField] Camera arCamera;
        [Tooltip("Supplies depth so plain tables can be found before ARCore maps them as planes.")]
        [SerializeField] AROcclusionManager occlusionManager;

        [Header("Model")]
        [SerializeField] ClonosModel modelPrefab;
        [Tooltip("Longest horizontal side of the model when first placed, in metres.")]
        [SerializeField, Range(0.2f, 3f)] float initialFootprint = 0.9f;
        [Tooltip("Zoom relative to the initial footprint.")]
        [SerializeField] float minZoom = 0.25f;
        [SerializeField] float maxZoom = 10f;
        [Tooltip("Higher is quicker; the zoom eases towards its target.")]
        [SerializeField] float zoomSharpness = 12f;

        [Header("Tabletop placement")]
        [SerializeField] TabletopSurface tabletop = new TabletopSurface();
        [SerializeField] Material indicatorMaterial;
        [SerializeField] float indicatorRadius = 0.07f;
        [SerializeField] float dragDegreesPerScreenWidth = 270f;

        static readonly List<ARRaycastHit> Hits = new List<ARRaycastHit>();
        readonly RaycastHit[] physicsHits = new RaycastHit[16];

        ClonosModel model;
        ARAnchor arAnchor;
        Transform anchor, pivot;
        bool placing, dragging, ignoreGesture, locked, everTracked;
        bool interaction = true;
        Vector2 pressPosition, lastPosition;
        float lastPinch;
        float yaw, zoom = 1f, shownZoom = 1f;
        Vector3 focus, focusTarget; // ground point under the asset that zooming centres on
        float floorY = float.PositiveInfinity, nextSurfaceCheck, nextAimCheck;
        string surfaceHint;
        bool tabletopVisible;
        LineRenderer indicator;
        float tapSlop;
        VisualizationMode mode;
        TrackingStatus? status;

        public Camera ARCamera => arCamera;

        void Awake()
        {
            Application.targetFrameRate = 60;
            tapSlop = Mathf.Max(12f, Screen.dpi * 0.08f);
            // Close inspection brings small equipment within a few centimetres of the lens.
            if (arCamera != null) arCamera.nearClipPlane = Mathf.Min(arCamera.nearClipPlane, 0.01f);
            indicator = CreateIndicator();
            if (occlusionManager != null)
            {
                // Depth is only used to find the table; it must not hide parts of the model.
                occlusionManager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
                occlusionManager.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
            }
        }

        void OnEnable()
        {
            EnhancedTouchSupport.Enable();
            ClonosEvents.VisualizationModeRequested.Subscribe(SetMode);
            ClonosEvents.RotationRequested.Subscribe(SetYaw);
            ClonosEvents.ZoomRequested.Subscribe(SetZoom);
            ClonosEvents.PlacementLockRequested.Subscribe(SetLocked);
            ClonosEvents.InteractionRequested.Subscribe(SetInteraction);
            ClonosEvents.AssetSelectRequested.Subscribe(Select);
            ClonosEvents.ResetRequested.Subscribe(OnReset);
        }

        void OnDisable()
        {
            ClonosEvents.VisualizationModeRequested.Unsubscribe(SetMode);
            ClonosEvents.RotationRequested.Unsubscribe(SetYaw);
            ClonosEvents.ZoomRequested.Unsubscribe(SetZoom);
            ClonosEvents.PlacementLockRequested.Unsubscribe(SetLocked);
            ClonosEvents.InteractionRequested.Unsubscribe(SetInteraction);
            ClonosEvents.AssetSelectRequested.Unsubscribe(Select);
            ClonosEvents.ResetRequested.Unsubscribe(OnReset);
            EnhancedTouchSupport.Disable();
        }

        void Update()
        {
            if (model == null) { UpdateSurfaces(); UpdateIndicator(); }
            else EaseZoom();
            UpdateTrackingStatus();

            var touches = Touch.activeTouches;
            if (touches.Count >= 2) { Pinch(touches[0], touches[1]); return; }
            lastPinch = 0f;

            if (touches.Count == 1)
            {
                var touch = touches[0];
                if (touch.began) Press(touch.screenPosition);
                else if (touch.ended) Release(touch.screenPosition);
                else if (touch.inProgress) Drag(touch.screenPosition);
                return;
            }

            // Mouse, for the editor and XR Simulation.
            var mouse = Mouse.current;
            if (mouse == null) return;
            var position = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) Press(position);
            else if (mouse.leftButton.wasReleasedThisFrame) Release(position);
            else if (mouse.leftButton.isPressed) Drag(position);
            var wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0f && model != null) SetZoom(zoom * (wheel > 0f ? 1.1f : 0.9f));
        }

        void UpdateTrackingStatus()
        {
            var tracking = ARSession.state == ARSessionState.SessionTracking
                           && (arAnchor == null || arAnchor.trackingState == TrackingState.Tracking);
            everTracked |= tracking;
            var next = everTracked && !tracking ? TrackingStatus.TrackingLost
                : model != null ? (locked ? TrackingStatus.PositionLocked : TrackingStatus.ModelPlaced)
                : tabletopVisible ? TrackingStatus.SurfaceDetected : TrackingStatus.Scanning;
            if (next == status) return;
            status = next;
            ClonosEvents.ARTrackingStateChanged.Raise(next);
        }

        // A few times a second is enough: find the floor, then show only the planes that are tabletops.
        void UpdateSurfaces()
        {
            if (Time.unscaledTime < nextSurfaceCheck) return;
            nextSurfaceCheck = Time.unscaledTime + 0.25f;
            foreach (var plane in planeManager.trackables)
                if (plane.alignment == PlaneAlignment.HorizontalUp && plane.size.x * plane.size.y >= tabletop.minFloorArea)
                    floorY = Mathf.Min(floorY, plane.center.y);
            tabletopVisible = false;
            foreach (var plane in planeManager.trackables)
            {
                var valid = IsTabletop(plane);
                tabletopVisible |= valid;
                if (plane.gameObject.activeSelf != valid) plane.gameObject.SetActive(valid);
            }
        }

        bool IsTabletop(ARPlane plane) => plane != null && plane.subsumedBy == null
            && plane.alignment == PlaneAlignment.HorizontalUp
            && tabletop.Accepts(plane.center.y, plane.size, plane.classifications, arCamera.transform.position.y, floorY);

        /// <summary>
        /// The tabletop under a screen point. A mapped plane is preferred; where ARCore has not mapped the table yet,
        /// a level patch of depth or feature points at table height will do.
        /// </summary>
        bool TryFindTabletop(Vector2 screen, out Pose pose, out ARPlane plane)
        {
            plane = null;
            pose = default;
            if (raycastManager.Raycast(screen, Hits, TrackableType.PlaneWithinPolygon | TrackableType.PlaneWithinBounds))
                foreach (var hit in Hits) // a small unusable fragment must not hide the table behind it
                {
                    var candidate = planeManager.GetPlane(hit.trackableId);
                    if (!IsTabletop(candidate)) continue;
                    pose = hit.pose;
                    plane = candidate;
                    return true;
                }

            if (!TryHitPoint(screen, out var centre)) return false;
            var height = centre.position.y;
            if (!tabletop.Accepts(height, Vector2.one, PlaneClassifications.None, arCamera.transform.position.y, floorY)) return false;
            // Edges, clutter and noise are not level: four points 8 cm around must agree with the middle.
            for (var i = 0; i < 4; i++)
            {
                var side = i < 2 ? arCamera.transform.right : Vector3.ProjectOnPlane(arCamera.transform.up, Vector3.up).normalized;
                var around = arCamera.WorldToScreenPoint(centre.position + side * (i % 2 == 0 ? 0.08f : -0.08f));
                if (!TryHitPoint(around, out var other) || Mathf.Abs(other.position.y - height) > 0.025f) return false;
            }
            pose = new Pose(centre.position, Quaternion.identity);
            return true;
        }

        bool TryHitPoint(Vector2 screen, out Pose pose)
        {
            var found = raycastManager.Raycast(screen, Hits, TrackableType.Depth | TrackableType.FeaturePoint);
            pose = found ? Hits[0].pose : default;
            return found;
        }

        // Follows the middle of the screen, appears only where a tap would work, and says why when it would not.
        void UpdateIndicator()
        {
            if (Time.unscaledTime < nextAimCheck) return;
            nextAimCheck = Time.unscaledTime + 0.1f;
            var middle = new Vector2(Screen.width, Screen.height) * 0.5f;
            var valid = TryFindTabletop(middle, out var pose, out _);
            indicator.enabled = valid;
            if (valid) indicator.transform.position = pose.position + Vector3.up * 0.002f;
            tabletopVisible |= valid;
            var hint = valid ? "Tap the table to place the plant" : WhyNot(middle);
            if (hint == surfaceHint) return;
            surfaceHint = hint;
            ClonosEvents.SurfaceHintChanged.Raise(hint);
        }

        string WhyNot(Vector2 screen)
        {
            if (!raycastManager.Raycast(screen, Hits, TrackableType.PlaneWithinPolygon | TrackableType.Depth | TrackableType.FeaturePoint))
                return "Aim at the table and move slowly from side to side.";
            var below = arCamera.transform.position.y - Hits[0].pose.position.y;
            if (below < tabletop.minBelowCamera) return "Hold the phone above the table.";
            // Rounded to 5 cm so the text does not flicker.
            var shown = Mathf.Round(below * 20f) / 20f;
            return tabletop.Accepts(Hits[0].pose.position.y, Vector2.one, PlaneClassifications.None, arCamera.transform.position.y, floorY)
                ? $"Surface {shown:0.00} m below the phone. Keep scanning it."
                : $"That is {shown:0.00} m below the phone, which reads as the floor. Aim at a table.";
        }

        LineRenderer CreateIndicator()
        {
            const int Points = 40;
            var line = new GameObject("PlacementIndicator").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = indicatorMaterial;
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = 0.006f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = Points;
            for (var i = 0; i < Points; i++)
            {
                var a = i * Mathf.PI * 2f / Points;
                line.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * indicatorRadius);
            }
            line.enabled = false;
            return line;
        }

        void Press(Vector2 position)
        {
            pressPosition = lastPosition = position;
            dragging = false;
            ignoreGesture = ClonosEvents.PointerOverUI != null && ClonosEvents.PointerOverUI(position);
        }

        void Drag(Vector2 position)
        {
            if (ignoreGesture) return;
            if (!dragging && (position - pressPosition).magnitude > tapSlop) dragging = true;
            if (dragging && model != null)
                SetYaw(yaw - (position.x - lastPosition.x) / Screen.width * dragDegreesPerScreenWidth);
            lastPosition = position;
        }

        void Release(Vector2 position)
        {
            if (ignoreGesture || dragging) return;
            if (model == null) Place(position);
            else if (interaction) Select(model.Pick(arCamera.ScreenPointToRay(position), physicsHits));
        }

        void Pinch(Touch a, Touch b)
        {
            ignoreGesture = true; // lifting one finger must not count as a tap
            var distance = Vector2.Distance(a.screenPosition, b.screenPosition);
            if (model != null && lastPinch > 1f) SetZoom(zoom * distance / lastPinch);
            lastPinch = distance;
        }

        async void Place(Vector2 position)
        {
            if (placing || !TryFindTabletop(position, out var hit, out var plane)) return;
            placing = true;

            // Face the model's front towards the viewer, standing flat on the surface.
            var away = Vector3.ProjectOnPlane(hit.position - arCamera.transform.position, Vector3.up);
            var rotation = away.sqrMagnitude > 0.001f ? Quaternion.LookRotation(away.normalized) : Quaternion.identity;
            var pose = new Pose(hit.position, rotation);

            ARAnchor created = null;
            if (anchorManager.descriptor != null && anchorManager.descriptor.supportsTrackableAttachments)
                created = anchorManager.AttachAnchor(plane, pose);
            if (created == null)
            {
                var result = await anchorManager.TryAddAnchorAsync(pose);
                if (result.status.IsSuccess()) created = result.value;
            }
            if (this == null) return;
            placing = false;
            if (created == null) { Debug.LogWarning("Clonos: could not create an AR anchor."); return; }
            arAnchor = created;
            Spawn(created.transform, rotation);
        }

        void Spawn(Transform parent, Quaternion rotation)
        {
            anchor = parent;
            pivot = new GameObject("ModelPivot").transform;
            pivot.SetParent(anchor, false);
            pivot.rotation = rotation;
            model = Instantiate(modelPrefab, pivot);
            model.transform.localScale = Vector3.one * (initialFootprint / Mathf.Max(model.size.x, model.size.z));
            yaw = 0f;
            zoom = shownZoom = 1f;
            focus = focusTarget = Vector3.zero;
            ClonosEvents.ZoomLimitsChanged.Raise(new Vector2(minZoom, maxZoom));
            ApplyPose();
            indicator.enabled = false;
            if (occlusionManager != null) occlusionManager.enabled = false;
            SetPlanes(false);
            ClonosEvents.ModelPlaced.Raise(model);
            SetMode(mode);
        }

#if UNITY_EDITOR
        /// <summary>Editor checks only: place without an AR surface.</summary>
        public void PlaceForTesting(Pose pose)
        {
            if (model != null) return;
            var holder = new GameObject("TestAnchor").transform;
            holder.SetPositionAndRotation(pose.position, pose.rotation);
            Spawn(holder, pose.rotation);
        }
#endif

        void Remove()
        {
            if (model == null) return;
            Select(null);
            if (anchor != null) Destroy(anchor.gameObject);
            anchor = pivot = null;
            arAnchor = null;
            model = null;
            SetLocked(false);
            SetPlanes(true);
            if (occlusionManager != null) occlusionManager.enabled = true;
            surfaceHint = null;
            ClonosEvents.ModelRemoved.Raise(true);
        }

        void OnReset(ResetKind kind)
        {
            if (kind == ResetKind.Placement) { Remove(); return; }
            if (kind != ResetKind.Zoom) SetYaw(0f);
            if (kind == ResetKind.Rotation || locked) return;
            SetZoom(1f);
            focusTarget = Vector3.zero; // back to where it was placed
        }

        // Rotation and zoom act on a child of the anchor, so the anchored position never moves.
        void SetYaw(float degrees)
        {
            if (model == null || locked) return;
            yaw = Mathf.Repeat(degrees, 360f);
            if (degrees >= 360f) yaw = 360f;
            ApplyPose();
        }

        void SetZoom(float value)
        {
            if (model == null || locked) return;
            zoom = Mathf.Clamp(value, minZoom, maxZoom);
            AimAtSelection();
            ClonosEvents.ZoomChanged.Raise(zoom);
        }

        // Only zooming moves the model: tapping another asset must not slide it from under the finger.
        void AimAtSelection()
        {
            if (model.Selected != null)
            {
                var point = pivot.InverseTransformPoint(model.Selected.LabelPosition) - model.transform.localPosition;
                focusTarget = new Vector3(point.x, 0f, point.z);
            }
            else if (zoom <= 1f) focusTarget = Vector3.zero;
        }

        // Scaling happens about the pivot on the table surface, so the ground stays on the table. From 100% to 200%
        // the model slides under the pivot until the chosen asset sits on the anchor, and slides back on the way out.
        void EaseZoom()
        {
            if (shownZoom == zoom && focus == focusTarget) return;
            var blend = 1f - Mathf.Exp(-zoomSharpness * Time.deltaTime);
            shownZoom = Mathf.Lerp(shownZoom, zoom, blend);
            if (Mathf.Abs(shownZoom - zoom) < zoom * 0.002f) shownZoom = zoom;
            focus = Vector3.Lerp(focus, focusTarget, blend); // Vector3 equality already allows for tiny differences
            if (focus == focusTarget) focus = focusTarget;
            pivot.localScale = Vector3.one * shownZoom;
            model.transform.localPosition = -focus * Mathf.Clamp01(shownZoom - 1f);
        }

        void ApplyPose()
        {
            pivot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            pivot.localScale = Vector3.one * shownZoom;
            ClonosEvents.RotationChanged.Raise(yaw);
            ClonosEvents.ZoomChanged.Raise(zoom);
        }

        void SetLocked(bool value)
        {
            if (locked == value || (value && model == null)) return;
            locked = value;
            ClonosEvents.PlacementLockChanged.Raise(locked);
        }

        void SetInteraction(bool value)
        {
            interaction = value;
            if (!value) Select(null);
            ClonosEvents.InteractionChanged.Raise(value);
        }

        void SetPlanes(bool visible)
        {
            planeManager.enabled = visible;
            foreach (var plane in planeManager.trackables) plane.gameObject.SetActive(visible);
            floorY = float.PositiveInfinity; // measured again after a reset
            nextSurfaceCheck = 0f;
        }

        void SetMode(VisualizationMode value)
        {
            mode = value;
            if (model != null) model.SetMode(value);
            ClonosEvents.VisualizationModeChanged.Raise(value);
        }

        void Select(ClonosAsset asset)
        {
            if (model == null) return;
            model.Select(asset);
            if (asset != null) ClonosEvents.AssetSelected.Raise(asset);
            else ClonosEvents.AssetDeselected.Raise(true);
        }
    }
}
