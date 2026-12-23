using System;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerAttackSetValidationTests
    {
        private const float TickDelta = 1f / 60f;

        private PlayerAttackSetConfig _set;
        private CombatActionProfileConfig[] _profiles;

        [SetUp]
        public void SetUp()
        {
            _set = ScriptableObject.CreateInstance<PlayerAttackSetConfig>();
            _set.name = "TestSet";
            _profiles = new[]
            {
                CreateProfile("Sword", 1, 0.2f, 0.1f, 0.3f, 0.15f, 0.25f),
                CreateProfile("Spin", 2, 0.25f, 0.15f, 0.35f, 0.2f, 0.3f),
                CreateProfile("Thrust", 3, 0.15f, 0.1f, 0.4f, 0.25f, 0.35f),
            };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_set);

            foreach (CombatActionProfileConfig profile in _profiles)
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ValidSetCompilesTimelineOfEverySlot()
        {
            SetSlots(Slot("Sword", _profiles[0]), Slot("Spin", _profiles[1]), Slot("Thrust", _profiles[2]));

            ActionTimingData[] timings = PlayerAttackSetValidation.Compile(_set, TickDelta);

            Assert.That(timings, Has.Length.EqualTo(3));
            AssertTiming(timings[0], 12, 6, 18, 9, 15);
            AssertTiming(timings[1], 15, 9, 21, 12, 18);
            AssertTiming(timings[2], 9, 6, 24, 15, 21);
        }

        [Test]
        public void MissingOrEmptySetIsRejected()
        {
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(null, TickDelta));

            SetSlots();
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));
        }

        [Test]
        public void TooManySlotsAreRejected()
        {
            var slots = new PlayerAttackSlotData[256];

            for (int index = 0; index < slots.Length; index++)
            {
                slots[index] = Slot("S", _profiles[0]);
            }

            SetSlots(slots);
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));
        }

        [Test]
        public void NullSlotOrProfileIsRejected()
        {
            SetSlots(Slot("Sword", _profiles[0]), Slot("Empty", null));
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));

            SetSlots(Slot("Sword", _profiles[0]), null);
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));
        }

        [Test]
        public void DuplicateAndZeroActionIdsAreRejected()
        {
            SetSlots(Slot("Sword", _profiles[0]), Slot("Again", _profiles[0]));
            Assert.Throws<InvalidOperationException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));

            SetField(_profiles[1], "_actionId", (ushort)0);
            SetSlots(Slot("Sword", _profiles[0]), Slot("Zero", _profiles[1]));
            Assert.Throws<ArgumentException>(() => PlayerAttackSetValidation.Compile(_set, TickDelta));
        }

        [Test]
        public void EmptyLabelFallsBackToTheProfileName()
        {
            Assert.That(PlayerAttackSetValidation.GetLabel(Slot("", _profiles[1])), Is.EqualTo("Spin"));
            Assert.That(PlayerAttackSetValidation.GetLabel(Slot("Custom", _profiles[1])), Is.EqualTo("Custom"));
        }

        private static void AssertTiming(
            ActionTimingData timing, int preparation, int active, int recovery, int windowStart, int windowEnd)
        {
            Assert.That(timing.PreparationTicks, Is.EqualTo(preparation));
            Assert.That(timing.ActiveTicks, Is.EqualTo(active));
            Assert.That(timing.RecoveryTicks, Is.EqualTo(recovery));
            Assert.That(timing.RecoveryCancelWindowStartTicks, Is.EqualTo(windowStart));
            Assert.That(timing.RecoveryCancelWindowEndTicks, Is.EqualTo(windowEnd));
        }

        private void SetSlots(params PlayerAttackSlotData[] slots)
        {
            SetField(_set, "_slots", slots);
        }

        private static PlayerAttackSlotData Slot(string label, CombatActionProfileConfig profile)
        {
            var slot = new PlayerAttackSlotData();
            SetField(slot, "_label", label);
            SetField(slot, "_profile", profile);
            return slot;
        }

        private static CombatActionProfileConfig CreateProfile(
            string name, ushort id, float preparation, float active, float recovery, float windowStart, float windowEnd)
        {
            var profile = ScriptableObject.CreateInstance<CombatActionProfileConfig>();
            profile.name = name;
            SetField(profile, "_actionId", id);
            SetField(profile, "_preparationSeconds", preparation);
            SetField(profile, "_activeSeconds", active);
            SetField(profile, "_recoverySeconds", recovery);
            SetField(profile, "_comboWindowStartSeconds", windowStart);
            SetField(profile, "_comboWindowEndSeconds", windowEnd);
            return profile;
        }

        private static void SetField<TTarget, TValue>(TTarget target, string field, TValue value)
        {
            typeof(TTarget).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }
    }
}
