using System.Collections.Generic;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerRosterServiceTests
    {
        private readonly List<GameObject> _owners = new();
        private NetworkEntityRegistry _registry;
        private PlayerRosterService _service;

        [SetUp]
        public void SetUp()
        {
            _registry = new NetworkEntityRegistry();
            _service = new PlayerRosterService(_registry);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject owner in _owners)
            {
                Object.DestroyImmediate(owner);
            }

            _owners.Clear();
        }

        [Test]
        public void EmptyRegistryHasNoPlayers()
        {
            Assert.That(_service.PlayerCount, Is.Zero);
            Assert.That(_service.AlivePlayerCount, Is.Zero);
        }

        [Test]
        public void CountsPlayersAndOnlyLivingOnesAsAlive()
        {
            Register(PlayerNetworkEntityConstants.Player, isDead: false);
            Register(PlayerNetworkEntityConstants.Player, isDead: true);
            Register(EnemyNetworkEntityConstants.Enemy, isDead: false);

            Assert.That(_service.PlayerCount, Is.EqualTo(2));
            Assert.That(_service.AlivePlayerCount, Is.EqualTo(1));
        }

        // An unspawned root has no network id, so the fake is placed into the type index directly.
        private void Register(NetworkEntityType entityType, bool isDead)
        {
            var owner = new GameObject("FakeEntityRoot");
            _owners.Add(owner);
            FakeEntityRoot root = owner.AddComponent<FakeEntityRoot>();
            root.Dead = isDead;

            var entitiesByType = (Dictionary<NetworkEntityType, List<BaseNetworkEntityRoot>>)
                typeof(NetworkEntityRegistry)
                    .GetField("_entitiesByType", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(_registry);

            if (!entitiesByType.TryGetValue(entityType, out List<BaseNetworkEntityRoot> entities))
            {
                entities = new List<BaseNetworkEntityRoot>();
                entitiesByType.Add(entityType, entities);
            }

            entities.Add(root);
        }

        private sealed class FakeEntityRoot : BaseNetworkEntityRoot, ICombatHealthAccessor
        {
            public bool Dead { get; set; }

            public int Health => Dead ? 0 : 1;

            public bool IsDead => Dead;

            public TickTimer DeathTimer => TickTimer.None;

            protected override IEnumerable<INetworkEntityComponent> CreateComponents()
            {
                return System.Array.Empty<INetworkEntityComponent>();
            }
        }
    }
}
