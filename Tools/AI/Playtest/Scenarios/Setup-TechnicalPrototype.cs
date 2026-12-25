// Checks the setup helpers of PlaytestHarness.cs in Scene_TechnicalPrototype and shows how a scenario uses them:
// a free place, a resting camera, a stick value after the dead zones and a replaced input reader. Run it after a
// change of those helpers. Network: the host places both characters and the client sees its own one there.
using System;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    private const float PathLength = 1.6f;

    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!(pt.Role == "solo" ? await pt.StartSinglePlayer() : await pt.StartNetwork())) return;
        await pt.Until(() => UnityEngine.Object.FindFirstObjectByType<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        var player = pt.LocalPlayer;

        var reader = new WalkReader();
        if (pt.Role != "solo")
        {
            await PlaceBoth(pt, player);
            // The pad is first used after the reader was replaced: the run must not be reported as I1.
            pt.ReplaceInputReader(reader);
            pt.Pad.Neutral();
            pt.Check("level.stays_reader", pt.InputLevel == "I2-reader", pt.InputLevel);
            return;
        }

        Vector2 place = Playtest.FindFreeGround(player, Vector2.zero, PathLength, Vector2.right);
        await pt.PlacePlayer(player, place);
        await pt.WaitSettled();
        pt.Check("place.reached", Vector2.Distance(player.transform.position, place) < 0.05f,
            $"at={Playtest.F(player.transform.position)} wanted={Playtest.F(place)}");

        // A blocked place is a setup problem, never a failed check.
        Vector2 wall = place;
        while (Playtest.IsFree(player, wall)) wall += Vector2.right * 0.1f;
        string refused = null;
        try { await pt.PlacePlayer(player, wall); }
        catch (PlaytestSetupException e) { refused = e.Message; }
        pt.Check("place.blocked_refused", refused != null, refused ?? $"placed inside an obstacle at {Playtest.F(wall)}");

        if (Mouse.current != null)
        {
            var probe = new VirtualPad();
            pt.Check("devices.muted", !Mouse.current.enabled, $"focused={Application.isFocused}");
            probe.Dispose();
            pt.Check("devices.restored", Mouse.current.enabled, $"focused={Application.isFocused}");
        }

        foreach (Vector2 wanted in new[] { new Vector2(0.5f, 0f), new Vector2(-0.3f, 0.4f), Vector2.up })
        {
            pt.Pad.RightStick(VirtualPad.AfterDeadZone(wanted));
            await pt.Seconds(0.2f);
            Vector2 read = Playtest.InputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick);
            pt.Check("stick.read", Vector2.Distance(read, wanted) < 0.01f, $"wanted={Playtest.F(wanted)} read={Playtest.F(read)}");
        }

        // The developer's mouse must not take over from the pad.
        if (Mouse.current != null)
        {
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(40f, 40f) });
            await pt.Seconds(0.2f);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(400f, 300f) });
            await pt.Seconds(0.2f);
        }
        pt.Check("pad.keeps_control", Playtest.InputReader.ActiveDevice == LocalInputDeviceKind.Gamepad,
            $"active={Playtest.InputReader.ActiveDevice} mouse={(Mouse.current == null ? "none" : "moved")}");

        // The camera shift follows the right stick, so its rest position differs from the one without the stick.
        await pt.WaitSettled();
        Vector3 shifted = Camera.main.transform.position;
        await pt.Seconds(0.5f);
        pt.Check("camera.at_rest", Vector3.Distance(Camera.main.transform.position, shifted) < 0.01f, Playtest.F(shifted));
        pt.Pad.Neutral();
        await pt.WaitSettled();
        pt.Check("camera.moved_back", Vector3.Distance(Camera.main.transform.position, shifted) > 0.1f, Playtest.F(Camera.main.transform.position));

        reader.Move = Vector2.right;
        pt.ReplaceInputReader(reader);
        float startX = player.transform.position.x;
        await pt.Seconds(0.4f);
        reader.Move = Vector2.zero;
        await pt.WaitSettled();
        pt.Check("reader.moves_player", player.transform.position.x - startX > 0.3f, $"dx={Playtest.F(player.transform.position.x - startX)}");
    }

    private static async Task PlaceBoth(Playtest pt, PlayerNetworkEntityComponent own)
    {
        if (pt.IsHost)
        {
            var other = pt.PlayerObject(2).GetComponent<PlayerNetworkEntityComponent>();
            Vector2 left = Playtest.FindFreeGround(own, new Vector2(-1.5f, -1f));
            Vector2 right = Playtest.FindFreeGround(other, new Vector2(1.5f, -1f));
            await pt.PlacePlayer(own, left);
            await pt.PlacePlayer(other, right);
            pt.Publish("client.x", right.x);
            pt.Publish("client.y", right.y);
            pt.Check("host.placed_both", true, $"host={Playtest.F(left)} client={Playtest.F(right)}");
            await pt.WaitSignal("client.checked");
            return;
        }

        var culture = System.Globalization.CultureInfo.InvariantCulture;
        string x = await pt.WaitValue("client.x");
        string y = await pt.WaitValue("client.y");
        Playtest.Require(x != null && y != null, "the host placed no character");
        var wanted = new Vector2(float.Parse(x, culture), float.Parse(y, culture));
        bool there = await pt.Until(() => Vector2.Distance(own.transform.position, wanted) < 0.05f, 5f);
        pt.Check("client.sees_place", there, $"at={Playtest.F(own.transform.position)} wanted={Playtest.F(wanted)}");
        pt.Signal("client.checked");
    }

    private sealed class WalkReader : ILocalInputReader
    {
        public Vector2 Move;
        public LocalInputDeviceKind ActiveDevice => LocalInputDeviceKind.Gamepad;
        public void Capture() { }
        public T ReadValue<T>(string action) where T : struct =>
            action == PlayerInputActionConstants.Move && typeof(T) == typeof(Vector2) ? (T)(object)Move : default;
        public LocalButtonStateData ReadButton(string action) => default;
    }
}
