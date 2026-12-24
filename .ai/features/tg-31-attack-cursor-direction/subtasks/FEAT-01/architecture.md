# Subtask Architecture

## Subtask and Scope

**FEAT-01 — Атака мышью к курсору.** Атака, нажатая мышью, идёт к курсору независимо от движения, а Host и клиент видят одно направление.

- **Требования:** RQ-01, RQ-03, RQ-04, RQ-05, RQ-06; AC-01, AC-02, AC-03, AC-06, AC-07, AC-08.
- **Не входит:** правый стик, его память и случайное направление (FEAT-02). До FEAT-02 атака с геймпада идёт по взгляду.
- **Не меняется:** область попадания, урон, фазы, буфер ввода, движение, уклонение, взгляд при ходьбе, сцены, префабы и конфиги атак.

## Expected Behavior

| Ситуация | Сейчас | После подзадачи |
| --- | --- | --- |
| Атака мышью | По последнему направлению движения | От позиции персонажа к курсору, под точным углом |
| Взгляд в начале атаки | По последнему движению | В ближайшее из четырёх направлений к курсору |
| Курсор двигают во время атаки | — | Направление и взгляд не меняются до конца выполнения |
| Атака из буфера, в том числе в окне раннего перехода | По последнему движению | К положению курсора в момент начала выполнения |
| Курсор ближе 0,1 единицы к позиции персонажа | — | По текущему взгляду |
| Прицела нет: геймпад до FEAT-02, камера недоступна, значение недопустимо | — | По текущему взгляду |

## Key Execution Chains

1. **Сбор прицела у владельца.** `OnInput` → `LocalInputProvider.Capture()` → устройство последнего нажатия Attack. Для мыши: положение курсора → `ILocalCamera.TryGetWorldPoint` → мировая точка в `PlayerInputData.Aim`. Иначе прицел пустой. Так происходит в каждом вводе, а не только при нажатии.
2. **Приём в симуляции.** Тик с вводом → `PlayerInputSourceComponent` пишет `Aim` в сетевое `LatestAim` → буферизует Attack по фронту кнопки, как сейчас.
3. **Начало атаки.** Вход в Attack или атака в окне раннего перехода → `PlayerAttackState.StartExecution()` → направление от позиции корня персонажа в этом тике к точке прицела → взгляд и `CombatAction.Direction`.
4. **Попадание.** Только Host: `CombatHitProbeComponent` строит область от той же позиции по `CombatAction.Direction`. Код не меняется.
5. **Показ у других.** Реплицированные `FacingDirection` и `CombatAction` → существующая презентация. Код не меняется.

## Entities

### Scripts and Types

Контекст GameCore, фича Input:

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `LocalInputDeviceKind` | New, `Scripts/Enums` | `Unknown`, `KeyboardMouse`, `Gamepad` | GameCore Input |
| `LocalInputDeviceUtility` | New, `Scripts/Static/Utilities` | Переводит `InputDevice` в `LocalInputDeviceKind`: клавиатура и указатель, геймпад, остальное — `Unknown` | Чистая функция |
| `LocalButtonStateData` | Change | Свойство `LastPressDevice`; последний параметр конструктора со значением по умолчанию `Unknown` | Существующие вызовы компилируются без правок |
| `LocalInputProvider` | Change | В `OnActionStarted` запоминает устройство, `Capture()` копирует его в снимок и не сбрасывает | `ILocalInputReader` не меняется |

Контекст TechnicalPrototype, фича LocalCamera:

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `ILocalCamera`, `LocalCameraComponent` | Change | `bool TryGetWorldPoint(Vector2 screenPosition, out Vector2 worldPoint)` | `false`, если камеры нет, она не ортографическая или результат не конечен |

Контекст TechnicalPrototype, фича Player:

| Entity | State: Reuse / Change / New | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `PlayerAimKind : byte` | New, `Scripts/Enums` | `None = 0`, `Point = 1`, `Direction = 2` | `Direction` заполнит FEAT-02 |
| `PlayerAimStateModel : INetworkStruct` | New, `Scripts/DataHolders/Models` | `PlayerAimKind Kind`, `Vector2 Value` | Один тип для ввода и сетевого состояния |
| `PlayerAimUtility` | New, `Scripts/Static/Utilities` | Возвращает направление единичной длины из прицела, позиции и взгляда | Чистая функция, порог 0,1 |
| `PlayerInputData` | Change | Поле `PlayerAimStateModel Aim` | Сетевой ввод |
| `PlayerInputActionConstants` | Change | `AimPoint = "Gameplay/AimPoint"` | — |
| `PlayerNetworkInputComponent` | Change | Получает `ILocalCamera` через DI, заполняет `Aim` | Владелец ввода |
| `IPlayerInputStateAccessor`, `IPlayerInputStateMutator` | Change | `LatestAim` и `SetLatestAim` вместо `LatestInputDirection` и `SetLatestInputDirection` | Корень персонажа |
| `PlayerNetworkEntityComponent` | Change | `[Networked] PlayerAimStateModel LatestAim` вместо `LatestInputDirection` | Сетевое состояние |
| `PlayerInputSourceComponent` | Change | Пишет `LatestAim` в каждом тике с вводом; запись направления движения удалена | — |
| `PlayerAttackState` | Change | Берёт направление через `PlayerAimUtility`; позиция — от `INetworkBehaviourAccessor` | Стоит на дочернем объекте, поэтому свой `transform` не использует |
| `PlayerFacingDirectionUtility`, `CombatHitProbeComponent` | Reuse | Без изменений | — |

### Other Assets

| Entity | State: Reuse / Change / New | Concrete Role / Change | Key References |
| --- | --- | --- | --- |
| `InputActions_TechnicalPrototype` | Change | Действие `Gameplay/AimPoint`: Value, Vector2, привязка `<Mouse>/position`, группа `Keyboard&Mouse` | Уже назначен в `InputFeature` |

## Key Code or Pseudocode

Предлагаемый API, эскизы не компилировались.

Владелец собирает прицел. FEAT-02 добавит сюда ветку геймпада:

```csharp
private PlayerAimStateModel ReadAim()
{
    LocalInputDeviceKind device =
        _localInputReader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice;

    if (device == LocalInputDeviceKind.KeyboardMouse &&
        _localCamera.TryGetWorldPoint(
            _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.AimPoint), out Vector2 point))
    {
        return new PlayerAimStateModel { Kind = PlayerAimKind.Point, Value = point };
    }

    return default;
}
```

Одна функция закрывает RQ-01, RQ-05 и защиту от недопустимого ввода:

```csharp
public static Vector2 ResolveDirection(
    in PlayerAimStateModel aim, Vector2 origin, PlayerFacingDirection facing)
{
    (Vector2 offset, float minLength) = aim.Kind switch
    {
        PlayerAimKind.Point => (aim.Value - origin, MinPointDistance),   // 0.1
        PlayerAimKind.Direction => (aim.Value, MinDirectionLength),      // 0.001
        _ => (Vector2.zero, MinDirectionLength),
    };

    float sqrLength = offset.sqrMagnitude;
    // NaN, infinity and overflow also fall back to the facing direction.
    return float.IsFinite(sqrLength) && sqrLength >= minLength * minLength
        ? offset / Mathf.Sqrt(sqrLength)
        : PlayerFacingDirectionUtility.ToVector(facing).normalized;
}
```

`StartExecution()` получает направление из этой функции, затем ставит взгляд через `FromVector` и вызывает `BeginCombatAction`. Отдельная ветка для нулевого вектора больше не нужна: вектор взгляда переводится в тот же взгляд.

## Dependencies on Other Systems and Features

| Зависимость | Зачем | Граница |
| --- | --- | --- |
| Player → LocalCamera | Перевести курсор в мировую точку | Только контракт `ILocalCamera`. LocalCamera зависит от GameCore и не знает о Player, цикла нет |
| Player → GameCore Input | Кнопки, курсор, устройство нажатия | `ILocalInputReader`; Input System остаётся внутри GameCore |
| Player → GameCore NetworkEntities | Позиция корня в симуляции | `INetworkBehaviourAccessor.ParentNetworkBehaviour`, как в состояниях врага |

`ICameraTargetRegistry` не нужен: позицию персонажа подставляет симуляция.

## Runtime Details

**Авторитет**

| Значение | Кто пишет | Кто читает | Как передаётся |
| --- | --- | --- | --- |
| `PlayerInputData.Aim` | Владелец в `OnInput` | Симуляция владельца и Host | Сетевой ввод каждого тика |
| `LatestAim` | Симуляция в `NetworkTick`: Host и предсказывающий владелец | `PlayerAttackState` | `[Networked]` |
| `CombatAction.Direction`, `FacingDirection` | Симуляция в начале выполнения; окончательно Host | Область попадания, презентация | `[Networked]`, без изменений |

- **DI и готовность.** `PlayerNetworkInputComponent` и `LocalCameraComponent` находятся в одной сцене, `ILocalCamera` уже связан в её контейнере. Привязки и сериализованные ссылки не добавляются. Локальный персонаж для сбора прицела не нужен. Если камера недоступна или уничтожена, прицел пустой.
- **Пропущенный тик ввода.** `LatestAim` не меняется, и атака использует последний принятый прицел. Полученный пустой прицел записывается как есть и ведёт к атаке по взгляду.
- **Повторный расчёт.** Камера и Input System читаются только в `OnInput`. Симуляция зависит от ввода тика, `LatestAim`, позиции и взгляда, поэтому повтор даёт тот же результат. Обычных полей с состоянием в симуляции не появляется.
- **Порядок в тике.** Источник ввода обновляется раньше машины состояний, поэтому атака видит прицел своего тика. Во время атаки скорость нулевая, и область попадания строится от той же позиции.
- **Начальное значение.** `None`, поэтому отдельная инициализация при спавне и позднем входе не нужна.

**Устройство нажатия**

| Случай | Результат |
| --- | --- |
| Нажатие короче одного опроса | `started` срабатывает, устройство сохраняется до `Capture()` и после него |
| Второе устройство нажато, пока держат первое | Действие уже активно: нет ни нового нажатия атаки, ни смены устройства |
| Два отдельных нажатия за один опрос | Берётся устройство последнего; симуляция, как и сейчас, видит не больше одного нажатия |
| Тестовый ввод без устройства | `Unknown`, атака по взгляду |

## Decisions and Open Questions

Блокирующих вопросов нет.

| Решение | Причина |
| --- | --- |
| Для мыши в сеть идёт мировая точка, а не готовое направление | Угол считается от позиции симуляции в момент начала атаки. Это убирает ошибку после ходьбы и уклонения, буквально выполняет RQ-04 и RQ-06 («направление рассчитывает Host») и не требует локального персонажа при сборе ввода |
| Вид прицела передаётся явно | Геймпаду точка не подходит: у него есть только направление. С `Direction` FEAT-02 не меняет сетевой контракт |
| `Direction` вводится сразу | Он нужен принятому RQ-02 в том же milestone |
| Порог 0,1 проверяет симуляция | Расстояние считается от настоящей точки области попадания |
| Отдельного класса проверки ввода нет | Любое недопустимое значение даёт атаку по взгляду. Прав клиенту это не добавляет: он и так выбирает направление |
| Интерфейс `ILocalInputReader` не меняется | Тестовые замены ввода продолжают компилироваться |

**Отличие от плана.** В `feature-plan.md` предлагалось передавать направление. Объём, порядок и покрытие подзадач не меняются. Риск ошибки угла после движения из плана снимается.

**Риски**

- **Трафик.** Ввод растёт на 12 байт за тик до сжатия, сетевое состояние — на 4 байта. `LatestAim` меняется при каждом движении курсора или камеры. Для кооператива это приемлемо; оптимизация не планируется.
- **Предсказание.** При плохой сети позиция клиента может отличаться от Host, и направление поправится снимком Host. Это существующее поведение боя.
- **Почти горизонтальный или вертикальный прицел.** В пределах около 0,6° от оси взгляд сохраняет прежнюю половину: это текущий порог `FromVector`. Угол области попадания остаётся точным.

## Planned Verification

### EditMode

| Файл | Проверки |
| --- | --- |
| `PlayerAimUtilityTests` (новый) | Точка: точный угол и длина 1. Расстояние 0,09 — по взгляду, 0,11 — к точке. `Direction`: нормализация и нулевой вектор. `None`, неизвестный вид, NaN, бесконечность и переполнение — по взгляду |
| `LocalInputDeviceUtilityTests` (новый, GameCore) | Мышь, клавиатура, геймпад, неизвестное устройство и `null` |
| `LocalInputReaderTests` (изменить) | До нажатия `LastPressDevice` равен `Unknown` |
| `LocalCameraComponentTests` (новый) | Центр и край кадра переводятся в мировые точки при смещённой камере с `RenderTexture`; без камеры и при перспективе — `false` |
| `PlayerEntityStateCompositionTests` (изменить) | Замена состояния ввода с настраиваемым `LatestAim`; вместо `null` — реальный `NetworkBehaviour` на тестовом объекте. Новые случаи: направление и взгляд при входе; прицел сменился во время атаки — направление прежнее; атака в окне перехода берёт новый прицел |

### PlayMode

Новый `PlayerAimPlayModeTests` наследует `BaseCombatSoloPlayModeTests`. Общая тестовая замена `ScriptedPlayerInputReader` хранит мировую точку прицела. При чтении `AimPoint` она переводит точку в экранную через камеру сцены, поэтому проверяется и `LocalCameraComponent`. Если точка не задана, устройство — `Unknown`.

| Тест | AC | Ожидаемый результат |
| --- | --- | --- |
| Атака стоя и при движении в другую сторону | AC-01, AC-08 | До нажатия взгляд следует движению. С первого тика атаки `CombatAction.Direction` отличается от направления на точку не больше чем на 0,5°, взгляд — ближайший |
| Короткая и длинная атака с двумя врагами на расстоянии 0,7 по разные стороны | AC-02 | Урон получает только враг со стороны прицела |
| Прицел перенесён во время атаки, затем атака в окне перехода | AC-03 | Первое выполнение сохраняет направление и взгляд, второе идёт к новой точке |
| Прицел в 0,05 от позиции персонажа | AC-06 | Направление равно вектору взгляда, взгляд не меняется |

Существующие тесты, которым нужен явный прицел вправо:

| Файл | Тест |
| --- | --- |
| `CombatDamagePlayModeTests` | `SoloFrontAttackHitsEachEnemyOncePerExecutionAndOnlyInActive` |
| `CombatHitReactionPlayModeTests` | `SoloPlayerHitsEnemyAndHitFeedbackAppearsOnceAndEndsWithoutChangingTheAttackLength` |
| `CombatAnimationPlayModeTests` | `SoloHitstopHoldsTheAttackersFrameAndDoesNotChangeTheAttackLength` |
| `PlayerAttackSelectionPlayModeTests` | `SoloEachSlotStartsItsActionWithItsDurationAndDamageOnlyInActive`, `SoloAttackZonesMatchTheirShapes` (через `PerformAttack`) |

В этих четырёх файлах приватный `ScriptedInputReader` заменяется общим. Ожидания тестов не меняются. `PlayerEntityStatePlayModeTests` и `MatchPlayModeTests` остаются без правок и служат регрессией AC-08.

### Playtest milestone MS-01

Агент может читать `PlayerNetworkEntityComponent`: `LatestAim`, `CombatAction.Direction`, `CombatAction.ExecutionId`, `FacingDirection`, `CurrentState`, `transform.position`, а также здоровье врага и `CombatHitProbeComponent.LastHitbox` на Host.

| Сценарий | Кто | Ожидаемый результат |
| --- | --- | --- |
| Host и клиент атакуют к точке против движения, ввод подменён (уровень I2), профиль `standard` | Агент | Для одного `ExecutionId` направление и взгляд совпадают на обоих участниках с допуском 0,5°; урон подтверждает Host (AC-07) |
| Движение, уклонение и смена атаки с виртуального геймпада | Агент | Поведение прежнее (AC-08) |
| Реальная мышь: атака в разные стороны, короткий клик, курсор на персонаже и за окном | Разработчик | Атака идёт к курсору без заметной задержки |

Общие проверки: `validate-unity.ps1`, `Validate-Architecture.ps1 -Mode Strict`, `git diff --check`.

## Acceptance

Решения разработчика по архитектуре ещё нет. Основа: `requirements.md`, принятый 23.12.2026, и `feature-plan.md` со статусом `agent_passed`. Самопроверка автоматического режима: RQ-01, RQ-03–RQ-06 и AC-01, AC-02, AC-03, AC-06, AC-07, AC-08 покрыты; нарушений `docs/NETWORK_STANDARD.md`, правил размещения и направления зависимостей не найдено.
