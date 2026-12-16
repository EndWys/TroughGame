# Subtask Architecture

Фича `tg-22-combat-system`, подзадача FEAT-001, класс XL, режим Automatic. Источники: `requirements.md` (ред. 1), `feature-plan.md` (раздел FEAT-001), DEC-001..003, код `main` (база `94ac4ee`), ветка `feature/tg-11-combat-system` (коммиты `5719088`, `85cc6a7`, `74ccea9` и жизненный цикл из `8bb1fa0`; читалась только на чтение), `docs/NETWORK_STANDARD.md`, `docs/ARCHITECTURE_RULES.md`, `docs/CONVENTIONS.md`, `unity-networking` (в т.ч. `network-state-machine.md`). Все типы, сигнатуры и код ниже — **предложения**; существующее на `main` помечено отдельно.

## Subtask and Scope

**FEAT-001 — единая Entity State Machine игрока и жизненный цикл компонентов сущности (DEC-003).**

Результат: игрок ходит и уклоняется ровно как на `main`, но состояние сущности ведёт общая Entity State Machine (ESM), а компоненты сетевой сущности получают единый контракт «готов / доступен / сброс локального рантайма», и `Despawned` отменяет всё, что сделано в `Spawned`/`Init`. Это основа для FEAT-002 (Enemy на той же базе) и всех боевых подзадач.

Требования: RQ-001 и RQ-007 (только основа: Dodge остаётся действием в машине состояний сущности), RQ-013 (согласованность Host/клиент, тики симуляции — без регресса). Приёмочных `AC-*` подзадача не закрывает (см. план: «поведение без AC»).

Граница. **Входит:** базовые `BaseEntityState`/`BaseEntityStateMachine`, контракт таймера состояния сущности, перевод Player на `PlayerEntityStateMachine`/`PlayerEntityState`/`PlayerEntityPayload`, создание состояний и процессоров через DI (`IClassFactory`), жизненный цикл компонентов (`INetworkEntityComponent`, базовые классы, корень, реестр), механические правки всех реализаторов контракта (включая Enemy и legacy `Prototype`, чтобы единая сборка компилировалась), тесты, обновление документации. **Не входит:** любая боевая логика; фазы Dodge и неуязвимость (FEAT-004); новый канал ввода/буфер (`PlayerInputData.DodgePressed`, `InputBufferController.BeginAction/EndAction` не меняются, FEAT-005); перевод Enemy на ESM и удаление `EnemyMovementStateComponent`/`BaseMovementStateMachine`/`IMovementState*` (FEAT-002); анимации и новые состояния. Что из плана сужено и почему — в «Decisions and Open Questions» (уровни объёма жизненного цикла).

## Expected Behavior

**Игровое поведение: без изменений.** Idle/Locomotion/Dodge, скорость ходьбы и Dodge (`DodgeMovementConfig`: скорость 8, длительность 0,2 с, один сегмент на `TickTimer`), буфер Dodge 0,15 с и его блокировка, 4-направленный facing, анимации (`AnimatorController_Player_Movement`, параметр `MovementState` с числовыми значениями 0/1/2), камера, `TargetableNetworkEntityComponent`. Dodge по-прежнему стартует только при направлении ввода (`PlayerInputSourceComponent` буферизует команду лишь при `MoveDirection.sqrMagnitude > 0`).

**Меняется (внутри, наблюдаемо только в отладке и тестах):**

| Было на `main` | Станет | Наблюдаемое следствие |
| --- | --- | --- |
| `PlayerMovementStateMachine` на `BaseMovementStateMachine`; состояния `BaseMovementState`, процессоры собирает `new` | `PlayerEntityStateMachine` на `BaseEntityStateMachine`; состояния `BaseEntityState`, процессоры создаёт `IClassFactory` | Имена типов/полей (`CurrentState` те же, `MovementStateTimer` → `EntityStateTimer`), поведение то же |
| Компонент: `Init/NetworkTick/ClientRender` виртуальны, нет понятия «готов» | Шаблонные методы `OnInitialize/OnNetworkTick/OnClientRender/OnResetLocalRuntime`; `NetworkTick`/`ClientRender` вызываются только у доступного компонента (`IsComponentAvailable`) | Недоинициализированная/отключённая (`!isActiveAndEnabled`)/уже сброшенная сущность не тикает |
| `Despawned` корня только снимает запись реестра по текущему `EntityId` | `Despawned` сбрасывает компоненты в обратном порядке и снимает запись реестра по **сохранённому** ID | Нет «хвостов» в реестре и у компонентов после despawn/leave; после `hasState == false` ID не читается из `[Networked]` |
| Сбой в `Spawned` оставлял сущность полуинициализированной и тикающей | Откат: сброс уже инициализированных компонентов, исключение пробрасывается, тик/рендер пропускаются | Меняется только путь ошибки |

Отключённых (`m_Enabled: 0`/неактивных) компонентов в префабах Player, Enemy и Dash Enemy нет (проверено по YAML), поэтому добавление `isActiveAndEnabled` в доступность поведение игрока и врагов не меняет.

## Key Execution Chains

**A. Spawn (на каждом пире).** Host спавнит игрока через `NetworkEntitySpawner` → `PlayerNetworkEntityFactory` (ID в `onBeforeSpawned`, без изменений) → Fusion вызывает `Spawned` на корне `PlayerNetworkEntityComponent` → `NetworkEntityComponentLifecycleProcessor.Initialize(...)` → `BeforeComponentsInitialized` (`Runner.SetIsSimulated(Object, true)` только для state/input authority) → регистрация в реестре с запоминанием ID → `CreateComponents()` → для каждого компонента `Init()` → `OnInitialize()`. У `PlayerEntityStateMachine`: строит словарь состояний, вызывает `state.Init()` у каждого (состояние создаёт свои процессоры через `IClassFactory`); если `HasSimulationAuthority`, `ChangeState(Idle)` → `AfterComponentsInitialized` (перенос в контейнер сущностей, `Notify` текущего состояния и facing медиатору → аниматор Idle). Только после успешного обхода корень считается инициализированным.

**B. Тик ходьбы.** Input authority: `PlayerNetworkInputComponent.OnInput` → `PlayerInputData` (без изменений). Каждый `FixedUpdateNetwork` корня (только если `IsInitialized`): `PlayerInputSourceComponent.OnNetworkTick` читает `GetInput` → кадр ввода → `PlayerEntityStateMachine.OnNetworkTick` (`ShouldSimulate()` = `HasSimulationAuthority`) → payload из `IPlayerInputAccessor.Input` → `UpdateStates(payload)`: процессоры текущего состояния по порядку (Idle: facing → переход в Dodge по буферу → переход в Locomotion; Locomotion: facing → Dodge → скорость → переход в Idle) → при смене `ChangeState` (`Exit`/запись `[Networked]` `CurrentState`/`PreviousState`/`Enter`) → `TransformMovementBodyComponent.OnNetworkTick` двигает тело → `NetworkTransform`. Прокси не симулируется: состояние приходит репликацией, `OnChangedRender` → `NotifyEntityStateChanged` → медиатор → `PlayerAnimatorComponent`.

**C. Dodge.** `DodgePressed` + направление → `PlayerInputSourceComponent` кладёт команду в буфер (0,15 с, `InputBufferController`) → `DodgeTransitionProcessor` в Idle/Locomotion видит команду → `ChangeState(Dodge)` → `PlayerDodgeState.Enter`: `BeginAction` (снимает команду из буфера и блокирует ввод), `StartStateTimer(0.2 с)` (`TickTimer.CreateFromSeconds`) → каждый тик `DodgeProcessor` задаёт скорость `direction × 8`, по `IsStateTimerFinished` обнуляет скорость и возвращает Locomotion → `Exit`: `EndAction`, `StopStateTimer`. Всё состояние — `[Networked]` на корне; при ресимуляции клиента `Enter` повторяется над откатанным буфером и таймером и даёт тот же результат.

**D. Despawn / leave.** Fusion `Despawned(runner, hasState)` на корне → `_lifecycle.Reset(ResetLocalRuntime)` → у каждого компонента в обратном порядке `ResetLocalRuntime()` → `OnResetLocalRuntime` (тело обнуляет скорость, `CameraTargetComponent` снимает регистрацию, медиатор очищает обработчики, источник ввода сбрасывает кадр) → список компонентов очищается → `NetworkEntityRegistry.Unregister(entity, savedId)`. Собственный `Despawned` дочернего `NetworkBehaviour` (камера) повторно вызывает идемпотентный сброс. Новый вход (rejoin) создаёт новую сущность по цепочке A, остаточного состояния у неё нет.

**E. Сбой инициализации.** Исключение (например, невалидный `DodgeMovementConfig`) в `Init` любого компонента → `Initialize` сбрасывает всё уже инициализированное в обратном порядке, пробрасывает исходную ошибку (ошибку сброса — `AggregateException`) → корень не `IsInitialized`, `FixedUpdateNetwork`/`Render` ничего не делают.

## Entities

### Scripts and Types

Контекст/фича-владельцы: **GameCore / NetworkEntities** (база сущностей и состояний), **GameCore / Movement, MovementSimulation, CameraTarget** (адаптация реализаторов), **TechnicalPrototype / Player** (Player ESM), **TechnicalPrototype / Enemy** и **legacy Prototype** (только компиляция).

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `INetworkEntityComponent` (`NetworkEntities/Abstract`) | change | + `bool IsInitialized`, `bool IsComponentAvailable`, `void ResetLocalRuntime()`. `HasValidNetworkContext`/`HasSimulationAuthority` остаются публичными членами базовых классов, не интерфейса | GameCore NetworkEntities; контракт для всех реализаторов |
| `BaseNetworkEntityComponent` | change | `Init/NetworkTick/ClientRender/ResetLocalRuntime` становятся невиртуальными и делегируют в `protected virtual OnInitialize/OnNetworkTick/OnClientRender/OnResetLocalRuntime`; `NetworkTick`/`ClientRender` идут только при `IsComponentAvailable`; `HasValidNetworkContext`, `HasSimulationAuthority`, `IsInitialized`, `IsComponentAvailable` | `ParentNetworkBehaviour` из DI (как сейчас) |
| `BaseNetworkEntityBehaviourComponent` | new | То же для компонентов, которые обязаны быть `NetworkBehaviour` (`TransformMovementBodyComponent`, `CameraTargetComponent`, `EnemyMovementStateComponent`); логика через общий `NetworkEntityComponentLifecycleProcessor` | GameCore NetworkEntities |
| `NetworkEntityComponentLifecycleProcessor` (`NetworkEntities/Other/Processors`) | new | `Initialize(initialize, reset)` с откатом, `Reset`, `IsInitialized`, `HasValidNetworkContext(parent)`, статический `ResetComponents(list)` в обратном порядке с `AggregateException`. Перенос из `tg-11` как есть | GameCore NetworkEntities; plain C#, без статического состояния |
| `BaseNetworkEntityCompositeComponent` | change | `OnInitialize/OnNetworkTick/OnClientRender`; `OnResetLocalRuntime` сбрасывает детей в обратном порядке и очищает список | как сейчас |
| `BaseNetworkEntityRoot` | change | `Spawned` → `_lifecycle.Initialize`, `Despawned` → `_lifecycle.Reset`; `FixedUpdateNetwork`/`Render` пропускаются без `IsInitialized`; запоминает `_registeredEntityId` и снимает запись реестра по нему. Публичный API не меняется | `[Networked] NetworkEntityIdValue` без изменений; `BeforeComponentsInitialized/AfterComponentsInitialized/CreateComponents` те же |
| `NetworkEntityRegistry` | change | `internal Unregister(BaseNetworkEntityRoot, NetworkEntityIdData)`; публичный `Unregister(entity)` вызывает его с текущим `EntityId` | реестр локален пиру, не реплицируется |
| `BaseNetworkEntityStateMachine<…>` | reuse | Без изменений логики; только перестаёт быть источником `Init/NetworkTick` (их заменяет шаблонный метод базового компонента) | `IStateDataMutator<TState>` из DI |
| `BaseEntityState<TStateType, TPayload>` (`Abstract`) | new | `BaseProcessorsBasedMonoBehaviourState` + `[Inject] IClassFactory` + `protected TProcessor CreateProcessor<TProcessor>(params object[])`. **Без `Restore()`** | GameCore NetworkEntities → Template (`ProjectCore.Template`: разрешённое направление GameCore → Template) |
| `BaseEntityStateMachine<TStateType, TState, TPayload>` (`Abstract`) | new | Заменяет роль `BaseMovementStateMachine`: `OnInitialize` (словарь состояний, `state.Init()`, `ChangeState(InitialState)` при `ShouldSimulate()`), `OnNetworkTick` (`ShouldSimulate()` → `TryGetPayload` → `BeforeStateUpdate` → `UpdateStates`). **Без полей `_restartRequested`/`_enteredState`**, без `IEntityStateRestart` | `where TState : BaseEntityState<TStateType, TPayload>`; `ShouldSimulate()` по умолчанию `HasSimulationAuthority` |
| `IEntityStateTimerAccessor` / `IEntityStateTimerMutator` (`Abstract`) | new | Заменяют `IMovementStateTimerAccessor/Mutator` (`bool IsStateTimerFinished`; `StartStateTimer(float seconds)`, `StopStateTimer()`). Хранение — `[Networked] TickTimer` на корне, как сейчас | Реализует корень сущности |
| `IMovementStateTimerAccessor` / `IMovementStateTimerMutator` | change (delete) | Удаляются; потребители переходят на `IEntityStateTimer*` | — |
| `DodgeProcessor<,>`, `DashProcessor<,>`, `IEnemyDashStateAccessor` | change | Только тип интерфейса таймера (`IEntityStateTimerAccessor`); логика не меняется | GameCore Movement / Enemy |
| `BaseMovementStateMachine<…>` | change | Только `Init/NetworkTick` → `OnInitialize/OnNetworkTick`; остаётся ради Enemy до FEAT-002, где удаляется | GameCore Movement |
| `CameraTargetComponent`, `TransformMovementBodyComponent` | change | База → `BaseNetworkEntityBehaviourComponent`; `CameraTarget`: регистрация в `OnInitialize`, снятие в `OnResetLocalRuntime` (и `Despawned`/`OnDestroy` вызывают сброс); тело: `OnNetworkTick` по `HasSimulationAuthority`, `OnResetLocalRuntime` обнуляет `_velocity` | `_velocity` по-прежнему обычное поле (известное отклонение, не в объёме) |
| `PlayerEntityStateMachine` (было `PlayerMovementStateMachine`) | change (rename) | `BaseEntityStateMachine<PlayerEntityState, BaseEntityState<PlayerEntityState, PlayerEntityPayload>, PlayerEntityPayload>`; `[MovedFrom]`; payload из `IPlayerInputAccessor` (вместо сериализованной ссылки на `PlayerInputSourceComponent`) | Player; файл переименовывается вместе с `.meta` (GUID сохраняется) |
| `PlayerEntityState` (было `PlayerMovementState`) | change (rename) | `byte`: Idle=0, Locomotion=1, Dodge=2; значения не меняются (на них завязан аниматор). Новые состояния только в конец | сетевая раскладка: тот же тип `byte` |
| `PlayerEntityPayload` (было `PlayerMovementPayload`) | change (rename) | `readonly struct`: `PlayerInputFrameData Input`, `ILocomotionPayload.Direction => Input.Direction` | DataHolders/Payloads |
| `PlayerEntityStateChangedPayload` (было `PlayerMovementStateChangedPayload`) | change (rename) | `CurrentEntityState`, `PreviousEntityState` | MediatorEventPayloads |
| `PlayerIdleState`, `PlayerLocomotionState`, `PlayerDodgeState` | change | База `BaseEntityState<…>`; `[Inject]` вместо сериализованных `_movementBody`; процессоры через `CreateProcessor<…>`; логика переходов и `Enter/Exit` Dodge прежние (`BeginAction`/`EndAction`, `StartStateTimer`/`StopStateTimer`) | `MovedFrom` сохраняется |
| `PlayerNetworkEntityComponent` (корень) | change | Реализует `IStateDataMutator<PlayerEntityState>` (вместо `IMovementStateDataMutator`) и `IEntityStateTimerMutator`; `MovementStateTimer` → `EntityStateTimer`; поле `_entityStateMachine` с `[FormerlySerializedAs("_movementStateMachine")]`; `NotifyEntityStateChanged`; из публичного API уходят `CurrentMovementStates/PreviousMovementStates/ChangeMovementState` | Единственный владелец `[Networked]` состояния |
| `PlayerInputSourceComponent` | change | Реализует `IPlayerInputAccessor`; `OnInitialize/OnNetworkTick/OnResetLocalRuntime`; поведение чтения `GetInput` и буферизации Dodge прежнее; `TryGetInput` остаётся для отладки | входит в `CreateComponents()` первым (продюсер до потребителя) |
| `IPlayerInputAccessor` (`Player/Abstract`) | new | `PlayerInputFrameData Input { get; }` — кадр текущего тика, нулевое направление при отсутствии ввода (как сейчас делает машина) | Привязывается установщиком |
| `PlayerMediatorComponent` | change | `OnInitialize` (обработчики), `OnResetLocalRuntime` (очистка), `Notify` — no-op пока не инициализирован; обработчик состояния принимает `PlayerEntityStateChangedPayload`; неизвестное состояние — `ArgumentOutOfRangeException` как сейчас | Presentation только через payload |
| `PlayerAnimatorComponent`, `PlayerDebugVisualizationComponent` | change | Тип enum и имя таймера; имена параметров аниматора и каналов отладки не меняются | — |
| `PlayerNetworkEntityInstaller` | change | + `ClassFactory` (`AsSingle`, в контейнере сущности), `TransformMovementBodyComponent` (интерфейсы, `FromInstance`), `IPlayerInputAccessor` (`FromInstance`), `IEntityStateRestart` **не** добавляется | Composition root; только привязки |
| `EnemyAbilityCollectionComponent`, `EnemyInputSourceComponent`, `EnemyBehaviourStateMachine` | change | Механически `Init/NetworkTick` → `OnInitialize/OnNetworkTick` | Логика не меняется; Enemy ESM — FEAT-002 |
| `EnemyMovementStateComponent` | change | База `NetworkBehaviour + INetworkEntityComponent` → `BaseNetworkEntityBehaviourComponent` (пустые `Init/NetworkTick/ClientRender` уходят); удаляется в FEAT-002 | GUID скрипта сохраняется |
| legacy `Prototype`: `ClimbDetectorComponent`, `GroundDetectorComponent`, `PlayerCameraComponent`, `PlayerPoseComponent`, `PlayerMediatorComponent` | change | Только механический перевод override на `OnXxx` (контекст вне поддерживаемого потока, но в общей сборке `ProjectCore.Runtime`; без этого сборка не компилируется) | Поведение legacy не проверяется |
| Тесты | см. «Planned Verification» | — | — |

### Prefabs

| Entity | State | Concrete Role / Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Player_NetworkEntity.prefab` | change | Объект `Movement`: скрипт `PlayerEntityStateMachine` (тот же GUID, класс переименован), убрано поле `_inputSource`; у `PlayerIdleState`/`PlayerLocomotionState`/`PlayerDodgeState` убрано `_movementBody` (через DI), `_locomotionMovementConfig`/`_dodgeMovementConfig` остаются; корень: `_movementStateMachine` → `_entityStateMachine` (сохраняется ссылка по `FormerlySerializedAs`); `PlayerNetworkEntityInstaller`: новые сериализованные `_inputSource`, `_movementBody`. Иерархия (`Visual`, `Movement`) и порядок компонентов не меняются | Все GUID скриптов и `fileID` объектов сохраняются; правка через Unity-API/сериализацию, не ручной перенос |
| `Prefab_Enemy_NetworkEntity.prefab`, `Prefab_Enemy_Dash_NetworkEntity.prefab` | reuse | YAML не меняется: переименований у Enemy нет, `EnemyMovementStateComponent` сохраняет GUID. Проверяется тестами и PlayMode | — |

### Other Assets

| Entity | State | Concrete Role / Change | Key References |
| --- | --- | --- | --- |
| `AnimatorController_Player_Movement.controller` | reuse | Параметры `MovementState`/`DirectionX`/`DirectionY` и состояния Idle/Locomotion/Dodge не меняются; значения `PlayerEntityState` = прежние | `PlayerPrefabTests` |
| `Config_TechnicalPrototype_Player_Dodge`, `Config_TechnicalPrototype_Player_Locomotion` | reuse | Те же значения (Dodge: скорость 8, 0,2 с) | `PlayerDodgeState`, `PlayerLocomotionState` |
| `docs/features/NETWORK_ENTITIES.md` | change | Новый раздел «Component lifecycle»: Init/Reset, доступность, `Despawned` сбрасывает компоненты, реестр снимается по сохранённому ID | Обновляется в этой подзадаче (план) |
| `docs/NETWORK_STANDARD.md` | change | Ссылка `NotifyMovementStateChanged` → `NotifyEntityStateChanged` (раздел Change Detection); при необходимости фраза о гарде `IsComponentAvailable` | — |
| `.claude/skills/unity-networking/references/network-state-machine.md`, `replicated-state.md` | change | Эталон `PlayerEntityStateMachine`/`BaseEntityStateMachine`, имена в примере; правило «повторный вход и восстановление выводятся из сетевых данных, не из полей» | Обновляется в этой подзадаче (план) |

## Key Code or Pseudocode

Все фрагменты — иллюстрации предлагаемых API, не готовая реализация и не доказательство компиляции.

**1. Шаблонный метод жизненного цикла компонента** (перенос из `tg-11`; тот же код в `BaseNetworkEntityBehaviourComponent`). `Init` публикует готовность только после успеха и откатывает при сбое; `NetworkTick`/`ClientRender` недоступны вне `IsComponentAvailable`, поэтому наследникам не нужны собственные проверки `Object.IsValid`.

```csharp
// proposed
public bool IsComponentAvailable =>
    IsInitialized && HasValidNetworkContext && isActiveAndEnabled;

public void Init() => _lifecycle.Initialize(OnInitialize, OnResetLocalRuntime);
public void NetworkTick() { if (IsComponentAvailable) OnNetworkTick(); }
public void ClientRender() { if (IsComponentAvailable) OnClientRender(); }
public void ResetLocalRuntime() => _lifecycle.Reset(OnResetLocalRuntime);
```

**2. Корень: `Despawned` отменяет `Spawned`.** ID берётся из сохранённого поля, потому что при `hasState == false` `[Networked]`-значение недоступно (`NetworkBehaviour.Despawned`: «if the state of the behaviour is still accessible»).

```csharp
// proposed
public override void Spawned() => _lifecycle.Initialize(InitializeRuntime, ResetLocalRuntime);
public override void Despawned(NetworkRunner runner, bool hasState) => _lifecycle.Reset(ResetLocalRuntime);

private void ResetLocalRuntime()
{
    try { NetworkEntityComponentLifecycleProcessor.ResetComponents(_components); }
    finally { _components.Clear(); _networkEntityRegistry?.Unregister(this, _registeredEntityId); _registeredEntityId = NetworkEntityIdData.None; }
}
```

**3. Базовая машина без флагов.** Тик целиком выводится из `[Networked]` состояния и кадра ввода; «уже сделано»/«нужен повтор» нигде не хранится в обычных полях (см. решение D2).

```csharp
// proposed
protected override void OnInitialize()
{
    InitializeStateMachine();
    foreach (TState state in States.Values) state.Init();   // processors are created here via IClassFactory
    if (ShouldSimulate()) ChangeState(InitialState);
}

protected override void OnNetworkTick()
{
    if (!ShouldSimulate() || !TryGetPayload(out TPayload payload)) return;
    BeforeStateUpdate(payload);
    UpdateStates(payload);
}
```

**4. Состояние создаёт процессоры через DI** (по DEC-003/плану). Необычные аргументы (конфиг, значение enum, id команды) передаются дополнительными параметрами, остальное резолвит контейнер сущности.

```csharp
// proposed: PlayerIdleState
protected override IReadOnlyList<IStateProcessor<PlayerEntityState, PlayerEntityPayload>> CreateProcessors() =>
    new IStateProcessor<PlayerEntityState, PlayerEntityPayload>[]
    {
        CreateProcessor<PlayerFourDirectionalFacingProcessor<PlayerEntityState, PlayerEntityPayload>>(),
        CreateProcessor<DodgeTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
            MovementInputCommandConstants.DodgeCommandId, PlayerEntityState.Dodge),
        CreateProcessor<DirectionalLocomotionTransitionProcessor<PlayerEntityState, PlayerEntityPayload>>(
            PlayerEntityState.Locomotion),
    };
```

Порядок процессоров тот же, что в `main` (facing → Dodge → Locomotion); `PlayerDodgeState` создаёт `DodgeProcessor<…>` с `_dodgeMovementConfig` и `PlayerEntityState.Locomotion`.

**5. Payload и машина игрока.**

```csharp
// proposed
public readonly struct PlayerEntityPayload : ILocomotionPayload
{
    public PlayerEntityPayload(PlayerInputFrameData input) { Input = input; }
    public PlayerInputFrameData Input { get; }
    Vector2 ILocomotionPayload.Direction => Input.Direction;
}

protected override bool TryGetPayload(out PlayerEntityPayload payload)
{
    payload = new PlayerEntityPayload(_input.Input);   // IPlayerInputAccessor, injected
    return true;
}
```

**6. Привязки установщика** (контейнер сущности, `GameObjectContext`).

```csharp
// proposed: PlayerNetworkEntityInstaller.BindAdditionalComponents
Container.BindInterfacesAndSelfTo<ClassFactory>().AsSingle();                       // container of this entity
Container.BindInterfacesAndSelfTo<TransformMovementBodyComponent>().FromInstance(_movementBody).AsSingle();
Container.Bind<IPlayerInputAccessor>().FromInstance(_inputSource).AsSingle();
// existing: PlayerMediatorComponent, InputBufferController
```

`ClassFactory` обязан быть привязан именно здесь: `IClassFactory` держит `DiContainer`, в котором он создан (`ARCHITECTURE_RULES`, Dependency Injection), а процессорам нужны привязки сущности (`IInputBufferController`, `IPlayerFacingDirectionMutator`, `IEntityStateTimerAccessor`, `IMovementBodyVelocityMutator`).

## Dependencies on Other Systems and Features

| Dependency | Why / how used | Boundary |
| --- | --- | --- |
| Template `BaseProcessorsBasedMonoBehaviourState`, `IClassFactory`/`ClassFactory` | База состояния и создание процессоров с Zenject-инъекцией | GameCore → Template разрешено; Template не меняется |
| Shared `IStateDataMutator<T>`, `IStateProcessor`, `IState` | Контракт состояния/машины; корень игрока реализует `IStateDataMutator<PlayerEntityState>` | Shared не меняется (в `tg-11` лишние правки `BaseStateProcessor` не переносятся) |
| GameCore Movement (`DodgeProcessor`, `LocomotionProcessor`, `*TransitionProcessor`, конфиги) | Логика Idle/Locomotion/Dodge не переписывается, процессоры переиспользуются | Меняется только тип интерфейса таймера |
| GameCore Input (`InputBufferController`, `InputBufferStateModel`, `IInputBufferStateMutator`) | Буфер Dodge и блокировка | Без изменений контракта и сетевой раскладки (FEAT-005) |
| Fusion 2.0.9 (`NetworkBehaviour.Spawned/Despawned(hasState)`, `TickTimer`, `Runner.SetIsSimulated`) | Жизненный цикл и таймеры | Только API SDK; поведение `OnChangedRender` не для начального значения учтено (начальное — в `AfterComponentsInitialized`) |
| FEAT-002 (Enemy) | Использует `BaseEntityStateMachine`, `BaseEntityState`, `IEntityStateTimer*`, `BaseNetworkEntityBehaviourComponent`; удаляет `BaseMovementStateMachine`, `BaseMovementState`, `IMovementState*`, `EnemyMovementStateComponent` | FEAT-001 оставляет их компилируемыми и рабочими |
| FEAT-004/005/006 | Берут расширения, не входящие сюда: тиковый API таймера и фазы (004), повторный вход, направление атаки и расширение ввода (005), `INetworkEntityIdAccessor`/`IEntityPositionAccessor` и регистрации hurtbox через жизненный цикл (006) | См. решение D5 |

## Runtime Details

### Инициализация, готовность, очистка

- Порядок инициализации: `Spawned` корня → `BeforeComponentsInitialized` → регистрация в реестре → `CreateComponents()` → `Init()` каждого компонента в порядке списка → `AfterComponentsInitialized`. Порядок `CreateComponents()` у Player остаётся (`_inputSourceComponent` первым, затем mediator, ESM, тело, камера, targetable): он же порядок тика — продюсер ввода перед потребителем.
- Инъекция `[Inject]` выполняется контейнером сущности до `Spawned`; `Awake/Start` в новых типах не используются.
- Готовность: `IsInitialized` ставится после успешного `OnInitialize` и снимается в начале любого сброса; `IsComponentAvailable` дополнительно требует валидный сетевой контекст (`Object.IsValid`, `Runner != null`) и `isActiveAndEnabled`.
- Очистка: единая точка `ResetLocalRuntime`; сбрасывает только локальное (`_velocity`, кадр ввода, обработчики медиатора, регистрация камеры, реестр). Ничего реплицируемого сброс не пишет.
- Подписок и асинхронной работы подзадача не добавляет. `OnDestroy` у `CameraTargetComponent` остаётся и вызывает тот же идемпотентный сброс.

### Таблица авторитета (сеть)

Состояние и ввод игрока уже реплицируются; подзадача **не добавляет и не удаляет `[Networked]`-поля и не меняет типы** (меняются только имена свойства таймера и enum-типа с тем же базовым `byte`). Все пиры всё равно должны быть одной сборки (правило проекта о сетевой раскладке).

| Факт / действие | Кто решает и пишет | Кто читает | Как доходит до остальных |
| --- | --- | --- | --- |
| Намерение: `MoveDirection`, `DodgePressed` | Input authority в `OnInput` | State authority и предсказывающий input authority через `GetInput` | `PlayerInputData : INetworkInput` (без изменений; bool-ребро `DodgePressed` — известное отклонение, FEAT-005) |
| Команда Dodge в буфере, блокировка | Симулирующие пиры в `NetworkTick` (`InputBufferController`) | Состояния/процессоры | `[Networked] InputBufferStateModel` на корне (без изменений) |
| `CurrentState`/`PreviousState` | ESM в `NetworkTick` на state authority и у предсказывающего input authority | Все пиры | `[Networked]` + `OnChangedRender` → mediator → аниматор |
| Таймер состояния `EntityStateTimer` | `Enter`/`Exit` состояния (`StartStateTimer`/`StopStateTimer`) | `DodgeProcessor` | `[Networked] TickTimer` на корне |
| `FacingDirection` | `PlayerFourDirectionalFacingProcessor` в состоянии | Все пиры | `[Networked]` + `OnChangedRender` |
| Позиция | `TransformMovementBodyComponent` в `NetworkTick` (state/input authority) | Все | `NetworkTransform` (без изменений); `_velocity` — обычное поле (известное отклонение) |
| ID сущности | State authority при спавне (`onBeforeSpawned`) | Все | `[Networked] uint NetworkEntityIdValue` (без изменений) |
| Готовность компонентов, реестр, цель камеры | Локально на каждом пире (`Spawned`→`Despawned`) | Локальные потребители | Не реплицируется |

Прокси (`!HasStateAuthority && !HasInputAuthority`): не симулируется (`SetIsSimulated` вызывается только для state/input authority), поэтому его `NetworkTick` не вызывается, а `HasSimulationAuthority == false` дополнительно защищает ESM и тело. Решений на клиенте, обязательных для других пиров, подзадача не добавляет; RPC нет; новый тип `NetworkEntityType` не вводится.

### Разделение `NetworkTick` / `ClientRender` и ресимуляция

| Где | Что выполняется |
| --- | --- |
| `NetworkTick` | Чтение ввода, обновление ESM (`Exit/Enter/Tick`), запись `[Networked]` состояния/таймера/буфера/facing, симуляция тела. Время только `Runner.DeltaTime` и `TickTimer` |
| `ClientRender` | Только защищённая диспетчеризация; ничего не пишется в `[Networked]` |
| `OnChangedRender` на корне | `NotifyEntityStateChanged` / `NotifyFacingDirectionChanged` → mediator → аниматор; начальное значение — в `AfterComponentsInitialized` (в т.ч. при позднем входе) |

Ресимуляция предсказывающего клиента: `Enter/Exit/Tick` могут исполниться несколько раз за один переход; они меняют только `[Networked]` состояние (`BeginAction`/`EndAction`, таймер, `CurrentState`) и скорость, которая каждый тик заново задаётся активным состоянием. Односторонних побочных эффектов (звук, VFX, RPC, события) нет, поэтому `Runner.IsForward` не нужен. Плоские поля, оставшиеся в симуляции: `_velocity` тела (известное отклонение, объём не меняется) и кадр ввода `PlayerInputSourceComponent` (перезаписывается в начале каждого тика до ESM — порядок компонентов, не накопление).

### Сетевые случаи (network `CASE-*`, для verification)

| Case | Что проверяется (наблюдатель) |
| --- | --- |
| Клиентское действие, Host наблюдает | Клиент проходит Dodge: у Host `CurrentState` игрока клиента проходит Dodge и возвращается в Idle/Locomotion; позиции сходятся в допуске |
| Решение Host, клиент наблюдает | Host-игрок делает Dodge: на клиенте (прокси) `CurrentState` и параметр аниматора `MovementState` проходят 2 и возвращаются |
| Предсказание | Собственная сущность клиента входит в Dodge сразу (до подтверждения Host) и заканчивает в том же состоянии/позиции, что у Host |
| Leave | Клиент покидает сессию: у Host запись реестра клиентского игрока исчезла, `ICameraTargetRegistry` Host не затронут, консоль без ошибок |
| Поздний вход | Игрок, вошедший позже, видит у присутствующих правильное текущее состояние (Idle/Locomotion) и facing; rejoin одного игрока в той же Play-сессии харнесс не гарантирует (см. «Planned Verification») |

Недопустимых клиентских запросов (RPC) нет — кейс не применяется.

## Decisions and Open Questions

### Решения

| ID | Решение | Основание |
| --- | --- | --- |
| D1 | Единая база `BaseEntityStateMachine`/`BaseEntityState` в GameCore `NetworkEntities`; `BaseMovementStateMachine`/`BaseMovementState` остаются только для Enemy до FEAT-002 | DEC-003: единая ESM для всех сущностей; Enemy не переводится в этой подзадаче |
| D2 | **Плоские поля `_restartRequested` и `_enteredState` не переносятся; `Restore()` и `IEntityStateRestart` не вводятся.** В этой подзадаче они ничего не обслуживают: `_restartRequested` нужен только для повторного входа в то же состояние (цепочка Attack→Attack, FEAT-005), `_enteredState`/`Restore` — в `tg-11` использовались, по коду, чтобы Idle заново обнулял скорость тела после смены состояния через реконсиляцию. Это нарушало бы `network-state-machine.md` («никаких флагов „уже сделано" в полях машины/состояний»), и `Restore()` лечил симптом известного отклонения `_velocity`. Правило для будущих подзадач: повторный вход и восстановление выводятся из сетевых данных (например, счётчик/id выполнения в сетевой модели действия, FEAT-005; Restart-сброс — FEAT-016), а состояние само идемпотентно задаёт локальный рантайм каждый тик | `NETWORK_STANDARD` (Simulation Loop, правило ресимуляции), `network-state-machine.md` (Do Not) |
| D3 | **Таймер состояния — `TickTimer`.** Вывод проверки: в `tg-11` `StateTimerEndTick` не отдельное хранилище, а `int?` чтение `EntityStateTimer.TargetTick` над `[Networked] TickTimer`; хранение уже соответствует стандарту. В FEAT-001 контракт остаётся секундным (`StartStateTimer(float)` → `TickTimer.CreateFromSeconds`, `IsStateTimerFinished = IsRunning && ExpiredOrNotRunning`) — идентично `main`. Тиковые `StartStateTimerTicks`/`StateTimerEndTick` для таймлайна фаз добавляет FEAT-004 вместе с потребителем | Правило `TickTimer`; отсутствие потребителя в FEAT-001 |
| D4 | Процессоры создаются через `IClassFactory` (как в плане и `tg-11`); `ClassFactory` привязывается в контейнере сущности. Альтернатива — оставить `new`-создание и сериализованные `_movementBody` (меньше правок prefab, но не даёт единой композиции для боевых состояний) | План FEAT-001; `ARCHITECTURE_RULES` (IClassFactory в каждом контексте, где нужно создание) |
| D5 | Объём жизненного цикла — три уровня (таблица ниже). **Предлагается L1** — уже, чем допущение плана (L2) | Ниже |
| D6 | `IPlayerInputAccessor` отдаёт существующий `PlayerInputFrameData` (без переименования в `Snapshot` и без поля `LastNonZeroDirection`) | Нет потребителя до FEAT-005; меньше правок |
| D7 | `IMovementStateTimer*` переименовываются в `IEntityStateTimer*` сразу (удаление старых), а не дублируются до FEAT-002 | Исключает два параллельных контракта; у Enemy затрагиваются три строки (`IEnemyDashStateAccessor`, `DashProcessor`, тест-заглушка) |
| D8 | Правки legacy `Prototype` — только механические (`Init/NetworkTick` → `OnXxx`); лишние `ArgumentNullException`/стилевые правки `tg-11` не переносятся | Единая сборка `ProjectCore.Runtime`; минимальный объём |
| D9 | Единственная публичная семантическая смена вне Player: `Render`/`NetworkTick` не вызываются у недоступного компонента; `Notify` медиатора — no-op до инициализации | Защита от доступа к `[Networked]` после despawn |

### Уровни объёма жизненного цикла (чтобы разработчик мог сузить)

| Уровень | Состав | Что даёт | Цена |
| --- | --- | --- | --- |
| **L0 — минимум для ESM** | Только `BaseEntityStateMachine`/`BaseEntityState`, `IEntityStateTimer*`, Player ESM. `INetworkEntityComponent` и базовые компоненты не меняются; `HasSimulationAuthority` и `ShouldSimulate()` пишутся в самой машине | Поведение игрока идентично; контракт GameCore не расширяется; правки только Player + минимальный GameCore | Жизненный цикл (готовность, сброс, откат при сбое `Spawned`, снятие реестра по ID) придётся вводить в первой боевой подзадаче, которой он нужен (FEAT-006: hurtbox/hit probe); DEC-003/план этого не предполагают |
| **L1 — предлагается** | L0 + `IsInitialized`/`IsComponentAvailable`/`ResetLocalRuntime` в `INetworkEntityComponent`, шаблонные методы в базовых классах, `BaseNetworkEntityBehaviourComponent`, `NetworkEntityComponentLifecycleProcessor`, корень (`Spawned`/`Despawned`, сохранённый ID), `NetworkEntityRegistry.Unregister(entity, id)`, `HasValidNetworkContext`/`HasSimulationAuthority`; миграция всех реализаторов (GameCore 3: `CameraTargetComponent`, `TransformMovementBodyComponent`, `BaseMovementStateMachine`; Player 2; Enemy 4; legacy `Prototype` 5) и тест жизненного цикла | Закрывает требование стандарта «`Despawned` отменяет всё, сделанное в `Spawned`/`Init`», нужное боевым подзадачам; однократная механическая миграция | Расширение контракта `INetworkEntityComponent` для всех реализаторов; около 14 механических правок реализаторов плюс базовые классы |
| **L2 — полный из плана / `tg-11`** | L1 + `INetworkEntityIdAccessor` (`EntityId` в компонентах), `IEntityPositionAccessor` (корень отдаёт позицию; тело считает `Position = root + offset`) | Готовые точки для hit probe/hurtbox | Два интерфейса и привязки без потребителя в FEAT-001, изменение расчёта `Position` тела без пользы для текущего поведения |

L2 добавляется аддитивно в FEAT-006 (первом потребителе: контакты по ID сущности и позиция hurtbox/hitbox) без пересмотра L1.

### Открытые вопросы и риски

Блокирующих вопросов нет. Решения, о которых разработчику стоит знать при acceptance (первая архитектура XL в MS-1 ждёт его решения):

1. **Сужение относительно плана (контракты).** Предлагаются L1 и перенос в первых потребителей: `IEntityStateRestart` и механизм повторного входа → FEAT-005 (и Restart-сброс FEAT-016); `IPlayerInputDirectionMutator` вместе с `[Networked] Vector2 LatestInputDirection` → FEAT-005 (новое поле меняет сетевую раскладку, поэтому лучше с потребителем); `INetworkEntityIdAccessor`, `IEntityPositionAccessor` → FEAT-006. План допускает сужение; координатору стоит скорректировать перечень «Ключевых сущностей» FEAT-001 в плане. Если разработчик хочет L0 или L2 — решение за ним; зависимых подзадач это не переставляет.
2. **Контракт `INetworkEntityComponent` меняется для всех реализаторов, включая legacy `Prototype`** (вынужденно: общая сборка). Изменение чисто механическое, но широкое; риск пропустить override контролируется компиляцией (методы становятся невиртуальными).
3. **Создание процессоров через DI переносит ошибки привязки из компиляции в рантайм** (состояние падает в `Init`). Смягчение: EditMode-тест композиции состояний с реальным `DiContainer` и PlayMode-проверка спавна.
4. **Правка prefab**: переименования полей и удаление сериализованных ссылок; ошибка приведёт к пустой ссылке. Смягчение: `FormerlySerializedAs`, сохранение GUID, обновлённый `PlayerPrefabTests`, проверка YAML на пустые ссылки.
5. **Устаревший Smoke-сценарий** `Tools/AI/Playtest/Scenarios/Smoke-TechnicalPrototype.cs` на `main` ссылается на `player.ActionState`/`ActionSnapshot`, которых на `main` нет (проверено grep по `Assets`): он не компилируется для этой базы. Это вне объёма FEAT-001 (инструмент; правка требует отдельного разрешения). Для verification нужны собственные сценарии в `.ai/features/tg-22-combat-system/playtest/`, не Smoke.
6. **Известные отклонения без изменений:** `PlayerInputData.DodgePressed` (bool, FEAT-005) и `TransformMovementBodyComponent._velocity` (плоское поле; сброс на `OnResetLocalRuntime` добавлен, но откат при ресимуляции по-прежнему не гарантируется). Они не блокируют фиксацию позиции в атаке на уровне FEAT-001; повторная оценка — в FEAT-005.

## Planned Verification

Все проверки ниже — планируемые, не выполненные.

### EditMode (GameCore и TechnicalPrototype, `Tests/Editor`)

| Тест | Ожидаемый результат |
| --- | --- |
| `NetworkEntityComponentLifecycleTests` (адаптация 267-строчного теста из `tg-11`, без частей про `EntityId`/позицию) | Готовность публикуется после инициализации и снимается перед сбросом; сбой `Init` откатывает частичное состояние и сохраняет исходную ошибку; сбой сброса не теряет причину; обёртки `MonoBehaviour`/`NetworkBehaviour` с одной политикой доступности; композит и корень сбрасывают детей в обратном порядке даже при сбое одного; сбой инициализации корня не допускает диспетчеризацию |
| `EntityStateMachineTests` (новый, фейковые `IStateDataMutator`/состояния) | `ChangeState(Initial)` только при `ShouldSimulate()`; `UpdateStates` не вызывается без payload/авторитета; переход вызывает `Exit` старого и `Enter` нового; в базе нет скрытых флагов: два одинаковых прогона по одному входу дают одинаковый результат |
| `PlayerEntityStateCompositionTests` (новый, настоящий `DiContainer` + `ClassFactory` + заглушки привязок) | Все три состояния инициализируются без ошибок DI; Idle при буфере Dodge → `Dodge`, при направлении → `Locomotion`, Dodge раньше Locomotion; Locomotion без направления → `Idle`; `Dodge` по `IsStateTimerFinished` → `Locomotion`; невалидный `DodgeMovementConfig` бросает при `Init` с именем конфига (прежнее требование) |
| Обновлённые `PlayerPrefabTests`, `MovementStateConfigurationTests`, `PlayerFacingDirectionProcessorTests`, `DodgeProcessorTests`, `EnemyPrefabTests` | Новые имена полей/типов (`_entityStateMachine`, `PlayerEntityStateMachine`, `PlayerEntityPayload`, `IEntityStateTimer*`); значения enum и параметры аниматора неизменны; Enemy/Dash Enemy собираются как прежде |
| `MovementSimulationServiceTests`, `MovementConfigValidationTests`, `MovementTransitionProcessorTests`, `InputBufferControllerTests` (существующие) | Остаются зелёными без правок логики |

Также проверки по `AGENTS.md`: `validate-unity.ps1` (компиляция в Editor, в т.ч. legacy `Prototype`), `Validate-Architecture.ps1 -Mode Strict` (папки/суффиксы новых типов), `Validate-WorkflowState.mjs`, `git diff --check`; `dotnet build` как запасной вариант только при актуальном csproj.

### PlayMode (класс XL, регрессия основы RQ-001/RQ-007; в `Contexts/TechnicalPrototype/Tests/Play`, новый `.asmref` на сборку Template Play)

`PlayerEntityStatePlayModeTests` (Solo через Preloader, как `ApplicationStartupPlayModeTests`; ввод на уровне I3 через сетевые аксессоры корня):

| Сценарий | Ожидаемое наблюдаемое |
| --- | --- |
| Спавн игрока | `PlayerEntityStateMachine.IsComponentAvailable`, `CurrentState == Idle`, запись в реестре, `ICameraTargetRegistry.CurrentTarget` — игрок |
| Буфер Dodge → Dodge → возврат | `CurrentState`: Idle → Dodge → Locomotion/Idle; `EntityStateTimer` запускается и останавливается; `IsLocked` во время Dodge и снят после; длительность около 0,2 с по тикам |
| Despawn через `NetworkEntitySpawner` | Реестр без игрока, `CurrentTarget == null`, компоненты `IsInitialized == false` (до уничтожения объекта), нет исключений в консоли |
| Повторный спавн | Новая сущность в реестре с новым ID, `CurrentState == Idle`, регистрация камеры восстановлена |

### Agent playtest (`Invoke-Playtest.ps1`, сценарии в `.ai/features/tg-22-combat-system/playtest/`)

Наблюдаемое состояние: `PlayerNetworkEntityComponent.CurrentState`/`PreviousState`/`EntityStateTimer`/`FacingDirection`/`IsLocked`/`BufferedCommand`, `PlayerEntityStateMachine.IsComponentAvailable`, `TransformMovementBodyComponent.Velocity`/`transform.position`, `NetworkEntityRegistry.GetByType(Player)`, параметр `MovementState` у `Animator` визуального объекта.

| CASE | Уровень ввода и режим | Ожидаемое |
| --- | --- | --- |
| CASE-001 Solo ходьба и Dodge | I1 (виртуальный геймпад, стик + кнопка Dodge из `InputActions_TechnicalPrototype`), `StartSinglePlayer` | Idle → Locomotion при стике, Dodge при кнопке со стиком, затем возврат; смещение за Dodge около `скорость × длительность` (8 × 0,2) в допуске по базовому замеру `main`; `MovementState` аниматора проходит 1 → 2 → 1/0; консоль без ошибок |
| CASE-002 Клиент → Host | I1 на клиенте, `-Network -NetworkProfile standard` | Host видит у игрока клиента те же состояния и позицию в допуске 0,05 (по образцу `Network-Move-TechnicalPrototype`) |
| CASE-003 Host → клиент и предсказание | I1 на Host и клиенте, `standard` | Прокси на клиенте повторяет `CurrentState`/анимацию; своя сущность клиента входит в Dodge до подтверждения и совпадает с Host по состоянию/позиции после схождения |
| CASE-004 Leave | `-Network`, выход клиента через сервис сессии сцены | У Host запись реестра клиентского игрока удалена, камера Host не затронута, консоль чистая |

Ограничения проверки (для verification): rejoin одного клиента внутри одной Play-сессии харнесс не гарантирует («restarting a Fusion session inside one Play session breaks the game's input»), поэтому rejoin остаётся за PlayMode-сценарием (повторный спавн) и developer-кейсом `pending_developer`; ручная проверка разработчика — ходьба/Dodge/анимации в Solo и Host+Client на глаз (идентичны прежним).

## Acceptance

Черновик, ожидает решения разработчика. Принятое содержимое и ссылка на решение будут записаны здесь после acceptance. В Automatic первая архитектура класса XL в MS-1 всё равно ждёт его решения. Вопрос к принятию: подтвердить объём L1 и перенос `IEntityStateRestart`, `IPlayerInputDirectionMutator`, `INetworkEntityIdAccessor`, `IEntityPositionAccessor` в FEAT-005/FEAT-006 (или выбрать L0/L2).
