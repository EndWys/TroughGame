using System;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class LocalCameraComponentTests
    {
        private GameObject _owner;
        private Camera _camera;
        private LocalCameraComponent _component;
        private RenderTexture _target;
        private GameObject _character;
        private GameObject _level;
        private Texture2D _levelTexture;
        private Sprite _levelSprite;
        private TestRegistry _registry;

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
            Object.DestroyImmediate(_character);
            Object.DestroyImmediate(_level);
            Object.DestroyImmediate(_levelSprite);
            Object.DestroyImmediate(_levelTexture);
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

        [TestCase(30)]
        [TestCase(144)]
        public void TheShiftToAStillCursorSettlesWithoutOvershootAtAnyFrameRate(int frameRate)
        {
            Follow(Vector2.zero);
            // 10 pixels per unit; the cursor is measured from the unshifted camera.
            _component.SetLookPoint(new Vector2(100f + 17f, 50f));
            float previous = 0f;

            for (int frame = 0; frame < frameRate / 2; frame++)
            {
                Step(1f / frameRate);
                Assert.That(Position.x, Is.InRange(previous - 0.0001f, 0.3001f), $"frame {frame}");
                previous = Position.x;
            }

            // The smoothed value of the same moment does not depend on the frame rate.
            Assert.That(Position.x, Is.EqualTo(0.3f * 0.96f).Within(0.01f));
            Run(1.5f);
            Assert.That(Position.x, Is.EqualTo(0.3f).Within(0.001f));
            Assert.That(Position.y, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void TheShiftFollowsTheStickDeflectionAndReturnsWhenItIsReleased()
        {
            Follow(Vector2.zero);

            _component.SetLookStick(new Vector2(0.5f, 0f));
            Run(2f);
            AssertPosition(new Vector2(0.3f, 0f));

            _component.SetLookStick(Vector2.up);
            Run(2f);
            AssertPosition(new Vector2(0f, 0.6f));

            _component.SetLookStick(Vector2.zero);
            Run(2f);
            AssertPosition(Vector2.zero);
        }

        [Test]
        public void TheViewStaysInsideTheLevelAndCutsTheShiftPerAxis()
        {
            // The 16 x 9 level and the 12 x 6 frame leave the camera centre 2 units aside and 1.5 up and down.
            AddLevel();
            Follow(Vector2.zero);
            _component.SetLookStick(Vector2.right);
            Vector2 previous = Position;

            for (int frame = 0; frame < 240; frame++)
            {
                _character.transform.position = new Vector3(Mathf.Min(7f, frame * 0.05f), 0f, 0f);
                Step(1f / 60f);
                Assert.That(Position.x, Is.LessThanOrEqualTo(2.0001f), $"frame {frame}");
                Assert.That(Vector2.Distance(Position, previous), Is.LessThan(0.1f), $"frame {frame}");
                previous = Position;
            }

            AssertPosition(new Vector2(2f, 0f));

            _character.transform.position = new Vector3(0f, -4f, 0f);
            _component.SetLookStick(new Vector2(-1f, -1f));
            Run(3f);
            AssertPosition(new Vector2(-0.6f / Mathf.Sqrt(2f), -1.5f));
        }

        [Test]
        public void TheShiftLeavesTheLevelEdgeWithoutDeadTime()
        {
            AddLevel();
            Follow(new Vector2(7f, 0f));
            _component.SetLookStick(Vector2.right);
            Run(3f);
            AssertPosition(new Vector2(2f, 0f));

            // A shift hidden behind the edge would have to unwind first and leave the camera at 2.
            _component.SetLookStick(Vector2.left);
            Run(10f / 60f);
            Assert.That(Position.x, Is.LessThan(1.95f));
        }

        [Test]
        public void AZoomChangeKeepsTheViewInsideTheLevel()
        {
            AddLevel();
            Follow(new Vector2(7f, 0f));
            Run(2f);
            AssertPosition(new Vector2(2f, 0f));

            // A wider frame is cut at once; a narrower one moves towards the new limit smoothly.
            _camera.orthographicSize = 4f;
            Step(1f / 60f);
            AssertPosition(Vector2.zero);
            Run(2f);

            _camera.orthographicSize = 2.5f;
            Step(1f / 60f);
            Assert.That(Position.x, Is.InRange(0.0001f, 1.5f));
            Run(2f);
            AssertPosition(new Vector2(3f, 0f));
        }

        [Test]
        public void TheDodgeFollowLagsMoreAndSwitchesWithoutAJump()
        {
            float walkLag = RunAtConstantSpeed(false);
            float dodgeLag = RunAtConstantSpeed(true);
            Assert.That(dodgeLag, Is.GreaterThan(walkLag * 1.3f));

            Vector2 before = Position;
            _component.SetDodgeFollow(false);
            Step(1f / 60f);
            // At 8 units per second the camera moves about 0.13 units per frame; a lost velocity gives about 0.07.
            Assert.That(Position.x - before.x, Is.InRange(0.12f, 0.2f));
        }

        [Test]
        public void AReplacedTargetIsApproachedFromTheCurrentPlace()
        {
            Follow(Vector2.zero);
            Run(1f);
            Object.DestroyImmediate(_character);
            _registry.Set(null);
            Step(1f / 60f);

            _character = new GameObject("NextCharacter");
            _character.transform.position = new Vector3(3f, 0f, 0f);
            _registry.Set(_character.transform);
            Step(1f / 60f);

            Assert.That(Position.x, Is.InRange(0.0001f, 1.5f));
            Run(2f);
            AssertPosition(new Vector2(3f, 0f));
        }

        private Vector2 Position => _owner.transform.position;

        private void Follow(Vector2 position)
        {
            AssignCamera();
            _owner.transform.position = new Vector3(0f, 0f, -10f);
            _registry = new TestRegistry();
            _character = new GameObject("Character");
            _character.transform.position = position;
            _registry.Set(_character.transform);
            Invoke("Construct", _registry);
        }

        private void AddLevel()
        {
            _camera.orthographicSize = 3f;
            _levelTexture = new Texture2D(160, 90);
            _levelSprite = Sprite.Create(
                _levelTexture, new Rect(0f, 0f, 160f, 90f), new Vector2(0.5f, 0.5f), 10f);
            _level = new GameObject("Level");
            SpriteRenderer levelRenderer = _level.AddComponent<SpriteRenderer>();
            levelRenderer.sprite = _levelSprite;
            typeof(LocalCameraComponent)
                .GetField("_levelBoundsRenderer", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_component, levelRenderer);
        }

        /// <summary>Lag behind a target running right at the Dodge speed for half a second.</summary>
        private float RunAtConstantSpeed(bool isDodge)
        {
            Object.DestroyImmediate(_character);
            Follow(Vector2.zero);
            typeof(LocalCameraComponent)
                .GetField("_followPosition", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_component, Vector2.zero);
            _component.SetDodgeFollow(isDodge);

            for (int frame = 1; frame <= 30; frame++)
            {
                _character.transform.position = new Vector3(frame * 8f / 60f, 0f, 0f);
                Step(1f / 60f);
            }

            float lag = _character.transform.position.x - Position.x;
            _character.transform.position += new Vector3(8f / 60f, 0f, 0f);
            return lag;
        }

        private void Run(float seconds)
        {
            for (int frame = 0; frame < Mathf.RoundToInt(seconds * 60f); frame++)
            {
                Step(1f / 60f);
            }
        }

        // The frame update without the player loop; no target leaves the camera in place.
        private void Step(float deltaTime)
        {
            if (_registry.CurrentTarget != null)
            {
                Invoke("UpdatePosition", deltaTime);
            }
        }

        private void Invoke(string method, object argument)
        {
            typeof(LocalCameraComponent)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_component, new[] { argument });
        }

        private void AssertPosition(Vector2 expected)
        {
            Assert.That(Vector2.Distance(Position, expected), Is.LessThan(0.01f), Position.ToString("F4"));
        }

        private sealed class TestRegistry : ICameraTargetRegistry
        {
            public event Action<ICameraTarget> TargetChanged;

            public ICameraTarget CurrentTarget { get; private set; }

            public void Set(Transform target)
            {
                CurrentTarget = target == null ? null : new TestTarget(target);
                TargetChanged?.Invoke(CurrentTarget);
            }

            public void Register(ICameraTarget target) => throw new NotSupportedException();

            public void Unregister(ICameraTarget target) => throw new NotSupportedException();
        }

        private sealed class TestTarget : ICameraTarget
        {
            public TestTarget(Transform target)
            {
                TargetTransform = target;
            }

            public Transform TargetTransform { get; }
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
