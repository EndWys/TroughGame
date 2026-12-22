using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.GameCore
{
    public sealed class CombatHitFeedbackComponentTests
    {
        private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        private GameObject _owner;
        private Transform _visual;
        private CombatHitFeedbackComponent _feedback;
        private CombatHitFeedbackConfig _config;
        private FakeReaction _reaction;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("FeedbackTest");
            _visual = new GameObject("Visual").transform;
            _visual.SetParent(_owner.transform, false);
            _visual.localPosition = new Vector3(0f, 0.4f, 0f);
            var renderer = _visual.gameObject.AddComponent<SpriteRenderer>();

            _config = ScriptableObject.CreateInstance<CombatHitFeedbackConfig>();
            _reaction = new FakeReaction();
            _feedback = _owner.AddComponent<CombatHitFeedbackComponent>();
            Set("_flashRenderer", renderer);
            Set("_shakeTarget", _visual);
            Set("_config", _config);
            Set("_reaction", _reaction);
            Invoke("OnInitialize");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void WithoutAnEffectItDoesNotOverwriteAnExternallyChangedLocalPosition()
        {
            var external = new Vector3(1f, 2f, 0f);
            _visual.localPosition = external;

            Invoke("Advance", 0.016f);
            Invoke("Advance", 0.016f);

            Assert.That(_visual.localPosition, Is.EqualTo(external));
        }

        [Test]
        public void ShakeDisplacesThePositionAndRestoresTheBaseOnceAtTheEnd()
        {
            var basePosition = _visual.localPosition;
            Invoke("OnClientRender");
            _reaction.State = new CombatHitReactionStateModel { ReceivedHitId = 1 };
            Invoke("OnClientRender");
            Invoke("Advance", 0.01f);

            Assert.That(_feedback.ShakeOffset.sqrMagnitude, Is.GreaterThan(0f));
            Assert.That(_visual.localPosition, Is.Not.EqualTo(basePosition));

            Invoke("Advance", _config.ShakeSeconds + 0.1f);
            Assert.That(_feedback.ShakeOffset, Is.EqualTo(Vector2.zero));
            Assert.That(_visual.localPosition, Is.EqualTo(basePosition));

            var external = new Vector3(3f, 0f, 0f);
            _visual.localPosition = external;
            Invoke("Advance", 0.016f);
            Assert.That(_visual.localPosition, Is.EqualTo(external));
        }

        [Test]
        public void ThereIsNoAnimatorField()
        {
            Assert.That(typeof(CombatHitFeedbackComponent).GetField("_animator", Any), Is.Null);
        }

        private void Set(string field, object value) =>
            typeof(CombatHitFeedbackComponent).GetField(field, Any).SetValue(_feedback, value);

        private void Invoke(string method, params object[] args) =>
            typeof(CombatHitFeedbackComponent).GetMethod(method, Any).Invoke(_feedback, args);

        private sealed class FakeReaction : ICombatHitReactionAccessor
        {
            public CombatHitReactionStateModel State;
            public CombatHitReactionStateModel CombatHitReaction => State;
            public bool IsHitstunActive => false;
            public int HitstunRemainingTicks => 0;
        }
    }
}
