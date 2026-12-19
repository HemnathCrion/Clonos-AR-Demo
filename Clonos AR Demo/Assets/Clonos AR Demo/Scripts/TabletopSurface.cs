using System;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Clonos.AR
{
    /// <summary>
    /// Decides whether a horizontal plane is a tabletop. Plane classification wins where the device supplies it
    /// (ARCore does not), otherwise the plane's height relative to the camera and the floor decides.
    /// </summary>
    [Serializable]
    public sealed class TabletopSurface
    {
        [Tooltip("The table must be at least this far below the camera, in metres.")]
        public float minBelowCamera = 0.08f;
        [Tooltip("Farthest below the camera while no floor has been seen.")]
        public float maxBelowCamera = 0.95f;
        [Tooltip("Farthest below the camera once a floor has been seen underneath.")]
        public float maxBelowCameraAboveFloor = 1.35f;
        [Tooltip("A plane this far above the lowest large plane is elevated.")]
        public float minAboveFloor = 0.3f;
        [Tooltip("Smallest usable side of a tabletop, in metres.")]
        public float minSide = 0.18f;
        [Tooltip("A lower plane needs this area, in square metres, to count as the floor.")]
        public float minFloorArea = 0.5f;

        const PlaneClassifications Raised = PlaneClassifications.Table;
        const PlaneClassifications NotATable = PlaneClassifications.Floor | PlaneClassifications.Ceiling
            | PlaneClassifications.Seat | PlaneClassifications.Couch;

        /// <param name="floorY">Height of the lowest large horizontal plane seen so far, or +infinity.</param>
        public bool Accepts(float planeY, Vector2 size, PlaneClassifications classification, float cameraY, float floorY)
        {
            if ((classification & NotATable) != 0) return false;
            if (Mathf.Min(size.x, size.y) < minSide) return false;
            var below = cameraY - planeY;
            if (below < minBelowCamera) return false;
            if ((classification & Raised) != 0) return true;
            return below <= (planeY - floorY >= minAboveFloor ? maxBelowCameraAboveFloor : maxBelowCamera);
        }
    }
}
