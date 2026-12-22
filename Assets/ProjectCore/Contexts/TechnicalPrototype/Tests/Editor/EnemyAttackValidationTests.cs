using System;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyAttackValidationTests
    {
        private const float Dt = Support.TickDelta;

        private CombatActionProfileConfig _shortProfile;
        private CombatActionProfileConfig _dashProfile;
        private DashMovementConfig _dash;

        [SetUp]
        public void SetUp()
        {
            _shortProfile = Support.CreateShortProfile();
            _dashProfile = Support.CreateDashProfile();
            _dash = ScriptableObject.CreateInstance<DashMovementConfig>();
            _dash.name = "TestDash";
        }

        [TearDown]
        public void TearDown()
        {
            Support.Destroy(_shortProfile);
            Support.Destroy(_dashProfile);
            Support.Destroy(_dash);
        }

        [Test]
        public void ShortAttackCompilesTimelineAndRejectsInvalidSetup()
        {
            EnemyShortAttackAbilityConfig config = Support.CreateShortConfig(_shortProfile);

            try
            {
                ActionTimingData timing = EnemyAttackValidation.ValidateShortAttack(config, Dt);
                Assert.That(
                    new[] { timing.PreparationTicks, timing.ActiveTicks, timing.RecoveryTicks },
                    Is.EqualTo(new[] { 18, 6, 18 }));
                Assert.That(EnemyAttackValidation.CountTicks(config.CooldownSeconds, Dt), Is.EqualTo(72));

                Support.SetField(config, "_cooldownSeconds", 0.5f);
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateShortAttack(config, Dt));

                Support.SetField(config, "_cooldownSeconds", 1.2f);
                Support.SetField(config, "_triggerDistance", 0f);
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateShortAttack(config, Dt));
            }
            finally
            {
                Support.Destroy(config);
            }
        }

        [Test]
        public void ShortAttackRejectsMissingProfileBoxHitboxAndRecoveryWindow()
        {
            EnemyShortAttackAbilityConfig missing = Support.CreateShortConfig(null);
            CombatActionProfileConfig box = Support.CreateProfile(
                "Box", 100, 0.3f, 0.1f, 0.3f, 0.5f, 0.45f, shape: CombatShapeType.Box);
            CombatActionProfileConfig window = Support.CreateProfile(
                "Window", 100, 0.3f, 0.1f, 0.3f, 0.5f, 0.45f, comboStart: 0.1f, comboEnd: 0.2f);
            EnemyShortAttackAbilityConfig boxConfig = Support.CreateShortConfig(box);
            EnemyShortAttackAbilityConfig windowConfig = Support.CreateShortConfig(window);

            try
            {
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateShortAttack(missing, Dt));
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateShortAttack(boxConfig, Dt));
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateShortAttack(windowConfig, Dt));
            }
            finally
            {
                Support.Destroy(missing);
                Support.Destroy(boxConfig);
                Support.Destroy(windowConfig);
                Support.Destroy(box);
                Support.Destroy(window);
            }
        }

        [Test]
        public void DashAttackActiveMustEqualTheFlight()
        {
            ActionTimingData timing = EnemyAttackValidation.ValidateDashAttack(_dash, _dashProfile, Dt);
            Assert.That(
                new[] { timing.PreparationTicks, timing.ActiveTicks, timing.RecoveryTicks },
                Is.EqualTo(new[] { 15, 30, 30 }));
            Assert.That(timing.ActiveEndTicks, Is.EqualTo(45));

            CombatActionProfileConfig shortActive = Support.CreateProfile(
                "ShortActive", 101, 0.25f, 0.40f, 0.50f, 0.2f, 0.45f);

            try
            {
                Assert.Throws<InvalidOperationException>(
                    () => EnemyAttackValidation.ValidateDashAttack(_dash, shortActive, Dt));
            }
            finally
            {
                Support.Destroy(shortActive);
            }
        }

        [Test]
        public void DashAttackStepMustNotExceedHitboxDiameterAndCooldownCoversAction()
        {
            CombatActionProfileConfig thin = Support.CreateProfile(
                "Thin", 101, 0.25f, 0.50f, 0.50f, 0.2f, 0.02f);

            try
            {
                Assert.Throws<InvalidOperationException>(() => EnemyAttackValidation.ValidateDashAttack(_dash, thin, Dt));

                Support.SetField(_dash, "_cooldownSeconds", 0.5f);
                Assert.Throws<InvalidOperationException>(
                    () => EnemyAttackValidation.ValidateDashAttack(_dash, _dashProfile, Dt));
            }
            finally
            {
                Support.Destroy(thin);
            }
        }

        [Test]
        public void TimelinesFollowTheTickRate()
        {
            const float Dt30 = 1f / 30f;
            ActionTimingData timing = EnemyAttackValidation.ValidateDashAttack(_dash, _dashProfile, Dt30);

            Assert.That(
                new[] { timing.PreparationTicks, timing.ActiveTicks, timing.RecoveryTicks },
                Is.EqualTo(new[] { 8, 15, 15 }));
        }

        [Test]
        public void StateUtilityBlocksDecisionsInActionStatesOnly()
        {
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Attack), Is.True);
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Dash), Is.True);
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Dead), Is.True);
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Hitstun), Is.True);
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Idle), Is.False);
            Assert.That(EnemyEntityStateUtility.IsActionInProgress(EnemyEntityState.Locomotion), Is.False);
        }

        internal static class Support
        {
            public const float TickDelta = 1f / 60f;

            public static CombatActionProfileConfig CreateProfile(
                string name,
                ushort actionId,
                float preparation,
                float active,
                float recovery,
                float offsetX,
                float radius,
                int damage = 5,
                CombatShapeType shape = CombatShapeType.Circle,
                float comboStart = 0f,
                float comboEnd = 0f)
            {
                var profile = ScriptableObject.CreateInstance<CombatActionProfileConfig>();
                profile.name = name;
                SetField(profile, "_actionId", actionId);
                SetField(profile, "_preparationSeconds", preparation);
                SetField(profile, "_activeSeconds", active);
                SetField(profile, "_recoverySeconds", recovery);
                SetField(profile, "_comboWindowStartSeconds", comboStart);
                SetField(profile, "_comboWindowEndSeconds", comboEnd);
                SetField(profile, "_hitbox", new CombatShapeSettings(shape, new Vector2(offsetX, 0f), radius, Vector2.one, 0f));
                SetField(profile, "_damage", damage);
                return profile;
            }

            public static CombatActionProfileConfig CreateShortProfile() =>
                CreateProfile("TestShortAttack", 100, 0.30f, 0.10f, 0.30f, 0.55f, 0.45f);

            public static CombatActionProfileConfig CreateDashProfile() =>
                CreateProfile("TestDashAttack", 101, 0.25f, 0.50f, 0.50f, 0.20f, 0.45f);

            public static EnemyShortAttackAbilityConfig CreateShortConfig(
                CombatActionProfileConfig profile, float trigger = 0.9f, float cooldown = 1.2f)
            {
                var config = ScriptableObject.CreateInstance<EnemyShortAttackAbilityConfig>();
                config.name = "TestShortAttackAbility";
                SetField(config, "_attackProfile", profile);
                SetField(config, "_triggerDistance", trigger);
                SetField(config, "_cooldownSeconds", cooldown);
                return config;
            }

            public static void SetField(object target, string field, object value)
            {
                Type type = target.GetType();
                FieldInfo info = null;

                while (type != null && info == null)
                {
                    info = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
                    type = type.BaseType;
                }

                info.SetValue(target, value);
            }

            public static void Destroy(Object target)
            {
                if (target != null) Object.DestroyImmediate(target);
            }
        }

        /// <summary>Tick-driven fake of the enemy action timeline, cooldown and combat action.</summary>
        internal sealed class FakeAttackState : IEnemyAttackStateMutator, ICombatActionMutator
        {
            private int _actionTarget = -1;
            private int _cooldownTarget = -1;

            public int Tick;
            public int BeginTimelineCount;
            public int EndTimelineCount;
            public int LastTimelineTicks;
            public int CooldownStartCount;
            public int LastCooldownTicks;
            public int BeginActionCount;
            public int EndActionCount;
            public ushort LastActionId;
            public Vector2 LastActionDirection;
            public uint ExecutionId;

            public Fusion.TickTimer ActionTimer =>
                _actionTarget < 0 ? Fusion.TickTimer.None : TickTimerTestSupportTests.FromTarget(_actionTarget);
            public Fusion.TickTimer CooldownTimer => default;
            public bool IsCooldownFinished => _cooldownTarget < 0 || Tick >= _cooldownTarget;
            public int ActionRemainingTicks => _actionTarget < 0 ? 0 : Math.Max(0, _actionTarget - Tick);
            public float TickDeltaSeconds => Support.TickDelta;
            public CombatActionStateModel CombatAction => new()
            {
                ActionId = LastActionId,
                ExecutionId = ExecutionId,
                Direction = LastActionDirection,
            };

            public void BeginAttackTimeline(int totalTicks)
            {
                BeginTimelineCount++;
                LastTimelineTicks = totalTicks;
                _actionTarget = Tick + totalTicks;
            }

            public void StartAttackCooldown(int ticks)
            {
                CooldownStartCount++;
                LastCooldownTicks = ticks;
                _cooldownTarget = Tick + ticks;
            }

            public void EndAttackTimeline()
            {
                EndTimelineCount++;
                _actionTarget = -1;
            }

            public void BeginCombatAction(ushort actionId, Vector2 direction)
            {
                BeginActionCount++;
                ExecutionId++;
                LastActionId = actionId;
                LastActionDirection = direction;
            }

            public void EndCombatAction()
            {
                EndActionCount++;
                LastActionId = 0;
                LastActionDirection = default;
            }
        }
    }
}
