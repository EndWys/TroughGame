using System;
using System.Collections.Generic;
using System.Linq;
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
    public sealed class EnemyAttackStateCompositionTests
    {
        private GameObject _owner;
        private LocomotionMovementConfig _locomotionConfig;
        private EnemyChaseConfig _chaseConfig;
        private DashMovementConfig _dashConfig;
        private EnemyDashAbilityConfig _dashAbilityConfig;
        private EnemyShortAttackAbilityConfig _shortConfig;
        private CombatActionProfileConfig _shortProfile;
        private CombatActionProfileConfig _dashProfile;
        private EnemyIdleState _idle;
        private EnemyLocomotionState _locomotion;
        private EnemyAttackState _attackState;
        private EnemyDashState _dashState;
        private EnemyDeadState _dead;
        private EnemyHitstunState _hitstun;
        private HitstunStateCompositionTests.FakeHitReaction _hitReaction;
        private EnemyShortAttackAbilityComponent _shortAbility;
        private EnemyDashAbilityComponent _dashAbility;
        private EnemyEntityStateMachine _machine;
        private FakeAttackState _attack;
        private FakeDash _dash;
        private FakeBody _body;
        private FakeStateData _stateData;
        private FakeAbilities _abilities;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("EnemyAttackStateCompositionTest");
            _locomotionConfig = ScriptableObject.CreateInstance<LocomotionMovementConfig>();
            _chaseConfig = ScriptableObject.CreateInstance<EnemyChaseConfig>();
            _dashConfig = ScriptableObject.CreateInstance<DashMovementConfig>();
            _dashConfig.name = "TestDash";
            _shortProfile = Support.CreateShortProfile();
            _dashProfile = Support.CreateDashProfile();
            _shortConfig = Support.CreateShortConfig(_shortProfile);
            _dashAbilityConfig = ScriptableObject.CreateInstance<EnemyDashAbilityConfig>();
            Support.SetField(_dashAbilityConfig, "_dashMovementConfig", _dashConfig);
            Support.SetField(_dashAbilityConfig, "_attackProfile", _dashProfile);

            _idle = _owner.AddComponent<EnemyIdleState>();
            _locomotion = _owner.AddComponent<EnemyLocomotionState>();
            _attackState = _owner.AddComponent<EnemyAttackState>();
            _dashState = _owner.AddComponent<EnemyDashState>();
            _dead = _owner.AddComponent<EnemyDeadState>();
            _hitstun = _owner.AddComponent<EnemyHitstunState>();
            _hitReaction = new HitstunStateCompositionTests.FakeHitReaction();
            _shortAbility = _owner.AddComponent<EnemyShortAttackAbilityComponent>();
            _dashAbility = _owner.AddComponent<EnemyDashAbilityComponent>();
            _machine = _owner.AddComponent<EnemyEntityStateMachine>();
            Support.SetField(_locomotion, "_locomotionMovementConfig", _locomotionConfig);
            Support.SetField(_locomotion, "_chaseConfig", _chaseConfig);
            Support.SetField(_dashState, "_dashMovementConfig", _dashConfig);
            Support.SetField(_shortAbility, "_attackState", _attackState);
            Support.SetField(_shortAbility, "_attackAbilityConfig", _shortConfig);
            Support.SetField(_dashAbility, "_dashState", _dashState);
            Support.SetField(_dashAbility, "_dashAbilityConfig", _dashAbilityConfig);
            Support.SetField(_machine, "_idleState", _idle);
            Support.SetField(_machine, "_locomotionState", _locomotion);
            Support.SetField(_machine, "_deadState", _dead);
            Support.SetField(_machine, "_hitstunState", _hitstun);

            _attack = new FakeAttackState();
            _dash = new FakeDash();
            _body = new FakeBody();
            _stateData = new FakeStateData();
            _abilities = new FakeAbilities(_shortAbility, _dashAbility);
            Inject();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Support.Destroy(_locomotionConfig);
            Support.Destroy(_chaseConfig);
            Support.Destroy(_dashConfig);
            Support.Destroy(_dashAbilityConfig);
            Support.Destroy(_shortConfig);
            Support.Destroy(_shortProfile);
            Support.Destroy(_dashProfile);
        }

        [Test]
        public void AttackRequestStartsTheAttackFromIdleAndLocomotion()
        {
            InitStates();

            Assert.That(_idle.Tick(AttackPayload(new Vector2(0f, 3f))), Is.EqualTo(EnemyEntityState.Attack));
            Assert.That(_attack.LastTimelineTicks, Is.EqualTo(42));
            Assert.That(_attack.LastCooldownTicks, Is.EqualTo(72));
            Assert.That(_attack.LastActionId, Is.EqualTo(100));
            Assert.That(_attack.LastActionDirection, Is.EqualTo(Vector2.up));
            Assert.That(_attack.ExecutionId, Is.EqualTo(1u));

            _attack.Tick = 100;
            Assert.That(_locomotion.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Attack));
            Assert.That(_attack.ExecutionId, Is.EqualTo(2u));
        }

        [Test]
        public void AttackIsNotStartedWithoutRequestOnCooldownOrWithoutDirection()
        {
            InitStates();

            Assert.That(_idle.Tick(Payload(Vector2.zero)), Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(_idle.Tick(AttackPayload(Vector2.zero)), Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(_attack.BeginTimelineCount, Is.Zero);

            Assert.That(_idle.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Attack));
            _attack.Tick = 71;
            // On cooldown the request is ignored and the enemy simply keeps moving.
            Assert.That(_idle.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_attack.BeginTimelineCount, Is.EqualTo(1));

            _attack.Tick = 72;
            Assert.That(_idle.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Attack));
        }

        [Test]
        public void AttackStateHoldsStillThroughPhasesAndReturnsToIdle()
        {
            InitStates();
            _idle.Tick(AttackPayload(Vector2.right));
            var phases = new List<ActionPhase>();
            EnemyEntityState result = EnemyEntityState.Attack;

            for (int tick = 1; tick <= 42 && result == EnemyEntityState.Attack; tick++)
            {
                _attack.Tick = tick;
                _body.Velocity = Vector2.one;
                result = _attackState.Tick(Payload(Vector2.right));
                Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

                if (result == EnemyEntityState.Attack)
                {
                    phases.Add(_attackState.Phase);
                }
            }

            Assert.That(result, Is.EqualTo(EnemyEntityState.Idle));
            Assert.That(_attack.Tick, Is.EqualTo(42));
            Assert.That(phases.Count(phase => phase == ActionPhase.Preparation), Is.EqualTo(17));
            Assert.That(phases.Count(phase => phase == ActionPhase.Active), Is.EqualTo(6));
            Assert.That(phases.Count(phase => phase == ActionPhase.Recovery), Is.EqualTo(18));
            Assert.That(phases[17], Is.EqualTo(ActionPhase.Active));
        }

        [Test]
        public void AttackExitEndsTheActionAndTimeline()
        {
            InitStates();

            _attackState.Exit();

            Assert.That(_attack.EndActionCount, Is.EqualTo(1));
            Assert.That(_attack.EndTimelineCount, Is.EqualTo(1));
        }

        [Test]
        [TestCase(5)]
        [TestCase(20)]
        [TestCase(30)]
        public void DeathInEveryAttackPhaseExitsTheAction(int tick)
        {
            InitStates();
            _idle.Tick(AttackPayload(Vector2.right));
            _stateData.ChangeState(EnemyEntityState.Attack);
            _attack.Tick = tick;

            _machine.ChangeState(EnemyEntityState.Dead);

            Assert.That(_stateData.CurrentState, Is.EqualTo(EnemyEntityState.Dead));
            Assert.That(_attack.EndActionCount, Is.EqualTo(1));
            Assert.That(_attack.LastActionId, Is.Zero);
            Assert.That(_machine.TryGetActiveAttack(out _), Is.False);
            Assert.That(_machine.CurrentActionPhase, Is.EqualTo(ActionPhase.None));
        }

        [Test]
        public void HitstunInterruptsAttackAndDashThroughTheirExit()
        {
            InitStates();
            _hitReaction.IsHitstunActive = true;

            _stateData.ChangeState(EnemyEntityState.Attack);
            RunBeforeStateUpdate();

            Assert.That(_stateData.CurrentState, Is.EqualTo(EnemyEntityState.Hitstun));
            Assert.That(_attack.EndActionCount, Is.EqualTo(1));
            Assert.That(_attack.EndTimelineCount, Is.EqualTo(1));
            Assert.That(_machine.TryGetActiveAttack(out _), Is.False);

            _stateData.ChangeState(EnemyEntityState.Dash);
            RunBeforeStateUpdate();

            Assert.That(_stateData.CurrentState, Is.EqualTo(EnemyEntityState.Hitstun));
            Assert.That(_dash.StopDashCount, Is.EqualTo(1));
            Assert.That(_attack.EndActionCount, Is.EqualTo(2));
            Assert.That(_attack.EndTimelineCount, Is.EqualTo(2));
        }

        [Test]
        public void HitstunStateStandsStillWhileActiveThenReturnsToIdle()
        {
            InitStates();
            _hitReaction.IsHitstunActive = true;
            _body.Velocity = Vector2.one;

            Assert.That(_hitstun.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Hitstun));
            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

            _hitReaction.IsHitstunActive = false;
            Assert.That(_hitstun.Tick(AttackPayload(Vector2.right)), Is.EqualTo(EnemyEntityState.Idle));
        }

        [Test]
        public void MachineExposesActiveAttackOnlyInActivePhaseOfActionStates()
        {
            InitStates();
            _idle.Tick(AttackPayload(Vector2.right));
            _stateData.ChangeState(EnemyEntityState.Attack);

            _attack.Tick = 5;
            Assert.That(_machine.TryGetActiveAttack(out CombatActionProfileConfig profile), Is.False);
            Assert.That(profile, Is.Null);
            Assert.That(_machine.CurrentActionPhase, Is.EqualTo(ActionPhase.Preparation));

            _attack.Tick = 20;
            Assert.That(_machine.TryGetActiveAttack(out profile), Is.True);
            Assert.That(profile, Is.SameAs(_shortProfile));
            Assert.That(_machine.CurrentActionPhase, Is.EqualTo(ActionPhase.Active));

            _attack.Tick = 30;
            Assert.That(_machine.TryGetActiveAttack(out _), Is.False);

            _stateData.ChangeState(EnemyEntityState.Dash);
            _attack.BeginAttackTimeline(75);
            _attack.Tick = 30 + 20;
            Assert.That(_machine.TryGetActiveAttack(out profile), Is.True);
            Assert.That(profile, Is.SameAs(_dashProfile));

            _stateData.ChangeState(EnemyEntityState.Locomotion);
            Assert.That(_machine.TryGetActiveAttack(out _), Is.False);
            Assert.That(_machine.CurrentActionPhase, Is.EqualTo(ActionPhase.None));
        }

        [Test]
        public void MachineExposesTheRunningTimelineOnlyInAttackAndDash()
        {
            InitStates();
            _idle.Tick(AttackPayload(Vector2.right));
            _stateData.ChangeState(EnemyEntityState.Attack);
            _attack.Tick = 5;

            Assert.That(_machine.TryGetRunningTimeline(out ActionTimingData timing, out int endTick), Is.True);
            Assert.That(timing.TotalTicks, Is.EqualTo(42));
            Assert.That(endTick, Is.EqualTo(5 - 5 + 42));

            _stateData.ChangeState(EnemyEntityState.Dash);
            _attack.BeginAttackTimeline(75);
            Assert.That(_machine.TryGetRunningTimeline(out timing, out endTick), Is.True);
            Assert.That(timing.TotalTicks, Is.EqualTo(75));
            Assert.That(endTick, Is.EqualTo(5 + 75));

            _attack.EndAttackTimeline();
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);

            _stateData.ChangeState(EnemyEntityState.Locomotion);
            Assert.That(_machine.TryGetRunningTimeline(out _, out _), Is.False);
        }

        [Test]
        public void MachineStatesIncludeAttackAndDash()
        {
            Assert.That(
                _machine.CreateStatesDictionary().Keys,
                Is.EquivalentTo(new[]
                {
                    EnemyEntityState.Idle, EnemyEntityState.Locomotion, EnemyEntityState.Dead,
                    EnemyEntityState.Attack, EnemyEntityState.Dash, EnemyEntityState.Hitstun,
                }));
        }

        [Test]
        public void DashAttackStandsThenFliesExactlyActiveTicksThenStandsAgain()
        {
            InitStates();
            var direction = new Vector2(0f, -1f);
            Assert.That(
                _locomotion.Tick(new EnemyEntityPayload(direction, true, new Vector2(0f, -2.5f))),
                Is.EqualTo(EnemyEntityState.Dash));
            _dash.IsStateTimerFinished = false;
            Assert.That(_attack.LastTimelineTicks, Is.EqualTo(75));
            Assert.That(_dash.LastDuration, Is.EqualTo(45 * Support.TickDelta).Within(1e-5f));

            int standingPreparation = 0;
            int flight = 0;
            int standingRecovery = 0;
            EnemyEntityState result = EnemyEntityState.Dash;

            for (int tick = 1; tick <= 75 && result == EnemyEntityState.Dash; tick++)
            {
                _attack.Tick = tick;
                _dash.IsStateTimerFinished = tick >= 45;
                _body.Velocity = Vector2.one;
                result = _dashState.Tick(Payload(Vector2.zero));

                if (result != EnemyEntityState.Dash)
                {
                    break;
                }

                ActionPhase phase = _dashState.Phase;

                if (phase == ActionPhase.Active)
                {
                    flight++;
                    Assert.That(_body.Velocity, Is.EqualTo(direction * _dashConfig.Speed));
                }
                else
                {
                    Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));

                    if (phase == ActionPhase.Preparation) standingPreparation++;
                    else standingRecovery++;
                }
            }

            Assert.That(result, Is.EqualTo(EnemyEntityState.Locomotion));
            Assert.That(_attack.Tick, Is.EqualTo(75));
            Assert.That(standingPreparation, Is.EqualTo(14));
            Assert.That(flight, Is.EqualTo(30));
            Assert.That(standingRecovery, Is.EqualTo(30));
        }

        [Test]
        public void DashEnterStopsTheBodyBeforePreparation()
        {
            InitStates();
            _body.Velocity = Vector2.one;

            _dashState.Enter();

            Assert.That(_body.Velocity, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void DashExitEndsDashActionAndTimeline()
        {
            InitStates();

            _dashState.Exit();

            Assert.That(_dash.StopDashCount, Is.EqualTo(1));
            Assert.That(_attack.EndActionCount, Is.EqualTo(1));
            Assert.That(_attack.EndTimelineCount, Is.EqualTo(1));
        }

        [Test]
        public void DashStateWithoutProfileFailsToInitialize()
        {
            Support.SetField(_dashAbilityConfig, "_attackProfile", null);
            _dashState.ApplyAttackProfile(null);

            Assert.Throws<InvalidOperationException>(_dashState.Init);
        }

        [Test]
        public void ShortAttackChaseProcessorRequiresPlayerCooldownAndTriggerDistance()
        {
            GameObject enemy = new("EnemyAt0");
            BaseEnemyChaseAbilityProcessor processor = _shortConfig.CreateChaseAbilityProcessor(
                new FakeNetworkAccessor(enemy.AddComponent<FakeNetworkBehaviour>()), _attack);
            NetworkEntityIdData player = new(PlayerNetworkEntityConstants.Player, 1u);

            try
            {
                Assert.That(processor.TryCreateInput(player, new Vector2(0f, 0.9f), default, out EnemyInputData input), Is.True);
                Assert.That(input.IsAttackRequested, Is.True);
                Assert.That(input.IsDashRequested, Is.False);
                Assert.That(input.Direction, Is.EqualTo(Vector2.up));

                Assert.That(processor.TryCreateInput(player, new Vector2(3f, 4f), default, out input), Is.False);
                Assert.That(processor.TryCreateInput(player, new Vector2(0.3f, 0.4f), default, out input), Is.True);
                Assert.That(input.Direction.magnitude, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(processor.TryCreateInput(player, new Vector2(0f, 0.91f), default, out _), Is.False);
                Assert.That(processor.TryCreateInput(player, Vector2.zero, default, out _), Is.False);

                NetworkEntityIdData other = new(EnemyNetworkEntityConstants.Enemy, 2u);
                Assert.That(processor.TryCreateInput(other, new Vector2(0f, 0.5f), default, out _), Is.False);

                _attack.StartAttackCooldown(10);
                Assert.That(processor.TryCreateInput(player, new Vector2(0f, 0.5f), default, out _), Is.False);
                _attack.Tick = 10;
                Assert.That(processor.TryCreateInput(player, new Vector2(0f, 0.5f), default, out _), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(enemy);
            }
        }

        private void RunBeforeStateUpdate()
        {
            typeof(EnemyEntityStateMachine)
                .GetMethod("BeforeStateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(_machine, new object[] { Payload(Vector2.zero) });
        }

        private void InitStates()
        {
            Support.SetField(_machine, "_states", _machine.CreateStatesDictionary());
            _idle.Init();
            _locomotion.Init();
            _attackState.Init();
            _dashState.Init();
        }

        private void Inject()
        {
            var container = new DiContainer();
            container.Bind<IClassFactory>().To<ClassFactory>().AsSingle();
            container.Bind<IMovementBodyVelocityMutator>().FromInstance(_body);
            container.Bind<IMovementCollisionBodyAccessor>().FromInstance(_body);
            container.Bind<IMovementObstacleProbe>().FromInstance(new FakeProbe());
            container.Bind<IEntityStateTimerAccessor>().FromInstance(_dash);
            container.Bind<IEnemyDashStateAccessor>().FromInstance(_dash);
            container.Bind<IEnemyDashStateMutator>().FromInstance(_dash);
            container.Bind<IEnemyAttackStateAccessor>().FromInstance(_attack);
            container.Bind<IEnemyAttackStateMutator>().FromInstance(_attack);
            container.Bind<ICombatActionMutator>().FromInstance(_attack);
            container.Bind<IEnemyAbilityCollection>().FromInstance(_abilities);
            container.Bind<INetworkBehaviourAccessor>().FromInstance(new FakeNetworkAccessor(null));
            container.Bind<IStateDataMutator<EnemyEntityState>>().FromInstance(_stateData);
            container.Bind<ICombatHealthAccessor>().FromInstance(new FakeHealth());
            container.Bind<ICombatHitReactionAccessor>().FromInstance(_hitReaction);
            container.Inject(_idle);
            container.Inject(_locomotion);
            container.Inject(_attackState);
            container.Inject(_dashState);
            container.Inject(_dead);
            container.Inject(_hitstun);
            container.Inject(_shortAbility);
            container.Inject(_dashAbility);
            container.Inject(_machine);
        }

        private static EnemyEntityPayload Payload(Vector2 direction) => new(direction, false, default);

        private static EnemyEntityPayload AttackPayload(Vector2 direction) =>
            new(direction, false, default, isAttackRequested: true);

        private sealed class FakeBody : IMovementBodyVelocityMutator, IMovementCollisionBodyAccessor
        {
            public Vector2 Velocity { get; set; }
            public Vector2 Position => Vector2.zero;
            public float CollisionRadius => 0.5f;
            public LayerMask CollisionMask => default;
        }

        private sealed class FakeProbe : IMovementObstacleProbe
        {
            public bool TryProbe(
                IMovementCollisionBodyAccessor body, Vector2 direction, float distance, out Vector2 obstacleNormal)
            {
                obstacleNormal = Vector2.zero;
                return false;
            }
        }

        private sealed class FakeDash : IEnemyDashStateMutator
        {
            public int StopDashCount;
            public Vector2 LastDirection;
            public float LastDuration;

            public bool IsStateTimerFinished { get; set; }
            public Vector2 DashTargetPosition => Vector2.zero;
            public Vector2 DashDirection => LastDirection;
            public bool IsDashActionFinished => IsStateTimerFinished;
            public bool IsDashCooldownFinished => true;
            public Fusion.TickTimer DashActionTimer => default;
            public Fusion.TickTimer DashCooldownTimer => default;

            public void StartDash(Vector2 targetPosition, Vector2 direction, float durationSeconds, float cooldownSeconds)
            {
                LastDirection = direction;
                LastDuration = durationSeconds;
            }

            public void StopDash() => StopDashCount++;
        }

        private sealed class FakeAbilities : IEnemyAbilityCollection
        {
            private readonly IEnemyAbility[] _abilities;

            public FakeAbilities(params IEnemyAbility[] abilities) => _abilities = abilities;

            public IReadOnlyList<TAbility> GetAbilities<TAbility>() where TAbility : class, IEnemyAbility =>
                _abilities.OfType<TAbility>().ToArray();
        }

        private sealed class FakeNetworkAccessor : INetworkBehaviourAccessor
        {
            public FakeNetworkAccessor(Fusion.NetworkBehaviour behaviour) => ParentNetworkBehaviour = behaviour;

            public Fusion.NetworkBehaviour ParentNetworkBehaviour { get; }
        }

        private sealed class FakeNetworkBehaviour : Fusion.NetworkBehaviour { }

        private sealed class FakeHealth : ICombatHealthAccessor
        {
            public int Health => 1;
            public bool IsDead => false;
            public Fusion.TickTimer DeathTimer => Fusion.TickTimer.None;
        }

        private sealed class FakeStateData : IStateDataMutator<EnemyEntityState>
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
