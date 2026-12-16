using System;
using System.Collections.Generic;
using NUnit.Framework;
using Shared;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace ProjectCore.GameCore
{
    public sealed class EntityStateMachineTests
    {
        private enum TestState : byte
        {
            A = 0,
            B = 1,
        }

        private readonly struct TestPayload { }

        private GameObject _owner;
        private TestMachine _machine;
        private TestStateData _data;
        private List<string> _log;

        [SetUp]
        public void SetUp()
        {
            _owner = new GameObject("EntityStateMachineTest");
            _log = new List<string>();
            _data = new TestStateData();
            _machine = _owner.AddComponent<TestMachine>();
            _machine.StateA = _owner.AddComponent<TestStateImpl>();
            _machine.StateB = _owner.AddComponent<TestStateImpl>();
            _machine.StateA.Setup("A", _log, TestState.A);
            _machine.StateB.Setup("B", _log, TestState.B);

            var container = new DiContainer();
            container.Bind<IStateDataMutator<TestState>>().FromInstance(_data);
            container.Bind<INetworkBehaviourAccessor>().FromInstance(new NullAccessor());
            container.Inject(_machine);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_owner);
        }

        [Test]
        public void InitialStateIsEnteredOnlyWhenSimulating()
        {
            _machine.Simulate = false;
            _machine.Init();
            Assert.That(_log, Is.Empty);

            _machine.ResetLocalRuntime();
            _machine.Simulate = true;
            _machine.Init();
            Assert.That(_log, Is.EqualTo(new[] { "A.Exit", "A.Enter" }));
            Assert.That(_data.CurrentState, Is.EqualTo(TestState.A));
        }

        [Test]
        public void TickDoesNothingWithoutAuthorityOrPayload()
        {
            _machine.Simulate = true;
            _machine.Init();
            _log.Clear();

            _machine.Simulate = false;
            _machine.RunTick();
            _machine.Simulate = true;
            _machine.HasPayload = false;
            _machine.RunTick();

            Assert.That(_machine.StateA.Ticks, Is.Zero);
        }

        [Test]
        public void TransitionExitsOldAndEntersNewState()
        {
            _machine.Simulate = true;
            _machine.Init();
            _log.Clear();
            _machine.StateA.Next = TestState.B;

            _machine.RunTick();

            Assert.That(_log, Is.EqualTo(new[] { "A.Exit", "B.Enter" }));
            Assert.That(_data.CurrentState, Is.EqualTo(TestState.B));
            Assert.That(_data.PreviousState, Is.EqualTo(TestState.A));
        }

        [Test]
        public void IdenticalRunsProduceIdenticalResults()
        {
            List<string> first = RunSequence();
            TearDown();
            SetUp();
            List<string> second = RunSequence();

            Assert.That(second, Is.EqualTo(first));
        }

        private List<string> RunSequence()
        {
            _machine.Simulate = true;
            _machine.Init();
            _machine.StateA.Next = TestState.B;
            _machine.RunTick();
            _machine.StateB.Next = TestState.B;
            _machine.RunTick();
            _machine.RunTick();
            return new List<string>(_log);
        }

        private sealed class NullAccessor : INetworkBehaviourAccessor
        {
            public Fusion.NetworkBehaviour ParentNetworkBehaviour => null;
        }

        private sealed class TestStateData : IStateDataMutator<TestState>
        {
            public TestState CurrentState { get; private set; }
            public TestState PreviousState { get; private set; }

            public void ChangeState(TestState newState)
            {
                PreviousState = CurrentState;
                CurrentState = newState;
            }
        }

        private sealed class TestStateImpl : BaseEntityState<TestState, TestPayload>
        {
            private string _name;
            private List<string> _log;
            private TestState _fallback;

            public TestState Next;
            public int Ticks;

            public void Setup(string name, List<string> log, TestState fallback)
            {
                _name = name;
                _log = log;
                _fallback = fallback;
                Next = fallback;
            }

            public override void Enter() { _log.Add(_name + ".Enter"); }

            public override void Exit() { _log.Add(_name + ".Exit"); }

            public override TestState Tick(TestPayload payload)
            {
                Ticks++;
                return Next;
            }

            protected override IReadOnlyList<IStateProcessor<TestState, TestPayload>> CreateProcessors() =>
                Array.Empty<IStateProcessor<TestState, TestPayload>>();

            protected override TestState FallbackState => _fallback;
        }

        private sealed class TestMachine : BaseEntityStateMachine<TestState, TestStateImpl, TestPayload>
        {
            public TestStateImpl StateA;
            public TestStateImpl StateB;
            public bool Simulate;
            public bool HasPayload = true;

            protected override TestState InitialState => TestState.A;

            public override Dictionary<TestState, TestStateImpl> CreateStatesDictionary() =>
                new() { { TestState.A, StateA }, { TestState.B, StateB } };

            protected override bool ShouldSimulate() => Simulate;

            protected override bool TryGetPayload(out TestPayload payload)
            {
                payload = default;
                return HasPayload;
            }

            public void RunTick() => OnNetworkTick();
        }
    }
}
