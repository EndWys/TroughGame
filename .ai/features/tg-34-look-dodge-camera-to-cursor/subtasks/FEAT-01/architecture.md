# Subtask Architecture

## Subtask and Scope

**FEAT-01 — Взгляд за прицелом.** В покое и при ходьбе персонаж смотрит на курсор или по правому стику. Источник выбирает последнее активное устройство. Host, клиент и наблюдатели видят один взгляд.

- **Требования:** RQ-01; для взгляда RQ-02, RQ-03, RQ-06. AC-01, AC-02, AC-16; для взгляда и атаки AC-03; для взгляда AC-08.
- **Не входит:** направление уклонения (FEAT-02) и камера (FEAT-03). До FEAT-02 рывок идёт по движению.
- **Не меняется:** прицел и направление атаки, движение, фазы, буфер ввода, сцены, префабы, конфиги, `InputActions_TechnicalPrototype`.

## Expected Behavior

| Ситуация | Сейчас | После подзадачи |
| --- | --- | --- |
| Покой или ходьба, активна мышь | Взгляд по последнему движению | В ближайшее из четырёх направлений к курсору |
| Покой или ходьба, активен геймпад | По движению левым стиком | По правому стику; после отпускания — по последнему направлению; до первого отклонения — по одному случайному |
| Игрок сменил устройство | Меняется только прицел атаки, при её нажатии | Взгляд сразу переходит на новое устройство |
| Атака нажата мышью и ждёт в буфере, игрок тронул стик | — | Атака идёт к курсору, взгляд до и после неё — по стику |
| Атака, уклонение, оглушение, смерть | Взгляд не следует вводу | Так же; затем взгляд сразу возвращается к прицелу |
| Курсор ближе 0,1 ед. к персонажу или прицел недопустим | — | Взгляд не меняется |

## Key Execution Chains

1. **Активное устройство.** Событие Input System → служебное действие `LocalInputProvider` → проверка «это настоящая активность» → `ActiveDevice`. До первого ввода значение — `KeyboardMouse`.
2. **Сбор ввода у владельца.** `OnInput` → `Capture()` → обновление памяти стика, как сейчас → два прицела одной функцией: `Aim` по устройству нажатия атаки, `LookAim` по `ActiveDevice`.
3. **Приём в симуляции.** Тик с вводом → `PlayerInputSourceComponent` пишет `LatestAim` и `LatestLookAim`. Если ввода в тике нет, оба значения остаются прежними.
4. **Взгляд.** Тик покоя или ходьбы → `PlayerFourDirectionalFacingProcessor` → `PlayerAimUtility.ResolveFacing` от позиции корня персонажа → `FacingDirection`. Источник ввода обновляется раньше машины состояний, поэтому используется прицел этого же тика.
5. **Показ.** Реплицированное `FacingDirection` → существующие mediator и animator. Код не меняется.

## Entities

### Scripts and Types

Контекст GameCore, фича Input:

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `ILocalInputReader` | Change | Свойство `LocalInputDeviceKind ActiveDevice { get; }` | Последнее устройство с настоящей активностью |
| `LocalInputProvider` | Change | Создаёт служебное действие, определяет активность, освобождает его в `Dispose()` | Единственный владелец `ActiveDevice` |
| `LocalInputDeviceKind`, `LocalInputDeviceUtility` | Reuse | Вид устройства по контролу | — |

Контекст TechnicalPrototype, фича Player:

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `PlayerInputData` | Change | Поле `PlayerAimStateModel LookAim` | Сетевой ввод |
| `PlayerNetworkInputComponent` | Change | `ReadAim()` получает устройство параметром и вызывается дважды | Владелец ввода и памяти стика |
| `IPlayerInputStateAccessor`, `IPlayerInputStateMutator` | Change | `LatestLookAim`, `SetLatestLookAim(PlayerAimStateModel)` | Корень персонажа |
| `PlayerNetworkEntityComponent` | Change | `[Networked] PlayerAimStateModel LatestLookAim` | Сетевое состояние |
| `PlayerInputSourceComponent` | Change | Записывает `LatestLookAim` рядом с `LatestAim` | — |
| `PlayerAimUtility` | Change | Новая `ResolveFacing`; общая с `ResolveDirection` проверка прицела вынесена в приватный метод | Чистые функции |
| `PlayerFourDirectionalFacingProcessor` | Change | Берёт прицел взгляда вместо движения. Зависимости: `IPlayerFacingDirectionMutator`, `IPlayerInputStateAccessor`, `INetworkBehaviourAccessor`. Ограничение `ILocomotionPayload` больше не нужно | Создаётся в `PlayerIdleState` и `PlayerLocomotionState`, их код не меняется |
| `PlayerAimStateModel`, `PlayerFacingDirectionUtility`, `PlayerAttackState` | Reuse | Без изменений | `Aim` и `LatestAim` остаются прицелом атаки; это уточняет комментарий у полей |

Новых типов и активов нет. Все нужные процессору контракты уже связаны в контейнере персонажа.

## Key Code or Pseudocode

Предлагаемый API, эскизы не компилировались.

**Активность устройства.** Одно действие типа `PassThrough` создаётся в коде и слушает все нужные контролы, а не только назначенные игровым командам:

```csharp
// LocalInputProvider.Initialize
_activity = new InputAction("DeviceActivity", InputActionType.PassThrough);
_activity.AddBinding("<Keyboard>/<Key>");
_activity.AddBinding("<Mouse>/<Button>");
_activity.AddBinding("<Mouse>/position");
_activity.AddBinding("<Gamepad>/<Button>");
_activity.AddBinding("<Gamepad>/<Stick>");
_activity.AddBinding("<Gamepad>/<Dpad>");
_activity.performed += OnActivityPerformed;
_activity.Enable();

private void OnActivityPerformed(InputAction.CallbackContext context)
{
    InputControl control = context.control;
    bool isActive = control switch
    {
        ButtonControl button => button.isPressed,                       // releases are not activity
        Vector2Control position when control.device is Mouse => HasMouseMoved(position.ReadValue()),
        Vector2Control stick => stick.ReadValue().magnitude > InputSystem.settings.defaultDeadzoneMin,
        _ => false,
    };

    if (!isActive) return;

    ActiveDevice = LocalInputDeviceUtility.GetKind(control.device);

    if (ActiveDevice == LocalInputDeviceKind.Gamepad)
    {
        _mouseAnchor = Mouse.current?.position.ReadValue() ?? default;
    }
}

private bool HasMouseMoved(Vector2 position) =>
    ActiveDevice == LocalInputDeviceKind.KeyboardMouse ||
    (position - _mouseAnchor).sqrMagnitude >= MinMouseMovePixels * MinMouseMovePixels;   // 4
```

**Взгляд без мерцания.** Смещение для точки измеряется в единицах мира, для стика это единичный вектор. Порог один:

```csharp
// PlayerAimUtility
private const float FacingAxisThreshold = 0.05f;

/// Nearest facing of the aim; each axis keeps its half until the aim passes it by the threshold.
public static PlayerFacingDirection ResolveFacing(
    in PlayerAimStateModel aim, Vector2 origin, PlayerFacingDirection facing) =>
    TryGetOffset(aim, origin, out Vector2 offset)      // Point: world offset; Direction: unit vector
        ? PlayerFacingDirectionUtility.FromVector(offset, facing, FacingAxisThreshold)
        : facing;
```

`TryGetOffset` содержит нынешние проверки `ResolveDirection`: 0,1 ед. для точки, 0,001 для направления, конечность числа. Результат `ResolveDirection` не меняется.

**Два прицела одной функцией:**

```csharp
Aim = ReadAim(_localInputReader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice),
LookAim = ReadAim(_localInputReader.ActiveDevice),
```

## Dependencies on Other Systems and Features

| Зависимость | Зачем | Граница |
| --- | --- | --- |
| Player → GameCore Input | Последнее активное устройство | `ILocalInputReader`; Input System остаётся внутри GameCore |
| Player → LocalCamera | Мировая точка курсора | Существующий `ILocalCamera.TryGetWorldPoint` |
| Player → GameCore NetworkEntities | Позиция корня в симуляции | `INetworkBehaviourAccessor`, как в `PlayerAttackState` |

## Runtime Details

**Авторитет**

| Значение | Кто пишет | Кто читает | Как передаётся |
| --- | --- | --- | --- |
| `ActiveDevice`, память стика | Локальный ввод владельца | `OnInput` | Не передаётся |
| `PlayerInputData.LookAim` | Владелец в `OnInput` | Симуляция владельца и Host | Сетевой ввод каждого тика |
| `LatestLookAim` | Симуляция в `NetworkTick`: Host и предсказывающий владелец | Процессор взгляда | `[Networked]` |
| `FacingDirection` | Симуляция; окончательно Host | Презентация всех участников | `[Networked]`, без изменений |

- **Повторный расчёт.** Взгляд зависит только от сетевого состояния: `LatestLookAim`, позиции и прежнего взгляда. Камера, Input System и случайное число в симуляции не читаются.
- **Недопустимый ввод клиента.** NaN, бесконечность и неизвестный вид прицела оставляют прежний взгляд.
- **Позднее подключение.** `FacingDirection` приходит со снимком. Начальное `LatestLookAim` — `None`, взгляд остаётся начальным.
- **Срок жизни.** Служебное действие живёт вместе с `LocalInputProvider`: включается в `Initialize`, отписывается и освобождается в `Dispose`. Новая сессия перезагружает сцену, поэтому активным снова считается мышь. Рестарт матча устройство не сбрасывает.
- **Время чтения.** `ActiveDevice` меняется только при обновлении Input System, поэтому внутри одного `OnInput` значение постоянно.

**Что считается активностью**

| Событие | Переключает? | Почему |
| --- | --- | --- |
| Любая клавиша, кнопка мыши или геймпада, D-pad | Да, при нажатии | Буквально RQ-03, даже если кнопка не назначена |
| Отпускание кнопки или стика | Нет | Не действие игрока |
| Движение только правым стиком | Да | Слушаются оба стика |
| Дрейф стика в мёртвой зоне | Нет | Порог совпадает с двойной мёртвой зоной действий `Move` и `AimStick`, около 0,225 хода. Поэтому не бывает случая «геймпад уже активен, а стик ещё читается как ноль» |
| Дрожание мыши до 4 пикселей от точки, где она была при последней активности геймпада | Нет | Датчик или толчок стола не отбирает прицел. Намеренное движение проходит порог незаметно |
| Прокрутка колеса | Нет | В RQ-03 не названа |
| Мышь в Editor без фокуса окна Game | Нет | **Факт пакета:** настройка по умолчанию не передаёт такой ввод игре |

**Мерцание спрайта**

Спрайты смотрят по диагоналям, поэтому граница между ними проходит по горизонтали и вертикали через персонажа. Риск появляется при ходьбе с курсором точно на этой линии. Камера догоняет персонажа по кадрам, а он движется по тикам, по 0,042 ед. Мировая точка курсора колеблется относительно персонажа примерно на 0,04–0,08 ед.

| Случай | Нынешний порог 0,01 от единичного вектора | Порог 0,05 |
| --- | --- | --- |
| Курсор в 1 ед. от персонажа | Полоса ±0,01 ед., мерцание возможно | ±0,05 ед., колебание не пересекает оба края |
| Стик точно вправо или вверх | ±0,6°, шума руки достаточно | ±2,9° |

В пределах полосы спрайт сохраняет прежнюю половину. Для мыши это около 8 пикселей при высоте кадра 1080, поэтому AC-01 на глаз не нарушается. Направление атаки этот порог не использует.

## Decisions and Open Questions

Блокирующих вопросов нет.

| Решение | Причина |
| --- | --- |
| Служебное действие в коде, а не в `InputActions_TechnicalPrototype` | Это не игровая команда. Активы не меняются, логика остаётся в GameCore |
| Действие, а не `InputSystem.onEvent` | Учитывает фокус Game и мёртвую зону; уже проверенный в тестах путь |
| `ActiveDevice` в `ILocalInputReader`, а не в отдельном контракте | Тесты подменяют весь ввод одним объектом. Отдельный контракт оставил бы в них настоящую мышь |
| Второе сетевое значение вместо одного общего | Иначе касание стика меняло бы цель атаки, нажатой мышью (AC-03) |
| `LatestLookAim` сетевое | Нужно в тиках без ввода и при повторном расчёте |

**Риски**

- **Трафик.** Ввод и состояние растут на 12 байт каждый до сжатия. Для кооператива приемлемо; Host и клиент должны запускать одну сборку.
- **Оба устройства сразу.** Если держать стик и двигать мышь, прицел может переходить между ними. Это прямое следствие правила «последнее активное».
- **Просадка кадров.** Сильный рывок частоты кадров может один раз сменить взгляд у самой границы. Постоянного мерцания порог не допускает.

## Planned Verification

### Существующие тесты, которые меняются

| Файл | Что меняется |
| --- | --- |
| `PlayerFacingDirectionProcessorTests` | Три теста переписываются: прицел вместо движения, сохранение половины у границы, отсутствие прицела |
| `PlayerEntityStateCompositionTests` | `TestInputState` получает `LatestLookAim`; ожидания прежние |
| `PlayerAimPlayModeTests.SoloAttackTurnsToTheAimPointStandingAndWhileMovingAway` | При ходьбе взгляд идёт к точке, а не по движению |
| `PlayerAimPlayModeTests.SoloAimOnTheCharacterAttacksAlongTheFacing` | Начальный взгляд задаёт прицел, а не ходьба |
| `PlayerAimPlayModeTests.SoloGamepadAttackFollowsTheStickAndKeepsItsLastDirectionAfterRelease` | После отпускания стика взгляд при ходьбе остаётся `NorthWest` вместо `SouthEast` |
| `PlayerEntityStatePlayModeTests.SoloHeldAttackRunsOnceAndKeepsPositionAndFacing` | Тестовый ввод сообщает активный геймпад; взгляд после атаки меняет стик, а не ходьба |

Четыре тестовые замены `ILocalInputReader` получают `ActiveDevice`. В `ScriptedPlayerInputReader` добавляется поле `LookDevice`; без него берётся `AttackDevice`, затем мышь при заданной точке, иначе `Unknown`. Остальные замены по умолчанию возвращают `Unknown`, то есть «прицела нет». Проверки урона, фаз и движения не меняются.

### Новые EditMode-тесты

| Файл | Проверки |
| --- | --- |
| `LocalInputReaderTests` | До ввода — мышь. Клавиша, кнопка мыши, неназначенная кнопка геймпада, D-pad, только правый стик переключают. Отпускание, стик 0,2 хода и сдвиг мыши на 2 пикселя не переключают; стик 0,25 и сдвиг на 10 пикселей переключают. После `Dispose` события не влияют |
| `PlayerAimUtilityTests` | `ResolveFacing`: четыре четверти для точки и направления; расстояние 0,09, NaN и `None` сохраняют взгляд; чередование ±0,04 ед. у границы не меняет взгляд, 0,06 меняет |
| `PlayerEntityStateCompositionTests` | В покое и при ходьбе взгляд идёт за `LatestLookAim`, а не за движением. В атаке, уклонении, оглушении и смерти не меняется. Атака берёт `LatestAim`, даже если `LatestLookAim` другой |

### Новые PlayMode-тесты в `PlayerAimPlayModeTests`

| Тест | AC | Ожидаемый результат |
| --- | --- | --- |
| Ходьба в четыре стороны, прицел напротив | AC-01, AC-16 | Взгляд к прицелу, персонаж сдвигается по движению |
| Правый стик при ходьбе, затем отпущен; отдельно — стик не трогали | AC-02 | Взгляд по стику, затем последнее направление; без отклонения `LatestLookAim` — одно и то же единичное направление |
| Атака из буфера нажата мышью, затем активен геймпад | AC-03 | Атака к точке с допуском 0,5°; после неё взгляд по стику не позже второго тика |

### Playtest milestone MS-01

Агент читает `ILocalInputReader.ActiveDevice` через `pt.Resolve`, а у `PlayerNetworkEntityComponent` — `LatestLookAim`, `LatestAim`, `FacingDirection`, `CurrentState`, `CombatAction.Direction` и позицию.

| Сценарий | Кто | Ожидаемый результат |
| --- | --- | --- |
| Свой `Gamepad` с обоими стиками, уровень I1: ходьба влево, взгляд вправо; отпускание; слабое отклонение 0,2 | Агент | AC-02; слабое отклонение не меняет `ActiveDevice` и взгляд |
| Ходьба вбок при неподвижном экранном курсоре точно над персонажем, уровень I2 | Агент | `FacingDirection` меняется не больше одного раза |
| Host и клиент идут против прицела, уровень I2, профиль `standard` | Агент | Взгляд обоих персонажей совпадает на обоих участниках; владелец видит отклик до ответа Host (AC-08) |
| Реальные мышь и геймпад по очереди | Разработчик | Переключение сразу и без случайных скачков (AC-03) |

Сценарий с геймпадом отмечает прогон недействительным, если `ActiveDevice` сменился без команды. Старый сценарий tg-31 `CASE-008` больше не годится как регрессия: он ждёт взгляд по движению.

Общие проверки: `validate-unity.ps1`, `Validate-Architecture.ps1 -Mode Strict`, `git diff --check`.

## Acceptance

Решения разработчика по архитектуре ещё нет. Основа: `requirements.md`, принятый 25.12.2026, и `feature-plan.md` со статусом `agent_passed`.

Самопроверка автоматического режима: RQ-01 и AC-01, AC-02, AC-16 покрыты; RQ-02, RQ-03, RQ-06 и AC-03, AC-08 покрыты в части взгляда и атаки. Нарушений `docs/NETWORK_STANDARD.md`, правил размещения и направления зависимостей не найдено.
