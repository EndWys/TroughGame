using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class LocalCameraComponentTests
    {
        private GameObject _owner;
        private Camera _camera;
        private LocalCameraComponent _component;
        private RenderTexture _target;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("LocalCameraComponentTest");
            _camera = _owner.AddComponent<Camera>();
            _component = _owner.AddComponent<LocalCameraComponent>();
            _target = new RenderTexture(200, 100, 0);
            _camera.targetTexture = _target;
            _camera.orthographic = true;
            _camera.orthographicSize = 5f;
            _owner.transform.position = new Vector3(3f, 4f, -10f);
        }

        [TearDown]
        public void TearDown()
        {
            _camera.targetTexture = null;
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_target);
        }

        [Test]
        public void ScreenPointsBecomeWorldPointsOfTheShownFrame()
        {
            AssignCamera();

            AssertPoint(new Vector2(100f, 50f), new Vector2(3f, 4f));
            AssertPoint(new Vector2(200f, 50f), new Vector2(13f, 4f));
            AssertPoint(new Vector2(100f, 0f), new Vector2(3f, -1f));
        }

        [Test]
        public void NoCameraPerspectiveOrInvalidPositionGivesNoPoint()
        {
            Assert.That(_component.TryGetWorldPoint(Vector2.zero, out _), Is.False);

            AssignCamera();
            Assert.That(_component.TryGetWorldPoint(new Vector2(float.NaN, 0f), out _), Is.False);

            _camera.orthographic = false;
            Assert.That(_component.TryGetWorldPoint(new Vector2(100f, 50f), out _), Is.False);
        }

        // Awake does not run for a component added in edit mode.
        private void AssignCamera()
        {
            typeof(LocalCameraComponent)
                .GetField("_camera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_component, _camera);
        }

        private void AssertPoint(Vector2 screenPosition, Vector2 expected)
        {
            Assert.That(_component.TryGetWorldPoint(screenPosition, out Vector2 point), Is.True);
            Assert.That(Vector2.Distance(point, expected), Is.LessThan(0.001f), point.ToString("F4"));
        }
    }
}
