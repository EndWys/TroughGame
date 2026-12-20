# FEAT-009 — Три атаки игрока и тестовый выбор атаки

Статус: `agent_passed` (Automatic, класс XL, MS-03; первая архитектура MS-03 — FEAT-008, поэтому остановки на принятие нет). Всё ниже — предложение до реализации, код не менялся и не проверялся.

## Subtask and Scope

- **Результат:** игрок исполняет любую из трёх атак — короткий фронтальный удар (квадрат 0,8×0,8, повёрнутый на 45°; уже есть как `FrontAttack`), круговую атаку вокруг себя, узкий длинный укол вперёд. Выбор атаки — простой тестовый: один слот, одна команда выполнения; выбор индивидуален для каждого игрока и виден.
- **Покрытие:** RQ-008, RQ-014 (основа RQ-002 — один слот команды; RQ-003/RQ-004 — формы и урон каждой атаки через уже существующие probe и урон); AC-010 (логика и зона; визуал клипов — FEAT-013), AC-015 (часть «выбор атак индивидуален»).
- **Не входит:** награды, прогрессия, экипировка, UI-окно выбора; анимации и следы атак (FEAT-013); hitstun и прерывание выбора реакцией (FEAT-011); сброс выбора при Restart (FEAT-016, см. решения); изменение общих правил фаз, probe, реестра целей и урона (FEAT-004, FEAT-006 — без правок).
- **Опирается на уже сделанное:** `CombatActionProfileConfig` с `_hitbox` (круг и повёрнутый прямоугольник), `ICombatActiveAttackAccessor`, `CombatHitProbeComponent`, `CombatActionStateModel`, `PlayerAttackState` с цепочкой в окне Recovery, `NetworkButtons`-ввод и `PreviousButtons`, `PlayerEntityStateMachine`. Код FEAT-008 не используется; общих файлов с ним нет (Enemy-папка и prefab врагов не затрагиваются).

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Атаки игрока | Одна: `FrontAttack` (ActionId 1; 0,20/0,10/0,30 с; окно Recovery [0,15; 0,25); box 0,8×0,8, offset 0,65, 45°; урон 10) | Три профиля: Sword (= прежний `FrontAttack`, без изменений), Spin, Thrust; исполняется выбранная |
| Spin (ActionId 2) | — | 0,25/0,15/0,35 с (60 Hz: 15/9/21), окно [0,20; 0,30) (тики 12..18 Recovery); круг r=0,9 вокруг игрока, offset (0; 0); урон 8 |
| Thrust (ActionId 3) | — | 0,15/0,10/0,40 с (9/6/24), окно [0,25; 0,35) (тики 15..21); box 1,6×0,3 вдоль направления, offset (0,9; 0), без поворота: покрывает 0,1..1,7 вперёд; урон 15 |
| Выбор | Нет | Новое действие ввода `CycleAttack` (клавиатура `Q`, геймпад правый бампер) переключает слот по кругу Sword → Spin → Thrust → Sword. Начальный — Sword |
| Смена во время атаки | — | Нажатие в состоянии `Attack` отклоняется молча: выбор и текущее выполнение (ActionId, таймер, фазы) не меняются; нажатие не буферизуется и не откладывается |
| Смена вне атаки | — | Принимается в Idle, Locomotion, Dodge (и в будущем Hitstun); в `Dead` отклоняется |
| Отображение | — | Debug visualization: значение «Selected Attack» и строка над игроком; видно у всех пиров (см. «Decisions» — почему не UI Toolkit) |
| Баланс (тестовый) | враг 50 HP: 5 ударов | Sword 10 (5 ударов), Spin 8 (7 ударов), Thrust 15 (4 удара). Разный урон нужен ещё и как наблюдаемая подпись выполненной атаки в тестах |

Правила RQ-001/RQ-002 для всех трёх атак те же: позиция и facing фиксируются с начала Preparation, направление берётся в тик старта, цепочка Attack→Attack/Dodge только в окне Recovery, буфер 0,15 с. У Spin направление не влияет на форму, но facing и фиксация действуют так же.

## Key Execution Chains

1. **Выбор (все пиры, одинаково):** клиент жмёт `Q`/RB → `PlayerNetworkInputComponent.OnInput` пишет бит `PlayerButton.CycleAttack` в `PlayerInputData.Buttons` → в `NetworkTick` `PlayerInputSourceComponent` получает фронт через `GetPressed([Networked] PreviousButtons)` и кладёт его в кадр ввода (`PlayerInputFrameData.CycleAttackPressed`) → `PlayerEntityStateMachine.BeforeStateUpdate` (проверка смерти раньше) → если состояние не `Attack` и не `Dead`, пишет `SelectedAttackIndex = (i + 1) % count` через `IPlayerAttackSelectionMutator` → иначе отклоняет без записи. Input authority предсказывает тем же кодом; Host — авторитетно; прокси получают `[Networked] byte`.
2. **Старт выполнения:** команда Attack из буфера (FEAT-004) → `PlayerAttackState.Enter`/`StartExecution` берёт `SelectedAttackIndex` (в этом же тике выбор уже применён — состояние машины пишется после `BeforeStateUpdate`) → профиль по индексу → `BeginCombatAction(profile.ActionId, direction)`, таймер на `TotalTicks` этого профиля.
3. **Фазы и попадание:** фаза = `Evaluate(TotalTicks − остаток таймера)` по таймлайну **профиля, найденного по сетевому `CombatAction.ActionId`**, а не по текущему выбору. `TryGetActiveAttack` отдаёт этот профиль в Active → существующий `CombatHitProbeComponent` строит форму из `profile.Hitbox` и бьёт по `profile.Damage` (код probe не меняется).
4. **Цепочка внутри атаки:** в окне Recovery буфер Attack → новое выполнение в том же состоянии `Attack`; профиль берётся по тому же выбору. Выбор в это время заблокирован (состояние `Attack`), поэтому цепочка не меняет тип атаки.
5. **Нажатие смены во время атаки:** фронт приходит, состояние `Attack` → отклонение; `SelectedAttackIndex` и `CombatAction` не меняются. Нажатие в тот же тик, в который `Tick` возвращает `Idle`, тоже отклоняется (правило проверяется по состоянию на начало тика); фронт не сохраняется.
6. **Смена и атака в одном кадре ввода:** выбор применяется до старта, поэтому атака стартует уже с новым слотом; порядок детерминирован и одинаков при ресимуляции.
7. **Отображение:** `PlayerDebugVisualizationComponent.DrawDebug` читает `SelectedAttackIndex` корня и подпись слота из набора (через state machine) → значение на канале `Player/State` и строка над игроком; работает на Host, клиенте и прокси, у позднего пира — по текущему значению.

## Entities

Пути от `Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Player/` (`Scripts/...`, `Assets/...`). В GameCore ничего не меняется.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `PlayerButton` (Enums) | change | `CycleAttack = 2` в конец | Player; раскладка ввода |
| `PlayerInputActionConstants` (Static/Constants) | change | `CycleAttack = "Gameplay/CycleAttack"` | Player |
| `PlayerNetworkInputComponent` | change | `SetButton(PlayerButton.CycleAttack, ...)` — тот же приём `IsHeld \|\| WasPressed` | Player; input authority |
| `PlayerInputFrameData` (DataHolders/Data) | change | `+ bool CycleAttackPressed` (необязательный второй параметр конструктора; существующие вызовы `new(direction)` остаются) | Player |
| `PlayerInputSourceComponent` | change | Кадр ввода получает `pressed.IsSet(PlayerButton.CycleAttack)`; в буфер команда не кладётся (выбор — не буферизуемая команда) | Player |
| `IPlayerAttackSelectionAccessor` (Abstract) | new | `int SelectedAttackIndex { get; }` | реализует корень |
| `IPlayerAttackSelectionMutator` (Abstract) | new | `: Accessor`; `void SetSelectedAttackIndex(int index)` (валидирует `0..byte.MaxValue`) | реализует корень |
| `PlayerNetworkEntityComponent` | change | `[Networked] private byte SelectedAttackSlotValue` и свойство `SelectedAttackIndex` (см. код) и реализация двух контрактов; привязка — существующим `BindInterfacesTo` корня, installer не меняется | Player; state authority пишет, input authority предсказывает |
| `PlayerAttackSlotData` (DataHolders/Data, `[Serializable]`) | new | `string Label`, `CombatActionProfileConfig Profile` | Player |
| `PlayerAttackSetConfig` (DataHolders/Configs) | new | `IReadOnlyList<PlayerAttackSlotData> Slots`; порядок = порядок цикла; слот 0 — начальный | Player; `CreateAssetMenu` |
| `PlayerAttackSetValidation` (Static/Validation) + `PlayerAttackSetErrors` (Static/Errors) | new | `ActionTimingData[] Compile(PlayerAttackSetConfig, float tickDeltaSeconds)`: 1..255 слотов, профиль не null, `ActionId` уникальны, каждый профиль компилируется `CombatActionProfileValidation.CompileTiming`; метка пуста — используется `profile.name` | Player |
| `PlayerAttackSelectionUtility` (Static/Utilities) | new | `bool CanChange(PlayerEntityState)` — `state != Attack && state != Dead`; `int Next(int current, int count)` | Player; чистая логика под EditMode |
| `PlayerAttackState` | change | Вместо `_actionProfile` — `[SerializeField] PlayerAttackSetConfig _attackSet`; кэш `ActionTimingData[]` (компилируется один раз в `CreateProcessors`); `StartExecution` берёт слот из `IPlayerAttackSelectionAccessor`; `Phase`/`Tick` — по таймлайну профиля, найденного по `CombatAction.ActionId`; `RunningProfile` (null вне выполнения), `SlotCount`, `GetLabel(int)` | Player |
| `PlayerEntityStateMachine` | change | В `Construct` + `IPlayerAttackSelectionMutator`; `BeforeStateUpdate`: смерть → затем обработка `CycleAttackPressed`; `TryGetActiveAttack` отдаёт `_attackState.RunningProfile`; `SelectedAttackLabel` | Player |
| `PlayerDebugVisualizationComponent` | change | «Selected Attack» (индекс, подпись, ActionId) на `Player/State`; строка над игроком | Player |

### Prefabs

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Player_NetworkEntity` | change | В `PlayerAttackState` убрать ссылку `_actionProfile`, задать `_attackSet`; остальное (ссылки state machine, debug) не меняется; GUID сохраняется; правка через Unity CLI | `Config_TechnicalPrototype_Player_AttackSet` |

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `InputActions_TechnicalPrototype.inputactions` | change | Действие `Gameplay/CycleAttack` (Button): `<Keyboard>/q` (группа Keyboard&Mouse), `<Gamepad>/rightShoulder` (группа Gamepad); новые id действия и биндингов; существующие привязки не трогаются |
| `Config_TechnicalPrototype_Player_FrontAttack` | reuse | Без изменений (Sword) |
| `Config_TechnicalPrototype_Player_SpinAttack` | new | `ActionId = 2`; 0,25/0,15/0,35 с; окно 0,20–0,30; hitbox Circle r=0,9, offset (0; 0); урон 8 |
| `Config_TechnicalPrototype_Player_ThrustAttack` | new | `ActionId = 3`; 0,15/0,10/0,40 с; окно 0,25–0,35; hitbox Box size (1,6; 0,3), offset (0,9; 0), rotation 0; урон 15 |
| `Config_TechnicalPrototype_Player_AttackSet` | new | Слоты: `Sword` → FrontAttack, `Spin` → SpinAttack, `Thrust` → ThrustAttack |

Расположение — `Features/Player/Assets/Configs`; ассеты создаются через Unity CLI (`--project-path D:/Repositories/TroughGame`), `.meta` пишет Unity. `ActionId` 1..3 не пересекаются с врагами (100, 101 — FEAT-008). Значения секунд проверены на квантование при `dt = (float)(1/60)`: 0,25→15, 0,15→9, 0,35→21, 0,4→24, 0,2→12, 0,3→18 тиков; тесты фиксируют фактические тики (на другом tick rate числа другие, это допустимо).

## Key Code or Pseudocode

Наброски, не готовая реализация.

**Состояние выбора на корне** (одно поле; значение по умолчанию 0 — первый слот, инициализация на spawn не нужна):

```csharp
[Networked] private byte SelectedAttackSlotValue { get; set; }
public int SelectedAttackIndex => SelectedAttackSlotValue;
public void SetSelectedAttackIndex(int index)
{
    if (index < 0 || index > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(index));
    SelectedAttackSlotValue = (byte)index;
}
```

**Правило смены** (state machine; смерть уже обработана выше, поэтому `Dead` отклоняется утилитой):

```csharp
protected override void BeforeStateUpdate(PlayerEntityPayload payload)
{
    if (_health.IsDead && _stateData.CurrentState != PlayerEntityState.Dead)
        ChangeState(PlayerEntityState.Dead);

    if (payload.Input.CycleAttackPressed && PlayerAttackSelectionUtility.CanChange(_stateData.CurrentState))
        _selection.SetSelectedAttackIndex(
            PlayerAttackSelectionUtility.Next(_selection.SelectedAttackIndex, _attackState.SlotCount));
    // Иначе: отклонено без следа, фронт не хранится (RQ-014: замена во время атаки запрещена).
}
```

Правило живёт там, где уже известны и состояние, и кадр ввода, поэтому нового компонента, порядка тиков и записи в prefab не требуется. Проверка идёт по `CurrentState` на начало тика, до `UpdateStates`.

**Профиль выполнения привязан к сетевому `ActionId`, не к текущему выбору** (запасная защита: даже при сбое гейта выполнение не подменится на лету, а при ресимуляции всё берётся из `[Networked]` значений):

```csharp
private bool TryGetRunning(out int slot)
{
    ushort actionId = _combatAction.CombatAction.ActionId;           // [Networked], откатывается с состоянием
    for (int i = 0; i < _set.Slots.Count; i++)                        // 3 слота, без аллокаций
        if (_set.Slots[i].Profile.ActionId == actionId) { slot = i; return actionId != 0; }
    slot = -1; return false;
}

public ActionPhase Phase => TryGetRunning(out int s) ? _timings[s].Evaluate(ElapsedTicks).Phase : ActionPhase.None;
public CombatActionProfileConfig RunningProfile => TryGetRunning(out int s) ? _set.Slots[s].Profile : null;

private void StartExecution()
{
    /* BeginAction(AttackCommandId), facing/direction — как сейчас */
    int slot = _selection.SelectedAttackIndex;                        // применён в этом же тике, до старта
    CombatActionProfileConfig profile = _set.Slots[slot].Profile;
    _combatAction.BeginCombatAction(profile.ActionId, direction.normalized);
    _timer.StartStateTimerTicks(_timings[slot].TotalTicks);
}
```

В `Tick` при неразрешённом `ActionId` (нет выполнения) состояние завершается переходом в `Idle`; на практике недостижимо, так как таймер и `CombatAction` откатываются вместе.

**Формы** (`CombatGeometryUtility.CreateWorldShape` уже поддерживает обе): Spin — `Circle`, `Offset (0,0)`, `Radius 0.9`; Thrust — `Box`, `Size (1.6, 0.3)` (x вдоль направления удара), `Offset (0.9, 0)`, `RotationDegrees 0`. Hurtbox цели — круг r=0,25 в точке корня + (0; 0,2); для тестов проверка охвата использует именно его (таблица в «Planned Verification»).

## Dependencies on Other Systems and Features

- **FEAT-004:** `PlayerAttackState` (цепочка, буфер, `StartStateTimerTicks`), `CombatActionStateModel`, `PlayerInputData.Buttons`/`PreviousButtons`. Расширяется, а не заменяется.
- **FEAT-006:** `CombatHitProbeComponent`, `ICombatActiveAttackAccessor`, форма и урон из профиля — без правок; новые профили заводятся данными.
- **Fusion 2.0.9:** `NetworkButtons.GetPressed`, `[Networked] byte`.
- **Дальше используют:** FEAT-011 — при добавлении `Hitstun` расширяет `PlayerAttackSelectionUtility.CanChange` (Hitstun разрешён, Dead и Attack нет) и прерывает `Attack` через `Exit`; FEAT-013 — выбирает клип по `CombatAction.ActionId` (1/2/3: Sword/Spin/Thrust) и `SelectedAttackIndex`; FEAT-016 — решает, сбрасывать ли выбор (по умолчанию нет); FEAT-018 — читает `SelectedAttackIndex` в сверке пиров.
- **FEAT-008 (параллельно):** независимо; общие файлы — только отдельные копии `ScriptedInputReader` в тестах PlayMode. Запрос `IPlayerAttackSelectionAccessor` привязывается корнем игрока, у врага не нужен.
- **Debug visualization (Template):** существующий канал `Player/State`, новые каналы и правки `Config_Template_DebugVisualization_Settings` не нужны.

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Намерение «сменить атаку» | Input authority (бит `CycleAttack` в `PlayerInputData.Buttons`) | Через `INetworkInput`; фронт выводит симуляция по `[Networked] PreviousButtons` |
| Принятие/отклонение смены, `SelectedAttackIndex` | State authority (Host) в `NetworkTick` по `CurrentState`; input authority предсказывает тем же кодом | `[Networked] byte` на корне игрока; прокси и поздно вошедший видят текущее значение |
| Профиль выполнения, фазы, hitbox, урон | Как в FEAT-004/006: ESM игрока; hit probe — только Host | `CombatAction.ActionId/ExecutionId`, `CurrentState`; hitbox не передаётся |
| Отображение | Локально на каждом пире в `DrawDebug` по сетевым значениям | Не передаётся |

- **Почему вход, а не RPC** (`NETWORK_STANDARD`, Input и RPCs): смена — повторяющееся намерение игрока, а не разовое событие без состояния; результат — постоянное состояние (слот), нужное позднему пиру. Стандарт предписывает кнопки как `NetworkButtons` с фронтом из `[Networked]` прошлых кнопок и состояние как `[Networked]`; RPC может прийти во время ресимуляции и не имеет детерминированного порядка относительно атаки того же кадра. Вход даёт порядок «выбор → старт атаки» внутри одного тика и работает при предсказании без отдельной ветки.
- **Resimulation:** состояние, влияющее на следующие тики (`SelectedAttackIndex`, `PreviousButtons`, `CurrentState`, `CombatAction`, таймер) — `[Networked]`; фронт и решение выводятся каждый раз заново, плоских полей и односторонних эффектов нет, `IsForward`-охрана не нужна. Профиль выполнения читается по `[Networked] ActionId`.
- **Пропуск input-кадра:** при отсутствии `GetInput` `PreviousButtons` не меняется, поэтому фронт находится в первом доступном кадре (поведение FEAT-004 сохраняется). Нажатие, пришедшее в состоянии `Attack`, отклоняется окончательно.
- **Late join / Despawn:** выбор — часть состояния корня; новая сущность после re-join стартует со слотом 0. Регистраций и подписок новый код не создаёт, очистка не нужна.
- **Сетевая раскладка меняется:** enum `PlayerButton` +1 бит (в рамках существующего `NetworkButtons`), `+1 byte` на корне игрока. Все пиры на одной сборке.
- **Типы данных:** конфиги и метки — не реплицируются (конфиг в prefab у всех пиров одинаков).

### UI

Отдельного UI Toolkit-экрана нет. Основание: в требованиях и плане нет источника дизайна индикатора выбранной атаки; в `TechnicalPrototype` нет UI Toolkit-кода, `UIDocument` и своего `PanelSettings`; окно матча (FEAT-016) и HP (FEAT-015) решаются отдельно. Минимальный индикатор сделан на существующем канале debug visualization (значение «Selected Attack» и строка над игроком) без новых PanelSettings, UXML/USS и ViewModel. Ограничение: индикатор виден, когда включён debug HUD/каналы (`_shouldShowHUDOnStart` сейчас 0 — включается разработчиком), и это сознательно временное решение до появления дизайна боевого HUD.

## Decisions and Open Questions

Блокирующих вопросов нет. Выборы агента (не требования; настраиваются или заменяются без смены контрактов):

- **Канал выбора — ввод, не RPC** (обоснование выше).
- **Один цикл-кнопка, а не три прямых.** RQ-014 говорит об одном слоте; один бит ввода и одно действие проще, чем три кнопки; для трёх атак достаточно ≤2 нажатий. Прямой выбор можно добавить позже без смены контракта состояния.
- **Клавиши:** `Q` (клавиатура) и правый бампер (геймпад). Не пересекаются с `WASD`, `Space`, левой кнопкой мыши, `buttonSouth`/`buttonWest`/`leftStick` и с F7/F8/F9 (`EnemySpawnComponent`, читается напрямую из `Keyboard.current`); `Q` не использует и `InputActions_Project_Default` (там `E`, `C`, `1`, `2`, `Enter`, `LeftShift`, `Space`, стрелки, WASD).
- **Допустимые состояния смены:** всё, кроме `Attack` и `Dead`. В Dodge смена разрешена (атака не идёт). Если в буфере лежит команда Attack, она исполнится с выбором на момент старта (не на момент нажатия) — слот определяется при исполнении.
- **Отклонение молчаливое:** нет сообщения, очереди и повтора; фидбэк отказа не требуется RQ-014.
- **Профиль выполнения определяется по сетевому `ActionId`**, поэтому AC-010 («замена во время атаки не меняет выполнение») обеспечивается дважды: гейтом и привязкой.
- **Набор профилей — отдельный `PlayerAttackSetConfig`**, а не массив на компоненте: подписи и порядок цикла правятся данными, валидация одна. Подписи слотов — часть данных набора, чтобы debug не зависел от имён ассетов.
- **Выбор не сбрасывается** смертью и Restart (это тестовый слот игрока, а не временный боевой эффект); FEAT-016 может решить иначе без изменения этой архитектуры. Новая сущность после re-join получает слот 0.
- **Числа Spin/Thrust и урон 10/8/15 — тестовый баланс** (не финальный): разные тайминги нужны, чтобы фазы различались при ручной проверке, разный урон — как подпись атаки в тестах. Цифра «около 5 ударов на врага» из RQ-004 относится к начальной атаке (Sword).
- **Правило одного попадания за выполнение (регистр FEAT-006)** действует для всех трёх; Spin поражает всех в радиусе по одному разу, Thrust — всех на линии.
- **Риск:** `PlayerAttackState._actionProfile` удаляется — ссылку в prefab нужно перенастроить (не текстовой правкой YAML), и обновить `PlayerPrefabTests`/`PlayerEntityStateCompositionTests`.
- **Риск:** FEAT-011 (следом) меняет те же `PlayerAttackState` и state machine; порядок задач последовательный, конфликта нет, но он должен сохранить `CanChange`.
- **Риск:** индикатор в debug виден только при включённой отладке; для полноценного HUD нужен дизайн (отложено).
- **Риск:** `Q` на нестандартных раскладках — физическая клавиша по `<Keyboard>/q` (имя по раскладке); для теста приемлемо.

## Planned Verification

Тесты запускаются на этапе реализации; здесь только план.

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `PlayerAttackSetValidationTests` (новый, `TechnicalPrototype/Tests/Editor`) | Пустой набор, null профиль, дубль `ActionId`, `ActionId == 0`, >255 слотов отклоняются; корректный набор даёт тики `12/6/18`, `15/9/21`, `9/6/24` и окна `9..15`, `12..18`, `15..21` при `dt = 1/60`; метка по умолчанию — имя профиля |
| `PlayerAttackSelectionUtilityTests` (новый) | `Next` по кругу для 1, 2, 3 слотов; `CanChange` false для `Attack`, `Dead`, true для `Idle`, `Locomotion`, `Dodge` |
| `PlayerAttackShapeCoverageTests` (новый; грузит три реальных ассета, геометрия `CombatGeometryUtility` без сцены) | Цель = hurtbox r=0,25 в (корень + (0; 0,2)), игрок смотрит вправо. Матрица попаданий: позади (−0,8; 0) — только Spin; сбоку (0; 0,8) — только Spin; близко впереди (0,7; 0) — все три; далеко впереди (1,6; 0) — только Thrust; сверх дальности (2,2; 0) — никто. Повторить для диагонального направления (поворот формы по `Direction`) |
| `PlayerEntityStateCompositionTests` (расширить; fake `IPlayerAttackSelectionMutator`) | Фронт `CycleAttackPressed` в Idle/Locomotion/Dodge меняет слот по кругу; в `Attack` и `Dead` — нет; `Attack` стартует с выбранным слотом (`ActionId` 1/2/3, длина таймера равна `TotalTicks` профиля); цепочка в окне Recovery не меняет `ActionId`; смена и Attack в одном кадре стартуют с новым слотом; `TryGetActiveAttack` отдаёт профиль выполняемой атаки, а не выбранной (искусственная смена индекса посреди выполнения не меняет `Phase`/`RunningProfile`) |
| `PlayerPrefabTests` (обновить) | `_attackSet` у `PlayerAttackState` задан, `_actionProfile` отсутствует, набор содержит ровно три слота с `ActionId` 1, 2, 3 и неповторяющимися метками; конфиги Spin/Thrust: форма, урон, окно |
| `PlayerInputSourceComponent`-тесты (расширить при наличии фикстуры) / `LocalInputReaderTests` | Действие `Gameplay/CycleAttack` читается из asset; бит устанавливается; удержание даёт один фронт |

### PlayMode (`Template/Tests/Play/PlayerAttackSelectionPlayModeTests.cs`, Solo; тик-драйвер и `ScriptedInputReader` по образцу `CombatDamagePlayModeTests`, чтение кнопок — по `actionPath`; ИИ врагов отключён через `IEnemyBehaviourStateMutator` в `Disabled`, враги ставятся по таблице охвата)

| AC | Ожидаемое |
| --- | --- |
| AC-010 (три атаки) | Выбор последовательно 0→1→2; для каждого слота атака стартует с `CombatAction.ActionId` 1/2/3; число тиков в `Attack` = `TotalTicks` профиля (45, 39 для Spin/Thrust, 36 для Sword без цепочки); урон по врагу в зоне ровно 10/8/15 и только в тики `Active`; `HitCount` соответствует числу целей |
| AC-010 (зона) | По матрице охвата: враги позади/сбоку получают урон только от Spin; далеко впереди — только от Thrust; близко — от любой |
| AC-010 (замена во время атаки) | Нажатие `CycleAttack` в Preparation, Active и Recovery атаки: `SelectedAttackIndex`, `ActionId`, `ExecutionId` и фаза не меняются; после выхода из `Attack` новое нажатие меняет слот; нажатие в тик выхода отклоняется |
| AC-010 (цепочка) | Chain Attack→Attack в окне Recovery для Spin и Thrust: `ExecutionId` +1, тот же `ActionId`, нажатие смены между ними отклонено |
| AC-010 (Dodge/Dead) | Смена в Dodge принимается; в `Dead` — нет |
| RQ-002 (один слот команды) | Пока выбран Thrust, буферизованная команда Attack исполняется с Thrust; смена слота между буфером и стартом (в Dodge) приводит к исполнению с новым слотом; просроченная команда не исполняется (поведение FEAT-004 не нарушено) |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`, виртуальный геймпад `GamepadButton.RightShoulder`/`West`, профиль `ideal`; `poor` — на финальном milestone; номера присваивает координатор)

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | Клиент нажимает RB в Idle дважды | `SelectedAttackIndex` клиентского игрока 0→1→2 у Host и клиента; у игрока Host значение 0 (AC-015 «выбор индивидуален») |
| N2 | Host выбирает Spin, клиент — Thrust, оба атакуют по своему врагу | У каждого игрока `CombatAction.ActionId` 2 и 3 у обоих пиров; HP врагов снижается на 8 и 15 соответственно, единожды за выполнение |
| N3 | Клиент жмёт Attack, затем RB в Active и в Recovery той же атаки | `SelectedAttackIndex` и `ActionId` не меняются у обоих; после выхода в Idle новое RB меняет слот |
| N4 | Клиент жмёт RB и Attack в одном кадре | Атака стартует с новым слотом; значения у Host и клиента совпадают |
| N5 | Поздний вход: Host выбрал Thrust до подключения второго клиента | Вошедший клиент видит у игрока Host индекс 2 |

### Агентский playtest (Solo)

Через виртуальный геймпад: RB, Attack (West) для каждого слота с контрольными врагами по таблице охвата. Наблюдаемое: `SelectedAttackIndex` и `PlayerNetworkEntityComponent.CombatAction.ActionId/ExecutionId` на корне, `PlayerEntityStateMachine.CurrentActionPhase`, `CurrentState`, `CombatHitProbeComponent.HitCount/HasHitbox/LastHitbox` (Host), `Health` врагов, канал `Combat/Hitbox` (форма: квадрат 45° / круг / узкая полоса) и значение «Selected Attack» на `Player/State`. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

## Implementation Order

Каждый шаг заканчивается компиляцией вместе с тестами.

1. Чистая логика: `PlayerAttackSlotData`, `PlayerAttackSetConfig`, `PlayerAttackSetValidation`/`Errors`, `PlayerAttackSelectionUtility` + EditMode-тесты.
2. Ввод: `PlayerButton.CycleAttack`, константа действия, `PlayerNetworkInputComponent`, `PlayerInputFrameData.CycleAttackPressed`, `PlayerInputSourceComponent`; действие и биндинги в `.inputactions`; правки `ScriptedInputReader`-копий в существующих PlayMode-тестах (маппинг по пути действия).
3. Контракты и корень: `IPlayerAttackSelectionAccessor/Mutator`, `[Networked]`-поле и реализация в `PlayerNetworkEntityComponent`.
4. `PlayerAttackState` (набор, кэш таймингов, `RunningProfile`, привязка к `ActionId`), `PlayerEntityStateMachine` (обработка фронта, `TryGetActiveAttack`), обновление `PlayerEntityStateCompositionTests`.
5. Ассеты Spin/Thrust/AttackSet и правка prefab через Unity CLI; `PlayerPrefabTests`, `PlayerAttackShapeCoverageTests`.
6. Debug-индикатор, PlayMode-тесты, сценарии playtest, самопроверка.

## Acceptance

Статус: `agent_passed`; это не принятие разработчиком.

Самопроверка по требованиям:

| RQ / AC | Где закрыто |
| --- | --- |
| RQ-008 (три атаки: квадрат 45°, круг вокруг себя, узкий длинный укол; общие правила фаз, попаданий, урона) | Профили Sword/Spin/Thrust, формы `CombatShapeSettings`; общий probe и фазы без правок; EditMode матрица охвата, PlayMode AC-010 |
| RQ-014 (один слот и одна команда; начальная атака + две альтернативы; выбор отображается и независим; замена во время атаки запрещена и не меняет выполнение; без наград/прогрессии/экипировки) | Цепочки 1, 5, 6; `[Networked] byte` на корне каждого игрока; гейт `CanChange` и привязка к `ActionId`; debug-индикатор; N1–N5 |
| AC-010 (каждый игрок выбирает и исполняет все три; зона соответствует типу; выбор виден и независим; замена во время атаки не меняет выполнение) | PlayMode AC-010 (три атаки, зона, замена), N1–N3; визуал клипов — FEAT-013 |
| AC-015, часть «выбор атак индивидуален» | N1, N2, N5; остальное AC-015 — FEAT-018 |
| RQ-002, RQ-001 (для новых атак) | Фазы/буфер/цепочка FEAT-004 без правок; PlayMode «цепочка», «один слот команды» |
| `NETWORK_STANDARD` | Намерение — `NetworkButtons` с фронтом из `[Networked] PreviousButtons`; решение Host в `NetworkTick`; состояние `[Networked]`; нет RPC и плоского состояния; сетевая раскладка меняется — одна сборка |

Не закрыто здесь по плану: анимации и следы атак (FEAT-013), hitstun как причина смены (FEAT-011), сброс выбора при Restart (FEAT-016), финальный баланс, полноценный UI выбора (нет дизайна).
