# FEAT-008 — Атаки врагов: короткая и рывком

Статус: `agent_passed` (Automatic, класс XL; остановка на принятие первой архитектуры MS-03 снята указанием разработчика 20.12.2026). Всё ниже — предложение до реализации.

## Subtask and Scope

- **Часть 1:** короткая фронтальная атака с круглым hitbox у обоих видов врагов (Enemy, Dash Enemy). Решение об атаке принимает AI на Host, исполняет Entity State Machine врага.
- **Часть 2** (в старых документах FEAT-010): атакующий рывок Dash Enemy. Hitbox следует за визуальной частью врага и активен на всём визуальном полёте без промежутков (DEC-002); одна цель — одно попадание за выполнение.
- **Покрытие:** RQ-003, RQ-004, RQ-009; AC-005, AC-011, AC-012 (в части врагов).
- **Не входит:** hitstun, прерывание атаки реакцией (FEAT-011), анимации и клипы атак врага (FEAT-013), Restart (FEAT-016), полоски HP (FEAT-015), массовый сценарий (FEAT-018).
- **Опирается на уже сделанное:** `CombatHitProbeComponent`, `CombatHurtboxRegistry`, `ICombatActiveAttackAccessor`, `CombatActionStateModel`, `CombatActionProfileConfig`, `CombatHealthComponent` (Team, `TryApplyDamage`), `EnemyEntityStateMachine`, `EnemyDashAbilityComponent`. Общий механизм фаз и контактов не меняется.

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Враг рядом с игроком | Стоит на дистанции 0,5, ничего не делает | Если игрок на расстоянии не более 0,9 и атака не на cooldown, начинает короткую атаку: Preparation 0,30 с, Active 0,10 с, Recovery 0,30 с. Стоит на месте всю атаку. Направление берётся в момент решения (на игрока) и не меняется |
| Урон | Враги не наносят урон | В Active hitbox (круг r=0,45, центр на 0,55 вперёд) наносит игроку 5 урона один раз за выполнение. Игрок умирает с 20-го попадания (100 HP) |
| Cooldown короткой атаки | — | 1,2 с от начала выполнения, затем следующая атака, если игрок снова в зоне |
| Dash Enemy | Рывок на 2,5 за 0,5 с сразу после решения, без урона | Рывок остаётся (дистанция, условия запуска, cooldown 10 с), но становится атакой: Preparation 0,25 с на месте (направление зафиксировано), Active 0,50 с — полёт и hitbox на каждом тике полёта, Recovery 0,50 с на месте. Урон 5, один раз за рывок на цель |
| Dash Enemy вблизи | — | Вблизи (до 0,9) бьёт короткой атакой; рывок — на дистанции 2,5 ± 0,2, как сейчас |
| Рывок упёрся в препятствие | Выход в Locomotion | Выход в Locomotion сразу, действие и hitbox заканчиваются вместе с полётом |
| Запретные состояния AI | AI во время Dash не даёт ввода | AI не даёт ввода и в Attack; мёртвый враг — AI `Disabled` (FEAT-006); цель мертва — не выбирается. Игрок в Dodge не запрещает атаку (удар пройдёт или нет по неуязвимости) |
| Смерть врага | Dead, despawn через 1 с | В любой фазе атаки смерть прерывает действие через `Exit`: нет hitbox, нет урона |

На 60 Hz (текущий `NetworkProjectConfig`): короткая атака 18/6/18 тиков (42), cooldown 72; атака рывка 15/30/30 (75), шаг полёта 5 × (1/60) = 0,083.

## Key Execution Chains

1. **Решение (AI, только Host):** `EnemyBehaviourChasingState.Tick` → если состояние сущности Dash/Attack/Dead, ввод очищается и решений нет → иначе по цепочке `BaseEnemyChaseAbilityProcessor` (сначала короткая атака, затем рывок) → первый процессор, вернувший `true`, даёт `EnemyInputData` (`IsAttackRequested`+`Direction` либо `IsDashRequested`+цель) → `EnemyInputSourceComponent`.
2. **Старт (ESM, Host):** в том же тике `EnemyEntityStateMachine` собирает payload → в Idle/Locomotion первым срабатывает переходный процессор: `EnemyAttackTransitionProcessor` (флаг атаки, cooldown, ненулевое направление) или `EnemyDashTransitionProcessor` (как раньше + профиль). Процессор сам: запускает таймер действия, `BeginCombatAction(actionId, direction)` (`ExecutionId + 1`), cooldown и возвращает `Attack` или `Dash`.
3. **Фазы:** фаза = `Evaluate(TotalTicks - остаток ActionTimer)` (как у игрока). Attack каждый тик обнуляет скорость. Dash в Preparation/Recovery обнуляет скорость, в Active вызывает существующий `DashProcessor` (скорость × направление), в конце Recovery выходит в Locomotion.
4. **Попадание:** в том же тике после `TransformMovementBodyComponent` тикает `CombatHitProbeComponent` врага (Host, forward): `ICombatActiveAttackAccessor` (ESM) отдаёт профиль только в Active → центр hitbox = `transform.position + R(Direction) * Offset` по позиции после движения этого тика → `CombatHurtboxRegistry.FillOverlapping(Enemies, shape)` → `TryApplyDamage(5)` по каждой не пораженной в этом `ExecutionId` цели (регистр — FEAT-006). Dodge Active отклоняет урон, цель не заносится в регистр.
5. **Смерть игрока от ударов:** HP 100 → 20 принятых попаданий → `Dead` (FEAT-006); враги теряют цель через `IsTargetable`.
6. **Смерть врага во время атаки:** `BeforeStateUpdate` → `ChangeState(Dead)` → `Exit` Attack/Dash: `EndCombatAction`, `StopAttack`, у Dash ещё `StopDash`. Probe при `IsDead` ничего не делает.
7. **Рывок по тикам (без промежутков):** тик T0+k, `k = elapsed`. Для `k < P` стоим. Для `P <= k < P+A` ESM ставит скорость, движение сдвигает `transform` корня (визуал — дочерний `Visual` с фиксированным смещением (0; 0,4), поэтому всегда равен корню + смещение), probe берёт позицию уже после сдвига. Hitbox активен ровно в те тики, в которые корень двигается. Следующий тик Recovery: скорость 0, hitbox нет, позиция не меняется.

## Entities

Пути от `Assets/ProjectCore/Contexts/`. `TP` = `TechnicalPrototype/Features/Enemy/Scripts`, `GC` = `GameCore/Features/Combat/Scripts`.

### Scripts and Types

| Entity | State | Role / Change | Owner / Contract |
| --- | --- | --- | --- |
| `CombatHitProbeComponent`, `CombatHurtboxRegistry`, `CombatHurtboxComponent`, `CombatHealthComponent`, `ICombatActiveAttackAccessor`, `ICombatActionMutator`, `CombatActionStateModel` (GC) | reuse | Без изменений. Probe добавляется на prefab врагов | GameCore Combat |
| `EnemyEntityState` (TP/Enums) | change | `Attack = 4` в конец (сейчас Idle=0, Locomotion=1, Dash=2, Dead=3, проверено в коде). Отдельного значения для атаки рывком нет: `Dash` и есть атака рывком; различать выполнения можно по `CombatAction.ActionId` | Enemy |
| `EnemyAttackStateModel : INetworkStruct` (TP/DataHolders/Models) | new | `TickTimer ActionTimer` (таймлайн действия), `TickTimer CooldownTimer` (cooldown короткой атаки) | Enemy |
| `IEnemyAttackStateAccessor` / `IEnemyAttackStateMutator` (TP/Abstract) | new | `ActionTimer`, `CooldownTimer`, `bool IsCooldownFinished`, `int ActionRemainingTicks`, `float TickDeltaSeconds`; `BeginAttackTimeline(int totalTicks)`, `StartAttackCooldown(int ticks)`, `EndAttackTimeline()`. Не наследует `IEntityStateTimerAccessor`, потому что на корне врага `IsStateTimerFinished` уже означает таймер рывка (`DashProcessor`) | Enemy; реализует корень |
| `IEnemyActionPhaseAccessor` (TP/Abstract) | new | `ActionPhase Phase`, `CombatActionProfileConfig ActionProfile`; реализуют `EnemyAttackState` и `EnemyDashState` | Enemy |
| `EnemyNetworkEntityComponent` | change | Реализует `ICombatActionMutator` (`[Networked] CombatActionStateModel CombatAction`, `Begin`/`End` как у игрока) и `IEnemyAttackStateMutator` (`[Networked] EnemyAttackStateModel AttackStateValue`); новое поле `CombatHitProbeComponent`, добавляется в `CreateComponents` после `_movementBodyComponent` | Enemy |
| `EnemyNetworkEntityInstaller` | change | `+ [SerializeField] EnemyEntityStateMachine`, `Container.Bind<ICombatActiveAttackAccessor>().FromInstance(_entityStateMachine)` (как у игрока). Интерфейсы корня привязывает существующий `BindInterfacesTo` | Enemy |
| `EnemyAttackState` (TP/Components/States) | new | Фазовое действие короткой атаки; реализует `IEnemyActionPhaseAccessor`; скорость 0 каждый тик; по `IsComplete` → Idle; `Exit` завершает действие. Профиль приходит от способности (`ApplyAttackProfile`) до `Init` | Enemy |
| `EnemyDashState` | change | Реализует `IEnemyActionPhaseAccessor`; `Tick` по фазам (Preparation/Recovery: скорость 0, Active: `base.Tick` → `DashProcessor`); `Exit` + `EndCombatAction`, `EndAttackTimeline`. Профиль — `ApplyAttackProfile` из ability config | Enemy |
| `EnemyAttackTransitionProcessor` (TP/Other/Processors) | new | Из Idle/Locomotion по `payload.IsAttackRequested`: проверка cooldown и направления, старт таймлайна, `BeginCombatAction`, старт cooldown, → `Attack` | Enemy |
| `EnemyDashTransitionProcessor` | change | Те же действия для рывка: `BeginAttackTimeline(timing.TotalTicks)`, `BeginCombatAction(profile.ActionId, direction)`; `StartDash(durationSeconds = timing.ActiveEndTicks × dt)` (задержка движения до конца Preparation) | Enemy |
| `EnemyShortAttackAbilityComponent` (TP/Components) | new | `IEnemyEntityStateContributor` + `IEnemyChaseAbilityContributor`: регистрирует состояние Attack, добавляет `EnemyAttackTransitionProcessor` для Idle/Locomotion, создаёт AI-процессор | Enemy |
| `EnemyShortAttackAbilityConfig` (TP/DataHolders/Configs) | new | `CombatActionProfileConfig _attackProfile`, `float _triggerDistance = 0.9`, `float _cooldownSeconds = 1.2`; `CreateChaseAbilityProcessor(...)` | Enemy |
| `EnemyShortAttackChaseAbilityProcessor` (TP/Other/Processors) | new | `BaseEnemyChaseAbilityProcessor`: цель — игрок, cooldown закончен, расстояние до цели ≤ `_triggerDistance`, ненулевое направление → `EnemyInputData(direction, isAttackRequested: true)`. Без собственного состояния (cooldown читает из сетевого аксессора) | Enemy |
| `EnemyDashAbilityConfig` | change | `+ CombatActionProfileConfig _attackProfile` (общий источник для движения и атаки рывка); публичный `AttackProfile` | Enemy |
| `EnemyDashAbilityComponent` | change | `AddEntityStates` вызывает `dashState.ApplyAttackProfile(config.AttackProfile)` и валидацию; профиль передаётся в `EnemyDashTransitionProcessor` | Enemy |
| `EnemyAttackValidation` (TP/Static/Validation) | new | `ValidateShortAttack(config, dt)`, `ValidateDashAttack(config, dt)`: см. раздел «Согласование рывка» | Enemy |
| `EnemyEntityStateUtility` (TP/Static/Utilities) | new | `bool IsActionInProgress(EnemyEntityState)` для Attack и Dash (и Dead); FEAT-011 добавит Hitstun | Enemy |
| `EnemyInputData`, `EnemyInputFrameData`, `EnemyEntityPayload` | change | `+ bool IsAttackRequested` (последний необязательный параметр конструктора, существующие вызовы остаются); `Direction` для атаки значит направление атаки | Enemy |
| `EnemyInputSourceComponent` | change | Переносит `IsAttackRequested` в кадр | Enemy |
| `EnemyEntityStateMachine` | change | Реализует `ICombatActiveAttackAccessor` (Active только если текущее состояние реализует `IEnemyActionPhaseAccessor` и его `Phase == Active`; поиск в `States` без аллокаций) и `CurrentActionPhase`; payload получает `IsAttackRequested` | Enemy |
| `EnemyBehaviourChasingState` | change | Вместо `state == Dash` — `EnemyEntityStateUtility.IsActionInProgress` (Dash, Attack, Dead): ввод очищается, решений нет | Enemy |
| `EnemyDebugVisualizationComponent` | change | Канал `Enemy/Attack`: фаза, `ActionId`, `ExecutionId`, таймер и cooldown; hitbox (`CombatShapeDebugUtility.HitboxChannel`) и `HitCount` с probe на Host, как у игрока | Enemy |

### Prefabs

Prefab YAML не правится текстом; изменения через Unity CLI (`--project-path D:/Repositories/TroughGame`), по одному prefab за раз, с проверкой сохранения GUID.

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Enemy_NetworkEntity` | change | Добавить `CombatHitProbeComponent` на корень; поле probe в `EnemyNetworkEntityComponent`; поле `_entityStateMachine` в installer; дочерний объект `ShortAttackAbility` с `EnemyShortAttackAbilityComponent` и `EnemyAttackState`; ссылки способности на состояние и конфиг; способность добавить в `_abilityComponents` | `Config_TechnicalPrototype_Enemy_ShortAttackAbility` |
| `Prefab_Enemy_Dash_NetworkEntity` | change | Вариант переопределяет массив `_abilityComponents` (сейчас size 1, только Dash): новый порядок `[ShortAttack, Dash]`. Остальное наследуется из базового prefab | `Config_TechnicalPrototype_Enemy_DashAbility` |

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `Config_TechnicalPrototype_Enemy_ShortAttack` (`CombatActionProfileConfig`) | new | `ActionId = 100`; 0,30 / 0,10 / 0,30 с; окно Recovery 0/0 (нет); hitbox: круг r=0,45, offset (0,55; 0); damage 5 |
| `Config_TechnicalPrototype_Enemy_DashAttack` (`CombatActionProfileConfig`) | new | `ActionId = 101`; 0,25 / 0,50 / 0,50 с; окно 0/0; hitbox: круг r=0,45, offset (0,20; 0); damage 5 |
| `Config_TechnicalPrototype_Enemy_ShortAttackAbility` (`EnemyShortAttackAbilityConfig`) | new | Профиль выше, `_triggerDistance` 0,9, `_cooldownSeconds` 1,2 |
| `Config_TechnicalPrototype_Enemy_DashAbility` | change | `_attackProfile` → `Config_TechnicalPrototype_Enemy_DashAttack` |

Ассеты создаются через Unity CLI, расположение — `TechnicalPrototype/Features/Enemy/Assets/Configs`. `ActionId` врагов (100, 101) отделены от идентификаторов игрока (1..3), это выбор агента: `ActionId` нужен только как ключ для презентации и отладки.

## Key Code or Pseudocode

Наброски, не готовая реализация.

**Корень врага** (поля и контракты, по образцу игрока):

```csharp
[Networked] public CombatActionStateModel CombatAction { get; private set; }
[Networked] private EnemyAttackStateModel AttackStateValue { get; set; }

public int ActionRemainingTicks => AttackStateValue.ActionTimer.TargetTick.HasValue
    ? Math.Max(0, AttackStateValue.ActionTimer.TargetTick.Value - Runner.Tick) : 0;

public void BeginAttackTimeline(int totalTicks) { /* копия, ActionTimer = CreateFromTicks(Runner, totalTicks), запись целиком */ }
```

**Короткая атака, старт** (процессор; рывок делает то же плюс `StartDash`):

```csharp
public bool Execute(EnemyEntityPayload payload, out EnemyEntityState resultState)
{
    if (!payload.IsAttackRequested || payload.Direction.sqrMagnitude <= Mathf.Epsilon
        || !_attack.IsCooldownFinished) { resultState = default; return false; }

    _attack.BeginAttackTimeline(_timing.TotalTicks);
    _attack.StartAttackCooldown(_cooldownTicks);
    _action.BeginCombatAction(_profile.ActionId, payload.Direction.normalized);
    resultState = EnemyEntityState.Attack;
    return true;
}
```

Старт в процессоре, а конец в `Exit` — тот же приём, что у существующего рывка (`StartDash` в процессоре, `StopDash` в `Exit`). `Exit` вызывает и смерть, и обычное окончание, и будущий hitstun.

**Атака рывком: движение подчинено фазам, фазы не знают про движение** (`EnemyDashState`):

```csharp
public override EnemyEntityState Tick(EnemyEntityPayload payload)
{
    ActionPhaseSnapshotData snapshot = _timing.Evaluate(ElapsedTicks);
    if (snapshot.IsComplete) return EnemyEntityState.Locomotion;
    if (snapshot.Phase != ActionPhase.Active)
    {
        _body.Velocity = Vector2.zero;           // Preparation/Recovery стоим
        return EnemyEntityState.Dash;
    }
    return base.Tick(payload);                    // существующий DashProcessor: скорость, препятствие
}
```

- `DashProcessor` не меняется: он двигает корень со скоростью `Distance / DurationSeconds` и выходит по препятствию или по таймеру рывка. Таймер рывка задаётся `ActiveEndTicks × dt` секунд: из-за округления `TickTimer.CreateFromSeconds` он закончится на тик того же значения или на один тик позже, не раньше. Позже безвредно (в Recovery процессор не вызывается), раньше сократило бы Recovery, поэтому именно такая формула.
- Active ровно равен полёту, поэтому окна без hitbox внутри полёта нет, и нет hitbox вне полёта.
- Лишних тиков нет: первый Active-тик двигает корень и в том же тике probe уже проверяет новую позицию.

**Решение для ESM по `ICombatActiveAttackAccessor`:**

```csharp
public bool TryGetActiveAttack(out CombatActionProfileConfig profile)
{
    if (States.TryGetValue(_stateData.CurrentState, out var state)
        && state is IEnemyActionPhaseAccessor action && action.Phase == ActionPhase.Active)
    { profile = action.ActionProfile; return true; }
    profile = null; return false;
}
```

**Согласование рывка** (`EnemyAttackValidation.ValidateDashAttack`, вызывается один раз при инициализации и тестом на ассеты):

```csharp
dashActiveTicks = ceil(dash.DurationSeconds / dt);
if (timing.ActiveTicks != dashActiveTicks) throw ...;            // Active == полёт
if (dash.Speed * dt > 2f * profile.Hitbox.Radius) throw ...;     // шаг не больше диаметра: круги соседних тиков перекрываются
if (profile.Hitbox.ShapeType != Circle || profile.Damage < 1) throw ...;
if (timing.HasRecoveryCancelWindow) throw ...;                   // у врага окна нет
```

Для 60 Hz: 30 = 30; шаг 0,083 ≤ 0,9.

**AI-условие** (`EnemyBehaviourChasingState.Tick`, первое после проверки настроек):

```csharp
if (EnemyEntityStateUtility.IsActionInProgress(_entityStateDataAccessor.CurrentState))
{
    _inputSource.SetInput(default);          // не принимает решений, пока идёт действие
    return EnemyBehaviourStateType.Chasing;
}
```

## Dependencies on Other Systems and Features

- **FEAT-006:** probe, реестр, урон, `IsDead`, `Dead` в ESM, `IsTargetable`. Probe реюзится без изменений: он берёт `Team` из `CombatHealthComponent` (у врагов Enemies, у игроков Players), поэтому враги не бьют врагов, а игроки не бьют игроков. Замена `ICombatActiveAttackAccessor` на привязку ESM врага — единственное, что нужно probe.
- **FEAT-002:** `EnemyDashAbilityComponent`, `IEnemyEntityStateContributor`, `IEnemyChaseAbilityContributor`, `DashProcessor`, `EnemyDashStateModel`. Контракты `StartDash/StopDash` сохраняются.
- **FEAT-004:** `ActionTimingData`, `CombatActionProfileValidation.CompileTiming`, `ExecutionId` как ключ повторного поражения.
- **FEAT-011 (далее):** hitstun добавит состояние в `EnemyEntityStateUtility.IsActionInProgress` и прервёт Attack/Dash через `Exit`; точка принятого урона — `CombatHealthComponent.TryApplyDamage`.
- **FEAT-013 (далее):** анимации по `CurrentEntityState`, `CombatAction.ActionId/ExecutionId`, фазе по тикам.
- Не меняются: `CombatFeature`, `CombatHurtboxRegistry`, `CombatShapeSettings`, геометрия, `IMovementObstacleProbe`, `EnemyTargetingService`, `EnemySteeringService`.

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Решение атаковать, направление | AI на Host (`EnemyBehaviourStateMachine`, state authority) | Не передаётся; следствие — состояние сущности |
| Состояние `Attack`/`Dash`, таймлайн, cooldown, `CombatAction` | ESM врага на Host в `NetworkTick` | `[Networked]` на корне врага (`CurrentEntityState`, `AttackStateValue`, `CombatAction`) |
| Позиция врага в рывке | Host (`TransformMovementBodyComponent`) | `NetworkTransform`, как сейчас |
| Hitbox, контакты, регистр поражённых целей | Host, probe врага (`IsServer && HasStateAuthority && IsForward`), обычные поля | Не передаются |
| Урон по игроку, HP, смерть | Host (`CombatHealthComponent`) | `CombatHealth` на корне игрока |
| Клиент | Не симулирует врагов, не решает, отображает состояние | Прокси врага: `OnChangedRender` не нужен до FEAT-013 |

- Прокси врага не симулируется; фаза/hitbox на клиенте не вычисляются. Для отладки клиента доступны `CurrentEntityState` и `CombatAction`.
- **Resimulation:** враги симулирует только Host (forward-тики), probe защищён `IsForward`. Новых one-shot эффектов, зависящих от повтора, нет. Реестр поражённых целей — обычное поле Host (как в FEAT-006), очищается в `OnResetLocalRuntime`.
- **Поздний вход/лишние проходы:** состояние атаки и таймеры — полностью `[Networked]`, поэтому вошедший посреди атаки клиент видит `Attack` и тот же `ExecutionId`.
- **Сетевая раскладка меняется:** `CombatAction` (14 байт), `EnemyAttackStateModel` (2 `TickTimer`), enum `EnemyEntityState` +1. Все пиры должны быть на одной сборке.
- **Порядок тиков:** внутри врага — AI, ESM, движение, probe (список `CreateComponents`). Между сущностями порядок не определён: цель, ещё не тикнувшая в этом тике, проверяется по позиции прошлого тика (FEAT-006); для рывка это допуск в один шаг (0,083), покрытый радиусом.
- **Cleanup:** `Exit` состояний и `OnResetLocalRuntime` probe очищают действие и реестр; despawn врага отменяет регистрацию hurtbox, как сейчас.
- **Движение-vs-визуал в коде:** `Visual` — дочерний объект корня со смещением (0; 0,4) и без собственного движения; корень двигается только `TransformMovementBodyComponent.ApplySimulation` в `NetworkTick`; `NetworkTransform` лишь интерполирует. Отдельного «визуального» пути, отличающегося от пути корня, нет, поэтому hitbox от позиции корня и есть hitbox от визуальной части. Центр визуала (корень + 0,4 по Y) в расчёт не входит: hurtbox игрока тоже берётся от корня со смещением (0; 0,2).

## Decisions and Open Questions

Блокирующих вопросов нет. Выборы агента (не требования; заметны при ручной проверке, настраиваются конфигами):

- **Кто стартует атаку:** AI формирует намерение (`IsAttackRequested` через `EnemyInputSourceComponent`), ESM исполняет через переходный процессор и проверяет cooldown. Так же устроен рывок. ESM не принимает решений об атаке, а AI не пишет состояние сущности.
- **Атака рывком = состояние `Dash`**, отдельного значения enum нет. Рывок без урона больше невозможен: профиль обязателен при инициализации.
- **Рывок получает Preparation 0,25 с** (требование RQ-001/003: каждая атака проходит фазы; валидация фаз требует положительной Preparation). Это меняет прежний рывок: теперь он начинается на 0,25 с позже решения, а сам полёт точно 30 тиков (раньше 29 из-за входа в состояние без первого Tick). Следствие: тесты рывка (`EnemyEntityStatePlayModeTests`, baseline FEAT-002) нужно обновить.
- **Числа теста:** короткая 0,30/0,10/0,30 с, r=0,45, offset 0,55, дистанция запуска 0,9, cooldown 1,2 с; рывок 0,25/0,50/0,50 с, r=0,45, offset 0,20. Урон 5, ориентир 20 попаданий — заданные факты; остальное — тестовый баланс.
- **Cooldown считается от начала выполнения** (как cooldown рывка) и валидируется не меньше длины атаки; прерывание не сбрасывает его.
- **Враг стоит на месте во всех фазах короткой атаки и не доворачивает** (по аналогии с RQ-001 для игрока); цель могла уйти за время Preparation, тогда удар промахивается.
- **Регистр поражённых целей** остаётся правилом FEAT-006: цель, уклонившаяся в Active и вышедшая из неуязвимости, может получить удар того же выполнения. Для длинного рывка (0,50 с против Dodge Active 0,20 с) это делает уклонение сквозь рывок менее надёжным; менять правило не предлагается без решения разработчика.
- **Риск:** `IMovementObstacleProbe` не видит игроков (у персонажей нет `Collider2D`), поэтому рывок проходит сквозь цель и бьёт её. Если у цели появится коллайдер, рывок упрётся и закончится раньше; hitbox при этом по-прежнему выдаст контакт во время сближения.
- **Риск:** кроме Host, hitbox нигде не рисуется (probe работает только на Host), поэтому визуальная проверка hitbox в Network-сценарии возможна на Host.

## Planned Verification

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `EnemyAttackValidationTests` | Профиль короткой и рывка: круг, damage 5, нет окна; Active рывка = тикам полёта (0,50 против 0,40 отклоняется); шаг ≤ диаметра; cooldown ≥ длительности; на разных tick rate |
| `EnemyAttackStateCompositionTests` (по образцу `EnemyEntityStateCompositionTests`, с fake-мутаторами) | Idle/Locomotion с флагом → Attack; без флага, на cooldown, с нулевым направлением — нет; `BeginCombatAction` увеличивает `ExecutionId` и пишет направление; Attack держит Velocity 0, фазы по остатку таймера, после окончания → Idle; `Exit` вызывает `EndCombatAction` и очищает таймлайн; смерть (`Dead`) в любой фазе |
| Тесты `EnemyDashState` | Preparation: скорость 0; Active: скорость = `направление × Speed` ровно `ActiveTicks` тиков; Recovery: 0; выход по препятствию в Locomotion с завершённым действием; `StartDash` получает `ActiveEndTicks × dt` |
| `EnemyShortAttackChaseAbilityProcessorTests` | Дистанция ≤ порога; цель не игрок; cooldown; нулевое расстояние; направление нормализовано |
| `EnemyEntityStateUtilityTests` и ESM | Dash/Attack/Dead блокируют решения; `TryGetActiveAttack` true только в Active и только в Attack/Dash |
| `CombatHurtboxRegistryTests` (расширить) | Атакующий Enemies не находит Enemies, находит Players |
| `EnemyPrefabTests` (расширить) | Оба prefab: probe на корне и в корне компонентов после `_movementBodyComponent`; installer ссылается на ESM; short attack ability в `_abilityComponents` (Dash — `[ShortAttack, Dash]`); конфиги валидны; профили/значения: damage 5, радиусы, `ActionId` 100/101; HP 50 |

### PlayMode (`Template/Tests/Play/EnemyAttackPlayModeTests.cs`, Solo, по образцу `CombatDamagePlayModeTests`; тик-драйвер как там)

| AC | Ожидаемое |
| --- | --- |
| AC-005 | Игрок стоит рядом с Enemy: HP игрока меняется только в тик Active (`CurrentActionPhase == Active`), каждое выполнение ровно −5, `HitCount == 1`; при Dodge Active на тике удара HP не меняется. Враг рядом с другим врагом: HP не меняется. Игрок на 5 HP умирает от следующего попадания и остаётся `Dead` |
| AC-005 (ориентир 20) | Агентский сценарий S1 (см. ниже): 4 врага у стоящего игрока, суммарно 20 принятых ударов приводят к `Dead`; из PlayMode — config/EditMode (5 × 20 = 100) и прямой тест FEAT-006 |
| AC-011 | Enemy и Dash Enemy оба совершают `Attack` (`ExecutionId` растёт); Dash Enemy на дистанции 2,5 переходит в `Dash`, а Enemy — нет. Проверка по тикам рывка: пока позиция меняется (кроме последнего выхода) `HasHitbox == true`; на каждом тике центр hitbox отличается от позиции корня на постоянный вектор; число тиков hitbox = `ActiveTicks`; расстояние от центра предыдущего тика до центра текущего ≤ радиус. За пределами Active `HasHitbox == false`, HP не меняется |
| AC-011 (запрещённые состояния) | Пока состояние Attack или Dash, ввод AI пуст; при `Disabled` AI (через `IEnemyBehaviourStateMutator`) атаки нет 3 с при игроке в зоне; цель — мёртвый игрок не выбирается |
| AC-012 | Враг убит в Preparation и в Active: `CurrentEntityState == Dead`, `CombatAction.ActionId == 0`, HP игрока не меняется, `HasHitbox == false`; рывок прерван смертью: скорость 0, `DashActionTimer` остановлен |
| Один удар за рывок | Игрок стоит на линии рывка: ровно −5, `HitCount == 1` после всего полёта; вторая цель на линии — тоже −5; следующий рывок по cooldown (поставить `CooldownTimer` в 0) снова поражает |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`, `ideal`; `poor` — на финальном milestone; номера условные, присваивает координатор)

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | Enemy рядом со стоящим игроком клиента, 3 выполнения | `Health` игрока клиента 100 → 95 → 90 → 85 у обоих; `ExecutionId` врага совпадает; клиент видит `Attack` врага |
| N2 | Клиент уклоняется (Dodge) так, чтобы Active уклонения покрыл Active атаки | HP у обоих не изменилось; контрольное выполнение без Dodge — −5 |
| N3 | Dash Enemy на 2,5 от игрока клиента, в линии рывка | Состояние `Dash` у обоих, позиция врага сходится; HP клиента −5 ровно один раз; число тиков hitbox на Host = `ActiveTicks` (непрерывно); у клиента значение HP то же |
| N4 | Игрок Host и игрок клиента на линии одного рывка | Оба −5 один раз (`HitCount == 2`) |
| N5 | Враг убит Host в Preparation атаки | `Dead` у обоих, HP игрока не изменилось, враг исчезает через 1 с |

### Агентский playtest (Solo, I3)

- **S1:** 4 врага, игрок не двигается: серия значений `Health` 100, 95, … 0 по 5, `Dead`; ни одного значения вне шага 5; `CurrentState` игрока `Dead`, враги переходят в `Waiting`/`TargetSelection`.
- **S2:** Dash Enemy: последовательность состояний Locomotion → Dash (стоим 15 тиков, летим 30, стоим 30) → Locomotion; смещение корня за полёт ≈ 2,5; по тикам `HasHitbox` совместно с движением.
- Наблюдаемое для агента: `CurrentEntityState`, `CombatAction.ActionId/ExecutionId`, `CurrentActionPhase` ESM, `ActionRemainingTicks`/`CooldownTimer` (новые аксессоры корня), `CombatHitProbeComponent.HitCount/HasHitbox/LastHitbox` (Host), `Health` игрока, `CurrentBehaviourState`, `TargetEntityId`; debug-канал `Combat/Hitbox` и `Enemy/Attack`. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

## Implementation Order

Каждый шаг заканчивается компиляцией вместе с тестами.

1. Типы: enum, `EnemyAttackStateModel`, аксессоры, корень врага (`CombatAction`, таймлайн), `EnemyInputData/Frame/Payload`, `EnemyInputSourceComponent`; тесты корня и payload.
2. Валидация и утилита состояний: `EnemyAttackValidation`, `EnemyEntityStateUtility` + тесты.
3. Короткая атака: `EnemyAttackState`, переходный процессор, способность, конфиг, AI-процессор, `EnemyBehaviourChasingState`, ESM (`ICombatActiveAttackAccessor`), тесты композиции.
4. Рывок: `EnemyDashAbilityConfig/Component`, `EnemyDashState`, `EnemyDashTransitionProcessor`, тесты; обновить существующие тесты рывка и baseline FEAT-002.
5. Ассеты (профили, ability config, ссылка из Dash config) и prefab (probe, installer, способность, вариант Dash) через Unity CLI; `EnemyPrefabTests`.
6. Debug visualization, PlayMode-тесты, сценарии playtest, самопроверка.

## Acceptance

Статус: `agent_passed`; это не принятие разработчиком.

Самопроверка по требованиям:

| RQ / AC | Где закрыто |
| --- | --- |
| RQ-003, AC-011 (одна цель — одно попадание, только Active) | Цепочка 4, 7; регистр FEAT-006; PlayMode «Один удар за рывок», N3, N4 |
| RQ-004, AC-005 (5 урона, 20 попаданий, Dodge, friendly fire, мёртвый) | Профили damage 5; probe + `TryApplyDamage`; AC-005 PlayMode, S1, N1, N2 |
| RQ-009, AC-011 (обе короткие атаки, рывок только у Dash Enemy, hitbox на всём полёте, AI-запреты) | `EnemyShortAttackAbilityComponent` на обоих prefab, Dash — только у варианта; `EnemyAttackValidation`; тесты AC-011 |
| AC-012 (мёртвый враг/игрок не участвуют) | Цепочки 5 и 6; PlayMode AC-012, N5 |
| DEC-002 (hitbox на всём визуальном полёте, без промежутков, один удар на цель) | Active равен полёту (валидация), шаг ≤ диаметра, hitbox от позиции после движения тика |

Не закрыто здесь по плану: hitstun и feedback (FEAT-011), анимации (FEAT-013), Restart (FEAT-016), финальный баланс.
