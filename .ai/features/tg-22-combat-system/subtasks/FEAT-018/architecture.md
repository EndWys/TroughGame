# FEAT-018 — Сетевая сверка и сценарий массового боя

Статус: предложение агента. Ждёт решения разработчика по разделу «Решение разработчика»: численность и условия массового сценария, пороги, состав пиров. AC-016 прямо оставляет их на согласование до проверки. Реализация от этих чисел не зависит, от них зависит только verification MS-05. Код, ассеты и сцена не менялись и не проверялись. Факты о коде и harness проверены чтением файлов ветки `feature/tg-27-combat-system` (HEAD `51accf8`).

## Subtask and Scope

- **Результат.** Воспроизводимые средства проверки RQ-013, AC-015 и AC-016:
  - debug-спавн волны врагов;
  - сводка боевого состояния, которую можно сравнить между пирами;
  - сценарии Solo и Host+Client со сверкой, разными FPS и массовым боем;
  - фактические замеры CPU и сети в `.ai/evidence`;
  - ручной кейс разработчика на 4 игрока.
- **Покрытие:** RQ-013 (1–4 игрока, согласованность, независимость от FPS, нет зависания и потери управления под массой, замеры); AC-015; AC-016. Попутно — замер MS-03-VER-001 на `standard`.
- **Не входит:**
  - оптимизация, если жёсткие критерии не нарушены: найденное фиксируется наблюдением;
  - изменения правил боя, сетевой раскладки, ввода и RPC;
  - расширение playtest-harness на 4 пира: tooling, нужно отдельное разрешение, см. Р-1;
  - замеры в билде.
- **Кто пишет сценарии.** По навыку verification сценарии `CASE-*.cs` пишет `unity-playtester` на verification MS-05. Здесь заданы кейсы, ожидаемые результаты и способ измерения.

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Много врагов сразу | Только по одному: cheat `enemy_spawn` / `enemy_dash_spawn`. Периодический spawn матча держит не больше 8 живых | Cheat `enemy_spawn_wave [count=24] [dash_every=3]` у Host/Solo спавнит волну одним вызовом (каждый `dash_every`-й — Dash Enemy). `count` от 1 до 64. На клиенте — исключение, как у прочих `enemy_*` |
| Сверка между пирами | Сценарии сравнивают отдельные поля вручную | Cheat `match_digest` на любом пире печатает `Match <State>` и сводку по командам (Players/Enemies): число, живые, мёртвые, ΣHP, ΣReceivedHitId, ΣConfirmedHitId, число неуязвимых и в hitstun. Сводка в покое совпадает у всех пиров. Сценарии вызывают ту же `CombatDigestUtility` |
| 1/2/4 игрока | Агентские сетевые кейсы — только Host + 1 клиент (`AgentNetTest.asset`: один virtual player; `StartNetwork(expectedPlayers = 2)`) | Solo и 2 пира — агентские кейсы (`standard`). 4 пира — по Р-1 (рекомендация: ручной кейс разработчика с `match_digest`) |
| Разный FPS | Не проверялся. `ApplicationInitializationFlow` ставит `targetFrameRate = 60`, у обоих уровней качества `vSyncCount = 0` | Сценарии на время меняют `Application.targetFrameRate` у роли (20 / 60 / без ограничения) и восстанавливают 60. `QualitySettings` не трогаются: в Editor такие правки сохраняются в ассет |
| Замеры | Нет | Каждая роль пишет `<role>/perf.json` с посекундными строками (кадр, main thread, GC, Fusion: трафик, пакеты, RTT, ресимуляции, `ForwardTicks`, `TimeResets`) и итогами в `pt.Sample` |

Игровое поведение не меняется. Добавляются только две debug-команды и одна чистая утилита.

## Key Execution Chains

1. **Волна.** Host: Debug Console или сценарий → `enemy_spawn_wave 24 3` → `EnemySpawnValidation.ValidateWave` → `EnemySpawnComponent.CanManageEnemies()` → цикл `SpawnEnemy()`/`SpawnDashEnemy()` (существующий путь: `NetworkEntitySpawner` → `EnemyNetworkEntityFactory` с `EnsureHost`, round-robin по 4 точкам) → 24 объекта в реестре Host в том же кадре → клиенты получают обычный spawn. Враги расходятся по кольцу подхода (`EnemySteeringService.GetApproachOffset`) и разделению.
2. **Сводка.** Любой пир: `match_digest` → `CombatDigestUtility.Capture(NetworkEntityRegistry)`. Обход `EntitiesById`, только валидные объекты. Команда берётся из `CombatHealthComponent.Team`, данные — из root-контрактов `ICombatHealthAccessor`, `ICombatHitReactionAccessor`, `ICombatInvulnerabilityAccessor`. Затем `Format` → строка в консоли. Сеть не пишется.
3. **Сверка в покое (сценарий).** Host останавливает бой (AI врагов → `Disabled`, ввод игроков отпущен) → обе роли ждут не меньше 1,5 с + RTT (трупы удаляются через 1 с) → каждая роль публикует таблицу по `EntityId` (HP, Dead, ReceivedHitId, ConfirmedHitId, SelectedAttackIndex, IsInvulnerable, IsHitstunActive) и строку digest → наблюдающая сторона сравнивает.
4. **Однократность попаданий (сценарий, Host).** `SimulationBehaviour` + `IAfterTick`, `Runner.IsForward` (готовый приём CASE-041). Каждый тик:
   - Δ`ReceivedHitId` каждой цели не больше числа атакующих в Active в этом тике;
   - для каждого кластера перекрывающихся Active-выполнений (`ExecutionId` атакующих) Δ цели не больше числа выполнений в кластере;
   - инварианты HP, см. Р-6.
5. **Тайминги при разном FPS (сценарий).** Тот же tick-наблюдатель считает forward-тики, которые сущность провела в фазе или состоянии (Attack, Dodge, Hitstun, атака врага). Счёт сравнивается со скомпилированным `ActionTimingData` / `HitstunTicks` при FPS 20, 60 и без ограничения. Дополнительно — wall-time с допуском в 1 кадр + 1 тик.
6. **Замеры (сценарий, каждая роль).** Каждый кадр: `Time.unscaledDeltaTime`, `ProfilerRecorder` «Main Thread» и «GC Allocated In Frame» (если доступны), `Runner.TryGetFusionStatistics(out m)` → `m.CompleteSnapshot`. Сумма за окно 1 с — так считают графики Fusion Stats (`accumulateTimeMs = 1000` для трафика и пакетов). Итог: p50/p95/p99/max кадра, число кадров > 50/100/250 мс, B/s in/out, пакеты/с, RTT, ресимуляции/с, `ForwardTicks`/с, `TimeResets` → `perf.json` + `pt.Sample`.
7. **Поражение и Restart под нагрузкой.** В начале кейса `match_start`. Периодический spawn почти не работает: при ≥ 8 живых очередной spawn пропускается (FEAT-016). В конце поддержка жизни выключается → игроки гибнут → `Defeated` → `match_restart` (Host) → в одном тике удаляется около 24 врагов и пересоздаются игроки → обе роли в покое: врагов 0, digest «чистый», объект игрока новый (DEC-006).

## Entities

Пути: `GC` = `Assets/ProjectCore/Contexts/GameCore`, `TP` = `Assets/ProjectCore/Contexts/TechnicalPrototype`.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `CombatDigestTeamData` (`GC/Features/Combat/Scripts/DataHolders/Data`) | new | `readonly struct`: `Count`, `Alive`, `Dead`, `HealthSum`, `ReceivedHitSum` (`ulong`), `ConfirmedHitSum` (`ulong`), `Invulnerable`, `Hitstun` | GameCore Combat |
| `CombatDigestData` (там же) | new | `readonly struct`: `CombatDigestTeamData Players`, `CombatDigestTeamData Enemies` (по `CombatTeam`) | GameCore Combat |
| `CombatDigestUtility` (`GC/Features/Combat/Scripts/Static/Utilities`) | new | Чистый `Accumulate(team, health, isDead, receivedHitId, confirmedHitId, isInvulnerable, isHitstunActive)`. `Capture(NetworkEntityRegistry)` — обход `EntitiesById`, только `Object.IsValid`, без кэша и статического состояния. `Format(CombatDigestData)` → одна строка, инвариантная культура | GameCore Combat; потребители — `MatchCheatHandler` и сценарии |
| `EnemySpawnValidation` | change | `+ ValidateWave(int count, int dashEveryNth)`: `1 ≤ count ≤ 64`, `dashEveryNth ≥ 0`, иначе `ArgumentOutOfRangeException` | Enemy |
| `EnemyCheatHandler` | change | `+ [CheatCommand("enemy_spawn_wave", "Enemy")] SpawnWave([CheatArgument("count")] int count = 24, [CheatArgument("dash_every")] int dashEveryNth = 3)`. Валидация, `CanManageEnemies()`, цикл по существующим `SpawnEnemy`/`SpawnDashEnemy`. Возвращает `Spawned enemies: N (dash D).` | Enemy |
| `MatchCheatHandler` | change | `+ NetworkEntityRegistry` в конструкторе; `+ [CheatCommand("match_digest", "Match")]` — на любом пире, только чтение: `Match {State} | {CombatDigestUtility.Format(...)}` | Match |
| `EnemySpawnComponent`, `MatchComponent`, `IEnemySpawner`, `IMatchController`, компоненты Combat, корни Player/Enemy | reuse | Не меняются | — |

Prefab, сцена и ассеты не меняются. Сетевая раскладка не меняется.

### Tests (new)

| Entity | Role |
| --- | --- |
| `GC/Tests/Editor/CombatDigestUtilityTests.cs` | `Accumulate`: живой и мёртвый, суммы счётчиков, неуязвимость и hitstun считаются. `Format` стабилен и не зависит от культуры (`de-DE`) |
| `TP/Tests/Editor/EnemySpawnValidationTests.cs` (или дополнение существующего набора Enemy) | `ValidateWave`: 0, 65 и `dashEveryNth = -1` отклоняются; 1, 24/3, 64/0 принимаются |
| `Template/Tests/Play/CombatMassPlayModeTests.cs` | Solo, по образцу `MatchPlayModeTests` (`ForwardTickDriver`, `KeepPlayerAlive`), см. Planned Verification |
| `Template/Tests/Play/CombatFrameRatePlayModeTests.cs` | Solo, `targetFrameRate` 20 и −1, восстановление 60 в `TearDown`, см. Planned Verification |

## Key Code or Pseudocode

Набросок, не готовая реализация.

**Волна идёт существующим путём spawn** — без новой сетевой логики и новых точек:

```csharp
// EnemyCheatHandler (proposed)
[CheatCommand("enemy_spawn_wave", "Enemy")]
private string SpawnWave([CheatArgument("count")] int count = 24, [CheatArgument("dash_every")] int dashEveryNth = 3)
{
    EnemySpawnValidation.ValidateWave(count, dashEveryNth);
    if (!_enemySpawnComponent.CanManageEnemies())
        throw new InvalidOperationException("Enemy wave spawn is only available in a running Solo or Host session.");

    int spawned = 0, dash = 0;
    for (int i = 0; i < count; i++)
    {
        bool isDash = dashEveryNth > 0 && (i + 1) % dashEveryNth == 0;   // 24/3 -> 16 Enemy + 8 Dash
        if (!(isDash ? _enemySpawnComponent.SpawnDashEnemy() : _enemySpawnComponent.SpawnEnemy())) break;
        spawned++; if (isDash) dash++;
    }
    return $"Spawned enemies: {spawned} (dash {dash}).";
}
```

Тот же приём, что у принятых `enemy_spawn`/`enemy_dash_spawn`: команда Host-консоли, spawn через фабрику с `EnsureHost`. Это разовое действие Host, а не решение симуляции. Сводка выбора: в «Decisions», A2.

**Сводка — чистая функция над реестром**, одинаковая у Host, клиента и сценария:

```csharp
// CombatDigestUtility.Capture (proposed)
foreach (BaseNetworkEntityRoot root in registry.EntitiesById.Values)
{
    if (root == null || root.Object == null || !root.Object.IsValid) continue;
    if (!root.TryGetRootContract(out ICombatHealthAccessor health) ||
        !root.TryGetEntityComponent(out CombatHealthComponent combat)) continue;
    root.TryGetRootContract(out ICombatHitReactionAccessor reaction);
    root.TryGetRootContract(out ICombatInvulnerabilityAccessor invulnerability);
    // Accumulate into Players or Enemies by combat.Team
}
// Format: "players 2 (alive 2, dead 0) hp 200 rx 0 cx 0 | enemies 0 (alive 0, dead 0) hp 0 rx 0 cx 0 | invulnerable 0 hitstun 0"
```

**Однократность при нескольких атакующих (сценарий, Host, `IAfterTick`)** — проверяемое необходимое условие без доступа к журналу probe:

```csharp
// per forward tick on Host
int activeAttackers = players.Count(p => p.TryGetActiveAttack(out _));
foreach (enemy in enemies)
{
    int delta = enemy.ReceivedHitId - last[enemy];
    Check(delta <= activeAttackers);                       // per tick
    clusterHits[enemy] += delta;                           // per cluster of overlapping Active executions
}
// when a cluster closes (no attacker in Active): Check(clusterHits[e] <= cluster.ExecutionIds.Count) for every e
```

## Dependencies on Other Systems and Features

- **FEAT-016 (Match):**
  - `match_start`/`match_restart`/`match_state` и `IMatchController` — начало, поражение и Restart под нагрузкой;
  - `MaxAliveEnemies = 8` фактически выключает периодический spawn при массе;
  - Restart пересоздаёт игроков (DEC-006): после него сценарий заново получает объект через `pt.PlayerObject(id)`.
- **Enemy (FEAT-002/008/016):**
  - `EnemySpawnComponent`, `IEnemySpawner.EnemyCount`, `EnemyCheatHandler`;
  - AI переводится сценарием в `EnemyBehaviourStateType.Disabled` для покоя (приём CASE-046);
  - `EnemySteeringService` обходит всех врагов для каждого врага: O(n²) за тик, `foreach` по `IReadOnlyList` — источник нагрузки, который замеряется.
- **GameCore Combat (FEAT-006/011):**
  - `CombatHealthComponent.Team`/`MaxHealth`;
  - `CombatHitReactionStateModel.ReceivedHitId`/`ConfirmedHitId`: монотонные реплицируемые счётчики, база сверки;
  - `ICombatActiveAttackAccessor`, `ICombatActionAccessor.CombatAction.ExecutionId`, `ICombatActionTimelineAccessor`;
  - реестр probe — поле Host, наружу не виден, поэтому однократность проверяется по счётчикам.
- **FEAT-009:** выбор атаки через ввод (как в кейсах FEAT-009). В массе оба игрока на Spin (8 урона, радиус 0,9) — наибольшее число одновременных попаданий и однозначный инвариант HP врага.
- **NetworkEntities:** `NetworkEntityRegistry.EntitiesById`, `TryGetRootContract`, `TryGetEntityComponent` — регистрация на всех пирах (сценарии CASE-046 читают реестр у клиента).
- **Template Cheat:** `CheatArgumentAttribute` с значениями по умолчанию (как в `CheatServiceTests`).
- **Harness (`Tools/AI/Playtest`):**
  - Solo (`StartSinglePlayer`) и Host + 1 клиент (`-Network`, MPPM `AgentNetTest.asset`);
  - `-NetworkProfile standard` = ideal + poor (200 мс, джиттер 50 мс, потери 5%);
  - `pt.Sample`, файлы в `EvidenceDirectory`;
  - `SimulationBehaviour` из файла сценария — проверено в CASE-041;
  - harness не меняется.
- **Fusion 2.0.9:**
  - `NetworkRunner.TryGetFusionStatistics(out FusionStatisticsManager)` → `CompleteSnapshot`: `InBandwidth`, `OutBandwidth`, `InPackets`, `OutPackets`, `RoundTripTime`, `Resimulations`, `ForwardTicks`, `TimeResets`, `InputOutBandwidth`;
  - конфиг: tick 60, `PlayerCount = 4`, `PeerMode = Single`, `MaxObjectDestroysSentPerPacket = 32`.
- **Unity:** `Application.targetFrameRate` (runtime, не ассет), `Unity.Profiling.ProfilerRecorder`.

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Волна врагов | Только Host/Solo: cheat → `EnemySpawnComponent` → фабрика с `EnsureHost` | Обычный spawn Fusion |
| Сводка `match_digest` | Каждый пир читает свой реестр | Не реплицируется: сравнивается человеком или сценарием |
| Бой, HP, счётчики, таймеры | Без изменений (Host) | Без изменений |
| Поддержка жизни и отключение AI в сценариях | Host-сценарий в `AfterTick` (I3, тестовая манипуляция, учитывается в инвариантах) | Реплицируемые HP и состояния |
| FPS роли | Сценарий этой роли, локально | — |

- Новых `[Networked]` полей, RPC и полей ввода нет. Протокол и раскладка не меняются, сборка у всех пиров та же.
- `CombatDigestUtility` не хранит состояния. Подписок, асинхронной работы и регистраций у новых типов нет. DI: `MatchCheatHandler` получает `NetworkEntityRegistry` конструктором. Регистрация в `MatchFeature` не меняется (`BindInterfacesAndSelfAsSingle<MatchCheatHandler>`).
- Tick/Render: сводка читается из UI-потока консоли. Сценарии меряют тики в `IAfterTick` (forward), кадры — в цикле сценария.

## Decisions and Open Questions

### Решение разработчика

AC-016 оставляет численность, условия и бюджеты на согласование до проверки. RQ-013 запрещает выдуманные численные обещания. Поэтому пороги делятся на две группы:

- **жёсткие** — провал кейса: зависание, потеря управления, однократность, сверка;
- **пороги внимания** — CPU и сеть: значения сохраняются, превышение даёт наблюдение P3 для разработчика, а не провал.

Все замеры делаются в Editor на одной машине, где одновременно работают два Editor (основной и клон MPPM). Это не обещание для билда.

| # | Вопрос | Рекомендация агента | Альтернативы |
| --- | --- | --- | --- |
| Р-1 | 4 игрока (AC-015 «в Solo, с 2 и с 4») | **A.** Агентские кейсы — Solo и Host+Client. 4 игрока — ручной кейс разработчика на manual_check: MPPM, основной Editor + 3 virtual players. После поражения (`Defeated`, состояние перестаёт меняться) и после Restart сравнить `match_digest` во всех 4 окнах; плюс массовый бой на 4 игроках | **B.** Расширить harness до N клиентов: `-Clients`, роли `client1..3`, MPPM-сценарий с 3 virtual players, `StartNetwork(expectedPlayers)`, регрессия tooling. Отдельное разрешение и отдельный коммит; замеры CPU при 4 Editor на одной машине мало показательны. **C.** Без 4 игроков — не рекомендуется: расходится с AC-015 |
| Р-2 | Численность и форма массового сценария | Волна `enemy_spawn_wave 24 3` (16 Enemy + 8 Dash). Пока живых < 16, Host-сценарий докидывает до 24 (проверка раз в 1 с). 30 с активного боя. Два игрока (Host и клиент), оба на Spin, атакуют непрерывно. Host поддерживает жизнь игроков: при HP < 30 ставит 100, сумма восполнений учитывается в инварианте. Затем поддержка выключается → поражение → `match_restart` под нагрузкой. Solo: те же 24 на одного игрока. Стресс 48 врагов — только Solo, 15 с, только наблюдение, без вердикта | Меньше (16) или больше (32) живых; без поддержки жизни: бой длится около 3–5 с до смерти игроков, проверке управления не хватает времени |
| Р-3 | Профили и FPS | Сетевые кейсы — `standard` (ideal и poor), как положено последнему сетевому milestone. FPS: Solo — 20 / 60 / без ограничения. Host+Client — (Host 60, клиент 20), затем (Host 20, клиент 60) в одном кейсе. Если фактический FPS отличается от заданного больше чем на 20%, кейс `inconclusive`, а не провал | Добавить 30 и 144 (Editor может не выдать 144) |
| Р-4 | «Без критического зависания» (жёсткие) | Окно боя — с 1 с после волны до конца 30 с. **F1:** ни одного кадра > 250 мс ни у одного пира; кадр спавна волны и кадр Restart ≤ 500 мс. **F2:** у Host `ForwardTicks` ≥ 54 в каждом окне 1 с (90% от 60). **F3:** у клиента `TimeResets` = 0 на ideal и ≤ 1 на poor. **F4:** консоли без ошибок и исключений (проверка harness) | Порог кадра 500 мс / 1 с |
| Р-5 | «Нет устойчивой потери управления» (жёсткие, Host — авторитет) | **C1:** непрерывный Hitstun игрока ≤ `HitstunTicks + 1` (16 тиков). **C2:** между входами в Hitstun не меньше `ProtectionTicks` (60 тиков, 1 с): защита от стан-лока держится под массой. **C3:** каждые 3 с проба Dodge через виртуальный геймпад (I1) у Host и клиента; на время пробы ввод атаки отпускается, иначе последняя команда заменит Dodge. Dodge начинается на Host ≤ 1,0 с на ideal и ≤ 1,0 с + RTT на poor. Требуется для всех проб, пока игрок жив | Порог пробы 0,5 с: возможен ложный провал, если проба пришлась на начало атаки (0,75 с) и hitstun |
| Р-6 | «Нет нарушений однократного применения» (жёсткие) | **H1:** Δ`ReceivedHitId` цели за тик ≤ числа атакующих в Active. **H2:** за кластер перекрывающихся Active-выполнений Δ ≤ числа выполнений в кластере. **H3:** HP врага = max(0, 50 − 8·n), где n — его Δ`ReceivedHitId` (все атакующие на Spin). У игрока (100 − HP) + восполнения = 5·n, пока жив. **H4:** после смерти у сущности не растут `ReceivedHitId` и `ConfirmedHitId`. **H5:** у клиента счётчики прокси не убывают. В покое по каждому `EntityId` HP, Dead, оба счётчика и `match_digest` совпадают с Host | — |
| Р-7 | CPU и сеть (пороги внимания, не провал) | Editor, 24 врага, ideal. Кадр p95 ≤ 33 мс, p99 ≤ 50 мс у каждого пира. GC ≤ 10 КБ за кадр (медиана). Host: исходящий трафик на клиента ≤ 50 КБ/с. Клиент: исходящий (ввод) ≤ 5 КБ/с. Ресимуляции/с, пакеты/с и RTT только фиксируются. На poor всё фиксируется без порогов | Без порогов, только запись |
| Р-8 | MS-03-VER-001 на `standard` | Замерить: тики Hitstun, которые видит клиент-владелец, против Host на ideal и poor, и величину коррекции позиции. На poor владелец скорее всего Hitstun не увидит: предсказание впереди больше чем на 15 тиков. Рекомендация — принять как свойство задержки, по образцу DEC-007, без исправления в FEAT-018. Исправление — предсказание hitstun на клиенте — это новый сетевой контракт | Исправлять (новая подзадача, вне плана) |

Блокирующих вопросов по поведению, владению, сетевой авторитетности и контрактам нет. Р-1 меняет только способ проверки 4 игроков, Р-2…Р-8 — условия и пороги verification. Без решения можно реализовать шаги 1–4. Verification MS-05 без решения по Р-1…Р-7 не начинается.

### Выборы агента (без решения разработчика)

- **A1. Сверка через существующие реплицируемые счётчики**, а не через новый журнал попаданий в коде. `ReceivedHitId`/`ConfirmedHitId`, HP и `ExecutionId` с tick-наблюдателем дают H1–H5 без продакшен-кода в бою. Журнал probe остаётся полем Host (FEAT-006).
- **A2. Волна — цикл по существующим `SpawnEnemy`/`SpawnDashEnemy` из cheat-команды**, как принятые `enemy_spawn`. Маршрут через команду в тике Host (как `MatchCommand`) потребовал бы нового поля и состояния в `EnemySpawnComponent` ради debug-функции. Предел 64 защищает heap Fusion (8 МБ) и одиночный кадр.
- **A3. `match_digest` в `MatchCheatHandler`, логика — в GameCore Combat.** Сводка — свойство боя любого gameplay-контекста. Команда относится к циклу матча и выдаёт и `MatchState`. В отличие от `match_start`/`match_restart`, работает и на клиенте: только чтение.
- **A4. Замеры CPU и сети — код сценариев**, а не продакшен-код или harness. Сценарии пишут `perf.json` в evidence, поэтому AC-016 «сохранены локально» выполняется в игнорируемой `.ai/evidence`.
- **A5. `targetFrameRate` меняется только на время сценария** и восстанавливается в `finally`. `vSyncCount` уже 0, `QualitySettings` не трогаются.
- **A6. Поддержка жизни игроков — тестовая манипуляция Host-сценария** (уровень I3, приём `MatchPlayModeTests.KeepPlayerAlive`). Она учитывается в H3 и выключается перед проверкой поражения и Restart.

### Риски

- **Editor — не билд.** Два Editor на одной машине (12 логических CPU), Game/Scene view, Editor-overhead. Замеры относительные, их цель — найти зависания и тренды. Для билда нужен отдельный замер разработчиком (не входит).
- **Семантика `FusionStatisticsSnapshot`** (значение за кадр или за обновление) проверяется в SDK только по коду графиков Fusion Stats. Первый прогон на ideal сверяет сумму за 1 с с графиком. Если `TryGetFusionStatistics` вернёт false, сеть записывается как `unavailable` с причиной, а кейс решается по жёстким критериям.
- **Кадр спавна волны.** 24 `GameObjectContext` с инъекцией Zenject в одном кадре на каждом пире — вероятный главный пик. Отсюда отдельный порог 500 мс (F1). То же для Restart: около 24 despawn + пересоздание игроков. При 48 врагах число удалений за тик больше `MaxObjectDestroysSentPerPacket = 32`: удаления растянутся на несколько пакетов, это наблюдение.
- **O(n²) и аллокации в `EnemySteeringService`** (три обхода реестра через интерфейс на врага за тик) и двойной обход целей (MS-02-REV-003) могут дать GC-пики. Если нарушены F1/F2, это finding для rework с решением разработчика. Иначе — наблюдение по Р-7.
- **Проба Dodge** зависит от правила «последняя команда» (RQ-002): сценарий обязан отпустить атаку на время пробы.
- **Frame rate клона MPPM** в фоне может отличаться от заданного: `runInBackground = 1`, но Editor может притормаживать. Поэтому кейс проверяет фактический FPS (Р-3).
- **Длительность.** Массовый кейс — около 60–90 с игры. Нужен `-TimeoutSeconds 240`. Повторный прогон всех сетевых кейсов проекта на `standard` в MS-05 может упереться в `-MaxBatchMinutes 45` на профиль: координатору стоит разбить batch.
- **4 игрока по варианту A** проверяются только руками. Сводка `match_digest` делает сравнение объективным, но без агентского вердикта.

## Planned Verification

Тесты и кейсы запускаются на реализации и verification. Здесь только план.

### EditMode

| Тест | Ожидаемое |
| --- | --- |
| `CombatDigestUtilityTests` | 2 игрока (100, 0 HP) + 3 врага → `Players(2, alive 1, dead 1)`, суммы HP и счётчиков верны, неуязвимые и hitstun считаются. `Format` одинаков в `InvariantCulture` и `de-DE` |
| `EnemySpawnValidationTests` | `ValidateWave(0,3)`, `(65,3)`, `(24,-1)` → исключение; `(1,0)`, `(24,3)`, `(64,0)` — без исключения |

### PlayMode (Solo, ключевые AC для класса XL)

| Тест | AC | Ожидаемое |
| --- | --- | --- |
| `CombatMassPlayModeTests.SoloWaveSpawnsRequestedEnemies` | AC-016 | `ICheatService.ExecuteAsync("enemy_spawn_wave 24 3")` → `EnemyCount == 24`, из них 8 Dash. `enemy_spawn_wave 65` → ошибка |
| `CombatMassPlayModeTests.SoloMassCombatKeepsHitAccounting` | AC-016 | 24 врага с AI атакуют игрока 10 с; `ForwardTickDriver` поддерживает жизнь. Каждый тик: (100 − HP) + восполнения = 5·Δrx; Δrx игрока за тик ≤ числа врагов в Active; C1 и C2 выполняются; ошибок в консоли нет. После этого `match_digest` = `Format(Capture(...))` |
| `CombatFrameRatePlayModeTests.SoloTimingsDoNotDependOnFrameRate` | AC-015 | При `targetFrameRate` 20 и −1: forward-тики короткой атаки врага = скомпилированному итогу (0,3/0,1/0,3 с → 42 тика при 60 Гц); `HitstunTimer` игрока = 15 тиков; `ForwardTicks` за 1 с — 60 ± 2. В `TearDown` возвращается 60 |

### Агентские кейсы (номера `CASE-*` присваивает координатор)

| Кейс | Режим, профиль, ввод | Действие | Ожидаемое |
| --- | --- | --- | --- |
| N1 Solo-FPS | Solo; I1 (атака, Dodge), I3 (враг, удар) | FPS 20 → 60 → без ограничения: Front-атака, Dodge, удар врага по игроку | Forward-тики Attack = 36, Dodge и Hitstun = скомпилированным значениям, одинаково при каждом FPS. Wall-time отличается не больше чем на 1 кадр + 1 тик. Фактический FPS в пределах ±20% (Р-3) |
| N2 Solo-масса | Solo; I1 + I3 | Р-2 для одного игрока: `match_start`, волна 24, 30 с, затем поражение и `match_restart`. Стресс 48 — 15 с, только наблюдение | F1, F2, C1–C3, H1–H4. После Restart врагов 0, digest «чистый». `perf.json` сохранён |
| N3 Сверка 2P | Host+Client; `standard`; I1 | Волна 6 (`6 3`). Host на Front, клиент на Thrust (выбор индивидуален). Бой ≤ 20 с, Dodge у обоих. Затем покой. Затем враги убивают клиента. `match_start`, поражение, Restart | В покое таблица по `EntityId` и `match_digest` у клиента = Host. Выбор атаки у каждого свой. В покое `IsInvulnerable == false` у всех. Мёртвый клиент: ввод не действует, `ConfirmedHitId` и `CombatAction` не меняются. После Restart digest у обоих «чистый». Наблюдение MS-03-VER-001 (Р-8) записано |
| N4 FPS 2P | Host+Client; `standard`; I1 | (Host 60, клиент 20): атака и Dodge клиента. (Host 20, клиент 60): атака Host | На Host forward-тики фаз атаки и Dodge клиента = скомпилированным. У клиента-владельца forward-тики своих фаз те же. Атака Host у клиента по wall-time в допуске 1 кадр Host + 1 тик + RTT-джиттер. Тики атаки врага на Host не меняются |
| N5 Масса 2P | Host+Client; `standard`; I1 + I3 | Р-2 полностью | F1–F4, C1–C3, H1–H5. В покое сверка по `EntityId` и digest. После Restart под нагрузкой: у обоих врагов 0, новый объект клиента управляется. `perf.json` у обеих ролей, пороги Р-7 отражены в заметках |
| N6 4 игрока | Разработчик, manual_check (по Р-1 A) | MPPM: основной Editor + 3 virtual players. `match_start`, `enemy_spawn_wave 24 3`, бой 30–60 с с разными атаками. Затем поражение, `match_digest` во всех 4 окнах. Затем Restart и снова `match_digest` | Нет зависаний и потери управления на глаз. Строки digest во всех окнах совпадают в `Defeated` и после Restart. Полоски HP совпадают |

Наблюдаемые для сценариев:

- игрок: `pt.PlayerObject(id)` → `PlayerNetworkEntityComponent`: `CurrentState`, `CombatHealth.Health`, `IsDead`, `IsInvulnerable`, `SelectedAttackIndex`, `CombatHitReaction.{ReceivedHitId, ConfirmedHitId, HitstunTimer}`, `CombatAction.ExecutionId`, `TryGetActiveAttack`, `TryGetRunningTimeline`;
- враги: `NetworkEntityRegistry.GetByType(EnemyNetworkEntityConstants.Enemy)`, те же контракты;
- матч и spawn: `IMatchController.State`, `IEnemySpawner.EnemyCount`;
- сводка: `CombatDigestUtility.Capture/Format`;
- замеры: `Runner.TryGetFusionStatistics`, `ProfilerRecorder`, `Time.unscaledDeltaTime`.

Evidence: `.ai/evidence/playtest/tg-22-combat-system/MS-05/<CASE>/<run>/{host,client}/perf.json`.

Проверки реализации: `validate-unity.ps1` (Compile, EditMode, два PlayMode-набора), `Validate-Architecture.ps1 -Mode Strict`, `git diff --check`.

### Порядок реализации

1. GameCore: `CombatDigestTeamData`, `CombatDigestData`, `CombatDigestUtility`; `CombatDigestUtilityTests`.
2. Enemy: `EnemySpawnValidation.ValidateWave`, `enemy_spawn_wave`; тесты валидации.
3. Match: `match_digest` в `MatchCheatHandler`.
4. PlayMode: `CombatMassPlayModeTests`, `CombatFrameRatePlayModeTests`.
5. Verification MS-05 (после решений Р-1…Р-8): сценарии N1–N5 пишет playtester, N6 становится `pending_developer`.

## Acceptance

Статус: черновик, ждёт решения разработчика по Р-1…Р-8. Остальное прошло самопроверку агента; это не принятие разработчиком.

| RQ / AC / стандарт | Где закрыто |
| --- | --- |
| RQ-013 «1–4 игрока» | N1/N2 (Solo), N3–N5 (2 игрока), N6 или Р-1 B (4 игрока); `PlayerCount = 4` в конфиге |
| RQ-013 / AC-015 «результаты совпадают у Host и клиентов» | Цепочка 3, N3, N5 (таблица по `EntityId`, digest, H5), N6 (digest на 4 пирах) |
| AC-015 «выбор индивидуален, неуязвимость не вечна, мёртвые не продолжают бой» | N3 |
| RQ-013 / AC-015 «время не зависит от FPS и Animation Events» | Цепочка 5, N1, N4, `CombatFrameRatePlayModeTests`. Кадры анимации уже выбираются по фазе (FEAT-013) |
| AC-016 «нет критического зависания» | Р-4 (F1–F4), N2, N5 |
| AC-016 «нет устойчивой потери управления» | Р-5 (C1–C3), N2, N5, `CombatMassPlayModeTests` |
| AC-016 «нет нарушений однократного применения» | Р-6 (H1–H5), цепочка 4, N2, N5, `CombatMassPlayModeTests` |
| AC-016 «наблюдения CPU и сети сохранены локально»; «численность и условия определяются до проверки» | Цепочка 6, `perf.json` в `.ai/evidence`; Р-2, Р-3, Р-7 — решение разработчика до verification |
| `NETWORK_STANDARD` | Новых сетевых полей, RPC и ввода нет. Spawn через фабрику с `EnsureHost`. Сводка только читает. Проверка: `-Network`, `standard` на последнем сетевом milestone, сверка ожиданием покоя, а не в один момент |
| `ARCHITECTURE_RULES` / `CONVENTIONS` | Логика сводки в GameCore Combat, без зависимостей от контекста. Команды — в `*CheatHandler` своих фич. `*Utility` в `Static/Utilities`, `*Validation` в `Static/Validation`, `*Data` в `DataHolders/Data`. Статического состояния нет |
