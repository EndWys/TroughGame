using System;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCore.GameCore
{
    public sealed class CombatHealthBarComponentTests
    {
        private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        private GameObject _owner;
        private Transform _fill;
        private CombatHealthBarComponent _bar;
        private CombatHealthConfig _config;
        private CombatHealthComponent _health;
        private FakeHealth _state;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("HealthBarTest");
            _fill = new GameObject("Fill").transform;
            _fill.SetParent(_owner.transform, false);
            _fill.localScale = new Vector3(0.6f, 0.07f, 1f);

            _config = ScriptableObject.CreateInstance<CombatHealthConfig>();
            _health = _owner.AddComponent<CombatHealthComponent>();
            FieldInfo config = typeof(CombatHealthComponent).GetField("_config", Any);
            Assert.That(config, Is.Not.Null);
            config.SetValue(_health, _config);

            _state = new FakeHealth { Value = _health.MaxHealth };
            _bar = _owner.AddComponent<CombatHealthBarComponent>();
            Set("_health", _health);
            Set("_fill", _fill);
            Set("_healthState", _state);
            Invoke("OnInitialize");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void FirstRenderAppliesTheCurrentHealth()
        {
            _state.Value = _health.MaxHealth / 2;
            Assert.That(_bar.DisplayedHealth, Is.EqualTo(-1));

            Invoke("OnClientRender");

            Assert.That(_bar.DisplayedHealth, Is.EqualTo(_health.MaxHealth / 2));
            Assert.That(_bar.DisplayedFraction, Is.EqualTo(_health.MaxHealth / 2 / (float)_health.MaxHealth).Within(0.0001f));
            Assert.That(_fill.localScale.x, Is.LessThan(0.6f));
        }

        [Test]
        public void UnchangedHealthDoesNotOverwriteTheFill()
        {
            Invoke("OnClientRender");
            var external = new Vector3(2f, 2f, 1f);
            _fill.localScale = external;

            Invoke("OnClientRender");
            Invoke("OnClientRender");

            Assert.That(_fill.localScale, Is.EqualTo(external));
        }

        [Test]
        public void ChangedHealthIsAppliedOnce()
        {
            Invoke("OnClientRender");
            _state.Value = 0;
            Invoke("OnClientRender");

            Assert.That(_bar.DisplayedFraction, Is.EqualTo(0f));
            Assert.That(_fill.localScale.x, Is.EqualTo(0f));
        }

        [Test]
        public void ResetBeforeFirstInitializeKeepsTheAuthoredLayout()
        {
            // The entity lifecycle calls OnResetLocalRuntime before OnInitialize (MS-04 CASE-042).
            var bar = new GameObject("FreshBar").AddComponent<CombatHealthBarComponent>();
            Transform fill = new GameObject("FreshFill").transform;
            fill.SetParent(bar.transform, false);
            fill.localScale = new Vector3(0.6f, 0.07f, 1f);

            try
            {
                Field("_health").SetValue(bar, _health);
                Field("_fill").SetValue(bar, fill);
                Field("_healthState").SetValue(bar, _state);

                Method("OnResetLocalRuntime").Invoke(bar, null);
                Method("OnInitialize").Invoke(bar, null);
                Method("OnClientRender").Invoke(bar, null);

                Assert.That(bar.DisplayedHealth, Is.EqualTo(_health.MaxHealth), "The render must have run.");

                Assert.That(fill.localScale.x, Is.EqualTo(0.6f).Within(0.0001f));
                Assert.That(fill.localScale.y, Is.EqualTo(0.07f).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(bar.gameObject);
            }
        }

        [Test]
        public void ResetRestoresTheFullLayout()
        {
            Invoke("OnClientRender");
            _state.Value = 0;
            Invoke("OnClientRender");

            Invoke("OnResetLocalRuntime");

            Assert.That(_bar.DisplayedHealth, Is.EqualTo(-1));
            Assert.That(_fill.localScale.x, Is.EqualTo(0.6f).Within(0.0001f));
            Assert.That(_fill.localPosition, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void MissingReferencesThrowOnInitialize()
        {
            Set("_fill", null);

            var exception = Assert.Throws<TargetInvocationException>(() => Invoke("OnInitialize"));
            Assert.That(exception.InnerException, Is.TypeOf<InvalidOperationException>());
        }

        private static FieldInfo Field(string name)
        {
            FieldInfo field = typeof(CombatHealthBarComponent).GetField(name, Any);
            Assert.That(field, Is.Not.Null, name);
            return field;
        }

        private static MethodInfo Method(string name)
        {
            MethodInfo method = typeof(CombatHealthBarComponent).GetMethod(name, Any);
            Assert.That(method, Is.Not.Null, name);
            return method;
        }

        private void Set(string field, object value) => Field(field).SetValue(_bar, value);

        private void Invoke(string method) => Method(method).Invoke(_bar, null);

        private sealed class FakeHealth : ICombatHealthAccessor
        {
            public int Value;
            public int Health => Value;
            public bool IsDead => Value <= 0;
            public TickTimer DeathTimer => default;
        }
    }
}
