using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    [RequireComponent(typeof(Camera))]
    public sealed class LocalCameraComponent : MonoBehaviour, ILocalCamera
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private SpriteRenderer _levelBoundsRenderer;
        [SerializeField] private Collider2D[] _levelBoundaryColliders;
        [SerializeField, Min(0f)] private float _followSmoothTime = 0.08f;
        [SerializeField, Min(0f), Tooltip("Follow smoothing while the local character dodges.")]
        private float _dodgeFollowSmoothTime = 0.12f;
        [SerializeField, Min(0f), Tooltip("No shift while the cursor is this close to the character.")]
        private float _lookDeadZone = 1f;
        [SerializeField, Min(0f), Tooltip("Cursor distance of the full shift. If it exceeds the dead zone by no " +
            "more than the maximum shift, the shift switches on at once instead of growing.")]
        private float _lookFullDistance = 3f;
        [SerializeField, Min(0f), Tooltip("Largest shift, for the mouse and the stick alike.")]
        private float _lookMaxShift = 0.6f;
        [SerializeField, Min(0f), Tooltip("Smoothing of the shift towards the aim.")]
        private float _lookSmoothTime = 0.2f;
        [SerializeField, Range(0.2f, 0.4f)] private float _maxZoomChange = 0.4f;
        [SerializeField, Range(-1f, 1f)] private float _zoomFactor;

        private ICameraTargetRegistry _cameraTargetRegistry;
        private Transform _target;
        private float _initialOrthographicSize;
        // The follow and the shift are smoothed apart: their sum, cut at the level edge, is the camera position.
        private Vector2 _followPosition;
        private Vector2 _followVelocity;
        private Vector2 _lookShift;
        private Vector2 _lookVelocity;
        // Screen position of the cursor or stick deflection, as told by the flag.
        private Vector2 _lookInput;
        private bool _isLookPoint;
        private bool _isDodgeFollow;

        [Inject]
        private void Construct(ICameraTargetRegistry cameraTargetRegistry)
        {
            _cameraTargetRegistry = cameraTargetRegistry ??
                throw new System.ArgumentNullException(nameof(cameraTargetRegistry));
            _cameraTargetRegistry.TargetChanged += OnTargetChanged;
            OnTargetChanged(_cameraTargetRegistry.CurrentTarget);
        }

        public float ZoomFactor => _zoomFactor;

        private void Awake()
        {
            _followPosition = transform.position;

            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }

            if (_camera != null)
            {
                _initialOrthographicSize = _camera.orthographicSize;
            }
        }

        private void LateUpdate()
        {
            if (_camera == null || !_camera.orthographic)
            {
                return;
            }

            UpdateZoom();
            FitViewportToLevelBounds();

            if (_target == null)
            {
                return;
            }

            UpdatePosition(Time.deltaTime);
        }

        public void SetZoomFactor(float zoomFactor)
        {
            _zoomFactor = Mathf.Clamp(zoomFactor, -1f, 1f);
        }

        public bool TryGetWorldPoint(Vector2 screenPosition, out Vector2 worldPoint)
        {
            worldPoint = default;

            if (_camera == null || !_camera.orthographic || !IsFinite(screenPosition))
            {
                return false;
            }

            Vector2 point = _camera.ScreenToWorldPoint(screenPosition);

            if (!IsFinite(point))
            {
                return false;
            }

            worldPoint = point;
            return true;
        }

        public void SetLookPoint(Vector2 screenPosition)
        {
            _lookInput = screenPosition;
            _isLookPoint = true;
        }

        public void SetLookStick(Vector2 deflection)
        {
            _lookInput = deflection;
            _isLookPoint = false;
        }

        public void SetDodgeFollow(bool isActive)
        {
            _isDodgeFollow = isActive;
        }

        private void UpdatePosition(float deltaTime)
        {
            // SmoothDamp divides by the step, so a paused frame leaves the camera where it is.
            if (deltaTime <= 0f)
            {
                return;
            }

            Vector2 target = _target.position;
            // Where the camera would stand without the shift and without the follow lag.
            Vector2 basePosition = ClampToLevelBounds(target);
            float followTime = _isDodgeFollow ? _dodgeFollowSmoothTime : _followSmoothTime;
            _followPosition = Vector2.SmoothDamp(
                _followPosition, basePosition, ref _followVelocity, followTime, Mathf.Infinity, deltaTime);

            // The shift target is cut at the edge, so no hidden shift is left to unwind there.
            Vector2 shift = GetLookShift(basePosition - target);
            Vector2 shiftTarget = ClampToLevelBounds(basePosition + shift) - basePosition;
            _lookShift = Vector2.SmoothDamp(
                _lookShift, shiftTarget, ref _lookVelocity, _lookSmoothTime, Mathf.Infinity, deltaTime);

            Vector2 position = ClampToLevelBounds(_followPosition + _lookShift);
            transform.position = new Vector3(position.x, position.y, transform.position.z);
        }

        private Vector2 GetLookShift(Vector2 baseOffset)
        {
            if (!_isLookPoint)
            {
                return Vector2.ClampMagnitude(_lookInput, 1f) * _lookMaxShift;
            }

            if (!TryGetWorldPoint(_lookInput, out Vector2 point))
            {
                return Vector2.zero;
            }

            // Screen offset in world units plus the base offset: neither the shift nor the lag is part of it.
            Vector2 cursor = point - (Vector2)transform.position + baseOffset;
            return LocalCameraLookUtility.GetPointShift(cursor, _lookDeadZone, _lookFullDistance, _lookMaxShift);
        }

        private static bool IsFinite(Vector2 value) => float.IsFinite(value.x) && float.IsFinite(value.y);

        private void OnTargetChanged(ICameraTarget cameraTarget)
        {
            _target = cameraTarget?.TargetTransform;
            _followVelocity = Vector2.zero;
        }

        private void OnDestroy()
        {
            if (_cameraTargetRegistry != null)
            {
                _cameraTargetRegistry.TargetChanged -= OnTargetChanged;
            }
        }

        private void UpdateZoom()
        {
            if (_initialOrthographicSize <= 0f)
            {
                return;
            }

            float maxZoomChange = Mathf.Clamp(_maxZoomChange, 0.2f, 0.4f);
            float zoomScale = 1f - (_zoomFactor * maxZoomChange);
            _camera.orthographicSize = _initialOrthographicSize * zoomScale;
        }

        private Vector2 ClampToLevelBounds(Vector2 position)
        {
            if (!TryGetLevelBounds(out Bounds levelBounds))
            {
                return position;
            }

            float halfHeight = _camera.orthographicSize;
            float halfWidth = halfHeight * _camera.aspect;

            position.x = ClampViewportAxis(
                position.x,
                levelBounds.min.x + halfWidth,
                levelBounds.max.x - halfWidth,
                levelBounds.center.x);
            position.y = ClampViewportAxis(
                position.y,
                levelBounds.min.y + halfHeight,
                levelBounds.max.y - halfHeight,
                levelBounds.center.y);

            return position;
        }

        private void FitViewportToLevelBounds()
        {
            if (!TryGetLevelBounds(out Bounds levelBounds))
            {
                return;
            }

            float maximumOrthographicSize = Mathf.Min(
                levelBounds.size.y * 0.5f,
                levelBounds.size.x / (2f * _camera.aspect));

            if (maximumOrthographicSize > 0f && _camera.orthographicSize > maximumOrthographicSize)
            {
                _camera.orthographicSize = maximumOrthographicSize;
            }
        }

        private bool TryGetLevelBounds(out Bounds levelBounds)
        {
            if (_levelBoundsRenderer == null)
            {
                levelBounds = default;
                return false;
            }

            levelBounds = _levelBoundsRenderer.bounds;

            if (_levelBoundaryColliders == null)
            {
                return true;
            }

            float minimumX = levelBounds.min.x;
            float maximumX = levelBounds.max.x;
            float minimumY = levelBounds.min.y;
            float maximumY = levelBounds.max.y;

            foreach (Collider2D boundaryCollider in _levelBoundaryColliders)
            {
                if (boundaryCollider == null || !boundaryCollider.enabled)
                {
                    continue;
                }

                Bounds colliderBounds = boundaryCollider.bounds;
                bool isHorizontalBoundary = colliderBounds.size.x >= colliderBounds.size.y;

                if (isHorizontalBoundary)
                {
                    if (colliderBounds.center.y >= levelBounds.center.y)
                    {
                        maximumY = Mathf.Min(maximumY, colliderBounds.min.y);
                    }
                    else
                    {
                        minimumY = Mathf.Max(minimumY, colliderBounds.max.y);
                    }
                }
                else if (colliderBounds.center.x >= levelBounds.center.x)
                {
                    maximumX = Mathf.Min(maximumX, colliderBounds.min.x);
                }
                else
                {
                    minimumX = Mathf.Max(minimumX, colliderBounds.max.x);
                }
            }

            levelBounds.SetMinMax(
                new Vector3(minimumX, minimumY, levelBounds.min.z),
                new Vector3(maximumX, maximumY, levelBounds.max.z));
            return true;
        }

        private static float ClampViewportAxis(float value, float minimum, float maximum, float fallback)
        {
            return minimum > maximum
                ? fallback
                : Mathf.Clamp(value, minimum, maximum);
        }
    }
}
