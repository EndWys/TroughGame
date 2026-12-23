# FEAT-016 — Цикл попытки: состояние, Restart, окно Host и spawn

Статус: принято разработчиком 22.12.2026 (DEC-006): вариант A окна Host и D1; ранее — одна развилка для разработчика: форма окна Host (см. «Решение разработчика»). Остальное — предложение агента: блокирующих вопросов по поведению, владению, сетевой авторитетности и контрактам нет. Код, ассеты и сцена не менялись и не проверялись. Факты о текущем коде проверены чтением файлов ветки `feature/tg-27-combat-system` (HEAD `40438c8`).

## Subtask and Scope

- **Часть 1 — состояние попытки и Restart.** Host-авторитетное состояние попытки `Waiting → Running → Defeated → (Restart) → Waiting`. После смерти всех игроков spawn останавливается. Restart удаляет оставшихся врагов, возвращает всех игроков на стартовые точки с полным HP и без временных боевых эффектов, ставит `Waiting`. Нового матча автоматически нет.
- **Часть 2 — окно Host и периодический spawn.** Host открывает окно матча хоткеем. Start запускает периодический spawn Enemy и Dash Enemy. При поражении окно Restart открывается у Host само. Клиент окна не видит. Отладочный spawn по F7/F8/F9 из `EnemySpawnComponent.Update` убирается: остаются cheat-команды Debug Console.
- **Покрытие:** RQ-012; AC-014; RQ-007/AC-006 в части «Restart не оставляет неуязвимость»; RQ-010 в части «игрок неактивен до Restart».
- **Не входит:** финальный дизайн окна, массовый spawn и сверка 1/2/4 пиров (FEAT-018), лечение и возрождение как механика, изменение правил боя.

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Состояние попытки | Нет | `[Networked] MatchStateModel` на сцене-объекте: `Waiting` (по умолчанию) / `Running` / `Defeated`. Меняет только Host |
| Враги до Start | Только вручную: F7/F9, cheat `enemy_spawn` | Сами не появляются. Cheat-команды Debug Console остаются отладкой |
| Start | — | `Waiting → Running`. Первый враг через 1 с, далее каждые 4 с. Каждый третий — Dash Enemy (E, E, D, …). Пока живых врагов 8, очередной spawn пропускается. Все числа — тестовый баланс в конфиге |
| Поражение | Мёртвые игроки лежат, враги живут | Все присутствующие игроки мертвы (их хотя бы один) → `Defeated` в том же или следующем тике. Spawn останавливается. Оставшиеся враги живут до Restart. У Host само открывается окно с кнопкой Restart |
| Restart | — | В одном тике Host: все враги удаляются (и умирающие тоже), каждый игрок пересоздаётся на своей стартовой точке, состояние → `Waiting`, таймер spawn снят. Новый игрок — как при первом входе: полное HP, `Idle`, без неуязвимости, hitstun, действия, буфера и feedback. Выбор атаки (FEAT-009) сохраняется. Окно закрывается |
| Новый матч | — | Только вручную: Host снова открывает окно хоткеем и жмёт Start |
| Клиент | — | Окно не рисуется и хоткей игнорируется. Последствия (враги, свой игрок на старте, HP) видны через обычную репликацию |
| F7/F8/F9 | Spawn/despawn из `Update` (известное отклонение стандарта) | Удалены. Те же операции — cheat `enemy_spawn`, `enemy_dash_spawn`, `enemy_despawn` |
| Вход игрока посреди попытки | Spawn на следующей точке | Без изменений. В `Running`/`Defeated` он живой. `Defeated` остаётся `Defeated` до Restart: поражение проверяется только в `Running` |

## Key Execution Chains

1. **Start.** Host: хоткей → окно (или cheat `match_start`) → `IMatchController.RequestStart()` → проверка `CanStart(Waiting)` → команда `Start` в поле Host-объекта → ближайший `MatchComponent.FixedUpdateNetwork` (Host) → `MatchState = Running`, `EnemySpawnTimer = CreateFromSeconds(FirstSpawnDelaySeconds)`, `SpawnedEnemyCount = 0` → окно закрывается, увидев `Running`.
2. **Периодический spawn.** Host, каждый тик в `Running`: таймер истёк → если `IEnemySpawner.EnemyCount < MaxAliveEnemies`, то `MatchRuleUtility.IsDashEnemySpawn(SpawnedEnemyCount, DashEnemyEveryNth)` выбирает `SpawnDashEnemy()` или `SpawnEnemy()` → `NetworkEntitySpawner` → `EnemyNetworkEntityFactory` (как сейчас), `SpawnedEnemyCount++` → таймер перезапускается на `SpawnIntervalSeconds`. Клиенты видят спавн врага обычной репликацией.
3. **Поражение.** Host, тик в `Running`: `IPlayerRosterProbe` считает игроков в реестре и живых среди них (`ICombatHealthAccessor.IsDead`) → `MatchRuleUtility.IsDefeated(count, alive)` → `MatchState = Defeated`, `EnemySpawnTimer = None`. `MatchWindowComponent` у Host видит переход в `Defeated` и открывает окно с Restart.
4. **Restart.** Host: кнопка Restart (или cheat `match_restart`) → `RequestRestart()` (допустимо в `Running` и `Defeated`) → команда → `FixedUpdateNetwork` → (а) `IEnemySpawner.DespawnEnemies()` → (б) `IPlayerSpawner.RespawnPlayers()`: для каждого `Runner.ActivePlayers` запоминается `SelectedAttackIndex`, старый объект удаляется через `NetworkEntitySpawner.Despawn`, новый спавнится на точке этого игрока с тем же выбором, затем `SetPlayerObject` → (в) `MatchState = Waiting`, `EnemySpawnTimer = None`. У старого объекта на всех пирах `Despawned` → `ResetLocalRuntime` (hurtbox, камера, feedback, часы анимации, полоска HP, тело). У нового на всех пирах `Spawned` → чистый `Init`. HP = Max пишет Host в `CombatHealthComponent.OnInitialize`. `CameraTargetComponent` нового объекта у input authority регистрирует камеру.
5. **Окно (только Host).** `MatchWindowComponent.OnGUI`: если `!IMatchController.CanControl` (клиент или нет сессии) — ничего не рисует и не обрабатывает клавишу. Иначе F6 переключает видимость. Содержимое зависит от состояния: `Waiting` — Start, `Running` — только статус, `Defeated` — Restart. `Update` отслеживает смену состояния: вход в `Defeated` открывает окно, вход в `Running` или `Waiting` закрывает.

## Entities

Пути: `TP` = `Assets/ProjectCore/Contexts/TechnicalPrototype`, `M` = `TP/Features/Match` (новая фича). Match — отдельная фича TechnicalPrototype: цикл попытки связывает игроков и врагов. Поэтому ни Player, ни Enemy не должны его содержать. Match зависит от публичных контрактов Player, Enemy и GameCore, обратных зависимостей нет.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `MatchState : byte` (`M/Scripts/Enums`) | new | `Waiting = 0`, `Running = 1`, `Defeated = 2`. Значение по умолчанию — `Waiting` | Match |
| `MatchCommand : byte` (`M/Scripts/Enums`) | new | `None`, `Start`, `Restart`: ожидающая команда Host | Match |
| `MatchStateModel` (`M/Scripts/DataHolders/Models`, `INetworkStruct`) | new | `MatchState State; TickTimer EnemySpawnTimer; ushort SpawnedEnemyCount`. Пишется целиком | Match |
| `MatchEnemySpawnConfig` (`M/Scripts/DataHolders/Configs`) | new | `FirstSpawnDelaySeconds` (1), `SpawnIntervalSeconds` (4), `DashEnemyEveryNth` (3; 0 — без Dash), `MaxAliveEnemies` (8; 0 — без предела). Меню `SO/TechnicalPrototype/Match/EnemySpawn` | Match |
| `MatchValidation` (`M/Scripts/Static/Validation`) | new | `ValidateEnemySpawnConfig`: задержка ≥ 0, интервал > 0, `DashEnemyEveryNth` ≥ 0, `MaxAliveEnemies` ≥ 0 | Match; EditMode |
| `MatchRuleUtility` (`M/Scripts/Static/Utilities`) | new | `CanStart(MatchState)`, `CanRestart(MatchState)` (`Running` или `Defeated`), `IsDefeated(int playerCount, int alivePlayerCount)` (`count > 0 && alive == 0`), `IsDashEnemySpawn(int spawnedCount, int everyNth)` | Match; EditMode |
| `MatchWindowUtility` (`M/Scripts/Static/Utilities`) | new | `bool ResolveIsOpen(bool isOpen, bool togglePressed, MatchState previous, MatchState current)`: вход в `Defeated` открывает окно, вход в `Running`/`Waiting` закрывает, иначе действует переключатель | Match; EditMode |
| `IMatchController` (`M/Scripts/Abstract`) | new | `MatchState State`, `bool CanControl` (сессия идёт, `IsServer`, state authority), `bool RequestStart()`, `bool RequestRestart()` (false — не Host или недопустимое состояние) | Match; потребители — окно и cheat |
| `MatchComponent` (`M/Scripts/Components`) | new | `NetworkBehaviour` на сцене-объекте `MatchController`. `[Networked] MatchStateModel MatchStateValue` (private set). Цепочки 1–4. DI: `IEnemySpawner`, `IPlayerSpawner`, `IPlayerRosterProbe`. Сериализуемое поле `_enemySpawnConfig`. Поле Host `_pendingCommand`, сбрасывается в `Despawned`. Для чтения: `State`, `SpawnedEnemyCount`, `EnemySpawnTimer`. До `Spawned` `State` возвращает `Waiting`, а `CanControl` — false (без обращения к сетевым свойствам) | Match |
| `MatchWindowComponent` (`M/Scripts/Components`) | new (форма — решение разработчика) | Только Host, цепочка 5. IMGUI в скине Fusion, по образцу `NetworkSessionDebugGUIComponent`. Сериализуемые поля: `GUISkin _skin` (скин `FusionBootstrapDebugGUI.BaseSkin`, GUID `e59b35df…`), `KeyCode _toggleKey = F6`. DI: `IMatchController`. Для чтения: `IsOpen`, `IsDrawn` (последний `OnGUI` нарисовал окно). Сеть не пишет | Match |
| `MatchCheatHandler` (`M/Scripts/Managers/Handlers`) | new | `BaseCheatHandler`, группа `Match`: `match_start`, `match_restart`, `match_state`. На клиенте — `InvalidOperationException`, как в `EnemyCheatHandler` | Match |
| `MatchFeature` (`M/Scripts/Init`) | new | `BaseMonoBehaviourFeature` на `SceneFeatures`. `[SerializeField] MatchComponent _matchComponent`. Привязки: `BindFromInstance<IMatchController, MatchComponent>`, `BindInterfacesAndSelfAsSingle<MatchCheatHandler>`. `InitializeAsync`: проверка ссылки и конфига, `MatchCheatHandler.Initialize()` | Match |
| `TechnicalPrototypeContextInstaller` | change | `+ AddFeatureFromComponent<MatchFeature>()` после `EnemyFeature` | TP |
| `IEnemySpawner` (`TP/Features/Enemy/Scripts/Abstract`) | new | `bool SpawnEnemy()`, `bool SpawnDashEnemy()`, `int DespawnEnemies()`, `int EnemyCount` (враги в реестре, включая умирающих) | Enemy |
| `EnemySpawnComponent` | change | Удаляются `Update` и `using UnityEngine.InputSystem`. Реализует `IEnemySpawner`. `EnemyCount` = `_networkEntityRegistry.GetByType(Enemy).Count`. `ValidateConfiguration` проверяет и `_dashEnemyPrefab`. Публичный API, которым пользуются PlayMode-тесты, сохраняется | Enemy |
| `EnemyFeature` | change | `+ BindFromInstance<IEnemySpawner, EnemySpawnComponent>(_spawnComponent)`. Существующая привязка компонента для `EnemyCheatHandler` остаётся | Enemy |
| `IPlayerSpawner` (`TP/Features/Player/Scripts/Abstract`) | new | `int RespawnPlayers()`: только Host, возвращает число пересозданных игроков | Player |
| `IPlayerRosterProbe` (`TP/Features/Player/Scripts/Abstract`) | new | `int PlayerCount`, `int AlivePlayerCount` | Player |
| `PlayerRosterService` (`TP/Features/Player/Scripts/Managers/Services`) | new | `IPlayerRosterProbe` по `NetworkEntityRegistry.GetByType(Player)` и `TryGetRootContract<ICombatHealthAccessor>`. Обход списка по индексу, без аллокаций | Player |
| `PlayerSpawnComponent` | change | Реализует `IPlayerSpawner`. `+ Dictionary<PlayerRef, int> _spawnPointIndexByPlayer` — поле Host: заполняется в `OnPlayerJoined`, удаляется в `OnPlayerLeft`, очищается в `Despawned` (с вызовом `base`). Общий `SpawnPlayer(runner, player, spawnPointIndex, selectedAttackIndex)` для входа и Restart | Player |
| `PlayerSpawnPayload` | change | `+ int SelectedAttackIndex` (по умолчанию 0; при входе 0, при Restart — прежний) | Player |
| `PlayerNetworkEntityFactory` | change | В `onBeforeSpawned`: `+ SetSelectedAttackIndex(payload.SelectedAttackIndex)` рядом с `SetEntityId`. `+ EnsureHost` в `Spawn`/`Despawn`, как у `EnemyNetworkEntityFactory`: закрывает известное отклонение, раз файл затрагивается | Player |
| `PlayerFeature` | change | `+ BindFromInstance<IPlayerSpawner, PlayerSpawnComponent>(_spawnComponent)`, `+ BindAsSingle<IPlayerRosterProbe, PlayerRosterService>()` (или эквивалентный helper `BaseMonoBehaviourFeature`) | Player |
| `PlayerNetworkEntityComponent`, `EnemyNetworkEntityComponent`, ESM, компоненты Combat | reuse | Не меняются. Чистое начало — свойство нового объекта, а не код сброса (см. «Decisions», D1) | — |

### Scene Objects (`Scene_TechnicalPrototype`, только через Unity CLI)

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `===== GAMEPLAY =====/Match/MatchController` | new | `NetworkObject` + `MatchComponent` (`_enemySpawnConfig` → конфиг). Сцена-объект Fusion: state authority — Host | `Config_TechnicalPrototype_Match_EnemySpawn` |
| `===== CONTEXT =====/SceneFeatures` | change | `+ MatchFeature` (`_matchComponent` → `MatchController`) | — |
| `===== UI =====/MatchUI` | new (после решения) | `MatchWindowComponent` (`_skin` → Fusion GUISkin) | Fusion `GUISkin` |
| `===== GAMEPLAY =====/Enemy/SpawnPoints/SpawnPoint_02..04` | new | Ещё три точки врагов по краям арены, не ближе примерно 3 ед. к точкам игроков. Координаты подбираются на реализации по уровню. `EnemySpawnComponent._spawnPoints` — 4 элемента (round-robin уже есть) | — |

Изменения сцены добавочные: 3 объекта, 1 компонент, 3 точки. Prefab игрока и врагов не меняются.

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `M/Assets/Configs/Config_TechnicalPrototype_Match_EnemySpawn.asset` | new | 1 / 4 / 3 / 8 — тестовый баланс |

## Key Code or Pseudocode

Набросок, не готовая реализация.

**Команда исполняется в тике Host, а не в обработчике UI** (`NETWORK_STANDARD`, Simulation Loop: решения — только в `FixedUpdateNetwork`):

```csharp
// MatchComponent
public bool RequestRestart()
{
    if (!CanControl || !MatchRuleUtility.CanRestart(State)) return false;
    _pendingCommand = MatchCommand.Restart;      // Host-only field; the scene object is never resimulated
    return true;
}

public override void FixedUpdateNetwork()
{
    if (!HasStateAuthority || !Runner.IsServer) return;

    MatchStateModel s = MatchStateValue;
    MatchCommand command = _pendingCommand;
    _pendingCommand = MatchCommand.None;

    if (command == MatchCommand.Restart && MatchRuleUtility.CanRestart(s.State))
    {
        _enemySpawner.DespawnEnemies();
        _playerSpawner.RespawnPlayers();
        MatchStateValue = new MatchStateModel { State = MatchState.Waiting };
        return;
    }

    if (command == MatchCommand.Start && MatchRuleUtility.CanStart(s.State))
    {
        MatchStateValue = new MatchStateModel
        {
            State = MatchState.Running,
            EnemySpawnTimer = TickTimer.CreateFromSeconds(Runner, _enemySpawnConfig.FirstSpawnDelaySeconds),
        };
        return;
    }

    if (s.State != MatchState.Running) return;

    if (MatchRuleUtility.IsDefeated(_roster.PlayerCount, _roster.AlivePlayerCount))
    {
        MatchStateValue = new MatchStateModel { State = MatchState.Defeated, SpawnedEnemyCount = s.SpawnedEnemyCount };
        return;
    }

    if (!s.EnemySpawnTimer.Expired(Runner)) return;

    if (_enemySpawnConfig.MaxAliveEnemies == 0 || _enemySpawner.EnemyCount < _enemySpawnConfig.MaxAliveEnemies)
    {
        bool dash = MatchRuleUtility.IsDashEnemySpawn(s.SpawnedEnemyCount, _enemySpawnConfig.DashEnemyEveryNth);
        if (dash ? _enemySpawner.SpawnDashEnemy() : _enemySpawner.SpawnEnemy()) s.SpawnedEnemyCount++;
    }

    s.EnemySpawnTimer = TickTimer.CreateFromSeconds(Runner, _enemySpawnConfig.SpawnIntervalSeconds);
    MatchStateValue = s;
}
```

- `_pendingCommand` — обычное поле Host. Это допустимо: объект симулирует только Host, ресимуляции нет (`NETWORK_STANDARD`: «host-local plain fields are allowed there»). Команда живёт не дольше одного тика, клиентам и поздно вошедшим не нужна.
- Цепочка Restart целиком в одном тике и в одном владельце. Порядок тиков между сущностями на результат не влияет.

**Restart как пересоздание игрока** (`PlayerSpawnComponent`, Host):

```csharp
public int RespawnPlayers()
{
    if (!HasStateAuthority) return 0;
    int count = 0;
    foreach (PlayerRef player in Runner.ActivePlayers)
    {
        if (!Runner.TryGetPlayerObject(player, out NetworkObject current) ||
            !current.TryGetComponent(out PlayerNetworkEntityComponent entity)) continue;

        int selectedAttack = entity.SelectedAttackIndex;      // FEAT-009: selection survives Restart
        _networkEntitySpawner.Despawn(entity);
        SpawnPlayer(Runner, player, _spawnPointIndexByPlayer[player], selectedAttack);   // + SetPlayerObject
        count++;
    }
    return count;
}
```

**Начальное значение выбора — до репликации** (`NETWORK_STANDARD`, Replicated State: начальные значения — в `onBeforeSpawned`):

```csharp
(_, spawned) =>
{
    var root = spawned.GetComponent<PlayerNetworkEntityComponent>();
    root.SetEntityId(entityId);
    root.SetSelectedAttackIndex(payload.SelectedAttackIndex);
}
```

**Окно** (`MatchWindowComponent`, IMGUI, если разработчик выберет вариант A):

```csharp
private void Update()
{
    MatchState current = _match.State;
    _isOpen = MatchWindowUtility.ResolveIsOpen(_isOpen, togglePressed: false, _lastState, current);
    _lastState = current;
}

private void OnGUI()
{
    IsDrawn = false;
    if (!_match.CanControl) return;                         // client or no session: nothing, hotkey ignored
    Event e = Event.current;
    if (e.type == EventType.KeyDown && e.keyCode == _toggleKey) { _isOpen = !_isOpen; e.Use(); }
    if (!_isOpen) return;

    // Fusion scaled skin, top-right corner (Fusion's own panel is top-left)
    // Label "Match: <State>"; Waiting -> "Start" => _match.RequestStart(); Defeated -> "Restart" => _match.RequestRestart()
    IsDrawn = true;
}
```

## Dependencies on Other Systems and Features

- **GameCore NetworkEntities:** `NetworkEntitySpawner`, `NetworkEntityRegistry.GetByType`, `BaseNetworkEntityRoot.TryGetRootContract`, жизненный цикл `Spawned`/`Despawned` → `ResetLocalRuntime` (FEAT-001). Despawn и spawn игрока проверены входом и выходом (FEAT-001 CASE-004). Контракты не меняются.
- **GameCore Combat (FEAT-006):** `ICombatHealthAccessor.IsDead` для поражения; Host ставит `Health = MaxHealth` в `CombatHealthComponent.OnInitialize` нового объекта.
- **Player (FEAT-001, FEAT-009):** `PlayerSpawnComponent` — точки и `SetPlayerObject`; `SelectedAttackIndex`/`SetSelectedAttackIndex` — перенос выбора.
- **Enemy (FEAT-002, FEAT-006, FEAT-008):** `EnemySpawnComponent` и фабрика с `EnsureHost`. Despawn врага по `DeathTimer` (FEAT-006) не конфликтует с `DespawnEnemies`: оба идут через реестр и проверяют `IsValid`.
- **FEAT-011, FEAT-013, FEAT-015:** реакции, feedback, часы анимации и полоска HP — состояние объекта или его локальная презентация. Новый объект начинает с нуля, старый сбрасывается своим `OnResetLocalRuntime`. Отдельный код сброса в этих компонентах не нужен (таблица ниже). Предложения из их архитектур (`SetCombatHitReaction` с сохранением счётчиков, переход `Dead → Idle`) не реализуются.
- **CameraTarget / LocalCamera:** `CameraTargetRegistry.Unregister` снимает цель только если она текущая. Поэтому порядок «despawn старого / spawn нового» на клиенте не важен. Камера плавно (0,08 с) переходит к новой цели.
- **Template Cheat / DebugConsole:** `BaseCheatHandler`, `CheatCommand`, как у `EnemyCheatHandler`.
- **Fusion 2.0.9:** `Runner.ActivePlayers`, `TryGetPlayerObject`, `SetPlayerObject`, `TickTimer`, сцена-объект `NetworkObject`; `FusionScalableIMGUI.GetScaledSkin` (уже используется в `NetworkSessionDebugGUIComponent`).
- **FEAT-018:** использует `match_*` и `IMatchController` для сценариев 1/2/4 пиров и массового боя.

### Что очищает Restart (проверка по прежним архитектурам)

| Состояние | Где живёт | Чем очищается |
| --- | --- | --- |
| HP, `DeathTimer`, `Dead` (FEAT-006) | `[Networked] CombatHealth`, `CurrentState` игрока | Новый объект: Host пишет `Health = Max`, ESM входит в `Idle` при `Init` |
| Неуязвимость Dodge (FEAT-004/006, RQ-007) | `InvulnerabilityStartTimer`/`InvulnerabilityTimer` | Новый объект: `TickTimer.None` |
| Hitstun, защитный интервал, счётчики попаданий (FEAT-011) | `[Networked] CombatHitReaction` | Новый объект: таймеры `None`, счётчики 0; feedback берёт первую точку отсчёта без показа |
| Flash, shake, hitstop (FEAT-011) | Локальный `Render` | Старый объект: `OnResetLocalRuntime` при despawn; у нового своего нет |
| Текущее действие, `ExecutionId`, реестр поражённых целей (FEAT-004/006/009) | `CombatAction`, поле Host у probe | Новый объект; probe старого очищается в reset |
| Буфер ввода, прошлые кнопки, направление | `InputBufferStateValue`, `PreviousButtons`, `LatestInputDirection` | Новый объект |
| Часы анимации, клип смерти (FEAT-013) | Локальный `Render` по состоянию | Новый объект выводит позу из `Idle` |
| Полоска HP (FEAT-015) | Локальный `Render` | Новый объект: первый `Render` применяет полное HP |
| Hurtbox в реестре, цель камеры, debug-регистрации | Локальные регистрации | `Despawned` старого снимает, `Init` нового ставит |
| Враги: AI, атаки, рывок, трупы | Объекты врагов | Удаляются |
| Выбор атаки (FEAT-009) | `SelectedAttackSlotValue` | **Сохраняется**: передаётся в payload (не временный боевой эффект) |

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Start / Restart | Только Host: окно или cheat → команда → `FixedUpdateNetwork` сцена-объекта | Следствия: `[Networked] MatchStateModel`, spawn/despawn сущностей |
| Состояние попытки, таймер spawn, число spawn | Host, `MatchComponent` | `[Networked] MatchStateModel` на сцене-объекте (клиенты и поздно вошедшие видят текущее) |
| Поражение | Host, по реплицированному HP игроков в реестре | `MatchState = Defeated` |
| Spawn врагов | Host, через `NetworkEntitySpawner` и фабрику с `EnsureHost` | Обычный spawn Fusion |
| Пересоздание игроков | Host: despawn, spawn с input authority этого игрока, `SetPlayerObject` | Обычный despawn/spawn; новый объект предсказывается своим input authority (`SetIsSimulated` в корне, как сейчас) |
| Окно матча | Локально у Host (`CanControl`) | Не реплицируется; клиент не рисует |
| Клиент | Ничего не пишет. Cheat `match_*` на клиенте отклоняется исключением | — |

- **Почему без RPC и без нового input:** командует только Host на своём экземпляре. Канал клиент → Host не нужен, поэтому RPC и поля ввода не добавляются (`NETWORK_STANDARD`, RPCs: «prefer replicated state»).
- **Tick/Render split:** решения — в `FixedUpdateNetwork` сцена-объекта на Host. Окно читает `State` в `Update`/`OnGUI` и только ставит команду. Gameplay-время — `TickTimer` от `Runner`, `Time.deltaTime` не используется.
- **Resimulation:** `MatchComponent` симулирует только Host (сцена-объект, `SetIsSimulated` не вызывается), повторов нет, `IsForward` не нужен. Spawn и despawn — побочные эффекты на Host в forward-тике. Новый игрок у клиента — обычный предсказываемый объект: его состояние приходит со спавном.
- **Сетевая раскладка меняется:** новый сцена-объект `NetworkObject` с `[Networked] MatchStateModel` (1 байт + `TickTimer` + `ushort`). Поля игрока и врага не меняются. Все пиры на одной сборке.
- **Late join:** вошедший видит текущий `MatchState`, врагов и игроков. Окно ему (клиенту) не нужно. Host-поле `_spawnPointIndexByPlayer` получает запись при его входе.
- **Leave / session restart:** сцена перезагружается через `INetworkSessionService`. `MatchComponent.Despawned` сбрасывает `_pendingCommand`, `PlayerSpawnComponent.Despawned` очищает словарь и вызывает `base` (снятие callbacks). Статики и `ProjectContext`-состояния нет.
- **DI и инициализация:** `MatchFeature` регистрируется после `PlayerFeature`/`EnemyFeature`. `MatchComponent` и `MatchWindowComponent` получают зависимости через `[Inject] Construct`, как `EnemySpawnComponent` и `NetworkSessionDebugGUIComponent`. `MatchCheatHandler.Initialize()` вызывается в `InitializeAsync` фичи. Подписок и асинхронной работы нет.
- **UI:** runtime UI Toolkit не используется (вариант A). Объект `MatchUI` стоит под `===== UI =====` (`SCENE_HIERARCHY_STANDARD`: камера для IMGUI в сцене уже есть).

## Decisions and Open Questions

### Решение разработчика: форма окна Host

Источника дизайна окна матча в требованиях и плане нет. План предлагал popup/screen UI Toolkit, а новое runtime UI без источника дизайна — обязательная остановка Automatic. Готового popup в `TechnicalPrototype` нет: каталог Popup пустой, CommonUI нет, popup контекста `Prototype` не является образцом.

| Вариант | Что это | Плюсы | Минусы |
| --- | --- | --- | --- |
| **A (рекомендуется)** | Маленькое IMGUI-окно Host в существующем скине Fusion, по образцу панели `NetworkSessionDebugGUIComponent` («Leave Session») в этом же контексте. Правый верхний угол: строка `Match: <State>` и одна кнопка (`Start` в `Waiting`, `Restart` в `Defeated`). F6 открывает и закрывает, при поражении открывается само. Подписи на английском, как у панели Fusion | Новый визуальный дизайн не нужен: стиль уже есть в сцене. Один компонент, без UXML/USS/PanelSettings/ViewModel. Временное окно прототипа | Отладочный вид. Отклонение от плана (UI Toolkit). Стандарт UI Toolkit к IMGUI не применяется, запрета runtime IMGUI в `docs/` нет. Заменяется, когда появится дизайн |
| B | Popup UI Toolkit через Template `PopupSystem` (popup-хост и `PopupFeature` в сцене уже есть) с compact MVVM | Соответствует плану и стандарту UI | Нужен источник дизайна (макет или явное принятие агентской заглушки как дизайна). Плюс ~6 файлов: definition, каталог, UXML, USS, PopupView, ViewModel |
| C | Только cheat-команды Debug Console | Ничего нового | Не выполняет RQ-012: Debug Console видна и клиенту, не открывает Restart при поражении, это не «окно матча». Не рекомендуется |

Нужно решение: **A** или **B (с источником дизайна)**. От выбора зависят только шаг 6 и объект `MatchUI`. Шаги 1–5 и 7 от него не зависят. Проверку вида окна координатору стоит добавить как `pending_developer`-кейс на manual_check.

### Выборы агента (не требуют решения; меняются без смены контрактов)

- **D1. Restart пересоздаёт игроков, а не сбрасывает их на месте.** План предполагал сброс компонентов и «телепорт через API телепорта». API телепорта в проекте нет. Сброс на месте потребовал бы перечислить и обнулить 12 из 13 `[Networked]` полей корня игрока (сохранив монотонность `ExecutionId` и счётчиков feedback), добавить выход из `Dead` в ESM, ввести `NetworkTransform.Teleport` для предсказываемого тела с плоским `_velocity` (известное отклонение) и поддерживать этот список при каждом новом поле. Пересоздание даёт ровно состояние первого входа. Путь despawn/spawn игрока уже проверен входом и выходом (CASE-004). Будущие поля очищаются без правок Restart. Цена: у игрока меняются `EntityId` и `NetworkObject`, поэтому сценарии playtest должны заново получать объект через `pt.PlayerObject(id)`. `IEntityStateRestart` и сброс `Dead → Idle` не вводятся. Поведение для игрока то же, что в RQ-012.
- **D2. Выбор атаки сохраняется через payload** (решение FEAT-009 «не сбрасывается Restart»).
- **D3. `match_restart` допустим и в `Running`** (окно показывает Restart только в `Defeated`, по RQ-012). Без этого нельзя проверить «Restart снимает неуязвимость» (RQ-007): в `Defeated` все игроки мертвы, а смерть уже снимает неуязвимость.
- **D4. Числа spawn — тестовый баланс в конфиге:** 1 с до первого, 4 с интервал, каждый третий Dash, не больше 8 живых. Предел защищает долгую попытку от неограниченного роста; `0` его отключает.
- **D5. Поражение проверяется только в `Running`.** Игрок, вошедший в `Defeated`, жив, но попытка остаётся `Defeated` до Restart: Restart поднимет всех вместе. Вход в `Running` — как сейчас.
- **D6. F7/F8/F9 удаляются без замены хоткеями.** Debug-операции остаются в cheat-командах Debug Console. Так закрываются известные отклонения `EnemySpawnComponent.Update` и (раз файл затрагивается) `PlayerNetworkEntityFactory` без `EnsureHost`. Обе строки удаляются из `NETWORK_STANDARD.md`, Known Deviations.

### Риски

- **Клик ЛКМ по кнопке окна — это ещё и ввод Attack** (IMGUI не перехватывает Input System). При Restart новый игрок Host с `PreviousButtons = 0` может начать атаку в первом тике, если кнопка ещё зажата. Это безвредно: врагов нет. Тот же эффект уже есть у кнопки «Leave Session». Не исправляется. Риск фиксируется для manual_check.
- **Новый сцена-объект `NetworkObject`:** Fusion должен запечь его в сцене (SortKey) при сохранении через Unity CLI. Сцена — одна сборка у всех пиров. Проверяется сетевым кейсом и `ApplicationStartupPlayModeTests`.
- **`ApplicationStartupPlayModeTests` проверяет иерархию сцены поимённо** (дети `UI`, `GAMEPLAY`, точки врага, фичи `SceneFeatures`). Тест нужно обновить вместе со сценой.
- **Despawn и spawn игрока в одном тике на клиенте под `poor`:** между снимками возможен кадр без своего объекта (камера без цели). Ожидаемо, проверяется на `standard`.

## Planned Verification

Тесты запускаются на этапе реализации; здесь только план.

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `MatchRuleUtilityTests` (TP) | `CanStart` только `Waiting`; `CanRestart` в `Running`/`Defeated`, но не в `Waiting`; `IsDefeated`: (0,0) → false, (2,0) → true, (2,1) → false; `IsDashEnemySpawn(0..5, 3)` → F,F,T,F,F,T; `everyNth = 0` → всегда false |
| `MatchWindowUtilityTests` (TP) | Вход в `Defeated` открывает; вход в `Running`/`Waiting` закрывает; без смены состояния действует переключатель; повтор того же состояния окно не трогает |
| `MatchValidationTests` (TP) | Отклоняет интервал ≤ 0 и отрицательные значения; принимает тестовый ассет |
| `PlayerRosterServiceTests` (TP) | С fake-корнями: счёт игроков и живых, мёртвые не считаются живыми, враги в счёт не входят |
| `EnemyPrefabTests` / сцена (обновить) | `EnemySpawnComponent` реализует `IEnemySpawner` и не имеет `Update`; 4 точки spawn без null; `MatchController` — `NetworkObject` + `MatchComponent` с конфигом; `SceneFeatures` содержит `MatchFeature` |

### PlayMode (`Template/Tests/Play/MatchPlayModeTests.cs`, Solo, по образцу `CombatDamagePlayModeTests`)

| AC | Ожидаемое |
| --- | --- |
| AC-014 (до Start) | 3 с после старта сессии `EnemyCount == 0`, `State == Waiting` |
| AC-014 (Start) | `RequestStart()` → `Running`; первый враг около 1 с (±1 тик); за 9 с ещё 2 (интервал 4 с); третий — Dash Enemy |
| AC-014 (поражение) | `TryApplyDamage` на Host до смерти игрока → `Defeated` не позже следующего тика; за следующие 8 с `SpawnedEnemyCount` и число врагов не растут |
| AC-014, AC-006 (Restart) | `RequestRestart()` → в следующем тике врагов 0; объект игрока новый (`EntityId` другой); позиция = его точка spawn; `Health == MaxHealth`; `CurrentState == Idle`; `IsInvulnerable == false`; `IsHitstunActive == false`; `CombatAction.ActionId == 0`; `SelectedAttackIndex` сохранён; `State == Waiting`; 8 с без врагов |
| AC-006 (Restart посреди Dodge) | В `Running`, в Active Dodge (`IsInvulnerable == true`) → `RequestRestart()` → новый объект не неуязвим; урон проходит |
| RQ-012 (повторная попытка) | После Restart снова `RequestStart()` → цикл повторяется. `RequestStart()` в `Running` и `RequestRestart()` в `Waiting` возвращают false |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`; MS-05 — профиль `standard`: ideal и poor; номера присваивает координатор)

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | Клиент жмёт F6, Host ещё не нажал Start | У клиента `MatchWindowComponent.IsDrawn == false`, `CanControl == false`; у Host после F6 `IsDrawn == true` |
| N2 | Host: Start | У клиента `MatchState` → `Running`; враги появляются у обоих, число врагов в реестре совпадает в допуске |
| N3 | Host убивает обоих игроков (`TryApplyDamage`) | `Defeated` у обоих; число врагов перестаёт расти; у Host окно открылось само, у клиента нет |
| N4 | Host: Restart | У обоих: врагов 0; игрок клиента — новый объект на своей точке с полным HP и `Idle`; цель камеры клиента — новый объект; клиент двигается вводом и Host видит позицию; консоли чистые |
| N5 | Клиент выполняет `match_start` / `match_restart` | Исключение, `MatchState` у Host не меняется |
| N6 | `Running`, клиент в Active Dodge, Host `match_restart` | Новый объект клиента не неуязвим у обоих (`IsInvulnerable == false`), hitstun нет |

### Агентский playtest (Solo, со скриншотами на verification MS-05)

Наблюдаемое: `IMatchController.State`, `MatchComponent.SpawnedEnemyCount`, `EnemySpawnTimer`; `IEnemySpawner.EnemyCount`; у игрока через `pt.PlayerObject(id)`: `EntityId`, позиция, `CombatHealth.Health`, `CurrentState`, `IsInvulnerable`, `IsHitstunActive`, `CombatAction`, `SelectedAttackIndex`; `ICameraTargetRegistry.CurrentTarget`; `MatchWindowComponent.IsOpen`/`IsDrawn`. Скриншоты: окно в `Waiting`, `Running`, `Defeated`; чистая сцена после Restart. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

Разработчику на manual_check: вид окна и полный цикл Start → поражение → Restart → Start (`pending_developer`).

### Порядок реализации

1. Контракты и Enemy: `IEnemySpawner`, правки `EnemySpawnComponent` (без `Update`), `EnemyFeature`; тесты.
2. Player: `IPlayerSpawner`, `IPlayerRosterProbe`, `PlayerRosterService`, payload, фабрика (`SetSelectedAttackIndex`, `EnsureHost`), `PlayerSpawnComponent.RespawnPlayers`, `PlayerFeature`; EditMode.
3. Match-ядро: enum, модель, конфиг и ассет, валидация, `MatchRuleUtility`, `IMatchController`, `MatchComponent`, `MatchCheatHandler`, `MatchFeature`, installer; EditMode.
4. Сцена через Unity CLI: `MatchController`, `MatchFeature`, точки врагов; обновить `ApplicationStartupPlayModeTests`.
5. `MatchPlayModeTests` (Solo).
6. Окно Host по решению разработчика (A: `MatchWindowComponent`, `MatchWindowUtility`, `MatchUI`); тесты.
7. `NETWORK_STANDARD.md` Known Deviations (две строки), сценарии playtest N1–N6.

## Acceptance

Статус: принято разработчиком 22.12.2026 — выбран вариант A (IMGUI), D1 принят (DEC-006). Остальное прошло самопроверку агента; это не принятие разработчиком.

Самопроверка:

| RQ / AC / стандарт | Где закрыто |
| --- | --- |
| RQ-012 «хоткеем открывает окно; Start запускает периодический spawn» | Цепочки 1, 2, 5; F6 только у Host; конфиг spawn |
| RQ-012 «после смерти всех spawn останавливается, Host получает окно Restart» | Цепочка 3; `Defeated` снимает таймер; окно открывается само |
| RQ-012 «Restart удаляет врагов, полные HP и стартовые позиции, очищает эффекты, возвращает ожидание; нет автостарта» | Цепочка 4, D1, таблица очистки; `Waiting` без таймера; новый Start только вручную |
| AC-014 | PlayMode AC-014, N1–N5 |
| RQ-007 / AC-006 «Restart не оставляет неуязвимость, Host и клиенты согласны» | Новый объект без таймеров неуязвимости; PlayMode «посреди Dodge», N6 |
| RQ-010 «игрок неактивен до Restart» | До Restart мёртвый объект не трогается; Restart заменяет его живым |
| `NETWORK_STANDARD` | Решения в `FixedUpdateNetwork` Host; `[Networked]` состояние на сцена-объекте; spawn/despawn через `NetworkEntitySpawner` и фабрики с `EnsureHost`; начальные значения в `onBeforeSpawned`; Host-поля только на объектах без ресимуляции; RPC и input не добавляются; закрыты два известных отклонения |
| `ARCHITECTURE_RULES` / `CONVENTIONS` | Новая фича `Match` с `Init/MatchFeature`; зависимости только через контракты Player/Enemy (`IPlayerSpawner`, `IPlayerRosterProbe`, `IEnemySpawner`) и GameCore; `*Component` в `Components`, `*Utility` в `Static/Utilities`, `*Validation` в `Static/Validation`, `*Model`/`*Config` в `DataHolders`, `*Handler`/`*Service` в `Managers`; ассет `Config_TechnicalPrototype_Match_EnemySpawn` |
| `SCENE_HIERARCHY_STANDARD` | Фича на `SceneFeatures`, сцена-объект под `GAMEPLAY/Match`, окно под `UI/MatchUI` |
| `UI_TOOLKIT_STANDARD` | Вариант A: не применяется (IMGUI). Вариант B: compact MVVM через Template Popup после получения источника дизайна |

Не закрыто здесь по плану: сверка 1/2/4 пиров и массовый бой (FEAT-018), финальный дизайн окна.
