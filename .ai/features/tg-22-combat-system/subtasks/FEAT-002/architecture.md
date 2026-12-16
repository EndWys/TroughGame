# Subtask Architecture

Фича `tg-22-combat-system`, подзадача FEAT-002, класс XL, режим Automatic. Источники: `requirements.md` (ред. 1), `feature-plan.md` (раздел FEAT-002), DEC-003, принятая архитектура FEAT-001 и её код на ветке (`39d14b8`, `4181d1e`: `BaseEntityState`, `BaseEntityStateMachine`, `BaseNetworkEntity*Component`, `NetworkEntityComponentLifecycleProcessor`, `PlayerEntityStateMachine` как эталон), ветка `feature/tg-11-combat-system` (читалась только на чтение: `EnemyEntityStateMachine`, `EnemyEntityState`, `EnemyEntityPayload`, `IEnemyEntityStateContributor`, правки Enemy), `docs/NETWORK_STANDARD.md`, `docs/ARCHITECTURE_RULES.md`, `docs/CONVENTIONS.md`, `unity-networking` (`network-state-machine.md`), отложенные замечания P3 FEAT-001-REV-002 и FEAT-001-REV-003 из `state.yaml` (только чтение). Все типы, сигнатуры и код ниже — **предложения**; существующее на ветке помечено отдельно.

## Subtask and Scope

**FEAT-002 — единая Entity State Machine (ESM) врага (DEC-003).**

Результат: оба префаба (Enemy и Dash Enemy) ведут состояние сущности через ту же базу, что и игрок (`BaseEntityStateMachine`/`BaseEntityState`). Состояние `Idle/Locomotion/Dash` живёт на корне `EnemyNetworkEntityComponent`, компонент `EnemyMovementStateComponent` удаляется, расширение состояниями способностей идёт через `IEnemyEntityStateContributor`. AI-машина `EnemyBehaviourStateMachine` остаётся отдельной и только читает состояние сущности. Поведение врагов (преследование, рывок Dash Enemy, спавн, отладочная визуализация) не меняется; боя нет.

Требования: **RQ-009 (только основа)** — состояния врага (Attack, Hitstun, Dead и т. д.) в FEAT-008/010 добавляются в ту же машину; RQ-001/RQ-007 затрагиваются косвенно (единая модель для всех сущностей), RQ-013 — без регресса тиков симуляции. Приёмочных `AC-*` подзадача не закрывает (план: «поведение без AC»).

Граница. **Входит:** `EnemyEntityStateMachine`/`EnemyEntityState`/`EnemyEntityPayload`/`IEnemyEntityStateContributor` вместо `EnemyMovement*`; перевод Idle/Locomotion/Dash состояний на `BaseEntityState` с процессорами через `IClassFactory`; `[Networked]` состояние сущности на корне и удаление `EnemyMovementStateComponent`; правка установщика и обоих prefab; перевод чтения состояния в `EnemyBehaviourChasingState`; закрытие замечаний FEAT-001-REV-002 и FEAT-001-REV-003 (в части имён таймера); обновление и добавление тестов; точечное обновление ссылок в документации. **Не входит:** любая боевая логика и новые состояния врага; изменение AI (`EnemyBehaviour*`, цели, steering, `EnemyDashChaseAbilityProcessor`, `EnemyDashAbilityConfig`); `EnemySpawnComponent` и его отклонение (`Update` с клавиатурой, FEAT-017); анимации врага и mediator (у врага их нет); переименование объекта `Movement` в prefab; удаление `BaseMovementState*`/`IMovementStateData*` (см. решение D6); тиковый таймер/фазы (FEAT-004).

## Expected Behavior

**Игровое поведение: без изменений.** Враг спавнится в точке по кругу, выбирает цель (ближайший игрок), преследует её со скоростью `Config_TechnicalPrototype_Enemy_Locomotion`, огибает препятствия (`ObstacleAvoidanceLocomotionProcessor`), расходится с соседями (steering); Dash Enemy при дистанции до точки рывка `2.5 ± 0.2` и завершённой перезарядке совершает рывок (`DashMovementConfig`: дистанция 2.5, длительность 0.5 с, перезарядка 10 с, скорость 5), прерывает его при препятствии, затем возвращается в Locomotion. Во время рывка AI не выдаёт ввод. Отладочная визуализация (`Enemy/Behaviour`, `Enemy/Target`, `Enemy/Steering`) без изменений.

**Меняется внутри (наблюдаемо в отладке, тестах и сетевой раскладке):**

| Было | Станет | Наблюдаемое следствие |
| --- | --- | --- |
| `EnemyMovementStateMachine` на `BaseMovementStateMachine`; состояния `BaseMovementState`; процессоры собирают `new` и сериализованные `_movementBody` | `EnemyEntityStateMachine` на `BaseEntityStateMachine`; состояния `BaseEntityState`; процессоры создаёт `IClassFactory` | Те же переходы Idle → Locomotion → Dash → Locomotion; ссылки `_movementBody` в префабах убраны |
| Состояние сущности — `[Networked]` в отдельном `NetworkBehaviour` `EnemyMovementStateComponent` (`CurrentState/PreviousState`, `int`-enum) | `[Networked] CurrentEntityState/PreviousEntityState` на корне (`byte`-enum), как у игрока | Один `NetworkBehaviour` в prefab меньше; поле читается у корня; сетевая раскладка меняется (все пиры — одной сборки) |
| `IEnemyMovementAbilityContributor` | `IEnemyEntityStateContributor` | Контракт способности: добавить состояния и переходные процессоры, без ссылок на тело и пробу препятствий |
| `ShouldSimulateMovement` врага = `HasStateAuthority` без проверки контекста | `ShouldSimulate()` базы = `HasSimulationAuthority` (валидный контекст и state/input authority); у врага input authority нет, значит равно state authority | Решения на Host как раньше; клиент и прокси не симулируют |
| Недоступный компонент мог тикать | `NetworkTick`/`ClientRender` только у доступного компонента (FEAT-001) | Поведение здорового врага то же; у despawn-нутого враг не тикает |

Отключённых (`m_Enabled: 0`) компонентов в Enemy-префабах нет (проверено в FEAT-001), поэтому `isActiveAndEnabled` в доступности поведение не меняет.

## Key Execution Chains

**A. Spawn (на каждом пире).** Host: `EnemySpawnComponent.SpawnEnemy/SpawnDashEnemy` → `NetworkEntitySpawner` → `EnemyNetworkEntityFactory.Spawn` (ID в `onBeforeSpawned`, без изменений) → Fusion `Spawned` на корне → `NetworkEntityComponentLifecycleProcessor.Initialize` → регистрация в реестре → `CreateComponents()` → `Init()` по порядку: `EnemyInputSourceComponent` → `EnemyAbilityCollectionComponent` (собирает `IEnemyAbility`) → `EnemyBehaviourStateMachine` → `EnemyEntityStateMachine` → `TransformMovementBodyComponent`. У `EnemyEntityStateMachine.OnInitialize`: `CreateStatesDictionary()` (Idle, Locomotion + состояния контрибьюторов, т. е. Dash), у каждого `state.Init()` → состояние создаёт процессоры через `IClassFactory` (Idle/Locomotion спрашивают у контрибьюторов переходные процессоры); на Host `ChangeState(Idle)` пишет `[Networked]` состояние корня. На клиенте и прокси машина инициализирует состояния, но не симулирует и не пишет; состояние приходит репликацией. Затем `AfterComponentsInitialized` (перенос в контейнер врагов). Порядок компонентов сохраняется: AI-машина раньше машины сущности, чтобы ввод кадра уже был рассчитан к моменту `UpdateStates`.

**B. Тик преследования (Host).** Каждый `FixedUpdateNetwork` корня (при `IsInitialized`): `EnemyBehaviourStateMachine.OnNetworkTick` → `EnemyBehaviourChasingState.Tick` читает `IStateDataAccessor<EnemyEntityState>.CurrentState` (в Dash — обнуляет ввод), выбирает цель/steering, пишет кадр в `EnemyInputSourceComponent.SetInput` → `EnemyEntityStateMachine.OnNetworkTick` (`ShouldSimulate()`) строит `EnemyEntityPayload` из `TryGetInput` → `UpdateStates`: Idle: [переходные процессоры контрибьюторов] → `DirectionalLocomotionTransitionProcessor` (направление → Locomotion); Locomotion: [контрибьюторы] → `ObstacleAvoidanceLocomotionProcessor` (скорость) → `NoDirectionTransitionProcessor` (нет направления → Idle) → при смене `ChangeState` (`Exit`/запись `[Networked]`/`Enter`) → `TransformMovementBodyComponent.OnNetworkTick` двигает тело → `NetworkTransform` реплицирует позицию. Клиент видит только позицию и реплицируемое состояние.

**C. Рывок Dash Enemy (Host).** `EnemyBehaviourChasingState` через `EnemyDashChaseAbilityProcessor` (без изменений) подаёт `IsDashRequested + Direction + DashTargetPosition` → в Idle/Locomotion `EnemyDashTransitionProcessor` (из `EnemyDashAbilityComponent.AddTransitionProcessors`) проверяет путь пробой препятствия и вызывает `IEnemyDashStateMutator.StartDash(...)` (пишет `EnemyDashStateModel` на корне: цель, направление, `ActionTimer`, `CooldownTimer`) → результат `Dash` → `ChangeState(Dash)`. В Dash `DashProcessor` каждый тик задаёт скорость `direction × speed`; по `IEntityStateTimerAccessor.IsStateTimerFinished` (корень отдаёт `IsDashActionFinished`) или препятствию впереди обнуляет скорость и возвращает Locomotion → `EnemyDashState.Exit` → `StopDash` (останавливает `ActionTimer`, перезарядка продолжает идти). Пока `CurrentEntityState == Dash`, AI-состояние Chasing не обновляет ввод.

**D. Despawn (Host или удаление у клиента).** `Despawned(runner, hasState)` → `_lifecycle.Reset` → у компонентов в обратном порядке `ResetLocalRuntime` (тело обнуляет скорость, источник ввода очищает кадр) → список компонентов очищается → запись реестра снимается по сохранённому ID. `[Networked]` значения сброс не пишет. Враг не остаётся «полуинициализированным».

**E. Сбой инициализации.** Невалидный `DashMovementConfig` (null или некорректные значения) бросает в `EnemyDashState.Init` (через `MovementConfigValidation.ValidateDash`) → откат уже инициализированных компонентов (FEAT-001), корень не `IsInitialized`, тик и рендер ничего не делают.

## Entities

Контекст/фича-владельцы: **TechnicalPrototype / Enemy** (вся замена), **GameCore / NetworkEntities** (ужесточение ограничения базы машины), **GameCore / Movement** (имена параметров таймера в `DodgeProcessor`/`DashProcessor`).

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `EnemyEntityStateMachine` (`Components/StateMachines`; было `EnemyMovementStateMachine`) | change (rename) | `BaseEntityStateMachine<EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>, EnemyEntityPayload>`; `[MovedFrom]`; словарь состояний = Idle, Locomotion + состояния контрибьюторов; payload из `EnemyInputSourceComponent.TryGetInput`; `ShouldSimulate()` базы (без переопределения); сериализованные `_idleState`, `_locomotionState`, `_inputSource` остаются; файл и `.meta` переименовываются вместе (GUID `93273a05…` сохраняется) | Enemy; `IStateDataMutator<EnemyEntityState>` и `IEnemyAbilityCollection` из DI |
| `EnemyEntityState` (`Enums`; было `EnemyMovementState`) | change (rename) | `enum EnemyEntityState : byte { Idle = 0, Locomotion = 1, Dash = 2 }`; значения прежние, тип `int` → `byte` (раскладка меняется в любом случае, как у `PlayerEntityState`). Новые состояния только в конец | Enemy; часть сетевой раскладки |
| `EnemyEntityPayload` (`DataHolders/Payloads`; было `EnemyMovementPayload`) | change (rename) | Поля те же: `Direction`, `IsDashRequested`, `DashTargetPosition`; `ILocomotionPayload` | Enemy |
| `IEnemyEntityStateContributor` (`Abstract`; было `IEnemyMovementAbilityContributor`) | change (rename) | `AddEntityStates(IDictionary<EnemyEntityState, BaseEntityState<…>>)`, `AddTransitionProcessors(EnemyEntityState source, IList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>>)`; ссылок на тело/пробу нет | Enemy; реализует `EnemyDashAbilityComponent` |
| `EnemyIdleState`, `EnemyLocomotionState`, `EnemyDashState` (`Components/States`) | change | База `BaseEntityState<EnemyEntityState, EnemyEntityPayload>`; процессоры через `CreateProcessor<…>`; убраны `[SerializeField] _movementBody` и инъекция `IMovementObstacleProbe` (процессоры получают их из контейнера); конфиги (`_locomotionMovementConfig`, `_chaseConfig`, `_dashMovementConfig`) остаются сериализованными; валидация конфигов в `CreateProcessors` прежняя; `EnemyDashState.Exit` по-прежнему `StopDash` | Enemy; порядок процессоров прежний |
| `EnemyDashAbilityComponent` | change | Реализует `IEnemyEntityStateContributor` и `IEnemyChaseAbilityContributor`; `AddEntityStates` добавляет `Dash`; `AddTransitionProcessors` для Idle/Locomotion создаёт `EnemyDashTransitionProcessor` через `IClassFactory` с аргументом `DashMovementConfig`; `CreateChaseAbilityProcessor` не меняется; убраны `_movementBody`, инъекции `IEnemyDashStateMutator`/`IMovementObstacleProbe` | Enemy; новая инъекция `IClassFactory`, сохраняются `IEnemyDashStateAccessor`/`INetworkBehaviourAccessor` для цепочки AI |
| `EnemyDashTransitionProcessor` (`Other/Processors`) | change | Интерфейс `IMovementStateProcessor<EnemyEntityState, EnemyEntityPayload>`; конструктор прежний (тело и проба из контейнера, `IEnemyDashStateMutator` из корня, конфиг — аргумент) | Enemy |
| `EnemyNetworkEntityComponent` (корень) | change | Реализует `IStateDataMutator<EnemyEntityState>` явно (рядом с прежним `IEnemyBehaviourStateMutator`): `[Networked] CurrentEntityState/PreviousEntityState`, запись только через `ChangeState`; поле `_entityStateMachine` с `[FormerlySerializedAs("_movementStateMachine")]`; убрано `_movementStateComponent`; `CreateComponents()` без него; публичные `CurrentState/PreviousState` остаются поведенческими (прежний публичный API) | Единственный владелец `[Networked]` состояния; `IEnemyDashStateMutator` и модель рывка без изменений |
| `EnemyMovementStateComponent` | change (delete) | Удаляется: `NetworkBehaviour` состоял только из пары `[Networked]` полей | GUID `f2f7795f…` используется только базовым prefab Enemy (проверено) |
| `EnemyBehaviourChasingState` | change | Вместо `IMovementStateDataAccessor<EnemyMovementState>` инъекция `Shared.IStateDataAccessor<EnemyEntityState>`; условие `CurrentState == Dash` | AI читает, не пишет; остальной код без изменений |
| `EnemyNetworkEntityInstaller` | change | + `ClassFactory` (`AsSingle`, в контейнере сущности), + `TransformMovementBodyComponent` (интерфейсы и self, `FromInstance`, сериализованный `_movementBody`), − `_movementStateComponent` и его привязка; остальные привязки те же | Composition root; только привязки |
| `EnemyInputSourceComponent` | change | + `OnResetLocalRuntime() => ClearInput()` (по образцу `PlayerInputSourceComponent`) | Локальный кадр; поведение на живой сущности то же |
| `EnemyBehaviourStateMachine`, `EnemyAbilityCollectionComponent`, `EnemyDebugVisualizationComponent`, `EnemySpawnComponent`, фабрика, steering/targeting | reuse | Без изменений | — |
| `BaseEntityStateMachine<…>` (GameCore) | change | `where TState : BaseEntityState<TStateType, TPayload>` вместо `BaseProcessorsBasedMonoBehaviourState<…>` (закрывает FEAT-001-REV-002); лишний `using ProjectCore.Template` убирается | GameCore NetworkEntities; оба потребителя (Player, Enemy) и тестовый `TestStateImpl` уже `BaseEntityState` |
| `DodgeProcessor<,>`, `DashProcessor<,>` | change | Параметр и поле `movementStateTimerAccessor`/`_movementStateTimerAccessor` → `entityStateTimerAccessor`/`_entityStateTimerAccessor` (FEAT-001-REV-003); логика не меняется | GameCore Movement; именованный аргумент в `DodgeProcessorTests` обновляется; создаются через `IClassFactory` по типам аргументов, на DI имя не влияет |
| `BaseMovementState`, `BaseMovementStateMachine`, `IMovementStateDataAccessor/Mutator` | reuse | **Не удаляются**: на них опирается legacy `Prototype` (общая сборка `ProjectCore.Runtime`); см. D6. `IMovementStateProcessor` остаётся маркером процессоров движения | GameCore Movement |
| Тесты | change/new | См. «Planned Verification» | — |

### Prefabs

| Entity | State | Concrete Role / Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Enemy_NetworkEntity.prefab` | change | Корень: `_movementStateMachine` → `_entityStateMachine` (ссылка сохраняется по `FormerlySerializedAs`), удалено `_movementStateComponent`; удалён компонент `EnemyMovementStateComponent` с корневого объекта и его `fileID` из списка `NetworkedBehaviours` у `NetworkObject`; новые backing-поля `_CurrentEntityState/_PreviousEntityState` (значения 0); объект `Movement` с машиной сохраняется (скрипт — тот же GUID, класс переименован; обновляется `m_EditorClassIdentifier`); у `EnemyLocomotionState` убран `_movementBody`; у `EnemyNetworkEntityInstaller` убран `_movementStateComponent`, добавлен `_movementBody` → `TransformMovementBodyComponent` корня | Все GUID скриптов и `fileID` объектов сохраняются; правка через Unity-API/сериализацию (`SerializedObject`/`PrefabUtility`), не ручной перенос YAML; после правки проверить, что список `NetworkedBehaviours` у `NetworkObject` совпадает с набором `NetworkBehaviour` префаба (Fusion перепекает его при импорте) |
| `Prefab_Enemy_Dash_NetworkEntity.prefab` (вариант базового) | change | У `EnemyDashState` и `EnemyDashAbilityComponent` убраны `_movementBody` (вместе с переопределением `_movementBody` в `PrefabInstance`); остаются `_dashMovementConfig` и `_dashAbilityConfig`; устаревшие переопределения несуществующих полей (`_dashState`/`_dashMovementConfig` на Idle/Locomotion/машине/установщике) не используются, при правке чистятся через `PrefabUtility`, если это можно сделать без побочных изменений; `_abilityComponents[0]` остаётся ссылкой на `EnemyDashAbilityComponent` | Тот же GUID префаба и вариантная связь с базовым |
| Сцена `Scene_TechnicalPrototype` | reuse | Ссылается на оба префаба только через `NetworkPrefabRef` в `EnemySpawnComponent`; GUID `EnemyMovementStateComponent`/машины в сцене не используются (проверено поиском по `Assets`) | — |

### Other Assets

| Entity | State | Concrete Role / Change | Key References |
| --- | --- | --- | --- |
| `Config_TechnicalPrototype_Enemy_Locomotion`, `Config_TechnicalPrototype_Enemy_Chase`, `Config_TechnicalPrototype_Enemy_DashAbility`, `Config_GameCore_Movement_Dash` | reuse | Значения не меняются (дистанция рывка 2.5, 0.5 с, перезарядка 10 с) | Состояния и `EnemyDashAbilityComponent` |
| `docs/CONVENTIONS.md` | change | Пример суффикса `Contributor`: `IEnemyMovementAbilityContributor` → `IEnemyEntityStateContributor` | — |
| `.claude/skills/unity-networking/references/network-state-machine.md` | change | Введение: Enemy ESM (`EnemyEntityStateMachine`) тоже на `BaseEntityStateMachine`; остаётся отдельная AI-машина `EnemyBehaviourStateMachine` на старой базе | Обновляется в этой подзадаче |
| `docs/features/NETWORK_ENTITIES.md`, `docs/NETWORK_STANDARD.md` | reuse | Упоминаний удаляемых типов нет (проверено поиском); правки не нужны | — |

## Key Code or Pseudocode

Все фрагменты — иллюстрации предлагаемых API, не готовая реализация и не доказательство компиляции.

**1. Контракт контрибьютора** (перенос из `tg-11`, переход на `IStateProcessor`, на который теперь опирается `BaseEntityState`). Состояние и процессоры способности добавляются снаружи, но без ссылок на тело, пробу и таймеры: их контейнер даёт процессорам сам.

```csharp
// proposed
public interface IEnemyEntityStateContributor : IEnemyAbility
{
    void AddEntityStates(
        IDictionary<EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>> entityStates);

    void AddTransitionProcessors(
        EnemyEntityState sourceState,
        IList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>> processors);
}
```

**2. Машина врага** (адаптация `tg-11` к FEAT-001). Отличие от `tg-11`: нет переопределения `ShouldSimulate()` — у врага нет input authority, поэтому `HasSimulationAuthority` из базы равно прежнему `HasStateAuthority`, а проверка контекста бесплатна.

```csharp
// proposed
[MovedFrom(true, sourceNamespace: "ProjectCore.TechnicalPrototype",
    sourceAssembly: "ProjectCore.Runtime", sourceClassName: "EnemyMovementStateMachine")]
public sealed class EnemyEntityStateMachine : BaseEntityStateMachine<
    EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>, EnemyEntityPayload>
{
    [SerializeField] private EnemyIdleState _idleState;
    [SerializeField] private EnemyLocomotionState _locomotionState;
    [SerializeField] private EnemyInputSourceComponent _inputSource;

    protected override EnemyEntityState InitialState => EnemyEntityState.Idle;

    public override Dictionary<EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>>
        CreateStatesDictionary()
    {
        var states = new Dictionary<...> { { Idle, _idleState }, { Locomotion, _locomotionState } };
        foreach (var c in _abilityCollection.GetAbilities<IEnemyEntityStateContributor>())
            c.AddEntityStates(states);                       // Dash from EnemyDashAbilityComponent
        return states;
    }

    protected override bool TryGetPayload(out EnemyEntityPayload payload)
    {
        _inputSource.TryGetInput(out EnemyInputFrameData input);   // default frame when absent
        payload = new EnemyEntityPayload(input.Direction, input.IsDashRequested, input.DashTargetPosition);
        return true;
    }
}
```

**3. Состояние создаёт процессоры через DI.** Конфиги и значения enum передаются аргументами, тело/проба/таймер резолвит контейнер сущности; порядок процессоров тот же, что на ветке (контрибьюторы → locomotion/transition).

```csharp
// proposed: EnemyDashState.CreateProcessors
MovementConfigValidation.ValidateDash(_dashMovementConfig);
return new IStateProcessor<EnemyEntityState, EnemyEntityPayload>[]
{
    CreateProcessor<DashProcessor<EnemyEntityState, EnemyEntityPayload>>(
        _dashMovementConfig,
        (Func<Vector2>)GetDashDirection,
        (Func<float>)GetSimulationDeltaTime,
        EnemyEntityState.Locomotion),
};

// proposed: EnemyLocomotionState.CreateProcessors
processors.Add(CreateProcessor<ObstacleAvoidanceLocomotionProcessor<EnemyEntityState, EnemyEntityPayload>>(
    _locomotionMovementConfig, _chaseConfig.ObstacleProbeDistance));
processors.Add(CreateProcessor<NoDirectionTransitionProcessor<EnemyEntityState, EnemyEntityPayload>>(
    EnemyEntityState.Idle));
```

Делегаты передаются приведёнными к `Func<…>`, потому что `IClassFactory`/Zenject сопоставляет дополнительные аргументы по типу (как в `tg-11`); корректность сопоставления (два `Func`, `float`, enum) проверяется тестом композиции.

**4. Корень: состояние сущности рядом с поведением.** Явная реализация `IStateDataMutator<EnemyEntityState>` исключает конфликт имён с публичным `CurrentState` поведения (прежний API), DI связывает по интерфейсу.

```csharp
// proposed
public sealed class EnemyNetworkEntityComponent : BaseNetworkEntityRoot,
    IEnemyBehaviourStateMutator, IEnemyTargetMutator, IEnemyDashStateMutator,
    IStateDataMutator<EnemyEntityState>
{
    [SerializeField, FormerlySerializedAs("_movementStateMachine")]
    private EnemyEntityStateMachine _entityStateMachine;

    [Networked] public EnemyEntityState CurrentEntityState { get; private set; }
    [Networked] public EnemyEntityState PreviousEntityState { get; private set; }

    EnemyEntityState IStateDataAccessor<EnemyEntityState>.CurrentState => CurrentEntityState;
    EnemyEntityState IStateDataAccessor<EnemyEntityState>.PreviousState => PreviousEntityState;

    void IStateDataMutator<EnemyEntityState>.ChangeState(EnemyEntityState newState)
    {
        PreviousEntityState = CurrentEntityState;
        CurrentEntityState = newState;
    }

    protected override IEnumerable<INetworkEntityComponent> CreateComponents() => new INetworkEntityComponent[]
    {
        _inputSourceComponent, _abilityCollectionComponent, _behaviourStateMachine,
        _entityStateMachine, _movementBodyComponent,    // order = tick order; behaviour before entity machine
    };
}
```

**5. Способность создаёт переходный процессор через фабрику.**

```csharp
// proposed: EnemyDashAbilityComponent
processors.Add(_classFactory.Create<EnemyDashTransitionProcessor>(
    new object[] { RequireDashAbilityConfig().DashMovementConfig }));   // body, probe, dash mutator from the entity container
```

**6. Установщик** (контейнер сущности, как у игрока): без привязки тела и фабрики `DashProcessor`/`ObstacleAvoidanceLocomotionProcessor` не соберутся.

```csharp
// proposed: EnemyNetworkEntityInstaller.BindAdditionalComponents
Container.BindInterfacesAndSelfTo<ClassFactory>().AsSingle();
Container.BindInterfacesAndSelfTo<TransformMovementBodyComponent>().FromInstance(_movementBody).AsSingle();
// existing: input source, ability collection, targeting and steering services
// removed: EnemyMovementStateComponent binding
```

**7. Закрытие REV-002.**

```csharp
// proposed: BaseEntityStateMachine
where TState : BaseEntityState<TStateType, TPayload>
```

Машина вызывает только `state.Init()`, поэтому ослабленное ограничение ничего не давало, но позволяло подставить состояние без `CreateProcessor`/`IClassFactory`; ужесточение проверяется компилятором, потребители уже подходят.

## Dependencies on Other Systems and Features

| Dependency | Why / how used | Boundary |
| --- | --- | --- |
| FEAT-001: `BaseEntityStateMachine`, `BaseEntityState`, `BaseNetworkEntity*Component`, `NetworkEntityComponentLifecycleProcessor`, `IEntityStateTimer*` | База для Enemy ESM; готовность/сброс/авторитет компонентов | Меняется только ограничение `TState` (D2); контракт жизненного цикла не трогается |
| Template `IClassFactory`/`ClassFactory`, `BaseProcessorsBasedMonoBehaviourState` | Создание процессоров и переходных процессоров | GameCore/TechnicalPrototype → Template разрешено; Template не меняется |
| Shared `IStateDataMutator/Accessor<T>`, `IStateProcessor` | Контракт состояния/машины; корень врага реализует два `IStateDataMutator` (поведение и сущность) | Shared не меняется |
| GameCore Movement/MovementSimulation (`DashProcessor`, `DirectionalLocomotionTransitionProcessor`, `NoDirectionTransitionProcessor`, `ObstacleAvoidanceLocomotionProcessor`, `TransformMovementBodyComponent`, `IMovementObstacleProbe`, конфиги) | Логика Idle/Locomotion/Dash не переписывается | Меняются только имена таймера в двух процессорах (D3) |
| Enemy AI (`EnemyBehaviourStateMachine`, `EnemyBehaviourChasingState`, `EnemyInputSourceComponent`) | Источник ввода и потребитель состояния сущности | AI читает `IStateDataAccessor<EnemyEntityState>`; ввод по-прежнему через `EnemyInputSourceComponent` |
| Fusion 2.0.9 (`NetworkBehaviour.Spawned/Despawned`, `TickTimer`) | Жизненный цикл, `[Networked]`, `EnemyDashStateModel` | Только API SDK |
| Legacy `Prototype` | Использует `BaseMovementState*`, `IMovementStateDataMutator` | Контракты остаются (D6) |
| FEAT-008, FEAT-010, FEAT-007 (последующие) | Добавляют состояния Attack/Hitstun/Dead врага и привязку hitbox к рывку; используют `IEnemyEntityStateContributor`, `EnemyEntityState`, состояние на корне | FEAT-002 даёт точки расширения, но не вводит их заранее |

## Runtime Details

### Инициализация, готовность, очистка

- Порядок: `Spawned` корня → регистрация → `CreateComponents()` → `Init()` компонентов → `AfterComponentsInitialized`. `EnemyAbilityCollectionComponent` стоит раньше обеих машин, поэтому `GetAbilities` в `CreateStatesDictionary`/`CreateProcessors` уже работает; `EnemyBehaviourStateMachine` раньше `EnemyEntityStateMachine`, и состояние Chasing читает состояние сущности предыдущего тика (так и сейчас).
- Инъекция: `GameObjectContext` врага (`EnemyNetworkEntityInstaller`) выдаёт состояниям `IClassFactory`, `IEnemyAbilityCollection`, `IEnemyDashStateMutator`, `INetworkBehaviourAccessor`; процессорам через фабрику — `IMovementBodyVelocityMutator`, `IMovementCollisionBodyAccessor` (тело), `IMovementObstacleProbe` (внешний контекст, как сейчас), `IEntityStateTimerAccessor` (корень через `IEnemyDashStateAccessor`). `Awake/Start` не используются.
- Готовность: `IsInitialized` ставится после успешного `OnInitialize`, `IsComponentAvailable` дополнительно требует валидный сетевой контекст и `isActiveAndEnabled`. Очистка — единая `ResetLocalRuntime` (скорость тела, кадр ввода); ничего реплицируемого сброс не пишет. Подписок и асинхронной работы подзадача не добавляет.
- Ошибки привязки DI переходят из компиляции в рантайм (состояние падает в `Init`) — смягчение: EditMode-тест композиции с настоящим `DiContainer` и PlayMode-спавн обоих врагов.

### Таблица авторитета (сеть)

Враг без input authority, не предсказывается; решения только у state authority (Host/Solo). Подзадача меняет раскладку (состояние уезжает с отдельного `NetworkBehaviour` на корень, `int` → `byte`), поэтому все пиры должны быть одной сборки; новых RPC, ввода и типов сущностей нет.

| Факт / действие | Кто решает и пишет | Кто читает | Как доходит до остальных |
| --- | --- | --- | --- |
| Намерение врага (направление, запрос рывка, цель рывка) | State authority: `EnemyBehaviourChasingState` → `EnemyInputSourceComponent.SetInput` (локальный кадр) | `EnemyEntityStateMachine` на Host | Не передаётся (не `INetworkInput`); клиент видит следствие — позицию и состояние |
| Состояние сущности `CurrentEntityState/PreviousEntityState` | `EnemyEntityStateMachine.ChangeState` на state authority в `NetworkTick` | Host (AI читает `Dash`), все пиры для отладки/будущей презентации | `[Networked]` на корне; презентации у врага нет, `OnChangedRender` не нужен |
| Модель рывка (цель, направление, `ActionTimer`, `CooldownTimer`) | State authority: `EnemyDashTransitionProcessor` (`StartDash`), `EnemyDashState.Exit` (`StopDash`) | Host: `DashProcessor`, `EnemyDashChaseAbilityProcessor` (перезарядка) | `[Networked] EnemyDashStateModel` на корне (без изменений) |
| Поведенческое состояние, цель | State authority (AI), без изменений | Host/все | `[Networked]` на корне (без изменений) |
| Позиция | `TransformMovementBodyComponent` на state authority | Все | `NetworkTransform` (без изменений); `_velocity` — известное отклонение, не в объёме |
| ID сущности | State authority при спавне (`onBeforeSpawned`) | Все | `[Networked] NetworkEntityIdValue` (без изменений) |
| Готовность компонентов, реестр | Локально на каждом пире (`Spawned` → `Despawned`) | Локальные потребители | Не реплицируется |

### Реплицируемые поля

| Поле | Тип | Владелец | Изменение |
| --- | --- | --- | --- |
| `EnemyNetworkEntityComponent.CurrentEntityState`, `PreviousEntityState` | `EnemyEntityState : byte` | корень врага | **Новые** (были `EnemyMovementStateComponent.CurrentState/PreviousState`, `int`) |
| `EnemyMovementStateComponent` | `NetworkBehaviour` | — | **Удалён**; у `NetworkObject` на один `NetworkBehaviour` меньше |
| `CurrentBehaviourState`, `PreviousBehaviourState`, `TargetEntityIdValue`, `DashStateValue`, `NetworkEntityIdValue` | как были | корень врага | Без изменений |

### Разделение `NetworkTick` / `ClientRender`, ресимуляция и прокси

| Где | Что выполняется |
| --- | --- |
| `NetworkTick` (только Host/Solo) | AI → кадр ввода → ESM (`Exit/Enter/Tick`, запись `[Networked]` состояния и модели рывка) → тело; время только `Runner.DeltaTime` и `TickTimer` |
| `ClientRender` | Защищённая диспетчеризация; врагам визуализация не нужна, ничего не пишется |
| Прокси/клиент | Не симулирует (`SetIsSimulated` для врага не вызывается, input authority нет); `ShouldSimulate()` в любом случае ложно; видит позицию и реплицируемое состояние |

Предсказания и ресимуляции у врага нет (нет input authority), поэтому `Runner.IsForward` не нужен. Плоские поля, оставшиеся в симуляции Host: кадр `EnemyInputSourceComponent` (перезаписывается AI каждый тик до ESM, порядок компонентов), кеши retarget в `EnemyBehaviourChasingState` и `_velocity` тела — допустимо для Host-only симуляции («кэши, которые можно восстановить»), новых плоских полей подзадача не вводит.

### Сетевые случаи (network `CASE-*`, для verification)

| Case | Что проверяется (наблюдатель) |
| --- | --- |
| Решение Host, клиент наблюдает | Клиент видит двигающегося врага; у его прокси `CurrentEntityState` проходит Idle → Locomotion и сходится с Host; позиции сходятся в допуске |
| Рывок Dash Enemy, клиент наблюдает | Прокси на клиенте проходит `Dash` и возвращается в Locomotion; смещение около `2.5`; `DashActionTimer` у клиента конечен |
| Поздний вход | Клиент, вошедший при уже живых врагах, получает правильное состояние и позиции, консоль чистая |
| Despawn врагов на Host (`F8`/`DespawnEnemies`) | У клиента записи врагов исчезают из реестра, исключений нет (сброс прокси-сущностей через `Despawned`) |
| Leave клиента | Враги на Host не затронуты, цель при необходимости переназначается (AI без изменений), консоль чистая |

Клиентских запросов (RPC) и предсказания нет — кейсы «Invalid request» и «Prediction» не применяются.

## Decisions and Open Questions

### Решения

| ID | Решение | Основание |
| --- | --- | --- |
| D1 | Перенос из `tg-11` с сохранением GUID: `EnemyMovementStateMachine`/`EnemyMovementState`/`EnemyMovementPayload`/`IEnemyMovementAbilityContributor` **переименовываются** (файл + `.meta`, `[MovedFrom]`), а не создаются заново, как у игрока в FEAT-001. `tg-11` удалял и создавал файлы с новыми GUID | Сохранение ссылок prefab без ручного переноса; единый способ с FEAT-001 |
| D2 | Ограничение `BaseEntityStateMachine.TState` ужесточается до `BaseEntityState<TStateType, TPayload>` (**закрывает REV-002**) | Единственные потребители (Player, Enemy, тест) уже подходят; контракт «состояния создают процессоры через `IClassFactory`» фиксируется на компиляции. Альтернатива (оставить) — только отложить тот же вопрос на каждую следующую машину |
| D3 | `movementStateTimerAccessor` → `entityStateTimerAccessor` в `DodgeProcessor`/`DashProcessor` и тесте (**закрывает REV-003 в части имён**). Вторая часть замечания (роль имени `NetworkEntityComponentLifecycleProcessor`) не переносится сюда: переименование типа FEAT-001, не нужное Enemy, затрагивает базовые классы и остаётся отложенной | Переименование безопасно: `ClassFactory` сопоставляет аргументы по типам, а не по именам |
| D4 | Процессоры Enemy создаются через `IClassFactory` (как у игрока, FEAT-001 D4, и в `tg-11`); для этого установщик Enemy привязывает `ClassFactory` и `TransformMovementBodyComponent`, а сериализованные ссылки `_movementBody` убираются. Альтернатива — оставить `new` и ссылки (меньше правок prefab, но у Enemy остаётся старая композиция, и боевые состояния FEAT-008/010 не получают единый путь) | DEC-003; `ARCHITECTURE_RULES` (`IClassFactory` там, где нужно создание) |
| D5 | `EnemyEntityState : byte` со значениями 0/1/2; состояние на корне; `ShouldSimulate()` базы без переопределения; `_inputSource` у машины остаётся сериализованным (внедрение `IEnemyInputAccessor` не вводится — потребитель один, префаб уже хранит ссылку) | Раскладка меняется всё равно; у врага нет input authority, и `HasSimulationAuthority` эквивалентно прежнему условию |
| D6 | **`BaseMovementState`, `BaseMovementStateMachine`, `IMovementStateDataAccessor/Mutator` не удаляются.** План и архитектура FEAT-001 предполагали их удаление в FEAT-002, но legacy `Prototype` (общая сборка `ProjectCore.Runtime`, `BasePlayerMovementState`, `IPlayerDataMutator`, `PlayerMovementStateMachine`) их использует, и без них сборка не компилируется. Удаляется только `EnemyMovementStateComponent`. Legacy вне поддерживаемого потока, его правка в объём не входит | Проверено поиском по `Assets`; `tg-11` тоже оставил их |
| D7 | Цепочка AI `EnemyDashAbilityConfig.CreateChaseAbilityProcessor` и `EnemyDashChaseAbilityProcessor` не переводятся на `IClassFactory` (в `tg-11` это сделано) | Это AI, а не ESM; подзадача «поведение без изменений» минимизирует правки; точка расширения не нужна до FEAT-008/010 |
| D8 | Объект `Movement` в prefab (хозяин машины и состояний) не переименовывается в `States` (как в `tg-11`); отладка Enemy (`EnemyDebugVisualizationComponent`) не получает канал состояния сущности | Тот же объект и у игрока; требование «debug visualization без изменений». Состояние наблюдается через публичные `CurrentEntityState`/`PreviousEntityState` |
| D9 | `EnemyInputSourceComponent.OnResetLocalRuntime` очищает кадр ввода | Единый шаблон сброса из FEAT-001; на живую сущность не влияет |

### Открытые вопросы и риски

Блокирующих вопросов, меняющих поведение, владение, сетевую авторитетность или контракты, нет. Для сведения координатора:

1. **Отступление от текста плана/FEAT-001 (D6).** План говорил об удалении `BaseMovementStateMachine`/`IMovementState*` в FEAT-002; это невозможно без правки legacy `Prototype`. Не меняет игровое поведение и принятые требования; координатору стоит скорректировать формулировку «удаляется» в плане или поручить удаление отдельному разрешённому изменению.
2. **Сетевая раскладка меняется** (перенос состояния на корень, `int` → `byte`, один `NetworkBehaviour` меньше). Риск: остаточные ссылки на удалённый компонент в `NetworkObject`/prefab. Смягчение: правка через Unity-API, проверка `NetworkedBehaviours`, тест prefab на отсутствие `Missing Script`, PlayMode-спавн обоих врагов, сетевые CASE.
3. **DI-композиция процессоров переносит ошибки привязки в рантайм**; сопоставление дополнительных аргументов (два `Func`, `float`, enum) — тест композиции с настоящим `DiContainer`.
4. **Конфликт имён на корне:** публичное `CurrentState` у врага — поведенческое, а состояние сущности — явная реализация `IStateDataAccessor<EnemyEntityState>`. Потребители внутри контекста работают через интерфейсы DI, не через тип корня (`EnemyBehaviourChasingState`, `EnemyEntityStateMachine`); тесты и playtest используют `CurrentEntityState`.
5. **Устаревший Smoke-сценарий** `Tools/AI/Playtest/Scenarios/Smoke-TechnicalPrototype.cs` не компилируется на этой базе (известно с FEAT-001), поэтому сценарии подзадачи — собственные, в `.ai/features/tg-22-combat-system/playtest/`.
6. **Известные отклонения без изменений:** `EnemySpawnComponent.Update` (клавиатура в `Update`, FEAT-017) и `TransformMovementBodyComponent._velocity` (плоское поле; на Host-only врагах ресимуляции нет, поэтому не блокирует).

## Planned Verification

Все проверки ниже — планируемые, не выполненные.

### EditMode (`TechnicalPrototype/Tests/Editor`, `GameCore/Tests/Editor`)

| Тест | Ожидаемый результат |
| --- | --- |
| `EnemyEntityStateCompositionTests` (новый; настоящий `DiContainer` + `ClassFactory` + заглушки тела, пробы, таймера, `IEnemyDashStateMutator`, `IEnemyAbilityCollection`) | Все три состояния инициализируются без ошибок DI; Idle: направление → `Locomotion`, без направления → `Idle`; Locomotion без направления → `Idle`; при запросе рывка с контрибьютором Idle/Locomotion → `Dash` и вызывается `StartDash` с параметрами конфига; блокированный путь рывка рывок не запускает; Dash по `IsStateTimerFinished` или препятствию → `Locomotion`; `Exit` Dash вызывает `StopDash`; без контрибьютора состояния Dash в словаре нет |
| `MovementStateConfigurationTests` (обновление) | Невалидная длительность `DashMovementConfig` бросает при `Init` с именем конфига; валидное состояние инициализируется без доступа к вводу/симуляции; заглушка тела реализует и `IMovementCollisionBodyAccessor` |
| `EnemyPrefabTests` (обновление) | Оба префаба: нет `Missing Script`; корень ссылается на `_entityStateMachine`, нет `_movementStateComponent`; у `EnemyLocomotionState`/`EnemyDashState`/`EnemyDashAbilityComponent` нет `_movementBody`; у установщика `_movementBody` указывает на `TransformMovementBodyComponent`; `EnemyEntityStateMachine` на объекте `Movement` ссылается на Idle/Locomotion и `EnemyInputSourceComponent`; список `NetworkedBehaviours` у `NetworkObject` совпадает с `NetworkBehaviour` префаба; Dash-вариант: `_dashState`, `_abilityComponents[0]`, конфиги |
| `EntityStateMachineTests` (GameCore, существующий) | Остаётся зелёным при ужесточённом ограничении (`TestStateImpl : BaseEntityState`) |
| `DodgeProcessorTests`, `PlayerEntityStateCompositionTests`, `MovementTransitionProcessorTests`, `NetworkEntityComponentLifecycleTests` | Зелёные; в `DodgeProcessorTests` обновлён именованный аргумент |

Также проверки по `AGENTS.md`: `validate-unity.ps1` (компиляция в Editor, включая legacy `Prototype`), `Validate-Architecture.ps1 -Mode Strict` (папки/суффиксы), `Validate-WorkflowState.mjs`, `git diff --check`; `dotnet build` как запасной вариант только при актуальном csproj.

### PlayMode (класс XL; `Template/Tests/Play`, существующая сборка и вспомогательные приёмы `PlayerEntityStatePlayModeTests`/`ApplicationStartupPlayModeTests`)

| Сценарий | Ожидаемое наблюдаемое |
| --- | --- |
| `ApplicationStartupPlayModeTests.SoloEnemySpawnRegistersParentsAndClearsOnlyEnemies` (обновление) | Тот же сценарий, но с `EnemyEntityStateMachine` вместо `EnemyMovementStateMachine`, без `EnemyMovementStateComponent`; у каждого врага `CurrentEntityState == Locomotion`/`Idle` согласуется с поведением Chasing и движением; враги сдвигаются за 5 с |
| `EnemyEntityStatePlayModeTests` (новый) — Enemy | После спавна `EnemyEntityStateMachine.IsComponentAvailable`, все компоненты `IsInitialized`; через тики `CurrentEntityState` проходит Idle → Locomotion; запись в реестре есть |
| То же — Dash Enemy | При подходе к игроку `CurrentEntityState` проходит `Dash` ровно один раз, `DashActionTimer.IsRunning` в Dash и сброшен после; смещение за Dash около `2.5` (допуск по измерению baseline), возврат в Locomotion; повторный рывок в течение перезарядки (10 с) не стартует |
| То же — Despawn и повторный спавн | После despawn реестр без врага, `IsInitialized == false` у компонентов (до уничтожения объекта), нет исключений; новый враг получает новый ID и проходит те же состояния |

### Agent playtest (`Invoke-Playtest.ps1`, сценарии в `.ai/features/tg-22-combat-system/playtest/`; номера CASE уточняет координатор)

Наблюдаемое состояние: `EnemyNetworkEntityComponent.CurrentEntityState/PreviousEntityState`, `CurrentBehaviourState`, `TargetEntityId`, `DashActionTimer.IsRunning`/`IsDashCooldownFinished`, `transform.position`, `NetworkEntityRegistry.GetByType(EnemyNetworkEntityConstants.Enemy)`, `EnemyEntityStateMachine.IsComponentAvailable`. Спавн — `EnemySpawnComponent.SpawnEnemy()/SpawnDashEnemy()` на Host/Solo (сцена-объект, поиск через `FindFirstObjectByType`).

| CASE | Уровень ввода и режим | Ожидаемое |
| --- | --- | --- |
| Baseline (до реализации, на текущем HEAD) | `StartSinglePlayer`, игрок неподвижен | Сценарий записывает в `.ai/evidence/`: время до первой смены позиции Enemy, дистанцию остановки до игрока, у Dash Enemy — время до первого рывка, смещение и длительность рывка (по `DashActionTimer`, общему для старого и нового кода) |
| Solo: Enemy преследует | Enemy спавнится, игрок неподвижен; без ввода игрока | `CurrentEntityState`: Idle → Locomotion; позиция приближается к игроку и останавливается на прежней дистанции в допуске baseline; консоль без ошибок |
| Solo: Dash Enemy | Dash Enemy спавнится на удалении, игрок неподвижен | `Locomotion → Dash → Locomotion`, смещение за Dash около 2.5 (допуск как в baseline), длительность около 0.5 с, `IsDashCooldownFinished == false` после, второй рывок не раньше 10 с; AI-состояние остаётся `Chasing` |
| Despawn/respawn | `DespawnEnemies()`, затем повторный спавн | Реестр пуст и снова содержит нового врага с новым ID и состоянием Idle → Locomotion; консоль чистая |
| Host + Client (`-Network -NetworkProfile standard`) | Host спавнит Enemy и Dash Enemy; клиент наблюдает; затем клиент выходит и входит позже | Клиент видит врагов и их `CurrentEntityState` (прокси), позиции сходятся с Host в допуске (по образцу `Network-Move-TechnicalPrototype`); Dash виден на клиенте; после despawn на Host записи исчезают у клиента; поздний вход — корректное состояние; консоль чистая |

Ограничение: rejoin одного клиента внутри одной Play-сессии харнесс не гарантирует; поздний вход проверяется как «вход при уже живых врагах». Ручная проверка разработчика: враги ведут себя как раньше в Solo и Host+Client.

## Acceptance

Черновик, ожидает решения. Это не первая архитектура класса XL в MS-1 (первой была FEAT-001), поэтому в Automatic документ получает `agent_passed` после самопроверки; принятие разработчика не записано. Основание для принятия: перенос `EnemyEntityStateMachine`/`EnemyEntityState`/`EnemyEntityPayload`/`IEnemyEntityStateContributor`, состояние на корне, `EnemyMovementStateComponent` удалён, закрытие REV-002 (ужесточение `TState`) и REV-003 (имена таймера), отступление D6 (старые базы движения остаются из-за legacy `Prototype`).
