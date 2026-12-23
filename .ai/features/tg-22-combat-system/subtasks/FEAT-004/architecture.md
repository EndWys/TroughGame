# FEAT-004 — Фазы действий: фазовый Dodge и атака игрока с буфером ввода

Статус: `agent_passed` (Automatic; не первая архитектура MS-02). Всё ниже — предложение, код не менялся и не проверялся.

## Subtask and Scope

- **Часть 1:** фазы Preparation/Active/Recovery на тиках, фазовый Dodge с неуязвимостью в Active.
- **Часть 2** (в старых документах FEAT-005): одна фронтальная атака, ввод на `NetworkButtons`, буфер последней команды, цепочка в окне Recovery.
- **Покрытие:** RQ-001, RQ-002, RQ-007, RQ-013; AC-001, AC-002, AC-003, AC-007, AC-006 (без урона).
- **Не входит:** hitbox, урон (проверка «урон проходит/не проходит» из AC-006 — FEAT-006), анимация атаки (FEAT-013), выбор атаки (FEAT-009), Restart (FEAT-016).

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Dodge | 0,2 с движения на одном `TickTimer` | 0,03 / 0,20 / 0,10 с; движение (скорость 8) и неуязвимость только в Active; раннего выхода нет |
| Атака | нет | 0,20 / 0,10 / 0,30 с, окно [0,15; 0,25) от начала Recovery; с Preparation и до конца позиция и направление фиксированы |
| Направление атаки | — | берётся в тик старта: последнее ненулевое направление движения, иначе текущий facing |
| Буфер | один слот, только Dodge | тот же слот, Attack и Dodge, 0,15 с от тика нажатия; новая команда заменяет старую |
| Ввод | `bool DodgePressed` с клиента | `NetworkButtons`, фронт нажатия вычисляет симуляция |

На 60 Hz (текущий `NetworkProjectConfig`, округление вверх): Dodge 2/12/6 тиков, атака 12/6/18, окно — тики 27..32 от старта.

## Key Execution Chains

1. **Ввод:** `OnInput` пишет биты кнопок → `PlayerInputSourceComponent.NetworkTick` получает фронты относительно `[Networked] PreviousButtons` → кладёт команду в буфер → ESM в том же тике.
2. **Dodge:** Idle/Locomotion видит команду → `PlayerDodgeState.Enter` снимает её из буфера, обнуляет скорость, запускает таймер на сумму фаз → в Active `DodgeProcessor` задаёт скорость и выставляется неуязвимость → по окончании Recovery выход в Locomotion, `Exit` очищает неуязвимость, таймер и блокировку.
3. **Атака:** Idle/Locomotion видит команду → `PlayerAttackState.Enter`: снять команду, `ExecutionId + 1`, направление, facing, таймер → скорость 0 каждый тик → по окончании выход в Idle.
4. **Переход из атаки (только в окне):** команда Attack — новое выполнение внутри того же состояния; команда Dodge — переход в Dodge.
5. **Команда вне окна:** остаётся в буфере; если жива после выхода, её подхватывает Idle/Locomotion на следующем тике (так же Dodge после Dodge), иначе не исполняется.

## Entities

Пути от `Assets/ProjectCore/Contexts/`. «tg-11» — читать `git show origin/feature/tg-11-combat-system:<путь>`.

### Scripts and Types

| Entity | State | Role / Change | Owner / Contract |
| --- | --- | --- | --- |
| `ActionPhase`, `ActionPhaseSnapshotData`, `ActionTimingData`, `ActionTimingValidation`, `ActionTimingErrors` | new (tg-11) | Чистая математика фаз; в `ActionTimingData` добавляются `ActiveEndTicks` и `Evaluate(elapsedTicks)` (тело из `ActionTimelineData`) | `GameCore/Scripts` |
| `ActionTimelineData` | не переносится | Расчёт идёт от прошедших тиков, tick-якорь не нужен | — |
| `IEntityStateTimerMutator` | change | `+ StartStateTimerTicks(int)`, `int StateTimerRemainingTicks`, `float TickDeltaSeconds`. `Accessor` не меняется (его наследует dash врага) | GameCore NetworkEntities; реализует корень игрока |
| `InputCommandConstants` | change (из `MovementInputCommandConstants`) | `DodgeCommandId = 1`, `AttackCommandId = 2`, `BufferLifetimeSeconds = 0.15f` | GameCore Input |
| `InputBufferController`, `InputBufferStateModel` | reuse | Без изменений API и сетевой раскладки | GameCore Input |
| `BufferedCommandTransitionProcessor` | change (из `DodgeTransitionProcessor`) | Переименование: та же логика для Attack и Dodge | GameCore Movement |
| `DodgeMovementConfig`, `MovementConfigValidation` | change | `+ _preparationSeconds`, `_recoverySeconds`; `_durationSeconds` остаётся как Active; `CompileDodgeTiming(config, dt)` | GameCore Movement |
| `DodgeProcessor` | change | Вместо accessor таймера получает `Func<ActionPhaseSnapshotData>`: скорость только в Active, выход по `IsComplete` | GameCore Movement |
| `ICombatActionAccessor` / `Mutator`, `CombatActionStateModel` | new (сокращено из tg-11) | `BeginCombatAction(actionId, direction)`, `EndCombatAction()`; без `StartedTick` | GameCore Combat; реализует корень |
| `ICombatInvulnerabilityAccessor` / `Mutator` | new (tg-11, переделано) | `IsInvulnerable`; `StartInvulnerability(int ticks)`, `ClearInvulnerability()` | GameCore Combat; реализует корень |
| `CombatActionProfileConfig`, `CombatActionProfileValidation` | new (tg-11) | `ActionId`, три длительности, окно; `Kind` убран; валидация и компиляция в `ActionTimingData` | GameCore Combat |
| `PlayerButton` (enum) | new | `Dodge = 0`, `Attack = 1` | TechnicalPrototype Player |
| `PlayerInputData` | change | `Vector2 MoveDirection; NetworkButtons Buttons` | то же |
| `PlayerNetworkInputComponent` | change | Бит = `IsHeld \|\| WasPressed` (короткий тап не теряется) | то же |
| `IPlayerInputStateAccessor` / `Mutator` | new | `PreviousButtons`, `LatestInputDirection` и сеттеры | то же; реализует корень |
| `PlayerInputSourceComponent` | change | Фронты, буфер, последнее направление | то же |
| `PlayerDodgeState` | change | Тайминги, фазы, неуязвимость; свойство `Phase` | то же |
| `PlayerAttackState` | new (переписан, не tg-11) | Жизненный цикл атаки, цепочка внутри состояния; свойство `Phase` | то же |
| `PlayerIdleState`, `PlayerLocomotionState` | change | Добавляют переход в Attack | то же |
| `PlayerEntityState`, `PlayerEntityStateMachine` | change | `Attack = 3` в конец; `_attackState`; `CurrentActionPhase` | то же |
| `PlayerMediatorComponent` | change | `Attack` → `PlayIdle()` (без кейса сейчас будет исключение) | то же |
| `PlayerNetworkEntityComponent` | change | Четыре новых сетевых поля и их контракты | то же |
| `PlayerDebugVisualizationComponent` | change | Фаза, `ActionId`/`ExecutionId`, неуязвимость | то же |
| `PlayerInputActionConstants` | change | `Attack = "Gameplay/Attack"` | то же |

Из tg-11 **не берутся**: `PressSequence`, `LatestActionCommandId`, упаковка буфера, переименование `BeginAction/EndAction`, `PlayerCombatActionComponent`, `CombatActionPhaseProcessor`, `PlayerDodgeMovementProcessor`, `PlayerActionTransitionProcessor`, `PlayerAttackCompletionProcessor`, `IEntityStateRestart`, `Restore()`, отмена Dodge.

### Prefabs and Other Assets

| Entity | State | Role / Change |
| --- | --- | --- |
| `Prefab_Player_NetworkEntity` | change | Компонент `PlayerAttackState`, ссылки из state machine на него и на профиль; debug → state machine. GUID сохраняется |
| `InputActions_TechnicalPrototype` | change | Действие `Attack`: `<Mouse>/leftButton`, `<Gamepad>/buttonWest` |
| `Config_TechnicalPrototype_Player_Dodge` | change | 0,03 и 0,10 с |
| `Config_TechnicalPrototype_Player_FrontAttack` | new | `ActionId = 1`, 0,20/0,10/0,30, окно 0,15–0,25 |

## Key Code or Pseudocode

**Канал ввода и «последняя команда»** (набросок):

```csharp
if (!ParentNetworkBehaviour.GetInput(out PlayerInputData input))
{
    // нейтральный ввод; PreviousButtons не трогаем, чтобы не получить ложный фронт
    return;
}

NetworkButtons pressed = input.Buttons.GetPressed(_inputState.PreviousButtons);
_inputState.SetPreviousButtons(input.Buttons);
// LatestInputDirection обновляется только при ненулевом направлении
if (pressed.IsSet(PlayerButton.Attack)) Buffer(InputCommandConstants.AttackCommandId);
if (pressed.IsSet(PlayerButton.Dodge) && direction.sqrMagnitude > 0f)
    Buffer(InputCommandConstants.DodgeCommandId); // в один тик перезаписывает Attack
```

- Нажатия в разные тики: побеждает более позднее (RQ-002).
- Нажатия в один тик: порядок в `NetworkButtons` не различим, поэтому фиксированно остаётся **Dodge**. Это разрешение неразличимого случая, а не приоритет между нажатиями разных тиков.
- Dodge без направления, как сейчас, командой не является и Attack не вытесняет.

**Буфер и его срок:** слот `{ushort BufferedCommandId; TickTimer BufferedCommandTimer; NetworkBool IsLocked}`. Таймер создаётся только по фронту нажатия, поэтому удержание, фазы, блокировка и пропуск ввода его не продлевают. Состояние-получатель снимает команду в `Enter` через `BeginAction`; `ChangeState` вызывает старый `Exit` (`EndAction`) раньше нового `Enter`, поэтому существующего API хватает.

**Фазы и таймер.** Оба действия используют `EntityStateTimer` (`TickTimer` на сумму тиков); фаза выводится из остатка: `elapsed = TotalTicks - StateTimerRemainingTicks`, где корень считает остаток как `TargetTick - Runner.Tick`. Это соответствует правилу стандарта «длительности — `TickTimer`» и не требует второго якоря. Секунды компилируются в тики один раз в `Init` состояния (кэш конфига, не состояние между тиками).

**Атака** (набросок `PlayerAttackState`):

```csharp
public override PlayerEntityState Tick(PlayerEntityPayload payload)
{
    _body.Velocity = Vector2.zero; // идемпотентно каждый тик
    ActionPhaseSnapshotData snapshot = _timing.Evaluate(Elapsed);
    if (snapshot.IsComplete) return PlayerEntityState.Idle;
    if (!snapshot.IsRecoveryCancelWindowOpen) return PlayerEntityState.Attack;

    if (_buffer.HasBufferedCommand(InputCommandConstants.AttackCommandId))
    {
        _buffer.EndAction();
        StartExecution(); // BeginAction, BeginCombatAction, таймер, facing — то же, что Enter
        return PlayerEntityState.Attack;
    }

    return base.Tick(payload); // переход в Dodge
}

public override void Exit()
{
    _combat.EndCombatAction();
    _timer.StopStateTimer();
    _buffer.EndAction();
}
```

Цепочка Attack→Attack не требует повторного входа в состояние: новое выполнение отличается сетевым `ExecutionId`. Поэтому `IEntityStateRestart` и флаги в машине не вводятся (FEAT-001, D2).

**Неуязвимость** — отдельный `[Networked] TickTimer InvulnerabilityTimer`. В каждый тик Active: `StartInvulnerability(ActiveEndTicks - elapsed)` (конечный тик всегда один и тот же, повтор при ресимуляции безвреден). `IsInvulnerable = IsRunning && !Expired(Runner)`, то есть кончается по сроку без уведомления. `Exit` Dodge вызывает `ClearInvulnerability()`; смерть (FEAT-006) проходит через этот `Exit`, Restart (FEAT-016) вызывает очистку, despawn уничтожает поле вместе с объектом. На урон влияет с FEAT-006.

## Dependencies on Other Systems and Features

- FEAT-001: ESM, `BaseEntityState`, lifecycle компонентов, DI сущности. Корневые интерфейсы связывает существующий `BindInterfacesTo<TNetworkEntity>` — новых привязок в installer не нужно.
- Fusion 2.0.9: `NetworkButtons.GetPressed/IsSet`, `TickTimer.CreateFromTicks`, `TickTimer.TargetTick`.
- Дальше используют: FEAT-006 (`ExecutionId`, `Phase`, `IsInvulnerable`), FEAT-009 (`ActionId`, профиль), FEAT-013 (состояние, фаза, `ExecutionId`: `OnChangedRender` на `CurrentState` в цепочке не срабатывает).

## Runtime Details

| Факт | Кто пишет | Сетевое представление |
| --- | --- | --- |
| Кнопки и направление | input authority в `OnInput` | `PlayerInputData` |
| `PreviousButtons`, `LatestInputDirection` | `PlayerInputSourceComponent` (state authority, предсказывает input authority) | `[Networked]` на корне, new |
| Буфер, состояние, таймер, facing | ESM и input source в `NetworkTick` | существующие поля корня |
| `CombatAction { ushort ActionId; uint ExecutionId; Vector2 Direction }` | Attack state | `[Networked]`, new; `ActionId = 0` — нет действия, `ExecutionId` не сбрасывается |
| `InvulnerabilityTimer` | Dodge state | `[Networked]`, new; решает Host |

- Proxy не симулируют; фаза и `IsInvulnerable`, посчитанные на proxy по локальному тику, — только для отладки.
- Меняется сетевая раскладка (ввод, поля корня, enum): все пиры на одной сборке.
- `TransformMovementBodyComponent._velocity` остаётся известным отклонением: оба действия задают скорость каждый тик, поэтому фиксацию позиции оно не блокирует.
- Отклонение стандарта `DodgePressed` закрывается; строку в таблице Known Deviations `docs/NETWORK_STANDARD.md` и упоминания `DodgePressed` / `DodgeTransitionProcessor` в `references/network-input.md` обновить в этой подзадаче.

## Implementation Order

Каждый шаг заканчивается компиляцией вместе с тестами.

1. Типы фаз и валидация + `ActionTimingTests`.
2. Ввод: `PlayerButton`, `PlayerInputData`, input components, новые поля и контракты корня, `InputCommandConstants`, действие `Attack` в asset. Dodge работает как раньше.
3. Фазовый Dodge: таймер в тиках (и fake в `PlayerEntityStateCompositionTests`), конфиг, `DodgeProcessor`, неуязвимость, правка `DodgeProcessorTests`, `MovementStateConfigurationTests`, `MovementConfigValidationTests`, ассет Dodge.
4. Атака: контракты и модель действия, профиль, `PlayerAttackState`, переименование transition processor, enum, state machine, mediator, debug + EditMode-тесты.
5. Ассет профиля и prefab (через Unity CLI), `PlayerPrefabTests`.
6. PlayMode-тесты, сценарии playtest, документация.

## Decisions and Open Questions

Блокирующих вопросов нет. Выборы агента, заметные при ручной проверке:

- одновременное нажатие в один тик → Dodge;
- кнопка атаки: левая кнопка мыши / `buttonWest`;
- направление атаки — по движению (не по курсору); Dodge в Active, как сейчас, следует текущему вводу и без него стоит на месте;
- повтор Dodge из буфера проходит через один тик Locomotion.

Риск: клип Dodge рассчитан на 0,2 с, а состояние длится 0,33 с; синхронизация анимации — FEAT-013.

## Planned Verification

**EditMode:** тики Dodge и атаки и границы фаз/окна; некорректные тайминги отклоняются; `DodgeProcessor` двигает только в Active; с fake-таймером — неуязвимость только в Active, переходы из атаки только в окне, цепочка увеличивает `ExecutionId`; состав prefab.

**PlayMode** (`Template/Tests/Play/PlayerActionPhasePlayModeTests.cs`; ввод через подменный `ILocalInputReader` с кнопками; существующий Dodge-тест: длительность 0,2 → 0,33 с):

| AC | Ожидаемое |
| --- | --- |
| AC-001 | во всех фазах атаки позиция и facing не меняются при смене ввода; следующая атака идёт в новом направлении |
| AC-002 | из Attack затем Dodge остаётся Dodge; просроченная не исполняется; удержание не продлевает |
| AC-003 | до окна атака не прерывается; в окне `ExecutionId` растёт (или начинается Dodge) раньше конца Recovery |
| AC-006 | `IsInvulnerable` только в тики Active; после выхода и принудительного выхода из Dodge — false |
| AC-007 | Attack и Dodge не укорачивают Recovery; после него идёт только живая команда |

**Сетевые CASE** (Host + Client, `Invoke-Playtest.ps1 -Network`, виртуальный gamepad, `ideal`; poor — на финальном milestone):

| Кейс | Действие клиента | Что видит Host и клиент |
| --- | --- | --- |
| N1 | атака с удержанием направления, затем смена | одно нажатие — ровно один прирост `ExecutionId`; позиция и направление выполнения совпадают; удержание кнопки не повторяет атаку |
| N2 | Dodge | состояние Dodge, конечный тик неуязвимости, затем false у обоих; позиции сходятся |
| N3 | нажатие в окне; затем Attack → Dodge в блокировке | одинаковый `ExecutionId` без двойных приращений; исполнена только последняя команда |

Наблюдаемое для агента: `CurrentState`, `CombatAction`, `IsInvulnerable`, `EntityStateTimer`, `BufferedCommand` на корне, `CurrentActionPhase` на state machine. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

## Acceptance

`agent_passed`: самопроверка по RQ-001, RQ-002, RQ-007, RQ-013 и AC-001, AC-002, AC-003, AC-006 (кроме урона — FEAT-006, очистки при Restart — FEAT-016), AC-007. Это не приёмка разработчиком.
