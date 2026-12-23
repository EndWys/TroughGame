# FEAT-006 — Попадания, HP, авторитетный урон и смерть

Статус: `agent_passed` (Automatic; не первая архитектура MS-02). Всё ниже — предложение, код не менялся и не проверялся.

## Subtask and Scope

- **Часть 1:** hurtbox у всех сущностей, hitbox атаки игрока, Host-подтверждение попаданий без аллокаций.
- **Часть 2:** HP, команды, однократный урон, Dead, удаление врага, очистка целей AI.
- **Покрытие:** RQ-003, RQ-004, RQ-007 (урон против неуязвимости), RQ-010; AC-004, AC-005, AC-006, AC-012.
- **Не входит:** атаки врагов и их урон (FEAT-008), hitstun и feedback (FEAT-011), клипы смерти (FEAT-013), полоски HP (FEAT-015), Restart/Revive (FEAT-016).

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Атака игрока | только фазы | в тики Active наносит урон врагам под hitbox; одна цель — один раз за `ExecutionId` |
| HP | нет | игрок 100, Enemy и Dash Enemy по 50; фронтальная атака 10 (5 попаданий по врагу). Урон врага 5 задаётся в профиле FEAT-008 (20 попаданий по игроку) |
| Friendly fire | — | поражается только другая команда |
| Dodge | неуязвимость ни на что не влияет | в Active урон отклоняется, в Preparation/Recovery проходит |
| Враг при HP 0 | — | `Dead`, AI отключён, цель очищена, через 1 с despawn |
| Игрок при HP 0 | — | `Dead`, ввод не действует, враги его не выбирают; объект и камера остаются |

## Key Execution Chains

1. **Попадание:** ESM владельца ставит фазу → `CombatHitProbeComponent` (тикает после ESM и movement body; только Host на forward-тике) строит hitbox из профиля, позиции и `CombatAction.Direction` → `CombatHurtboxRegistry` отдаёт пересекающиеся живые hurtbox другой команды → для ещё не поражённой в этом выполнении цели `TryApplyDamage`.
2. **Урон:** `CombatHealthComponent` на Host отклоняет мёртвую или неуязвимую цель, иначе уменьшает HP; при переходе в 0 запускает `DeathTimer`.
3. **Смерть:** ESM в `BeforeStateUpdate` видит `IsDead` → `ChangeState(Dead)`; `Exit` прежнего состояния сам завершает атаку, Dodge (вместе с неуязвимостью) или dash.
4. **AI:** behaviour machine умершего врага переходит в `Disabled` и очищает цель. Мёртвый игрок перестаёт быть `IsTargetable` → преследующие уходят в `TargetSelection`.
5. **Удаление:** корень врага на Host после обхода компонентов видит истёкший `DeathTimer` → `NetworkEntitySpawner.Despawn(this)`.

## Entities

Пути от `Assets/ProjectCore/Contexts/`. «tg-11» — читать `git show feature/tg-11-combat-system:<путь>`.

### Scripts and Types

| Entity | State | Role / Change | Owner |
| --- | --- | --- | --- |
| `CombatGeometryUtility`, `CombatShapeData`, `CombatShapeSettings`, `CombatShapeType`, `CombatShapeValidation` и тесты геометрии | new (tg-11 как есть) | Круг и повёрнутый прямоугольник без `Collider2D` | GameCore Combat |
| `CombatActionProfileConfig`, `CombatActionProfileValidation` | change | `+ CombatShapeSettings _hitbox`, `int _damage` (1..255) | GameCore Combat |
| `CombatTeam : byte` | new | `Players = 0`, `Enemies = 1` | GameCore Combat |
| `CombatHealthConfig`, `CombatHealthValidation` | new | `Team`, `MaxHealth > 0`, `DeathSeconds >= 0` | GameCore Combat |
| `CombatHealthStateModel` (`INetworkStruct`) | new | `int Health; TickTimer DeathTimer` | GameCore Combat |
| `ICombatHealthAccessor` | new | `int Health`, `bool IsDead`, `TickTimer DeathTimer` | реализуют оба корня |
| `ICombatHealthMutator` | new | `SetCombatHealth(CombatHealthStateModel)` | реализуют оба корня |
| `CombatHealthComponent` | new | Наследует `BaseDamageableComponent` (сервис `IDamageableEntityService` продолжает работать); инициализирует HP на Host, `bool TryApplyDamage(byte)` | GameCore Combat |
| `ICombatHurtbox`, `CombatHurtboxComponent` | new (tg-11, переделано) | `TargetId` (`NetworkId`), `Team`, `IsAvailable` (не мёртв), `WorldShape`, `TryApplyDamage`; регистрируется в `Init`, снимается в reset | GameCore Combat |
| `CombatHurtboxRegistry` | new (вместо `CombatTargetQueryService`) | `Register`, `Unregister`, `FillOverlapping(team, in shape, List<ICombatHurtbox>)`; `BindAsSingle` в `CombatFeature` | GameCore Combat |
| `ICombatActiveAttackAccessor` | new | `bool TryGetActiveAttack(out CombatActionProfileConfig)`: true только в Active | реализует state machine атакующего |
| `CombatHitProbeComponent` | new (tg-11, переделано) | Цепочка 1; реестр поражённых целей; `CombatContactProcessor` не переносится | GameCore Combat |
| `ICombatInvulnerabilityMutator` | change | `StartInvulnerability(int delayTicks, int durationTicks)` | GameCore Combat |
| `PlayerDodgeState`, `PlayerAttackState` | change | Dodge задаёт окно неуязвимости один раз в `Enter`; Attack отдаёт профиль | TechnicalPrototype Player |
| `PlayerEntityState`, `EnemyEntityState` | change | `Dead` в конец (`4` и `3`) | TechnicalPrototype |
| `PlayerDeadState`, `EnemyDeadState` | new | `Enter`/`Tick` обнуляют скорость; переходов нет | TechnicalPrototype |
| `PlayerEntityStateMachine`, `EnemyEntityStateMachine` | change | Состояние Dead и проверка в `BeforeStateUpdate`; у игрока `ICombatActiveAttackAccessor` | TechnicalPrototype |
| `PlayerNetworkEntityComponent` | change | `+ CombatHealth`, `InvulnerabilityStartTimer`; health первым в `CreateComponents`, probe после movement body | Player |
| `EnemyNetworkEntityComponent` | change | `+ CombatHealth`, те же health и hurtbox; despawn (цепочка 5) | Enemy |
| `PlayerNetworkEntityInstaller`, `EnemyNetworkEntityInstaller` | change | Привязки новых компонентов | TechnicalPrototype |
| `ITargetableNetworkEntity`, `TargetableNetworkEntityComponent` | change | `+ bool IsTargetable` (`[InjectOptional]` health; без него true) | GameCore NetworkEntities |
| `EnemyTargetingService` | change | Все четыре метода учитывают `IsTargetable` | Enemy |
| `EnemyBehaviourStateMachine`, `EnemyBehaviourDisabledState` | change | Мёртвый → `Disabled` раньше `UpdateStates`; `Disabled.Enter` очищает цель | Enemy |
| `PlayerMediatorComponent` | change | `Dead` → `PlayIdle()` (заглушка до FEAT-013) | Player |
| debug visualization игрока и врага | change | Hurtbox, hitbox, HP, `HitCount` | TechnicalPrototype |

### Prefabs and Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `Prefab_Player_NetworkEntity` | change | Health, hurtbox, hit probe, Dead state; GUID сохраняется |
| `Prefab_Enemy_NetworkEntity`, `Prefab_Enemy_Dash_NetworkEntity` | change | Health, hurtbox, Dead state; hit probe — в FEAT-008 |
| `Config_TechnicalPrototype_{Player,Enemy,DashEnemy}_Health` | new | 100 / 50 / 50, `DeathSeconds = 1` |
| `Config_TechnicalPrototype_Player_FrontAttack` | change | box 0,8×0,8, offset 0,65, поворот 45°; damage 10 |

Hurtbox на всех prefab: круг r=0,25, offset (0; 0,20).

## Key Code or Pseudocode

**Запрос и защита от повтора** (буферы созданы заранее; `List` по индексу, без LINQ, замыканий и обхода словаря реестра сущностей):

```csharp
if (!runner.IsServer || !ParentNetworkBehaviour.HasStateAuthority || !runner.IsForward) return;
if (_health.IsDead || !_attack.TryGetActiveAttack(out var profile)) return;

uint executionId = _action.CombatAction.ExecutionId;
if (executionId != _ledgerExecutionId) { _hitTargets.Clear(); _ledgerExecutionId = executionId; }

_registry.FillOverlapping(_health.Team, shape, _candidates); // очищает список
for (int i = 0; i < _candidates.Count; i++)
{
    ICombatHurtbox target = _candidates[i];
    if (!_hitTargets.Contains(target.TargetId) && target.TryApplyDamage(damage))
        _hitTargets.Add(target.TargetId);
}
```

- Цель заносится в реестр только после принятого урона: уклонившийся в Active может получить удар той же атаки в Recovery, но не больше одного.
- `ExecutionId` не сбрасывается, поэтому цепочка атак очищает реестр сама.
- Реестр и `HitCount` — обычные поля Host. Это допустимо: их читает и пишет только State Authority, а Host не ресимулирует. Input authority в probe не входит. `OnResetLocalRuntime` всё очищает.

**Неуязвимость независима от порядка тиков.** Сейчас `PlayerDodgeState` пишет таймер в первом тике Active; если атакующий тикает раньше цели, этот тик остаётся уязвимым. Замена: два `[Networked] TickTimer` (начало и конец), записанные в `Enter`.

```csharp
// Enter
_invulnerability.StartInvulnerability(activeStartTicks, activeDurationTicks);
// корень
IsInvulnerable => InvulnerabilityStartTimer.Expired(Runner)
    && InvulnerabilityTimer.IsRunning && !InvulnerabilityTimer.Expired(Runner);
```

`ClearInvulnerability` сбрасывает оба; `Exit` Dodge вызывает его, как и сейчас. Для Dodge 2/12/6 неуязвимы тики 2..13.

**Урон** (`CombatHealthComponent`): принимается только на Host, если цель не мертва и `_invulnerability?.IsInvulnerable != true` (`[InjectOptional]`, у врагов нет). `Health = max(0, Health - amount)`; при 0 `DeathTimer = CreateFromSeconds(DeathSeconds)`.

**Despawn вне обхода компонентов**, иначе `Despawned` очистит список во время перебора:

```csharp
public override void FixedUpdateNetwork()
{
    base.FixedUpdateNetwork();
    if (HasStateAuthority && IsDead && DeathTimer.Expired(Runner))
        _networkEntitySpawner.Despawn(this);
}
```

`EnemySpawnComponent.DespawnEnemies` берёт врагов из реестра, поэтому удалённые умершие ему не мешают.

## Dependencies on Other Systems and Features

- FEAT-004: `CombatAction`, `ActionPhase`, профиль, неуязвимость. FEAT-001/002: ESM и lifecycle компонентов.
- `Prototype/PlayerHealthComponent` и `PlayerDamageTriggerComponent` не меняются.
- Дальше используют: FEAT-008 (probe, `ICombatActiveAttackAccessor`, урон врага), FEAT-011 (точка принятого урона), FEAT-015 (`Health`, `MaxHealth`), FEAT-016 (восстановление HP и выход из Dead).

## Runtime Details

| Факт | Кто решает | Представление |
| --- | --- | --- |
| Пересечение, поражённые цели | Host | не реплицируются |
| `CombatHealth` | только Host, клиент не предсказывает | `[Networked]` на корне |
| `Dead` | ESM из `CombatHealth`; свой игрок повторяет переход у input authority | существующие `CurrentState` / `CurrentEntityState` |
| Окно неуязвимости | ESM игрока; проверяет Host | два `[Networked] TickTimer` |
| AI, despawn | Host | обычная репликация Fusion |

- Позиции берутся из `transform` корня в тике, как в targeting и steering. Цель, ещё не тикнувшая, проверяется по позиции прошлого тика.
- Два смертельных удара в один тик: успевает первый по порядку симуляции, умерший уже не наносит урон. Взаимное убийство не гарантируется.
- Урон по игроку у input authority виден с сетевой задержкой; откат предсказанного движения после смерти ожидаем.
- Меняется сетевая раскладка: одна сборка у всех пиров.

## Implementation Order

Каждый шаг заканчивается компиляцией вместе с тестами.

1. Геометрия и формы с тестами; `_hitbox`, `_damage` в профиле, валидация, ассет атаки.
2. Окно неуязвимости: контракт, корень, `PlayerDodgeState`, fake в тестах.
3. HP: типы, `CombatHealthComponent`, корни, installers, конфиги и три prefab.
4. Hurtbox, registry, `ICombatActiveAttackAccessor`, hit probe, prefab; тесты.
5. Dead-состояния и enum, mediator, AI и targeting, despawn, prefab.
6. Debug visualization, PlayMode-тесты, сценарии playtest; обновить `docs` по сущностям, если там перечислены состояния или контракты.

## Decisions and Open Questions

Блокирующих вопросов нет. Выборы агента: HP 100/50/50 и урон 10/5; труп врага 1 с; урон задаётся на профиль атаки, а не на сущность; `BaseDamageSourceComponent` не используется.

## Planned Verification

**EditMode:** геометрия; registry отсекает свою команду и мёртвых; одна цель один раз за `ExecutionId`, несколько разных целей, новое выполнение снова поражает; отклонённый урон не попадает в реестр; отказ при смерти и неуязвимости; границы окна неуязвимости; targeting пропускает мёртвых; состав трёх prefab.

**PlayMode** (`Template/Tests/Play/CombatDamagePlayModeTests.cs`; урон по игроку — прямым вызовом `TryApplyDamage` на Host):

| AC | Ожидаемое |
| --- | --- |
| AC-004 | в Preparation/Recovery HP врага не меняется; за выполнение ровно −10 каждому из двух врагов; повторная атака ещё −10 |
| AC-005 | пятое попадание убивает; мёртвый и союзный игрок не получают урон; у игрока 20 вызовов по 5 дают смерть |
| AC-006 | урон отклоняется на первом и последнем тике Active, проходит в Preparation и Recovery; после принудительного выхода из Dodge проходит |
| AC-012 | смерть в Attack прекращает действие и новые попадания; враг удалён через 1 с; игрок остаётся `Dead`, враги меняют цель или ждут |

**Сетевые CASE** (Host + Client, `Invoke-Playtest.ps1 -Network`, `ideal`; poor — на финальном milestone):

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | клиент атакует двух врагов | каждый теряет ровно 10 за один `ExecutionId` (повторного урона нет) |
| N2 | клиент добивает врага | `Health = 0`, `Dead`, исчезновение у обоих |
| N3 | Host наносит урон игроку клиента во время Dodge | Active — без изменения HP, Recovery — изменение |
| N4 | Host убивает игрока клиента | `Dead`, ввод не двигает и не атакует, враги переключаются на Host |
| N5 | клиент атакует рядом с игроком Host | HP Host не меняется |

Наблюдаемое для агента: `CombatHealth`, `CurrentState`/`CurrentEntityState`, `CurrentBehaviourState`, `TargetEntityId`, `IsInvulnerable`, `HitCount` на probe. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

## Acceptance

`agent_passed`: самопроверка по RQ-003, RQ-004, RQ-007, RQ-010 и AC-004, AC-005, AC-006 (очистка при Restart — FEAT-016), AC-012 (placeholder-клип — FEAT-013). Полный ориентир по игроку с настоящими атаками врага закрывается в FEAT-008. Это не приёмка разработчиком.
