using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectCore.GameCore;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class LocalCameraPlayModeTests : BaseCombatSoloPlayModeTests
    {
        private const float ShiftTolerance = 0.02f;
        private const float SettleSeconds = 1.5f;
        // Open ground with room for the shift up and, for the Dodge, to the right.
        private static readonly Vector2 ShiftGround = new Vector2(-1.6f, 0f);
        private static readonly Vector2 DodgeGround = new Vector2(-0.6f, -1.4f);

        [UnityTest]
        public IEnumerator SoloScreenCursorShiftsTheCameraByItsVisibleDistance()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            yield return Place(player, ShiftGround);
            Camera camera = FindCamera().GetComponent<Camera>();
            Assert.That(Vector2.Distance(camera.transform.position, player.transform.position), Is.LessThan(0.01f),
                "the camera stands on the character without an aim");

            // Screen points are fixed before the shift: the visible distance is the base distance plus the shift.
            (float baseDistance, float shift)[] cases = { (1f, 0f), (1.7f, 0.3f), (2.4f, 0.6f), (3.4f, 0.6f) };
            var points = new Vector2[cases.Length];

            for (int index = 0; index < cases.Length; index++)
            {
                points[index] = camera.WorldToScreenPoint(
                    player.transform.position + Vector3.up * cases[index].baseDistance);
            }

            for (int index = 0; index < cases.Length; index++)
            {
                input.AimScreenPoint = points[index];
                yield return new WaitForSeconds(SettleSeconds);
                Vector2 settled = camera.transform.position;
                AssertShift(camera, player, new Vector2(0f, cases[index].shift));
                yield return new WaitForSeconds(0.3f);
                Assert.That(Vector2.Distance(camera.transform.position, settled), Is.LessThan(0.002f),
                    "the camera stands still under a still cursor");
            }
        }

        [UnityTest]
        public IEnumerator SoloRightStickShiftsTheCameraAndTakesOverFromTheMouse()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            yield return Place(player, ShiftGround);
            Camera camera = FindCamera().GetComponent<Camera>();
            input.AimScreenPoint = camera.WorldToScreenPoint(player.transform.position + Vector3.up * 3f);
            yield return new WaitForSeconds(SettleSeconds);
            AssertShift(camera, player, new Vector2(0f, 0.6f));

            foreach (float deflection in new[] { 0.5f, 1f, 0f })
            {
                input.LookDevice = LocalInputDeviceKind.Gamepad;
                input.AimStick = new Vector2(0f, deflection);
                yield return new WaitForSeconds(SettleSeconds);
                AssertShift(camera, player, new Vector2(0f, 0.6f * deflection));
            }
        }

        [UnityTest]
        public IEnumerator SoloCameraLagsMoreBehindADodge()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            LocalCameraComponent camera = FindCamera();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            var dodgeLag = new float[1];
            var walkLag = new float[1];

            yield return MeasureDodge(player, input, camera, dodgeLag);
            SetField(camera, "_dodgeFollowSmoothTime", GetField<float>(camera, "_followSmoothTime"));
            yield return MeasureDodge(player, input, camera, walkLag);

            Assert.That(dodgeLag[0], Is.GreaterThan(walkLag[0] + 0.1f), $"{dodgeLag[0]} against {walkLag[0]}");
        }

        [UnityTest]
        public IEnumerator SoloRestartDuringTheDodgeClearsTheDodgeFollow()
        {
            yield return StartSolo();

            var match = Object.FindFirstObjectByType<MatchComponent>();
            PlayerNetworkEntityComponent player = FindPlayer();
            NetworkEntityIdData oldId = player.EntityId;
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            LocalCameraComponent camera = FindCamera();
            yield return new WaitForSeconds(SettleSeconds);
            Vector2 atSpawn = camera.transform.position;
            yield return AimRightAndPlace(player, input);
            Assert.That(Vector2.Distance(camera.transform.position, atSpawn), Is.GreaterThan(0.5f),
                "the Dodge starts away from the spawn view");
            // Started only now: enemies must not reach the character while the camera settles.
            Assert.That(match.RequestStart(), Is.True);
            yield return WaitForState(match, MatchState.Running);
            bool restarted = false;
            bool followedDodge = false;
            input.Dodge = true;

            yield return RunTickSequence(() =>
            {
                if (player.CurrentState == PlayerEntityState.Dodge && GetField<bool>(camera, "_isDodgeFollow"))
                {
                    input.Dodge = false;
                    followedDodge = true;
                    restarted = match.RequestRestart();
                }
            }, () => restarted, 5f);

            Assert.That(followedDodge, Is.True);
            yield return WaitForState(match, MatchState.Waiting);

            PlayerNetworkEntityComponent next = FindPlayer();
            Assert.That(next.EntityId, Is.Not.EqualTo(oldId));
            Assert.That(GetField<bool>(camera, "_isDodgeFollow"), Is.False);
            yield return new WaitForSeconds(SettleSeconds);
            Assert.That(Vector2.Distance(camera.transform.position, atSpawn), Is.LessThan(ShiftTolerance),
                "the camera returned to the spawn view");
        }

        [UnityTest]
        public IEnumerator SoloDespawnDuringTheDodgeClearsTheDodgeFollow()
        {
            yield return StartSolo();

            PlayerNetworkEntityComponent player = FindPlayer();
            ScriptedPlayerInputReader input = UseScriptedInput();
            input.LookDevice = LocalInputDeviceKind.Gamepad;
            LocalCameraComponent camera = FindCamera();
            yield return AimRightAndPlace(player, input);
            bool despawned = false;
            input.Dodge = true;

            // No next character reports its state here, so only the reset of this one clears the flag.
            yield return RunTickSequence(() =>
            {
                if (!despawned && player.CurrentState == PlayerEntityState.Dodge &&
                    GetField<bool>(camera, "_isDodgeFollow"))
                {
                    input.Dodge = false;
                    despawned = true;
                    player.Runner.Despawn(player.Object);
                }
            }, () => despawned, 5f);

            Assert.That(despawned, Is.True);
            yield return null;
            yield return null;
            Assert.That(GetField<bool>(camera, "_isDodgeFollow"), Is.False);
        }

        /// <summary>One Dodge to the right with the stick released; the largest lag of the camera behind it.</summary>
        private IEnumerator MeasureDodge(
            PlayerNetworkEntityComponent player,
            ScriptedPlayerInputReader input,
            LocalCameraComponent camera,
            float[] maxLag)
        {
            yield return AimRightAndPlace(player, input);
            bool dodged = false;
            bool followed = false;
            input.Dodge = true;
            float end = Time.time + 0.8f;

            while (Time.time < end)
            {
                yield return null;

                if (player.CurrentState == PlayerEntityState.Dodge)
                {
                    input.Dodge = false;
                    dodged = true;
                    // The flag arrives with the render callback of the state, not with the tick.
                    followed |= GetField<bool>(camera, "_isDodgeFollow");
                }

                maxLag[0] = Mathf.Max(maxLag[0], player.transform.position.x - camera.transform.position.x);
            }

            Assert.That(dodged, Is.True);
            Assert.That(followed, Is.True, "the camera knew about the Dodge");
            Assert.That(GetField<bool>(camera, "_isDodgeFollow"), Is.False);
            Assert.That(player.transform.position.x, Is.EqualTo(DodgeGround.x + 1.6f).Within(0.05f));
        }

        private IEnumerator AimRightAndPlace(PlayerNetworkEntityComponent player, ScriptedPlayerInputReader input)
        {
            // The stick is remembered for the Dodge; released, it leaves the camera unshifted.
            input.AimStick = Vector2.right;
            yield return new WaitForSeconds(0.2f);
            input.AimStick = Vector2.zero;
            yield return Place(player, DodgeGround);
        }

        private IEnumerator Place(PlayerNetworkEntityComponent player, Vector2 position)
        {
            bool placed = false;

            yield return RunTickSequence(() =>
            {
                player.transform.position = position;
                Physics2D.SyncTransforms();
                placed = true;
            }, () => placed, 6f);
            yield return new WaitForSeconds(SettleSeconds);
        }

        private static void AssertShift(Camera camera, PlayerNetworkEntityComponent player, Vector2 expected)
        {
            Vector2 shift = camera.transform.position - player.transform.position;
            Assert.That(Vector2.Distance(shift, expected), Is.LessThan(ShiftTolerance),
                $"shift {shift:F4}, expected {expected:F4}");
        }

        private static IEnumerator WaitForState(MatchComponent match, MatchState state)
        {
            float deadline = Time.realtimeSinceStartup + 5f;

            while (match.State != state && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(match.State, Is.EqualTo(state));
        }

        private static LocalCameraComponent FindCamera() => Object.FindFirstObjectByType<LocalCameraComponent>();

        private static T GetField<T>(LocalCameraComponent camera, string name) =>
            (T)Field(name).GetValue(camera);

        private static void SetField<T>(LocalCameraComponent camera, string name, T value) =>
            Field(name).SetValue(camera, value);

        private static FieldInfo Field(string name) =>
            typeof(LocalCameraComponent).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        private static ScriptedPlayerInputReader UseScriptedInput()
        {
            var reader = new ScriptedPlayerInputReader();
            typeof(PlayerNetworkInputComponent)
                .GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Object.FindFirstObjectByType<PlayerNetworkInputComponent>(), reader);
            return reader;
        }
    }
}
