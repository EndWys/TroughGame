using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public interface ILocalCamera
    {
        float ZoomFactor { get; }

        void SetZoomFactor(float zoomFactor);

        /// <summary>World point under a screen position; false without a usable orthographic camera.</summary>
        bool TryGetWorldPoint(Vector2 screenPosition, out Vector2 worldPoint);
    }
}
