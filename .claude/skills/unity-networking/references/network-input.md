# Network Input

Path of one player action, TechnicalPrototype reference:

1. Unity Input System action → GameCore `LocalInputProvider` (`ILocalInputReader`):
   `Capture()` collects held state and press/release transitions since the previous
   capture.
2. `PlayerNetworkInputComponent.OnInput` (a `BaseNetworkCallbacksBehaviour` on the
   scene, runs on the input authority): `Capture()`, read actions, fill the
   `INetworkInput` struct, `input.Set(...)`.
3. Fusion sends the input to the state authority and keeps it for resimulation.
4. `PlayerInputSourceComponent.NetworkTick` (entity component): `GetInput(out PlayerInputData)`,
   converts to an input frame (`PlayerInputFrameData`), buffers commands
   (`IInputBufferController`).
5. The state machine consumes the frame in `NetworkTick` and the state authority
   validates the action (locks, cooldowns, buffered command).

## Add an Action

- Axis: add a value field to the input struct, clamp it in `OnInput`
  (`Vector2.ClampMagnitude(..., 1f)`) and again where it is consumed.
- Button: add a bit to one `NetworkButtons Buttons` field (an enum of button indexes in
  `Scripts/Enums`), set it from `IsHeld` in `OnInput`
  (`buttons.Set(PlayerButton.Dodge, button.IsHeld)`). In the simulation derive the edge
  against the previous buttons kept in the entity's state:

```csharp
// Root: [Networked] private NetworkButtons PreviousButtons { get; set; }
if (GetInput(out PlayerInputData input))
{
    NetworkButtons pressed = input.Buttons.GetPressed(PreviousButtons);
    PreviousButtons = input.Buttons;
    if (pressed.IsSet(PlayerButton.Dodge)) { /* buffer the command */ }
}
```

  A `bool ...Pressed` field computed on the client (current `DodgePressed`) is a known
  deviation; do not add new ones.
- Action names come from the action map constants (`PlayerInputActionConstants`), not
  string literals.
- Short timing windows (jump buffer, dodge) use the networked input buffer
  (`IInputBufferController.BufferCommand` / `BeginAction`), so they survive
  resimulation.

## Rules

- `GetInput` only in `NetworkTick`; it fails on proxies and may fail on the state
  authority when input is late. Decide explicitly: neutral input (current
  `PlayerInputSourceComponent` behaviour) or the last valid input.
- Never read `UnityEngine.InputSystem`, `Input.*`, UI events or the camera in
  simulation code; only the input struct.
- Input expresses intent; the simulation validates it. A client can send anything.
- Keep the struct small and fixed-size; it is sent every tick.
- AI entities (`EnemyInputSourceComponent : BaseEntityInputSourceComponent<EnemyInputFrameData>`)
  produce their input frame from state-authority logic instead of `GetInput`.

## Verify

- EditMode: conversion and validation logic (clamping, buffer windows).
- Network `CASE-*`: the client's action is executed once on the host and seen by the
  client, under the profile the verification skill selects (a lost or doubled press shows up
  under `poor`).
