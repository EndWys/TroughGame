using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using ProjectCore.Template;
using Shared;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

using Support = ProjectCore.TechnicalPrototype.EnemyAttackValidationTests.Support;
using FakeAttackState = ProjectCore.TechnicalPrototype.EnemyAttackValidationTests.FakeAttackState;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyEntityStateCompositionTests
    {
        private GameObject _owner;
        private LocomotionMovementConfig _locomotionConfig;
        private EnemyChaseConfig _chaseConfig;
        private DashMovementConfig _dashConfig;
        private EnemyDashAbilityConfig _dashAbilityConfig;
        private EnemyIdleState _idle;
        private EnemyLocomotionState _locomotion;
        private EnemyDashState _dash;
        private EnemyDashAbilityComponent _dashAbility;
        private EnemyEntityStateMachine _machine;
        private TestBody _body;
        private TestProbe _probe;
        private TestDashState _dashState;
        private TestAbilityCollection _abilities;
        private CombatActionProfileConfig _dashProfile;
        private FakeAttackState _attack;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("EnemyEntityStateCompositionTest");
            _locomotionConfig = ScriptableObject.CreateInstance<LocomotionMovementConfig>();
            _chaseConfig = ScriptableObject.CreateInstance<EnemyChaseConfig>();
            _dashConfig = ScriptableObject.CreateInstance<DashMovementConfig>();
            _dashConfig.name = "TestDash";
            _dashAbilityConfig = ScriptableObject.CreateInstance<EnemyDashAbilityConfig>();
            SetField(_dashAbilityConfig, "_dashMovementConfig", _dashConfig);
            _dashProfile = Support.CreateDashProfile();
            SetField(_dashAbilityConfig, "_attackProfile", _dashProfile);

            _idle = _owner.AddComponent<EnemyIdleState>();
            _locomotion = _owner.AddComponent<EnemyLocomotionState>();
            _dash = _owner.AddComponent<EnemyDashState>();
            _dashAbility = _owner.AddComponent<EnemyDashAbilityComponent>();
            _machine = _owner.AddComponent<EnemyEntityStateMachine>();
            SetField(_locomotion, "_locomotionMovementConfig", _locomotionConfig);
            SetField(_locomotion, "_chaseConfig", _chaseConfig);
            SetField(_dash, "_dashMovementConfig", _dashConfig);
            _dash.ApplyAttackProfile(_dashProfile);
            SetField(_dashAbility, "_dashState", _dash);
            SetField(_dashAbility, "_dashAbilityConfig", _dashAbilityConfig);
            SetField(_machine, "_idleState", _idle);
            SetField(_machine, "_locomotionState", _locomotion);

            _body = new TestBody();
            _probe = new TestProbe();
            _dashState = new TestDashState();
            _abilities = new TestAbilityCollection(_dashAbility);
            _attack = new FakeAttackState();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_locomotionConfig);
            Object.DestroyImmediate(_chaseConfig);
            Object.DestroyImmediate(_dashConfig);
            Object.DestroyImmediate(_dashAbilityConfig);
            Object.DestroyImmediate(_dashProfile);
        }

        [Test]
        public void AllStatesInitializeThroughTheClassFactory()
        {
            Inject(withDashAbility: true);

            Assert.DoesNotThrow(_idle.Init);
            Assert.DoesNotThrow(_locomotion.Init);
            Assert.DoesNotThrow(_dash.Init);
        }

        [Test]
        public void IdleAndLocomotionFollowDirectionWithoutDashRequest()
        {
            Inject(withDashAbility: true);
            _idle.Init();
            _locomotion.Init();

            Assert.That(_idle.Tick(Payload(Vector2.zero)), Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(_idle.Tick(Payload(Vector2.right)), Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_locomotion.Tick(Payload(Vector2.right)), Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.right * _locomotionConfig.MaxSpeed));
            Assert.That(_locomotion.Tick(Payload(Vector2.zero)), Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(_dashState.StartDashCount, Is.Zero);
        }

        [Test]
        public void DashRequestStartsDashFromIdleAndLocomotionWithConfigValues()
        {
            Inject(withDashAbility: true);
            _idle.Init();
            _locomotion.Init();
            var target = new Vector2(3f, 4f);

            Assert.That(_idle.Tick(Payload(Vector2.right, true, target)), Is.EqualTo(EnemyEntityState.Dash));
            Assert.That(_dashState.StartDashCount, Is.EqualTo(1));
            Assert.That(_dashState.LastTarget, Is.EqualTo(target));
            Assert.That(_dashState.LastDirection, Is.EqualTo(Vector2.right));
            // The flight timer covers Preparation plus Active: 15 + 30 ticks.
            Assert.That(_dashState.LastDuration, Is.EqualTo(45 * Support.TickDelta).Within(1e-5f));
            Assert.That(_attack.LastTimelineTicks, Is.EqualTo(75));
            Assert.That(_attack.LastActionId, Is.EqualTo(101));
            Assert.That(_dashState.LastCooldown, Is.EqualTo(_dashConfig.CooldownSeconds));

            Assert.That(_locomotion.Tick(Payload(Vector2.up, true, target)), Is.EqualTo(EnemyEntityState.Dash));
            Assert.That(_dashState.StartDashCount, Is.EqualTo(2));
        }

        [Test]
        public void BlockedDashPathDoesNotStartDash()
        {
            Inject(withDashAbility: true);
            _idle.Init();
            _probe.Blocked = true;

            Assert.That(
                _idle.Tick(Payload(Vector2.right, true, Vector2.one)),
                Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_dashState.StartDashCount, Is.Zero);
        }

        [Test]
        public void DashReturnsToLocomotionWhenTimerFinishesAndExitStopsDash()
        {
            Inject(withDashAbility: true);
            _dash.Init();
            _attack.BeginAttackTimeline(75);
            _attack.Tick = 20;

            _dashState.IsStateTimerFinished = true;
            Assert.That(_dash.Tick(Payload(Vector2.zero)), Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _dash.Exit();
            Assert.That(_dashState.StopDashCount, Is.EqualTo(1));
            Assert.That(_attack.EndActionCount, Is.EqualTo(1));
            Assert.That(_attack.EndTimelineCount, Is.EqualTo(1));
        }

        [Test]
        public void MachineStatesIncludeDashWithContributor()
        {
            Inject(withDashAbility: true);

            Assert.That(
                _machine.CreateStatesDictionary().Keys,
                Is.EquivalentTo(new[]
                {
                    EnemyEntityState.Idle, EnemyEntityState.Locomotion, EnemyEntityState.Dash, EnemyEntityState.Hitstun,
                    EnemyEntityState.Dead,
                }));
        }

        [Test]
        public void MachineStatesOmitDashWithoutContributor()
        {
            Inject(withDashAbility: false);

            Assert.That(
                _machine.CreateStatesDictionary().Keys,
                Is.EquivalentTo(new[] { EnemyEntityState.Idle, EnemyEntityState.Locomotion, EnemyEntityState.Dead, EnemyEntityState.Hitstun }));
        }

        [Test]
        public void IdleWithoutContributorDoesNotStartDash()
        {
            Inject(withDashAbility: false);
            _idle.Init();

            Assert.That(
                _idle.Tick(Payload(Vector2.right, true, Vector2.one)),
                Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_dashState.StartDashCount, Is.Zero);
        }

        [Test]
        public void InvalidDashConfigThrowsWithConfigNameOnInit()
        {
            Inject(withDashAbility: true);
            SetField(_dashConfig, "_durationSeconds", 0f);

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(_dash.Init);
            Assert.That(error.Message, Does.Contain("TestDash"));
        }

        private void Inject(bool withDashAbility)
        {
            _abilities.IsEmpty = !withDashAbility;
            var container = new DiContainer();
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(_body);
            container.Bind<IMovementCollisionBodyAccessor>().FromInstance(_body);
            container.Bind<IMovementObstacleProbe>().FromInstance(_probe);
            container.Bind<IEntityStateTimerAccessor>().FromInstance(_dashState);
            container.Bind<IEnemyDashStateAccessor>().FromInstance(_dashState);
            container.Bind<IEnemyDashStateMutator>().FromInstance(_dashState);
            container.Bind<IEnemyAttackStateMutator>().FromInstance(_attack);
            container.Bind<ICombatActionMutator>().FromInstance(_attack);
            container.Bind<IEnemyAbilityCollection>().FromInstance(_abilities);
            container.Bind<INetworkBehaviourAccessor>().FromInstance(new TestNetworkAccessor());
            container.Bind<IStateDataMutator<EnemyEntityState>>().FromInstance(new TestStateData());
            container.Bind<ICombatHealthAccessor>().FromInstance(new TestHealth());
            container.Bind<ICombatHitReactionAccessor>().FromInstance(new HitstunStateCompositionTests.FakeHitReaction());
            container.Inject(_idle);
            container.Inject(_locomotion);
            container.Inject(_dash);
            container.Inject(_dashAbility);
            container.Inject(_machine);
        }

        private static EnemyEntityPayload Payload(
            Vector2 direction,
            bool isDashRequested = false,
            Vector2 target = default) =>
            new(direction, isDashRequested, target);

        private static void SetField<TTarget, TValue>(TTarget target, string field, TValue value)
        {
            typeof(TTarget).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(target, value);
        }

        private sealed class TestBody : IMovementBodyVelocityMutator, IMovementCollisionBodyAccessor
        {
            public Vector2 Velocity { get; set; }
            public Vector2 Position => Vector2.zero;
            public float CollisionRadius => 0.5f;
            public LayerMask CollisionMask => default;
        }

        private sealed class TestProbe : IMovementObstacleProbe
        {
            public bool Blocked;

            public bool TryProbe(
                IMovementCollisionBodyAccessor body, Vector2 direction, float distance, out Vector2 obstacleNormal)
            {
                obstacleNormal = Vector2.zero;
                return Blocked;
            }
        }

        private sealed class TestDashState : IEnemyDashStateMutator
        {
            public int StartDashCount;
            public int StopDashCount;
            public Vector2 LastTarget;
            public Vector2 LastDirection;
            public float LastDuration;
            public float LastCooldown;

            public bool IsStateTimerFinished { get; set; }
            public Vector2 DashTargetPosition => LastTarget;
            public Vector2 DashDirection => LastDirection;
            public bool IsDashActionFinished => IsStateTimerFinished;
            public bool IsDashCooldownFinished => true;
            public TickTimer DashActionTimer => default;
            public TickTimer DashCooldownTimer => default;

            public void StartDash(Vector2 targetPosition, Vector2 direction, float durationSeconds, float cooldownSeconds)
            {
                StartDashCount++;
                LastTarget = targetPosition;
                LastDirection = direction;
                LastDuration = durationSeconds;
                LastCooldown = cooldownSeconds;
            }

            public void StopDash() => StopDashCount++;
        }

        private sealed class TestAbilityCollection : IEnemyAbilityCollection
        {
            private readonly IEnemyAbility[] _abilities;

            public TestAbilityCollection(params IEnemyAbility[] abilities)
            {
                _abilities = abilities;
            }

            public bool IsEmpty { get; set; }

            public IReadOnlyList<TAbility> GetAbilities<TAbility>() where TAbility : class, IEnemyAbility
            {
                return IsEmpty
                    ? Array.Empty<TAbility>()
                    : _abilities.OfType<TAbility>().ToArray();
            }
        }

        private sealed class TestNetworkAccessor : INetworkBehaviourAccessor
        {
            public NetworkBehaviour ParentNetworkBehaviour => null;
        }

        private sealed class TestHealth : ICombatHealthAccessor
        {
            public int Health => 1;
            public bool IsDead => false;
            public Fusion.TickTimer DeathTimer => Fusion.TickTimer.None;
        }

        private sealed class TestStateData : IStateDataMutator<EnemyEntityState>
        {
            public EnemyEntityState CurrentState { get; private set; }
            public EnemyEntityState PreviousState { get; private set; }

            public void ChangeState(EnemyEntityState newState)
            {
                PreviousState = CurrentState;
                CurrentState = newState;
            }
        }
    }
}
