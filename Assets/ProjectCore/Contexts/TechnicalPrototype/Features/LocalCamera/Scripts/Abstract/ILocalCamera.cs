using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface ILocalCamera
    {
        float ZoomFactor { get; }

        void SetZoomFactor(float zoomFactor);

        /// <summary>World point under a screen position; false without a usable orthographic camera.</summary>
        bool TryGetWorldPoint(Vector2 screenPosition, out Vector2 worldPoint);

        /// <summary>Shifts the view towards the cursor at this screen position.</summary>
        void SetLookPoint(Vector2 screenPosition);

        /// <summary>Shifts the view by the current stick deflection; zero keeps it centred.</summary>
        void SetLookStick(Vector2 deflection);

        /// <summary>Makes the camera follow the target with the Dodge smoothing.</summary>
        void SetDodgeFollow(bool isActive);
    }
}
