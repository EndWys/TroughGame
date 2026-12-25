# Subtask Architecture

## Subtask and Scope

**FEAT-02 — Уклонение к прицелу.** Рывок идёт к прицелу под точным углом на полную дистанцию, из движения и из покоя. Направление и взгляд фиксируются в начале и не меняются до конца.

- **Требования:** RQ-04, RQ-05; для уклонения RQ-02, RQ-03, RQ-06. AC-04, AC-05, AC-06, AC-07, AC-16; для уклонения AC-03, AC-08.
- **Опирается на код FEAT-01:** `LatestLookAim`, `PlayerAimUtility.ResolveDirection` и `ResolveFacing`.
- **Не входит:** камера (FEAT-03), ограничение повторного уклонения, новые клипы.
- **Не меняется:** скорость, фазы, длительность и неуязвимость уклонения, срок жизни команды в буфере, сетевой ввод, сцены, префабы, конфиги.

## Expected Behavior

| Ситуация | Сейчас | После подзадачи |
| --- | --- | --- |
| Уклонение при движении | По вводу движения, каждый тик заново | К прицелу, одно направление на весь рывок |
| Уклонение стоя | Нажатие отбрасывается | Рывок к прицелу |
| Слабое отклонение левого стика | Короткий рывок | Полная дистанция 1,6 ед. |
| Прицел или движение меняют во время рывка | Движение меняет путь | Ни путь, ни взгляд не меняются |
| Уклонение из буфера, в том числе из атаки | По движению | По прицелу в тике начала рывка |
| Курсор ближе 0,1 ед. к персонажу или прицел недопустим | — | По текущему взгляду |
| Конец рывка | Взгляд по прицелу (FEAT-01) | Так же |

## Key Execution Chains

1. **Нажатие.** Тик с вводом → `PlayerInputSourceComponent` видит фронт кнопки → команда попадает в буфер без проверки движения.
2. **Начало.** Idle, Locomotion или окно раннего перехода атаки → состояние Dodge → `PlayerDodgeState.Enter()`: направление по `LatestLookAim` этого же тика → сетевое `DodgeDirection` → взгляд.
3. **Рывок.** Каждый тик → `DodgeProcessor` берёт фазу и `DodgeDirection` → скорость только в фазе Active. Ввод не читается.
4. **Завершение.** Обычный конец, оглушение или смерть → `PlayerDodgeState.Exit()` → `DodgeDirection = 0`. Со следующего тика в покое или при ходьбе взгляд ведёт процессор FEAT-01.
5. **Наблюдатели.** Реплицированные позиция, `CurrentState` и `FacingDirection` → существующая презентация. Код не меняется.

## Entities

### Scripts and Types

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `DodgeProcessor` | Change | Параметр `Func<Vector2> directionSource` вместо `payload.Direction`; ограничение `ILocomotionPayload` больше не нужно | GameCore Movement. Источник обязан давать единичный вектор |
| `IPlayerDodgeDirectionAccessor` | New, `Scripts/Abstract` | `Vector2 DodgeDirection { get; }`; вне уклонения — ноль | Player |
| `IPlayerDodgeDirectionMutator` | New, `Scripts/Abstract` | Наследует accessor; `void SetDodgeDirection(Vector2 direction)` | Player |
| `PlayerNetworkEntityComponent` | Change | `[Networked] Vector2 DodgeDirection`, реализация mutator | Сетевое состояние. `BaseNetworkEntityInstaller` связывает интерфейсы корня сам |
| `PlayerDodgeState` | Change | `Enter()` фиксирует направление и взгляд, `Exit()` очищает направление, процессор получает источник | Новые зависимости: `IPlayerDodgeDirectionMutator`, `IPlayerInputStateAccessor`, `IPlayerFacingDirectionMutator`, `INetworkBehaviourAccessor` |
| `PlayerInputSourceComponent` | Change | Условие `direction.sqrMagnitude > 0f` удалено | — |
| `PlayerAimUtility`, `BufferedCommandTransitionProcessor`, `InputBufferController`, `PlayerAttackState` | Reuse | Без изменений | — |

Префабы и другие активы не меняются.

## Key Code or Pseudocode

Предлагаемый API, эскизы не компилировались.

```csharp
// PlayerDodgeState.Enter(), after BeginAction succeeds
Vector2 origin = _networkBehaviourAccessor.ParentNetworkBehaviour.transform.position;
PlayerAimStateModel aim = _inputState.LatestLookAim;
PlayerFacingDirection facing = _facing.FacingDirection;
// Fixed once and networked: later ticks and resimulation must not read the input again.
_dodgeDirection.SetDodgeDirection(PlayerAimUtility.ResolveDirection(aim, origin, facing));
_facing.SetFacingDirection(PlayerAimUtility.ResolveFacing(aim, origin, facing));

// Exit()
_dodgeDirection?.SetDodgeDirection(Vector2.zero);

// CreateProcessors()
Func<Vector2> directionSource = () => _dodgeDirection.DodgeDirection;
```

```csharp
// DodgeProcessor.Execute
_movementBodyVelocityMutator.Velocity = snapshot.Phase == ActionPhase.Active
    ? _directionSource() * _dodgeMovementConfig.Speed
    : Vector2.zero;
```

`ClassFactory` подбирает параметры по типу. `Func<Vector2>` и `Func<ActionPhaseSnapshotData>` различаются, поэтому путаницы нет.

## Dependencies on Other Systems and Features

| Зависимость | Зачем | Граница |
| --- | --- | --- |
| Player → GameCore Movement | Выполнение рывка | `DodgeProcessor` не знает о прицеле и получает готовое направление |
| Player → GameCore NetworkEntities | Точка отсчёта прицела | `INetworkBehaviourAccessor`, как в `PlayerAttackState` |

В рабочем коде `DodgeProcessor` использует только `PlayerDodgeState`; враги и другие контексты не затронуты.

## Runtime Details

**Авторитет**

| Значение | Кто пишет | Кто читает | Как передаётся |
| --- | --- | --- | --- |
| `DodgeDirection` | Симуляция в `Enter()` и `Exit()`: Host и предсказывающий владелец | `DodgeProcessor` того же персонажа | `[Networked]`, 8 байт, меняется дважды за рывок |
| `FacingDirection` | Симуляция в `Enter()`; окончательно Host | Презентация всех участников | `[Networked]`, без изменений |
| Позиция | Симуляция; окончательно Host | Все участники | Существующий `NetworkTransform` |

**Срок жизни `DodgeDirection`**

| Событие | Что происходит |
| --- | --- |
| Обычный конец | `ChangeState` вызывает `Exit()`, направление очищается |
| Оглушение или смерть во время рывка | Тот же `Exit()`, вызванный из `BeforeStateUpdate` |
| Уклонение сразу после уклонения | Между ними есть тик Locomotion: `Exit()` очищает, новый `Enter()` пишет заново |
| Рестарт матча | Персонаж создаётся заново, начальное значение — ноль |
| Позднее подключение посреди рывка | Наблюдатель видит позицию и взгляд; направление ему не нужно |

- **Повторный расчёт.** Клиент, вернувшийся в середину рывка, восстанавливает `DodgeDirection` вместе с остальным сетевым состоянием. Ни ввод, ни камера не читаются.
- **Тик без ввода.** Рывок из буфера берёт последний принятый `LatestLookAim`.
- **Точка отсчёта.** В тике перехода скорость обнуляется, фаза Preparation тоже неподвижна. Поэтому рывок начинается ровно из точки, от которой посчитан угол.
- **Дистанция.** 12 тиков Active × 8 ед./с ÷ 60 = 1,6 ед. Стены сокращают путь, как и раньше.
- **Недопустимый ввод клиента.** `ResolveDirection` всегда возвращает конечный единичный вектор, поэтому клиент не может ускорить или удлинить рывок.

## Decisions and Open Questions

Блокирующих вопросов нет.

| Решение | Причина |
| --- | --- |
| Взгляд округляет `ResolveFacing`, а не правило атаки | Покой, ходьба и уклонение берут один прицел, поэтому и правило одно: у границы четвертей спрайт не дёрнется ни в начале, ни в конце рывка. Угол рывка остаётся точным, расхождение со спрайтом у границы не больше 0,05 ед. |
| Направление очищается в `Exit()` | Одно место закрывает конец, оглушение и смерть; рядом так же снимается неуязвимость |
| Отдельные контракты для направления | Правило проекта для сетевого состояния: узкие accessor и mutator |
| `CombatAction.Direction` не используется | Поле описывает атаку, его читают область попадания и анимация |

**Следствия, которые увидит игрок**

- **Курсор ближе 1,6 ед.** Персонаж пролетает мимо курсора и после рывка разворачивается к нему. Это прямое следствие RQ-05 и RQ-01.
- **Уклонение стоя в буфере.** Нажатое стоя во время атаки, оно теперь заменяет буферизованную атаку. При одновременном нажатии побеждает уклонение. При движении эти правила уже действуют.

**Риск.** После рывка стоящий персонаж один тик находится в Locomotion и только затем в Idle. Так было и раньше, если отпустить движение во время рывка, но теперь случай станет обычным. Возможен короткий кадр ходьбы. Код заранее не усложняется: проверка есть в playtest, исправление — только при видимом дефекте.

## Planned Verification

### Допуски

| Что сравнивается | Допуск |
| --- | --- |
| `DodgeDirection` и направление от точки начала на прицел, в симуляции | 0,5° |
| Путь в симуляции: длина и угол к `DodgeDirection` | 1,6 ± 0,05 ед.; 0,5° |
| `DodgeDirection` одного рывка на Host и у клиента | 0,5° |
| Путь на экране наблюдателя, от покоя до покоя | 1,6 ± 0,1 ед.; 2° |
| Конечные позиции на обоих участниках после остановки | 0,1 ед. |

Измерения делаются в центре уровня, дальше 2 ед. от стен.

### Существующие тесты, которые меняются

| Файл | Что меняется |
| --- | --- |
| `DodgeProcessorTests` | Оба теста процессора передают `directionSource`; ввод в payload намеренно другой и не влияет |
| `PlayerEntityStateCompositionTests.DodgeMovesAndProtectsOnlyInActiveAndReturnsAfterRecovery` | Направление задаёт прицел, ввод движения нулевой |
| `PlayerEntityStateCompositionTests.TheLookAimDoesNotTurnTheCharacterInAttackDodgeHitstunAndDeath` | Для уклонения прицел меняется после `Enter()`: на входе персонаж теперь поворачивается |
| `PlayerEntityStateCompositionTests.HitstunInterruptsEveryActionAndItsExitClearsTheAction` | Дополнительно: после прерывания уклонения `DodgeDirection` равно нулю |
| `MovementStateConfigurationTests` | Контейнеру нужны три новые привязки для `PlayerDodgeState`; ожидания прежние |
| `PlayerEntityStatePlayModeTests.SoloBufferedDodgeRunsTimerLocksInputAndReturnsToLocomotion` | `DirectionalInputReader` сообщает геймпад, поэтому стик и рывок идут вправо, как прежде |

Остальные PlayMode-тесты с уклонением проверяют фазы, неуязвимость, буфер и длительность. От направления они не зависят и служат регрессией AC-16. Тестов, которые ждут отказа от уклонения стоя, нет.

### Новые EditMode-тесты в `PlayerEntityStateCompositionTests`

| Проверка | Ожидаемый результат |
| --- | --- |
| Вход с точкой, направлением и без прицела | Точный единичный вектор; без прицела — по взгляду |
| Прицел и движение меняются на каждом тике рывка | Скорость и взгляд прежние |
| Слабый и нулевой ввод движения | Скорость полная |
| `LatestAim` и `LatestLookAim` различаются | Рывок идёт по `LatestLookAim` |
| `Exit()` | `DodgeDirection` равно нулю |

### Новые PlayMode-тесты в `PlayerAimPlayModeTests`

| Тест | AC | Ожидаемый результат |
| --- | --- | --- |
| Рывок к точке стоя и при ходьбе в другую сторону | AC-04 | Угол, дистанция и взгляд в допуске |
| Рывок по правому стику, после отпускания и до первого отклонения | AC-05 | Направление стика, затем последнее, затем случайное единичное |
| Прицел и движение меняются посреди рывка | AC-06 | Путь и взгляд не меняются; не позже второго тика после рывка взгляд идёт за новым прицелом |
| Уклонение стоя нажато во время атаки, затем прицел перенесён | AC-07 | Рывок идёт к новой точке, а не к точке на момент нажатия |

### Playtest milestone MS-01

Агент читает `DodgeDirection`, `LatestLookAim`, `FacingDirection`, `CurrentState`, `IsInvulnerable` и позицию. `DodgeDirection` нужно запоминать во время рывка: после него там ноль.

| Сценарий | Кто | Ожидаемый результат |
| --- | --- | --- |
| Свой `Gamepad`, уровень I1: рывок стоя и против движения | Агент | AC-04, AC-05 в допуске |
| Host и клиент уклоняются по очереди, у клиента прицел меняется во время рывка, профиль `standard` | Агент | Направление, взгляд, путь и конечные позиции совпадают на обоих участниках (AC-08) |
| Снимки Game view в первые кадры после рывка стоя | Агент | Нет кадра ходьбы |
| Реальная мышь: рывок в разные стороны, из атаки, мимо близкого курсора | Разработчик | Отклик сразу, направление ожидаемое |

Проверка «рывок по движению» в сценарии tg-31 `CASE-008` больше не действует.

Общие проверки: `validate-unity.ps1`, `Validate-Architecture.ps1 -Mode Strict`, `git diff --check`.

## Acceptance

Решения разработчика по архитектуре ещё нет. Основа: `requirements.md`, принятый 25.12.2026, `feature-plan.md` со статусом `agent_passed` и код FEAT-01 в коммите `a1ad8f1`.

Самопроверка автоматического режима: RQ-04, RQ-05 и AC-04–AC-07, AC-16 покрыты; RQ-02, RQ-03, RQ-06 и AC-03, AC-08 покрыты в части уклонения. Нарушений `docs/NETWORK_STANDARD.md`, правил размещения и направления зависимостей не найдено.
