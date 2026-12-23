using System.Collections.Generic;
using Fusion;
using NUnit.Framework;
using UnityEngine;

namespace ProjectCore.GameCore
{
    public sealed class CombatHurtboxRegistryTests
    {
        [Test]
        public void FillOverlappingSkipsOwnTeamUnavailableAndDistantHurtboxes()
        {
            var registry = new CombatHurtboxRegistry();
            var enemy = new TestHurtbox(CombatTeam.Enemies, true, Vector2.zero);
            registry.Register(enemy);
            registry.Register(enemy);
            registry.Register(new TestHurtbox(CombatTeam.Players, true, Vector2.zero));
            registry.Register(new TestHurtbox(CombatTeam.Enemies, false, Vector2.zero));
            registry.Register(new TestHurtbox(CombatTeam.Enemies, true, new Vector2(5f, 0f)));
            var shape = new CombatShapeData(CombatShapeType.Circle, Vector2.zero, Vector2.zero, 0.5f, 0f);
            var results = new List<ICombatHurtbox>();

            registry.FillOverlapping(CombatTeam.Players, shape, results);
            Assert.That(results, Is.EqualTo(new ICombatHurtbox[] { enemy }));

            registry.Unregister(enemy);
            registry.FillOverlapping(CombatTeam.Players, shape, results);
            Assert.That(results, Is.Empty);
        }

        [Test]
        public void FillOverlappingForEnemyAttackerFindsPlayersAndNotEnemies()
        {
            var registry = new CombatHurtboxRegistry();
            var player = new TestHurtbox(CombatTeam.Players, true, Vector2.zero);
            registry.Register(player);
            registry.Register(new TestHurtbox(CombatTeam.Enemies, true, Vector2.zero));
            var shape = new CombatShapeData(CombatShapeType.Circle, Vector2.zero, Vector2.zero, 0.5f, 0f);
            var results = new List<ICombatHurtbox>();

            registry.FillOverlapping(CombatTeam.Enemies, shape, results);

            Assert.That(results, Is.EqualTo(new ICombatHurtbox[] { player }));
        }

        private sealed class TestHurtbox : ICombatHurtbox
        {
            private readonly Vector2 _center;

            public TestHurtbox(CombatTeam team, bool isAvailable, Vector2 center)
            {
                Team = team;
                IsAvailable = isAvailable;
                _center = center;
            }

            public NetworkId TargetId => default;
            public CombatTeam Team { get; }
            public bool IsAvailable { get; }
            public CombatShapeData WorldShape =>
                new(CombatShapeType.Circle, _center, Vector2.zero, 0.25f, 0f);
            public bool TryApplyDamage(byte amount, CombatHitImpactData impact) => false;
        }
    }
}
