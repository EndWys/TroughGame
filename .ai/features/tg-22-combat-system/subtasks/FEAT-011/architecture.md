# FEAT-011 — Реакции на попадание: hitstun, hitstop и обратная связь

Статус: `agent_passed` (Automatic, класс XL, MS-03; это не первая архитектура milestone, поэтому остановки на принятие разработчиком нет). Всё ниже — предложение до реализации, код и ассеты не менялись и не проверялись. Открытые вопросы, меняющие поведение, владение, сетевую авторитетность или контракты, отсутствуют; выборы агента перечислены в разделе «Decisions and Open Questions».

## Subtask and Scope

- **Часть 1 — hitstun.** Принятый Host урон оглушает цель: движение и действия блокируются, текущая атака/рывок/уклонение прерываются (`Exit` очищает так же, как при смерти). Отдельный параметр существа (защитный интервал) определяет, когда возможен следующий hitstun; отсчёт — от начала наложенного hitstun; урон защита не отменяет, стан повторным попаданием внутри интервала не продлевается; буфер ввода не продлевается.
- **Часть 2 — hitstop и обратная связь** (в старых документах FEAT-012). На подтверждённом попадании анимация атакующего останавливается на настраиваемое время (gameplay-время не меняется), цель кратко белеет и трясётся. Подтверждённое попадание — Host-событие в сетевом состоянии (счётчик); показ идемпотентен на каждом пире; поздний вход не воспроизводит старые события. Без отталкивания и звука.
- **Покрытие:** RQ-005, RQ-006; AC-008, AC-009; AC-013 только в части «реакции» (placeholder-клипы реакции и смерти — FEAT-013, см. «Decisions»). Связанные: RQ-004/AC-005 (урон не отменяется защитой), RQ-013/AC-015 (согласованность Host/клиент; полный прогон — FEAT-018).
- **Не входит:** клипы реакции/смерти и атак (FEAT-013), HP над персонажами (FEAT-015), сброс реакций при Restart (FEAT-016 вызывает готовый сброс, см. «Dependencies»), массовый сценарий (FEAT-018), звук, отталкивание, защищённые действия (RQ-005: их сейчас нет, поэтому hitstun прерывает любое действие).
- **Опирается на уже сделанное (код на ветке, проверено чтением):** `CombatHealthComponent.TryApplyDamage` — единственная точка принятого урона (проверки Host, жив, неуязвимость); `CombatHurtboxComponent` → `CombatHealthComponent`; `CombatHitProbeComponent` с реестром «одна цель за выполнение»; `PlayerEntityStateMachine`/`EnemyEntityStateMachine` (`BeforeStateUpdate` уже обрабатывает смерть); `PlayerAttackState`, `PlayerDodgeState`, `EnemyAttackState`, `EnemyDashState` с очисткой в `Exit`; `EnemyEntityStateUtility.IsActionInProgress`; `InputBufferController`; `PlayerMediatorComponent`; debug-визуализация (`CombatHitFlashDebugData`).

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Принятый урон | HP уменьшается, ничего больше | HP уменьшается; цель получает «событие полученного попадания»; если защита не идёт и удар не смертельный — hitstun |
| Hitstun цели | Нет | Состояние `Hitstun` (игрок, оба врага): скорость 0, действия и AI-решения не исполняются; текущие Attack/Dash/Dodge прерываются через `Exit`; через `HitstunSeconds` → `Idle` |
| Защитный интервал | Нет | `HitstunProtectionSeconds` от тика наложения hitstun. Попадание внутри интервала: урон есть, событие полученного попадания есть, новый hitstun не накладывается и текущий не продлевается. После интервала следующее попадание накладывает hitstun заново (таймер стана перезапускается) |
| Игрок | — | Тестово: стан 0,25 с, защита 1,0 с (60 тиков > стана 15): толпа не лочит — не менее 0,75 с доступных действий каждую секунду |
| Враги (оба вида) | — | Тестово: стан 0,40 с, защита 0,20 с (меньше стана): при ударах чаще раза в 0,2 с враг остаётся в стане непрерывно (слабый враг) |
| Смертельный удар | Dead | Dead; событие полученного попадания есть (вспышка), hitstun не накладывается |
| Уклонение | Урон не проходит в Active | Отклонённый урон (неуязвимость, смерть, friendly fire) не событие: ни вспышки, ни hitstop, ни стана. Попадание в Preparation/Recovery Dodge — принятый урон: Dodge прерывается hitstun (`Exit` снимает отложенную неуязвимость) |
| Буфер ввода игрока | Срок 0,15 с, не продлевается | Без изменений: ввод в стане продолжает собираться и в буфер попадает как обычно, срок не продлевается и буфер не очищается; команда, чей срок не истёк к концу стана, исполнится из `Idle` |
| Выбор атаки (FEAT-009) | Разрешён кроме Attack/Dead | Без изменений: в `Hitstun` разрешён (выбор — не действие) |
| Hitstop | Нет | Подтверждённое попадание атакующего даёт ему «событие подтверждённого попадания»: на каждом пире на `HitstopSeconds` (тест 0,08 с) `Animator.speed = 0` у визуала атакующего. Фазы, таймеры, hitbox и урон не затрагиваются |
| Flash/shake цели | Нет (только debug-подсветка hurtbox) | На событие полученного попадания: белая вспышка (0,12 с, убывает) и тряска визуала (0,15 с, амплитуда 0,04, 40 Гц, затухает), затем визуал точно возвращается в исходные цвет и позицию |
| Повтор/поздний вход | — | То же значение счётчика повторно не даёт эффекта; пир, вошедший позже, берёт текущие значения как точку отсчёта и старых событий не показывает |

Квантование на 60 Гц (`dt = 1/60`): 0,25→15, 1,0→60, 0,40→24, 0,20→12 тиков. Hitstun, наложенный в тик T, длится `D` тиков от T; цель входит в `Hitstun` в тик T или T+1 (порядок тиков между сущностями не определён), поэтому наблюдаемая длительность состояния `D−1..D` тиков.

## Key Execution Chains

1. **Попадание → принятый урон (Host, тик атакующего).** `CombatHitProbeComponent.OnNetworkTick` → `target.TryApplyDamage(damage)` → `CombatHurtboxComponent` → `CombatHealthComponent.TryApplyDamage`: проверки (не мёртв, не неуязвим) → запись HP → `ICombatHitReaction.RegisterReceivedHit(isLethal)` на цели. Это единственная точка «подтверждённого попадания по цели»; отклонённый урон до неё не доходит.
2. **Решение о hitstun (Host, внутри цепочки 1).** `CombatHitReactionComponent.RegisterReceivedHit`: `ReceivedHitId++`; если удар не смертельный и защитный таймер не идёт (нет или `Expired`) — `HitstunTimer = now + HitstunTicks`, `ProtectionTimer = now + ProtectionTicks` (оба от одного тика — начало наложенного hitstun); модель целиком записывается на корень цели (`[Networked]`).
3. **Подтверждение у атакующего (Host).** После цикла по целям probe: если хотя бы одна цель приняла урон в этом тике — один вызов `ICombatHitReaction.RegisterConfirmedHit()` на атакующем: `ConfirmedHitId++` (одно событие hitstop за тик атакующего, даже если принято два попадания).
4. **Вход в Hitstun (ESM цели, Host и предсказывающий клиент).** `BeforeStateUpdate`: смерть первой; иначе `IsHitstunActive` (`HitstunTimer` идёт и не `Expired`) и состояние не Hitstun/Dead → `ChangeState(Hitstun)`. `Exit` прежнего состояния чистит: Attack (`EndCombatAction`, таймер, разблокировка буфера), Dodge (`ClearInvulnerability`, разблокировка), Enemy Attack (`EndCombatAction`, `EndAttackTimeline`), Enemy Dash (`StopDash`, `EndCombatAction`, `EndAttackTimeline`). Дальше `UpdateStates` в тот же тик вызывает `Hitstun.Tick`.
5. **Стан и выход.** `Hitstun.Tick`: скорость 0; пока `IsHitstunActive` — остаётся; иначе игрок → `Idle`, враг → `Idle` (AI решает со следующего тика: в `Hitstun` `IsActionInProgress` держит ввод пустым). Новый hitstun после окончания защиты просто перезаписывает таймер — состояние продлевается без повторного входа. Hitbox прерванной атаки не бьёт: `TryGetActiveAttack` требует состояния Attack/Dash.
6. **Прокси и клиенты.** `HitstunTimer`, состояние и счётчики приходят `[Networked]`. Игрок-владелец (предсказание) и Host вычисляют вход в стан одним кодом из сетевых значений, в том числе при ресимуляции; прокси просто показывают `CurrentState`.
7. **Показ (Render, каждый пир).** `CombatHitFeedbackComponent.OnClientRender`: изменение `ReceivedHitId` относительно локально запомненного (первая проверка — только точка отсчёта) запускает flash/shake; изменение `ConfirmedHitId` — hitstop (`Animator.speed = 0` на `HitstopSeconds`, перезапуск при новом событии); затем продвижение таймеров по `Time.deltaTime`, запись `MaterialPropertyBlock._FlashAmount` и `localPosition` визуала; по окончании — восстановление исходных значений.
8. **Поздний вход.** Вошедший клиент получает корни сущностей с текущими счётчиками; первый `ClientRender` фиксирует их как отправную точку без эффекта; состояние стана приходит как обычное состояние; следующее новое событие показывается.

## Entities

Пути: `GC` = `Assets/ProjectCore/Contexts/GameCore/Features/Combat`, `TP` = `Assets/ProjectCore/Contexts/TechnicalPrototype/Features`. Hitstun и обратная связь — общая механика боя, поэтому логика и контракты в `GC` (GameCore), контекст-специфичные состояния — в `TechnicalPrototype/Player|Enemy`.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `CombatHitReactionStateModel : INetworkStruct` (`GC/Scripts/DataHolders/Models`) | new | `TickTimer HitstunTimer`, `TickTimer ProtectionTimer`, `uint ReceivedHitId`, `uint ConfirmedHitId`. Счётчики только растут и не сбрасываются | GameCore Combat; `[Networked]` на корне |
| `ICombatHitReactionAccessor` (`GC/Scripts/Abstract`) | new | `CombatHitReactionStateModel CombatHitReaction { get; }`, `bool IsHitstunActive { get; }`, `int HitstunRemainingTicks { get; }` | реализует корень; читают ESM, feedback, debug |
| `ICombatHitReactionMutator` (Abstract) | new | `: Accessor`; `void SetCombatHitReaction(CombatHitReactionStateModel state)` — запись модели целиком (как `ICombatHealthMutator.SetCombatHealth`) | реализует корень; пишет только `CombatHitReactionComponent` |
| `ICombatHitReaction` (Abstract) | new | `void RegisterReceivedHit(bool isLethal)` (роль цели), `void RegisterConfirmedHit()` (роль атакующего). Узкий вход для health и probe | реализует `CombatHitReactionComponent` |
| `CombatHitReactionComponent : BaseNetworkEntityComponent, ICombatHitReaction` (`GC/Scripts/Components`) | new | Host-решение: счётчики, hitstun, защитный интервал (цепочка 2–3). Без `OnNetworkTick`. Серилизованный `CombatHitReactionConfig`; в `OnInitialize` валидирует и компилирует тики (`Runner.DeltaTime`). Вне Host (`!Runner.IsServer \|\| !HasStateAuthority`) и вне `IsComponentAvailable` ничего не пишет | GameCore Combat |
| `CombatHitReactionConfig : ScriptableObject` (`GC/Scripts/DataHolders/Configs`) | new | `_hitstunSeconds` (>0), `_hitstunProtectionSeconds` (≥0; 0 = защиты нет). Геймплейные параметры существа | GameCore Combat; `CreateAssetMenu` `SO/GameCore/Combat/HitReaction` |
| `CombatHitReactionTimingData` (`GC/Scripts/DataHolders/Data`) | new | `readonly struct`: `HitstunTicks`, `ProtectionTicks` | GameCore Combat |
| `CombatHitReactionValidation` + `CombatHitReactionErrors` (`GC/Scripts/Static/Validation`, `.../Errors`) | new | `CompileTiming(config, tickDeltaSeconds)` → `CombatHitReactionTimingData` (ceil, как `ActionTimingValidation`); отклоняет NaN/inf/отрицательные, `HitstunSeconds <= 0` | GameCore Combat; тестируется в EditMode |
| `CombatHitFeedbackComponent : BaseNetworkEntityComponent` (`GC/Scripts/Components`) | new | Render-only (`OnClientRender`, цепочка 7): flash, shake, hitstop. Сериализованные ссылки: `_flashRenderer` (SpriteRenderer), `_shakeTarget` (Transform), `_animator` (Animator, может быть пустым — у врагов анимации нет до FEAT-013), `_config`. Публично для тестов и playtest (read-only): `FlashAmount`, `ShakeOffset`, `IsHitstopActive`, `ReceivedFeedbackCount`, `HitstopFeedbackCount`. Читает только `ICombatHitReactionAccessor`; ничего не пишет в сеть | GameCore Combat |
| `CombatHitFeedbackConfig : ScriptableObject` (Configs) | new | `_hitstopSeconds` (≥0; 0 = выкл., роль атакующего), `_flashSeconds`, `_shakeSeconds` (≥0), `_shakeAmplitude` (≥0, мировые единицы), `_shakeFrequencyHz` (>0). Презентационные параметры | GameCore Combat; `SO/GameCore/Combat/HitFeedback` |
| `CombatHitEventUtility` (`GC/Scripts/Static/Utilities`) | new | `bool Consume(uint current, ref bool hasBaseline, ref uint lastSeen)`: первый вызов — точка отсчёта (false), далее true ровно при `current != lastSeen` (одно срабатывание на любой скачок). Идемпотентность и «без повтора при позднем входе» — чистая логика под EditMode | GameCore Combat |
| `CombatHitFeedbackUtility` (Utilities) | new | `FlashAmount(elapsed, duration)` (1→0 линейно), `ShakeOffset(elapsed, duration, amplitude, frequencyHz)` (детерминированная синусоида, затухание, ноль в конце) | GameCore Combat |
| `CombatHealthComponent` | change | `Construct` + `ICombatHitReaction`; в `TryApplyDamage` после записи HP — `_hitReaction.RegisterReceivedHit(health == 0)` | GameCore Combat |
| `CombatHitProbeComponent` | change | `Construct` + `ICombatHitReaction`; локальный `bool confirmed` в цикле целей, после цикла — `RegisterConfirmedHit()`. Остальное (реестр, `IsForward`) без изменений | GameCore Combat |
| `CombatHitFlashDebugData` | change | `Update(uint receivedHitId)` вместо `Update(int health)`: debug-подсветка hurtbox совпадает с реальным событием (в том числе у клиентов), а не с «HP упало» | GameCore Combat; debug-only |
| `PlayerEntityState` / `EnemyEntityState` (Enums) | change | `Hitstun = 5` в конец обоих (Player: Idle..Dead=4; Enemy: Idle, Locomotion, Dash, Dead, Attack=4) | сетевая раскладка |
| `PlayerHitstunState` (`TP/Player/Scripts/Components/States`) | new | `Enter`/`Tick`: `IMovementBodyVelocityMutator.Velocity = 0`; `Tick` → `IsHitstunActive ? Hitstun : Idle`; нет процессоров, нет ссылок на буфер. `Exit` пуст | Player |
| `EnemyHitstunState` (`TP/Enemy/Scripts/Components/States`) | new | То же для врага | Enemy |
| `PlayerEntityStateMachine` | change | `[SerializeField] PlayerHitstunState`; запись в `CreateStatesDictionary`; `Construct` + `ICombatHitReactionAccessor`; `BeforeStateUpdate`: смерть → иначе вход в Hitstun; выбор атаки читает состояние после возможной смены | Player |
| `EnemyEntityStateMachine` | change | То же: `[SerializeField] EnemyHitstunState`, вход в Hitstun | Enemy |
| `EnemyEntityStateUtility.IsActionInProgress` | change | + `Hitstun`: AI-ввод пуст и решений нет, пока враг оглушён | Enemy |
| `PlayerNetworkEntityComponent`, `EnemyNetworkEntityComponent` (корни) | change | `[Networked] public CombatHitReactionStateModel CombatHitReaction { get; private set; }`, `SetCombatHitReaction`, `IsHitstunActive`/`HitstunRemainingTicks` (`TickTimer.IsRunning && !Expired(Runner)`); реализуют `ICombatHitReactionMutator` (привязывается существующим `BindInterfacesTo`); новое поле компонента реакции — в `CreateComponents` **перед** health; поле feedback-компонента — после health/hurtbox | Player / Enemy |
| `PlayerNetworkEntityInstaller`, `EnemyNetworkEntityInstaller` | change | `[SerializeField] CombatHitReactionComponent`; `Container.Bind<ICombatHitReaction>().FromInstance(...).AsSingle()` (как `ICombatActiveAttackAccessor`) | Player / Enemy |
| `PlayerMediatorComponent` | change | `case PlayerEntityState.Hitstun:` → `PlayIdle()` вместе с Attack/Dead. **Обязательно:** сейчас `default` бросает `ArgumentOutOfRangeException`, новое значение enum без ветки сломает презентацию | Player |
| `PlayerDebugVisualizationComponent`, `EnemyDebugVisualizationComponent` | change | Канал `Player/Reaction` / `Enemy/Reaction`: `Hitstun Active`, `Hitstun Ticks Left`, `Protection Active`, `Received Hit Id`, `Confirmed Hit Id`, плюс значения feedback (`Flash`, `Hitstop`). Hurtbox подсвечивается по `Consume`/счётчику, а не по HP | Player / Enemy |

### Prefabs

Prefab YAML не правится текстом; изменения через Unity CLI (`--project-path D:/Repositories/TroughGame`), по одному prefab, с проверкой сохранения GUID.

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Player_NetworkEntity` | change | На корень: `CombatHitReactionComponent`, `CombatHitFeedbackComponent`; в `PlayerNetworkEntityComponent` — два новых поля; в installer — поле реакции; в `PlayerEntityStateMachine` — `PlayerHitstunState` (новый компонент на объекте состояний рядом с `PlayerDeadState`). Feedback: `_flashRenderer` = SpriteRenderer `Visual`, `_shakeTarget` = Transform `Visual`, `_animator` = Animator `Visual`. SpriteRenderer `Visual` получает `Material_Combat_HitFlash` вместо `Sprite-Lit-Default` | `Config_TechnicalPrototype_Player_HitReaction`, `..._Player_HitFeedback` |
| `Prefab_Enemy_NetworkEntity` | change | То же для врага; `_animator` пуст. `Prefab_Enemy_Dash_NetworkEntity` — вариант: новые компоненты и поля наследуются из базового prefab (вариант переопределяет только `_abilityComponents`); конфиги Dash Enemy задаются переопределением ссылок на конфиги | `..._Enemy_HitReaction`, `..._Enemy_HitFeedback`; Dash: `..._DashEnemy_*` |

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `Config_TechnicalPrototype_Player_HitReaction` | new | `HitstunSeconds 0.25`, `HitstunProtectionSeconds 1.0` (защита длиннее стана — условие AC-008 «не стан-лок толпой») |
| `Config_TechnicalPrototype_Enemy_HitReaction`, `Config_TechnicalPrototype_DashEnemy_HitReaction` | new | `HitstunSeconds 0.40`, `HitstunProtectionSeconds 0.20` (защита короче стана — слабый враг может стоять в стане постоянно) |
| `Config_TechnicalPrototype_Player_HitFeedback`, `..._Enemy_HitFeedback`, `..._DashEnemy_HitFeedback` | new | `HitstopSeconds 0.08`, `FlashSeconds 0.12`, `ShakeSeconds 0.15`, `ShakeAmplitude 0.04`, `ShakeFrequencyHz 40` (тестовые значения, настраиваются) |
| `Shader_Combat_HitFlash` (`GC/Assets/Shaders`) | new | Прозрачный спрайтовый шейдер с одним проходом `LightMode = "UniversalForward"` (текущий renderer — `UniversalRenderer`, не 2D; Light2D в проекте нет), выведенный из `Sprite-Lit-Default` пакета URP 17.3 (те же `_MainTex`, `_RendererColor`, цвет вершин): итог `lerp(texture * vertexColor, float4(white, alpha), _FlashAmount)` с сохранением альфы. Свойство `_FlashAmount` (0..1) |
| `Material_Combat_HitFlash` (`GC/Assets/Materials`) | new | Материал на этом шейдере; `_FlashAmount = 0` в покое |

Папки `GC/Assets/Shaders` и `GC/Assets/Materials` новые: `CONVENTIONS` перечисляет `Materials`, но не `Shaders`; тип ресурса «шейдер» добавляется по аналогии (`Shader_<Feature>_<Purpose>`), валидатор архитектуры проверяет скрипты и не затрагивает ассеты. Конфиги — `TP/Player/Assets/Configs` и `TP/Enemy/Assets/Configs`, по образцу `Config_TechnicalPrototype_*_Health`; создаются через Unity CLI, `.meta` пишет Unity. Тесты ассетов в EditMode фиксируют значения.

## Key Code or Pseudocode

Наброски, не готовая реализация.

**Решение о hitstun** (единственное место, где живёт правило защитного интервала):

```csharp
// CombatHitReactionComponent (Host only)
public void RegisterReceivedHit(bool isLethal)
{
    if (!IsComponentAvailable || !HasHostAuthority) return;
    NetworkRunner runner = ParentNetworkBehaviour.Runner;
    CombatHitReactionStateModel state = _state.CombatHitReaction;

    state.ReceivedHitId++;                                   // событие «принятое попадание»
    bool protectionOver = !state.ProtectionTimer.IsRunning || state.ProtectionTimer.Expired(runner);
    if (!isLethal && protectionOver)
    {
        // Оба таймера стартуют в одном тике: интервал защиты считается от начала hitstun.
        state.HitstunTimer = TickTimer.CreateFromTicks(runner, _timing.HitstunTicks);
        state.ProtectionTimer = _timing.ProtectionTicks > 0
            ? TickTimer.CreateFromTicks(runner, _timing.ProtectionTicks) : TickTimer.None;
    }
    _state.SetCombatHitReaction(state);                      // модель целиком
}
```

Попадание внутри защиты меняет только счётчик: урон уже записан health, таймеры не тронуты — стан не продлевается и «следующая возможность» остаётся привязанной к началу предыдущего эффекта.

**Вход и выход состояния** (ESM; игрок, враг аналогично). Правило выводится из `[Networked]` каждый тик, флагов в полях нет:

```csharp
protected override void BeforeStateUpdate(PlayerEntityPayload payload)
{
    PlayerEntityState state = _stateData.CurrentState;
    if (_health.IsDead && state != PlayerEntityState.Dead)
        ChangeState(PlayerEntityState.Dead);
    else if (_hitReaction.IsHitstunActive && state != PlayerEntityState.Hitstun && state != PlayerEntityState.Dead)
        ChangeState(PlayerEntityState.Hitstun);     // Exit(Attack/Dodge) чистит действие, как при смерти
    /* выбор атаки — как сейчас, по актуальному _stateData.CurrentState */
}

// PlayerHitstunState
public override PlayerEntityState Tick(PlayerEntityPayload payload)
{
    _body.Velocity = Vector2.zero;
    return _reaction.IsHitstunActive ? PlayerEntityState.Hitstun : PlayerEntityState.Idle;
}
```

Hitstun-состояние не обращается к `IInputBufferController`: буфер не очищается и не продлевается (срок — сетевой `TickTimer`, считается дальше), ввод в нём продолжает собираться `PlayerInputSourceComponent` как обычно.

**Подтверждённое попадание у атакующего** (probe):

```csharp
bool confirmed = false;
for (int i = 0; i < _candidates.Count; i++)
{
    ICombatHurtbox target = _candidates[i];
    if (!_hitTargets.Contains(target.TargetId) && target.TryApplyDamage(damage))
    {
        _hitTargets.Add(target.TargetId);
        confirmed = true;
    }
}
if (confirmed) _hitReaction.RegisterConfirmedHit();   // одно событие hitstop за тик
```

**Идемпотентный показ** (Render):

```csharp
protected override void OnClientRender()
{
    CombatHitReactionStateModel s = _reaction.CombatHitReaction;
    if (CombatHitEventUtility.Consume(s.ReceivedHitId, ref _receivedBaseline, ref _lastReceivedId))
    { _flashElapsed = _shakeElapsed = 0f; ReceivedFeedbackCount++; }
    if (CombatHitEventUtility.Consume(s.ConfirmedHitId, ref _confirmedBaseline, ref _lastConfirmedId))
    { _hitstopElapsed = 0f; HitstopFeedbackCount++; }
    Advance(Time.deltaTime);          // flash/shake/hitstop по таймерам Render; Animator.speed = 0 пока идёт hitstop
}
```

`Consume` возвращает true при любом изменении значения, поэтому скачок счётчика на несколько единиц между снимками даёт одну реакцию; повторная обработка того же значения — ни одной. Поля `_…Baseline`, `_last…`, `_…Elapsed` — локальное состояние презентации (не симуляция), сбрасываются в `OnResetLocalRuntime` вместе с восстановлением `Animator.speed`, `localPosition` и `_FlashAmount = 0`.

**Контракт для FEAT-013 (не реализуется здесь).** Hitstop реализован через `Animator.speed`, поэтому клипы, которыми управляет Animator (в том числе по состоянию/фазе через параметры), остановятся автоматически; код, который будет выставлять кадр напрямую по тикам симуляции, обязан учитывать `IsHitstopActive`. Gameplay-тайминги не зависят от hitstop.

## Dependencies on Other Systems and Features

- **FEAT-006 (hit probe, health, hurtbox):** точки интеграции — `TryApplyDamage` (цель) и цикл целей probe (атакующий). Контракты `ICombatHurtbox`, `ICombatActiveAttackAccessor` не меняются; `TryApplyDamage(byte)` остаётся прежней сигнатурой (атакующий в событии не нужен: hitstop пишется на самом атакующем).
- **FEAT-008 (враги):** `EnemyEntityStateUtility.IsActionInProgress` расширяется `Hitstun`; прерывание Attack/Dash через `Exit` уже готово (обе очистки есть).
- **FEAT-009 (выбор атаки):** `PlayerAttackSelectionUtility.CanChange` не меняется (Hitstun разрешён) — фиксируется тестом.
- **FEAT-004:** фазы, `PlayerDodgeState.Exit` (`ClearInvulnerability`), буфер — без правок; тест покрывает прерывание Dodge.
- **Fusion 2.0.9:** `TickTimer.CreateFromTicks`, `Expired`, `[Networked]` struct; RPC и `ChangeDetector` не нужны (презентация сравнивает счётчик в `Render`).
- **Дальше используют:** FEAT-013 (клипы реакции по `CurrentState == Hitstun`; hitstop-контракт выше), FEAT-016 (Restart: сброс реакции — запись `SetCombatHitReaction(default с сохранением счётчиков)` или `TickTimer.None` обоих таймеров через уже существующий мутатор; отдельный метод не добавляется заранее), FEAT-018 (сверка `ReceivedHitId`/`ConfirmedHitId` и состояний между пирами).
- Не меняются: геометрия, реестр hurtbox, `CombatActionProfileConfig` и профили атак, input actions, `InputBufferController`.

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Принятое попадание, `ReceivedHitId` цели | Host, `TryApplyDamage` в тике атакующего (state authority цели) | `[Networked] CombatHitReaction` на корне цели; показ — `Render` по смене счётчика |
| Подтверждённое попадание, `ConfirmedHitId` атакующего | Host, probe в тике атакующего | `[Networked]` на корне атакующего; hitstop показывает `Render` каждого пира |
| Наложение hitstun и защитный интервал | Host, `CombatHitReactionComponent` (таймеры `TickTimer` в той же модели) | `[Networked]`; клиенты и предсказывающий владелец выводят вход в Hitstun из таймера сами |
| Состояние `Hitstun`, прерывание действия | ESM сущности: Host для всех; input authority предсказывает игрока тем же кодом | `CurrentState`/`CurrentEntityState` `[Networked]`; прокси не симулируется |
| Блок ввода/движения в стане | Симуляция: `Hitstun.Tick` не исполняет движение и команды | Следствие состояния |
| Flash, shake, hitstop (`Animator.speed`, цвет, смещение) | Только `Render` локально на каждом пире | Не реплицируются; выводятся из счётчиков |
| Клиент | Не пишет ни счётчики, ни таймеры (`TryApplyDamage` и `RegisterReceivedHit` проверяют Host) | — |

- **Почему счётчик в состоянии, а не RPC/параметры** (`NETWORK_STANDARD`, RPCs; `rpc-and-events.md`: «повторяемое событие: счётчик в состоянии, реакция на изменение»): hit — повторяющееся событие, RPC не получит поздний пир, а `bool` может схлопнуться в одном снимке. Новых RPC, input и спавна нет.
- **Tick/Render split:** `NetworkTick` — решение Host (счётчики, таймеры, вход/выход состояния); `Render` — только flash/shake/hitstop, ничего не пишется в сеть и не влияет на симуляцию. Hitstop не меняет `Runner`, таймеры и `TickTimer`.
- **Ресимуляция:** счётчики пишет только Host (проверка в `TryApplyDamage` и в компоненте); клиент не «предсказывает» попадание. Вход в стан выводится каждый тик из `[Networked]` таймера, поэтому откат/повтор тика даёт тот же результат; `Enter`/`Exit` изменяют только сетевое состояние и локальную скорость (идемпотентно). Одноразовых побочных эффектов в `NetworkTick` нет, `IsForward`-охраны не нужно; probe защищён `IsForward` как прежде. Задержка предсказания: владелец-клиент входит в стан после получения снимка с таймером (RTT), до этого может продолжать локально двигаться — штатное свойство предсказания, при расхождении состояние откатывается.
- **Порядок тиков между сущностями не определён:** цель входит в Hitstun в тот же тик (если тикает после атакующего) или в следующий — допуск ±1 тик, учтён в проверках.
- **Late join / Despawn:** состояние и таймеры — часть корня; счётчики — отправная точка у вошедшего, старые эффекты не воспроизводятся. `OnResetLocalRuntime` feedback-компонента восстанавливает визуал и сбрасывает локальную точку отсчёта; регистраций и подписок нет, `Despawned` ничего дополнительного не отменяет. Враг может деспавниться посреди эффекта — визуал и `Animator.speed` восстанавливаются сбросом.
- **Сетевая раскладка меняется:** `[Networked] CombatHitReactionStateModel` (два `TickTimer`, два `uint`) на корнях игрока и врага; enum `PlayerEntityState`/`EnemyEntityState` +1. Все пиры на одной сборке.
- **UI:** новых экранов нет; debug-каналы расширены. Flash белый через материал/`MaterialPropertyBlock` (`Render`-ресурс на SpriteRenderer, не UI Toolkit).

## Decisions and Open Questions

Блокирующих вопросов нет. Выборы агента (не требования, настраиваются данными или заменяются без смены контрактов):

- **Два конфига на существо.** `CombatHitReactionConfig` (геймплей: стан, защита) и `CombatHitFeedbackConfig` (презентация: hitstop, flash, shake). План допускал расширение `CombatHealthConfig` или новый конфиг; выбран разрез по ответственности: баланс и визуальные параметры правятся независимо, у `CombatHealthConfig` остаётся «здоровье». Три существа × два конфига — по образцу `*_Health`.
- **Hitstop — параметр атакующего (его `HitstopSeconds`)**, не профиля атаки и не цели: требования не различают атаки по hitstop, а добавить поле в `CombatActionProfileConfig` позже можно без смены сетевых контрактов.
- **Одно событие hitstop за тик атакующего** (а не по числу целей) и **перезапуск, а не сложение** при новом событии в окне hitstop.
- **Смертельный удар:** вспышка/тряска есть, hitstun нет — сущность и так в `Dead`.
- **Отклонённый урон (неуязвимость, смерть, friendly fire) не событие:** событие означает принятый Host урон.
- **Уклонение:** hitstun прерывает и Dodge (RQ-005: защищённых действий нет). Попадание возможно только в Preparation/Recovery Dodge — `Exit` снимает отложенную неуязвимость.
- **Выбор атаки в Hitstun разрешён** (не исполнение действия). Если разработчик решит иначе — правка в одном месте (`PlayerAttackSelectionUtility.CanChange`).
- **Защита короче стана допустима** (враг): повторный hitstun после окончания защиты перезапускает таймер и продлевает стан — это и есть «слабый враг в постоянном стане». `ProtectionTicks == 0` — защиты нет. Для игрока значение защиты > стана закрепляется тестом ассета, чтобы стан-лок толпой был невозможен конструктивно.
- **Hitstun не сбрасывает cooldown атак/рывка врага и не сбрасывает буфер игрока.**
- **Hitstop видим по-настоящему только с клипами.** Сейчас у игрока в Attack играет idle-клип (FEAT-004), у врагов аниматора нет: `Animator.speed = 0` у игрока почти незаметен, у врагов нечего останавливать. Механизм, события и наблюдаемое состояние (`IsHitstopActive`, `Animator.speed`) готовы; визуальная выразительность AC-009 «анимация атакующего показывает hitstop» и AC-013 (клипы реакции) закрываются вместе с FEAT-013 (`_animator` врага подключается там). Flash и shake видны сразу. Это ограничение явно переносится в отчёт приёмки, а не скрывается.
- **Шейдер — новый ресурс.** Белее белого `SpriteRenderer.color` сделать нельзя, поэтому нужен материал. Вывод из `Sprite-Lit-Default` и один проход `UniversalForward` сохраняют вид под текущим `UniversalRenderer`; риск — шейдер нельзя проверить без Editor, поэтому реализация сверяет рендер глазом/скриншотом и тестом ассета (`shader.isSupported`, свойство `_FlashAmount`).
- **Shake двигает `Visual` локально от запомненной базовой позиции** (клипы не анимируют позицию — проверено: `m_PositionCurves` пуст); при появлении позиционных кривых в FEAT-013 компонент нужно перевести на отдельный родительский объект.
- **`CombatHitFlashDebugData` переводится на счётчик**, чтобы debug-подсветка hurtbox (замечание CASE-017) показывала то же событие, что и реальная обратная связь.
- **Риск:** `ICombatHitReaction` становится обязательной зависимостью health и probe — нужно обновить prefab и тестовые fixture. **Риск:** правки двух prefab, installer и ESM через Unity CLI. **Риск:** `PlayerMediatorComponent` бросает на неизвестном значении enum — ветка Hitstun обязательна (тест). **Риск:** `Time.deltaTime` в Render делает PlayMode-проверку hitstop/flash по кадрам чувствительной к FPS редактора — окна проверяются как «активно в течение окна и неактивно после запаса», точные длительности — в EditMode по `CombatHitFeedbackUtility`.

## Planned Verification

Тесты запускаются на этапе реализации; здесь только план.

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `CombatHitReactionValidationTests` (GameCore) | Тики при 60 Гц: 0,25→15, 1,0→60, 0,40→24, 0,20→12; защита 0 → 0 тиков; отклонены `HitstunSeconds ≤ 0`, отрицательные/NaN/inf, пустой конфиг; feedback-параметры: `ShakeFrequencyHz ≤ 0` при `ShakeSeconds > 0` |
| `CombatHitEventUtilityTests` (GameCore) | Первый вызов — только точка отсчёта (false) при любом значении (поздний вход не воспроизводит); то же значение — false; +1 — true один раз; скачок на 5 — true один раз; повторная доставка того же значения — false; после сброса точки отсчёта снова без эффекта |
| `CombatHitFeedbackUtilityTests` (GameCore) | `FlashAmount` 1→0 монотонно, 0 при `elapsed ≥ duration` и `duration == 0`; `ShakeOffset` детерминирован (одинаковый ввод — одинаковый результат), ограничен амплитудой, ноль в конце окна |
| `PlayerEntityStateCompositionTests` (расширить; fake `ICombatHitReactionAccessor`) | `IsHitstunActive` в Idle/Locomotion/Dodge/Attack → `Hitstun`; Exit(Attack) вызвал `EndCombatAction`/остановку таймера/разблокировку буфера, Exit(Dodge) — `ClearInvulnerability`; смерть приоритетнее Hitstun; `Hitstun.Tick` держит состояние и скорость 0 пока активен, затем → `Idle`; `IInputBufferController` не вызывается стейтом (буфер не очищается и не продлевается); `CycleAttackPressed` в Hitstun меняет слот; `TryGetActiveAttack` в Hitstun — false |
| `EnemyEntityStateCompositionTests` / `EnemyAttackStateCompositionTests` (расширить) | Hitstun из Idle/Locomotion/Attack/Dash; `Exit(Dash)` — `StopDash`, `EndCombatAction`, `EndAttackTimeline`; `EnemyEntityStateUtility.IsActionInProgress(Hitstun)`; `TryGetActiveAttack` — false; смерть приоритетнее |
| `PlayerPrefabTests`, `EnemyPrefabTests` (расширить) | Оба prefab: `CombatHitReactionComponent` и `CombatHitFeedbackComponent` на корне и в `CreateComponents` (реакция перед health); поля корня, installer и ESM заданы; feedback-ссылки на `Visual` (у врага `_animator` пуст); материал `Material_Combat_HitFlash` на SpriteRenderer; ссылки на конфиги |
| `HitReactionConfigTests` (TechnicalPrototype) | Конфиги валидны; **игрок: `HitstunProtectionTicks > HitstunTicks`** (AC-008: стан-лок невозможен); враги: значения заданы (защита ≤ стан — слабый враг, как проектный ориентир теста); `Material_Combat_HitFlash` загружается, шейдер поддерживается и имеет `_FlashAmount` |

### PlayMode (`Template/Tests/Play/CombatHitReactionPlayModeTests.cs`, Solo, тик-драйвер и `ScriptedInputReader` по образцу `CombatDamagePlayModeTests`; AI врагов при необходимости `Disabled` через `IEnemyBehaviourStateMutator`; точный урон по тикам — прямым `CombatHealthComponent.TryApplyDamage` на Host, сквозной случай — реальной атакой врага)

| AC | Ожидаемое |
| --- | --- |
| AC-008 (стан и прерывание) | Игрок в Preparation/Active атаки получает урон: `CurrentState == Hitstun`, `CombatAction.ActionId == 0`, скорость 0, `HasHitbox == false`; ввод движения в стане не двигает; через ≈`HitstunTicks` (±1) → `Idle`, ввод снова двигает. Те же проверки для Dodge (Preparation/Recovery; в Active — урона и стана нет) и для Enemy в Attack и в Dash (`DashActionTimer` остановлен, позиция стоит) |
| AC-008 (защита) | Игрок: удар в тик T → стан; второй удар в T+3 → HP уменьшилось, `HitstunTimer.TargetTick` не изменился, `ReceivedHitId` +1, стан не продлён; удар в T+30 (стан кончился, защита идёт) → только урон, состояние остаётся `Idle`; удар в T+60 → новый стан. Толпа: 4 удара по одному за 5 тиков → один стан длиной `HitstunTicks`, HP −4·урон. Враг (защита 12 < стан 24): удары каждые 15 тиков 5 раз → из `Hitstun` не выходит, после последнего удара выходит через ≈24 тика |
| AC-008 (смерть, буфер) | Смертельный удар → `Dead`, `HitstunTimer` не наложен, `ReceivedHitId` +1. Буфер: команда Attack, нажатая в тике попадания, к окончанию стана (15 > 9) просрочена и не исполняется; нажатая на 10-м тике стана — исполняется сразу после стана; `BufferedCommandTimer.TargetTick` у команды не изменяется; в стане сохраняется «одна последняя команда» |
| AC-009 (событие) | Принятое попадание: `ReceivedHitId` цели +1 на попадание, `ConfirmedHitId` атакующего +1 один раз за тик даже при двух целях; отклонённое (Dodge Active, мёртвая цель, friendly fire) и повторное в том же выполнении не меняют счётчики; `Animator.speed` не меняется для цели |
| AC-009 (показ) | У цели `FlashAmount > 0` и ненулевой `ShakeOffset` после события, затем 0, `Visual.localPosition` равен базовому; у атакующего-игрока `IsHitstopActive` и `Animator.speed == 0` в окне, затем возвращается 1; повторные `ClientRender()` с тем же значением `ReceivedFeedbackCount`/`HitstopFeedbackCount` не увеличивают; новое событие в окне перезапускает окно. Gameplay-время не затронуто: число тиков атаки (`Attack` = 36/45/39 по профилю) и фазы одинаковы с hitstop и без него |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`, `ideal`; `poor` — на финальном milestone; номера присваивает координатор; виртуальный геймпад)

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | Враг Host бьёт стоящего игрока клиента | `CurrentState` игрока клиента `Hitstun` у Host и клиента, затем `Idle`; длительность на обоих пирах `HitstunTicks` ±2; движение клиента во время стана не меняет позицию ни у кого; HP совпадает |
| N2 | Клиент в Attack получает удар врага Host | Attack→Hitstun у обоих; `CombatAction.ActionId == 0`; после стана доступны Dodge/Attack |
| N3 | Два врага бьют игрока клиента с интервалом внутри защиты | HP падает на каждый удар на обоих пирах; новый стан не наложен до конца защиты (число входов в `Hitstun` на обоих пирах одинаково и равно ожидаемому); `ReceivedHitId` игрока клиента совпадает у Host и клиента |
| N4 | Игрок Host бьёт врага; затем игрок клиента бьёт врага | Враг: `ReceivedHitId` растёт на число принятых попаданий и совпадает на пирах; у каждого пира `ReceivedFeedbackCount` врага равен приросту `ReceivedHitId` с момента точки отсчёта (без дублей); у атакующего `ConfirmedHitId` и `IsHitstopActive` наблюдаются у обоих пиров (у клиента-атакующего и у прокси на Host) |
| N5 | Late join: Host бьёт врага несколько раз, затем присоединяется/переподключается клиент | У вошедшего `ReceivedHitId` врага > 0, но `ReceivedFeedbackCount == 0` (старое не воспроизведено); следующее попадание даёт ровно +1; консоль чистая |

### Агентский playtest (Solo, I3)

Наблюдаемое: `PlayerNetworkEntityComponent.CurrentState`/`CombatHitReaction` (`HitstunTimer`, `ProtectionTimer`, `ReceivedHitId`, `ConfirmedHitId`), `IsHitstunActive`, `HitstunRemainingTicks`, `CombatAction.ActionId`, у врага `CurrentEntityState`, `DashActionTimer`; у `CombatHitFeedbackComponent` — `FlashAmount`, `ShakeOffset`, `IsHitstopActive`, `ReceivedFeedbackCount`, `HitstopFeedbackCount`, `Animator.speed`; debug-каналы `Player/Reaction`, `Enemy/Reaction`, `Combat/Hitbox`, подсветка hurtbox (`Combat/Hurtbox/Hit`) на принятое попадание. Сценарии: S1 — враг у стоящего игрока: последовательность `Idle→Hitstun→Idle` с длительностью и каждый удар −5 HP, стан не чаще раза в `ProtectionTicks`; S2 — 4 врага вокруг игрока: число станов за секунду ≤ 1, между ними действия доступны (Dodge/Attack проходят); S3 — игрок бьёт врага: враг в стане непрерывно, пока удары чаще 12 тиков; прерванная атака/рывок врага; S4 — вспышка/тряска/hitstop (счётчики, `FlashAmount`, `Animator.speed`). Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

## Implementation Order

Каждый шаг заканчивается компиляцией вместе с тестами.

1. Чистая логика: `CombatHitReactionConfig`, `CombatHitFeedbackConfig`, `CombatHitReactionTimingData`, `CombatHitReactionValidation`/`Errors`, `CombatHitEventUtility`, `CombatHitFeedbackUtility` + EditMode-тесты.
2. Сетевая модель и контракты: `CombatHitReactionStateModel`, `ICombatHitReaction*`, поля/реализации на корнях игрока и врага, enum `Hitstun`.
3. Host-логика: `CombatHitReactionComponent`, правки `CombatHealthComponent` и `CombatHitProbeComponent`, installers; обновление fixture и существующих PlayMode-тестов.
4. Состояния: `PlayerHitstunState`, `EnemyHitstunState`, обе ESM, `EnemyEntityStateUtility`, `PlayerMediatorComponent`; EditMode-композиция.
5. Презентация: шейдер/материал, `CombatHitFeedbackComponent`, перевод `CombatHitFlashDebugData`, debug-каналы.
6. Ассеты (шесть конфигов) и prefab (оба + Dash-вариант) через Unity CLI; `PlayerPrefabTests`, `EnemyPrefabTests`, `HitReactionConfigTests`.
7. PlayMode-тесты, сценарии агентского playtest и сетевых CASE, самопроверка.

## Acceptance

Статус: `agent_passed`; это не принятие разработчиком.

Самопроверка по требованиям:

| RQ / AC | Где закрыто |
| --- | --- |
| RQ-005, AC-008 (стан блокирует движение/действия, прерывает атаку; защита от начала стана; урон не отменяется; без продления; действия возвращаются; игрок не стан-лочится, слабый враг может) | Цепочки 1–6; `RegisterReceivedHit` (одно правило, оба таймера от одного тика); `Hitstun`-состояния + `Exit` существующих состояний; тестовые значения игрок 0,25/1,0, враги 0,40/0,20; PlayMode AC-008, EditMode `HitReactionConfigTests`, N1–N3 |
| Буфер не продлевается | `Hitstun` не обращается к буферу; PlayMode «буфер», EditMode |
| RQ-006, AC-009 (hitstop атакующего, flash/shake цели, настраиваемые длительности, завершение, идемпотентность, без отталкивания и звука) | `ConfirmedHitId`/`ReceivedHitId` + `CombatHitEventUtility`; `CombatHitFeedbackComponent`; конфиги; EditMode утилит, PlayMode «показ», N4, N5. Ограничение: визуально выраженный hitstop анимации — вместе с клипами FEAT-013 (явно отмечено) |
| AC-013 (в части реакций) | Flash/shake видны сразу; клипы реакции и смерти — FEAT-013 |
| RQ-013, AC-015 (согласованность) | `[Networked]` модель, одинаковый вывод состояния на Host/предсказывающем клиенте; N1–N5; полный прогон 1/2/4 — FEAT-018 |
| `NETWORK_STANDARD` | Решение Host в `NetworkTick`, состояние и таймеры `[Networked]`/`TickTimer`, счётчик события, `Render` только визуал, нет RPC/статиков/случайности, поздний вход реконструируется из состояния; сетевая раскладка меняется — одна сборка |
| Конвенции | Типы по категориям и суффиксам (`Config`, `Model`, `Data`, `Validation`, `Errors`, `Utility`, `Component`, `State`); интерфейсы `Accessor`/`Mutator`; контракты в `Abstract` владельца; зависимости GameCore→Player/Enemy нет (общая механика в GameCore, состояния в контексте) |

Не закрыто здесь по плану: клипы реакции/смерти/атак и визуально выраженный hitstop (FEAT-013), HP над персонажами (FEAT-015), сброс реакции при Restart (FEAT-016), массовые и сетевые прогоны 1/2/4 игроков (FEAT-018), финальный баланс.
