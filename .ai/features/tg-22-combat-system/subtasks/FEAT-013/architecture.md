# FEAT-013 — Placeholder-анимации игрока и врагов

Статус: черновик, `waiting_for_approval`. Это первая архитектура MS-04 класса XL: по правилу координатора она ждёт принятия разработчиком, если указание разработчика от 20.12.2026 («Automatic без остановок», применённое к FEAT-008) больше не действует. Всё ниже — предложение до реализации. Код, ассеты и prefab не менялись и не проверялись. Факты о текущем коде проверены чтением файлов ветки `feature/tg-27-combat-system` (HEAD `74bf3b9`), ветки spike `e9b0d09` и коммита `cc9495a`.

## Subtask and Scope

- **Часть 1 — игрок.** Кадры и клипы для 4 диагональных направлений: взмах мечом (Sword, ActionId 1), вращение с огненным следом (Spin, 2), укол ледяным копьём с морозным следом (Ice, профиль Thrust, 3), реакция на попадание, смерть. Idle/Walk/Dodge остаются как есть.
- **Часть 2 — враги.** Перенос четырёх направленных idle-спрайтов из `cc9495a`, короткая атака обоих врагов (ActionId 100), атакующий рывок Dash Enemy (101), реакция, смерть, согласованная с таймером удаления. Enemy и Dash Enemy различаются внешне.
- **Общее.** Кадр выбирается по состоянию сущности, ActionId выполнения и фазе из тиков симуляции, Animation Events не используются. Hitstop (FEAT-011) останавливает именно эти клипы. Заодно закрывается MS-03-REV-003 (`CombatHitFeedbackComponent` каждый кадр пишет `Animator.speed` и `localPosition`).
- **Покрытие:** RQ-006 (видимый hitstop анимации атакующего), RQ-008, RQ-009 (визуал атак), RQ-010 (анимация смерти, удаление после неё), RQ-011 (анимационная часть). AC-010 (визуал по типу атаки), AC-012 (смерть врага и игрока), AC-013 (всё, кроме HP над персонажами).
- **Не входит:** HP над персонажами (FEAT-015), сброс при Restart (FEAT-016: презентация выводится из состояния, своего сброса не требует), замена склеенных кадров NorthWest (DEC-004, отдельно до конца прототипа), финальный арт, звук, новые сетевые поля, изменения gameplay-таймингов.

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| Атака игрока | В `Attack` играет Idle (`PlayerMediatorComponent` → `PlayIdle`) | Клип выбранной атаки в направлении `FacingDirection`. Кадры Preparation/Active/Recovery сменяются точно на границах фаз, вместе с debug-hitbox. След (`Trail`) виден только на кадрах Active и гаснет в первом кадре Recovery |
| Цепочка в окне Recovery | — | Новое выполнение (`ExecutionId` +1) начинает клип с первого кадра |
| Реакция и смерть игрока | Idle | `Hitstun` — 2 кадра на длину стана. `Dead` — 5 кадров падения за первые 75 % `DeathSeconds`, дальше последний кадр держится до Restart |
| Idle/Walk/Dodge | Есть | Без изменений: те же клипы, параметры и значения `MovementState` 0/1/2 |
| Hitstop | `Animator.speed = 0` у атакующего; клипов атак нет, поэтому эффект почти не виден; у врагов аниматора нет | Пока идёт hitstop, время клипа атаки у атакующего стоит, кадр не меняется. После hitstop кадр сразу догоняет фазу по тикам, накопленного сдвига нет. Gameplay-тайминги не меняются |
| Враг: вид | Один спрайт-заглушка, красный tint, аниматора нет | 4 направленных idle-спрайта; направление в Idle/Locomotion — по движению, в Attack/Dash — по `CombatAction.Direction`. Enemy без tint (исходные цвета), Dash Enemy с холодным синим tint |
| Враг: атаки | Нет визуала | Короткая атака лапами (6 кадров со следом когтей). У Dash Enemy рывок (6 кадров): присед в Preparation, вытянутый бросок со следом скорости на всём полёте в Active, восстановление в Recovery |
| Враг: реакция и смерть | Нет | `Hitstun` — 2 кадра; повторный стан начинает клип заново. `Dead` — 5 кадров за первые 75 % `DeathSeconds` (1,0 с), последние два полупрозрачные. Остаток 0,25 с держится последний кадр, затем Host удаляет врага. Удаление и его таймер не меняются |
| Сеть | — | Новых сетевых полей нет. Host, предсказывающий клиент и прокси видят одну последовательность кадров, каждый в своём времени рендера |

Отсчёт 60 Гц. Sword: Preparation 12, Active 6, Recovery 18 тиков. Spin: 15/9/21. Thrust: 9/6/24. Короткая атака врага: 18/6/18. Рывок: 15/30/30. Стан игрока 15 тиков, врага 24. Смерть 60 тиков, кадры смерти идут первые 45 из них.

## Key Execution Chains

1. **Время клипа действия (Render, каждый пир).** `CombatAnimationClockComponent.OnClientRender` берёт `renderTick = Object.RenderTime / Runner.DeltaTime` и ESM через `ICombatActionTimelineAccessor.TryGetRunningTimeline(out timing, out endTick)`: тайминг выполняемого действия по сетевому `ActionId` и конечный tick его сетевого таймера. Дальше `elapsed = renderTick − (endTick − timing.TotalTicks)`. `CombatAnimationTimeUtility.EvaluateActionTime(timing, elapsed, clipData)` находит фазу и долю внутри неё и возвращает нормированное время на центре кадра. Из `CombatAnimationConfig` по `ActionId` берётся номер клипа (`ActionClipIndex`).
2. **Почему отдельный `renderTick`.** Таймеры, прочитанные в `Render`, Fusion отдаёт во временной рамке объекта: Local для Host и владельца, Remote, с интерполяцией, для прокси. `Object.RenderTime` — время этой же рамки. `Runner.Tick` на клиенте — предсказанный tick, он на 11–14 тиков впереди (MS-03-VER-001): прокси показывал бы атаку с середины. Существующие `StateTimerRemainingTicks` и `ActionRemainingTicks` считают от `Runner.Tick` и обрезаются до 0, поэтому для презентации не годятся.
3. **Hitstop.** Удар принят → `ConfirmedHitId` атакующего +1 (FEAT-011) → `CombatHitFeedbackComponent.IsHitstopActive` на `HitstopSeconds`. Часы рендерятся после feedback (порядок `CreateComponents`) и передают прошлую позу в `CombatAnimationClockUtility.Evaluate`. Пока hitstop активен и выполнение то же (равны `ExecutionId` и `ActionId`), поза удерживается. На первом рендере hitstop время поднимается до первого кадра Active, только если до Active осталось не больше `HitstopContactToleranceTicks` (2 тика): удар подтверждается в Active, а рамка рендера может чуть отставать. Если hitstop пришёл раньше (поздний hitstop прошлого удара в атаке по цепочке), держится уже показанный кадр. После hitstop время снова считается из тиков. Внутри одного выполнения кадр не идёт назад (коррекция предсказания). `Animator.speed` больше никто не пишет. *(Уточнено Milestone Rework MS-04, попытки 1–2: MS-04-REV-007/008/009.)*
4. **Выбор клипа игрока.** `CurrentState` меняется → `OnChangedRender` → `PlayerMediatorComponent.HandleEntityStateChanged` → `PlayerAnimatorComponent.PlayAttack/PlayHit/PlayDeath/PlayIdle/PlayLocomotion/PlayDodge` ставит `MovementState` = значение `PlayerEntityState` (0..5). Каждый кадр `PlayerMediatorComponent.OnClientRender` передаёт `AttackClip = clock.ActionClipIndex` и `ActionTime` по текущему состоянию (`Attack` → `ActionTime`, `Hitstun` → `HitTime`, `Dead` → `DeathTime`). Any State переходы контроллера: `MovementState == 3 && AttackClip == k` → `Attack<k>`, `== 4` → `Death`, `== 5` → `Hit`. Состояния атак, реакции и смерти — 2D blend по `DirectionX/Y` (как Idle) с Motion Time = `ActionTime`.
5. **Враг.** `EnemyAnimatorComponent.OnClientRender` (после часов) читает `CurrentEntityState`, `CombatAction.Direction` и позицию корня. Направление: в `Attack`/`Dash` при `ActionId != 0` — направление действия; в `Idle`/`Locomotion` — по смещению отрисованной позиции, если оно больше порога; в `Hitstun`/`Dead` — последнее. Компонент ставит `EntityState`, `DirectionX/Y`, `ActionTime` в `AnimatorController_Enemy_Entity`.
6. **Реакция.** `HitstunTimer` (FEAT-011) → `HitTime = EvaluateProgressTime(renderTick − (endTick − HitstunTicks), HitstunTicks, 2 кадра, доля 1,0)`. Новый стан перезаписывает таймер, и клип начинается снова.
7. **Смерть и удаление.** Host: `TryApplyDamage` → `DeathTimer = CreateFromTicks(DeathTicks)` (сейчас `CreateFromSeconds`: меняется только способ, число тиков то же — 60) → `Dead`. `DeathTime = EvaluateProgressTime(elapsed, DeathTicks, 5, 0,75)`: кадр 4 наступает на 45-м тике и держится. На 60-м тике Host удаляет врага (`EnemyNetworkEntityComponent.FixedUpdateNetwork`, без изменений). Прокси рисуются с задержкой интерполяции; запас 15 тиков (0,25 с) больше неё, поэтому последний кадр видят все пиры. Игрок не удаляется, кадр 4 держится до Restart.
8. **Поздний вход.** Состояние и таймеры приходят с корнем. Первый `NotifyEntityStateChanged` в `AfterComponentsInitialized` выбирает клип. Время считается от уже идущего таймера, поэтому вошедший видит мёртвого игрока лежащим, а не заново падающим.

## Entities

Пути: `GC` = `Assets/ProjectCore/Contexts/GameCore/Features/Combat`, `TP` = `Assets/ProjectCore/Contexts/TechnicalPrototype/Features`. Связь «время действия → кадр», часы и исправление feedback — общая боевая презентация, поэтому они в GameCore Combat. Выбор клипа по enum состояния и направлению — в `TP/Player` и `TP/Enemy`.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `ICombatActionTimelineAccessor` (`GC/Scripts/Abstract`) | new | `bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)`: false вне действия. `endTick` — `TargetTick` сетевого таймера выполняемого действия | GameCore Combat; реализуют обе ESM |
| `CombatAnimationClipData` (`GC/Scripts/DataHolders/Data`, `[Serializable]`) | new | `ushort ActionId`, `int AnimatorClipIndex` (значение параметра `AttackClip`, у врага не используется), `int PreparationFrames`, `int ActiveFrames`, `int RecoveryFrames`, `TotalFrames` | GameCore Combat |
| `CombatAnimationConfig` (`GC/Scripts/DataHolders/Configs`) | new | `_actionClips` (`CombatAnimationClipData[]`), `_hitFrames` (2), `_deathFrames` (5), `_deathClipPortion` (0,75; доля `DeathTicks`, на которую растянуты кадры смерти). Презентационные данные на вид существа | GameCore Combat; `SO/GameCore/Combat/Animation` |
| `CombatAnimationValidation` + `CombatAnimationErrors` (`GC/Scripts/Static/Validation`, `.../Errors`) | new | Каждая фаза ≥ 1 кадра, `ActionId` уникальны и ≠ 0, `AnimatorClipIndex` > 0 и уникальны, hit/death ≥ 1, `0 < portion ≤ 1` | GameCore Combat |
| `CombatAnimationTimeUtility` (`GC/Scripts/Static/Utilities`) | new | `float EvaluateActionTime(ActionTimingData timing, float elapsedTicks, CombatAnimationClipData clip)` и `float EvaluateProgressTime(float elapsedTicks, int durationTicks, int frames, float portion)`. Обе возвращают центр кадра `(frame + 0,5) / TotalFrames` и ограничены первым и последним кадром. Детерминированы, без Unity-времени | GameCore Combat; EditMode |
| `CombatAnimationClockComponent` (`GC/Scripts/Components`) | new | Только Render: цепочки 1, 3, 6, 7. DI: `ICombatActionTimelineAccessor`, `ICombatActionAccessor`, `ICombatHealthAccessor`, `ICombatHitReactionAccessor`. Сериализуемые поля: `_config`, `_health` (`CombatHealthComponent`, для `DeathTicks`), `_hitReaction` (`CombatHitReactionComponent`, для `HitstunTicks`), `_feedback` (`CombatHitFeedbackComponent`, для `IsHitstopActive`). Публично для чтения (тесты, playtest): `RenderTick`, `ActionTime`, `ActionClipIndex`, `ActionPhase`, `HitTime`, `DeathTime`, `IsHeldByHitstop`. Ничего не пишет в сеть; `OnResetLocalRuntime` обнуляет значения | GameCore Combat |
| `CombatAnimationClockUtility` (`GC/Scripts/Static/Utilities`) | new (Milestone Rework MS-04) | Выбор показываемой позы: удержание в hitstop, допуск контакта `HitstopContactToleranceTicks` = 2, без отката внутри выполнения, сброс при смене выполнения. EditMode | GameCore Combat |
| `CombatAnimationFrameData` (`GC/Scripts/DataHolders/Data`) | new (Milestone Rework MS-04) | Показанная поза: `ExecutionId`, `ActionId`, `ActionTime`, `ActionPhase`, `IsHeldByHitstop`; `default` — действия нет | GameCore Combat |
| `CombatHitFeedbackComponent` | change | MS-03-REV-003: поле `_animator` и запись `Animator.speed` удаляются (hitstop применяют часы). `localPosition` пишется, только пока идёт shake, и один раз при его окончании. Property block пишется только при изменении `FlashAmount`. `IsHitstopActive` и счётчики сохраняются | GameCore Combat; меняется контракт FEAT-011 «hitstop = `Animator.speed`» |
| `CombatHealthComponent` | change | `public int DeathTicks` компилируется в `OnInitialize` на каждом пире (`ceil(DeathSeconds / DeltaTime)`, как `ActionTimingValidation`). `DeathTimer = TickTimer.CreateFromTicks(runner, DeathTicks)` вместо `CreateFromSeconds`: часы и таймер удаления используют одно число | GameCore Combat |
| `CombatHitReactionComponent` | change | `public int HitstunTicks => _timing.HitstunTicks` (тайминг уже компилируется в `OnInitialize` на каждом пире) | GameCore Combat |
| `IEntityStateTimerMutator` (`GameCore/Features/NetworkEntities/Scripts/Abstract`) | change | `+ TickTimer EntityStateTimer { get; }`. У корня игрока свойство уже есть. Нужно для `endTick` атаки игрока; меняются только тестовые fake | GameCore NetworkEntities |
| `PlayerAttackState` | change | `bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)`: `_timings[slot]` по сетевому `ActionId`, `endTick = EntityStateTimer.TargetTick`; false, если таймер не идёт | Player |
| `PlayerEntityStateMachine` | change | Реализует `ICombatActionTimelineAccessor`: только в `Attack`, иначе false | Player |
| `EnemyAttackState`, `EnemyDashState` | change | То же: `_timing`, `endTick = ActionTimer.TargetTick` (`IEnemyAttackStateAccessor.ActionTimer` уже есть) | Enemy |
| `EnemyEntityStateMachine` | change | Реализует `ICombatActionTimelineAccessor`: `Attack` → состояние атаки, `Dash` → состояние рывка | Enemy |
| `PlayerNetworkEntityInstaller`, `EnemyNetworkEntityInstaller` | change | ESM привязывается и как `ICombatActionTimelineAccessor`, рядом с привязкой `ICombatActiveAttackAccessor` | Player / Enemy |
| `PlayerAnimatorComponent` | change | `+ PlayAttack()`, `PlayHit()`, `PlayDeath()` (значение `MovementState` = `PlayerEntityState`), `SetAttackClip(int)`, `SetClipTime(float)`; для чтения `CurrentAnimationState`, `AttackClip`, `ClipTime`. Остаётся `MonoBehaviour` на `Visual` | Player |
| `PlayerMediatorComponent` | change | Ветки `Attack`/`Hitstun`/`Dead` вызывают свои клипы вместо `PlayIdle`. Состояние из payload запоминается в локальном поле презентации. Новый `OnClientRender` передаёт `AttackClip` и `ActionTime` (цепочка 4). Сериализуемый коллега `_animationClock` | Player |
| `PlayerNetworkEntityComponent` | change | `[SerializeField] CombatAnimationClockComponent`; в `CreateComponents` после `_combatHitFeedbackComponent` и перед `_playerMediatorComponent`. Сетевых полей нет | Player |
| `EnemyAnimatorComponent` (`TP/Enemy/Scripts/Components`) | new | `BaseNetworkEntityComponent` на `Visual`, только Render (цепочка 5). DI: `IStateDataAccessor<EnemyEntityState>`, `ICombatActionAccessor`. Сериализуемые поля: `_animator`, `_animationClock`. Для чтения: `CurrentState`, `FacingDirection` (`Vector2`, диагональ), `ClipTime`. Направление и прошлая позиция — локальные поля презентации, сбрасываются в `OnResetLocalRuntime` | Enemy |
| `EnemyFacingUtility` (`TP/Enemy/Scripts/Static/Utilities`) | new | `Vector2 ToDiagonal(Vector2 direction, Vector2 fallback, float axisThreshold)` → `(±1, ±1).normalized`. Свой у врага, чтобы не зависеть от `PlayerFacingDirectionUtility` чужой фичи | Enemy |
| `EnemyNetworkEntityComponent` | change | Поля `_combatAnimationClockComponent` и `_enemyAnimatorComponent`; в конце `CreateComponents`: … → probe → clock → animator (feedback уже стоит раньше) | Enemy |

Порядок рендера: `ClientRender` идёт по `CreateComponents`. Feedback рендерится раньше часов, часы — раньше потребителей (mediator игрока, `EnemyAnimatorComponent`). Аниматор Unity обновляется после `Update`, где Fusion вызывает `Render`, поэтому параметры кадра применяются в том же кадре.

### Prefabs

Prefab YAML текстом не правится. Изменения идут через Unity CLI (`--project-path D:/Repositories/TroughGame`), по одному prefab, с проверкой, что GUID сохранились.

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `Prefab_Player_NetworkEntity` | change | На корень `CombatAnimationClockComponent` (`_config`, `_health`, `_hitReaction`, `_feedback`); поле корня и `_animationClock` mediator. У `CombatHitFeedbackComponent` пропадает `_animator`. Под `Visual` дочерний `Trail`: `SpriteRenderer` выключен по умолчанию, `sortingOrder` 11 (у `Visual` 10), `localPosition (0; −2,6667; 0)` — точка корня сущности при `Visual` (0; 0,4) и масштабе 0,15, `localScale` 1 | `Config_TechnicalPrototype_Player_Animation`, `AnimatorController_Player_Movement` |
| `Prefab_Enemy_NetworkEntity` | change | На `Visual` `Animator` (`AnimatorController_Enemy_Entity`) и `EnemyAnimatorComponent`; `Trail` как у игрока; часы на корне; начальный спрайт `Sprite_Enemy_Idle_SouthWest_000`; `SpriteRenderer.color` белый (сейчас (1; 0,55; 0,55)) | `Config_TechnicalPrototype_Enemy_Animation` |
| `Prefab_Enemy_Dash_NetworkEntity` (вариант) | change | Наследует всё из базового. Переопределение `m_Color` меняется с красного (1; 0; 0,009) на синий (0,6; 0,8; 1). Конфиг анимации общий с базовым | — |

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `AnimatorController_Player_Movement` | change | Параметры `+ AttackClip` (int), `+ ActionTime` (float). Состояния `AttackSword`, `AttackSpin`, `AttackIce`, `Hit`, `Death` — 2D Simple Directional blend по `DirectionX/Y` из 4 клипов, Motion Time = `ActionTime`, Write Defaults включён (как у существующих). Any State переходы без exit time, длительность 0, без перехода в себя. Idle/Locomotion/Dodge и их переходы `MovementState == 0/1/2` не меняются. Имя контроллера не меняется: GUID и ссылки сохраняются |
| `AnimatorController_Enemy_Entity` (`TP/Enemy/Assets/Animations`) | new | Параметры `EntityState` (int, значения `EnemyEntityState`), `DirectionX`, `DirectionY`, `ActionTime`. Состояния `Idle` (для `EntityState` 0 и 1: ходьбы у врага нет), `Attack` (4), `Dash` (2), `Hit` (5), `Death` (3); blend и Motion Time как у игрока |
| `Config_TechnicalPrototype_Player_Animation` | new | Клипы `{1, 1, 2/2/2}`, `{2, 2, 2/4/2}`, `{3, 3, 2/2/2}`; hit 2, death 5, portion 0,75 |
| `Config_TechnicalPrototype_Enemy_Animation` | new | `{100, 1, 2/2/2}`, `{101, 2, 2/2/2}`; hit 2, death 5, portion 0,75 (общий для Enemy и Dash Enemy) |
| Клипы игрока (20) `TP/Player/Assets/Animations/Clips/Animation_Player_<Action>_<Direction>.anim` | new | `<Action>` ∈ {`AttackSword`, `AttackSpin`, `AttackIce`, `Hit`, `Death`}, 4 направления. Ключ на кадр через равные интервалы (12 кадров/с; длина роли не играет, время задаёт Motion Time), `loopTime` выкл. Привязки: `Visual` `m_Sprite`; у атак также `Trail` `m_Sprite`, `m_Enabled`, `m_SortingOrder` (11 для SE/SW, 9 для NE/NW — след позади). Имена в нормализованной форме `CONVENTIONS` (с `_` перед направлением) |
| Клипы врага (20) `TP/Enemy/Assets/Animations/Clips/Animation_Enemy_<Action>_<Direction>.anim` | new | `Idle`, `Attack`, `AttackDash`, `Hit`, `Death` × 4; привязки — как у игрока |
| Кадры (см. «Frame Production») | new | `…/Animations/Frames/<Action><Direction>/Sprite_<Owner>_<Action>_<Direction>_NNN.png` (+ `.meta` от Unity) |
| `Sprite_Enemy_Placeholder` | reuse | Больше не используется prefab. Остаётся в проекте: без согласия разработчика ассеты, созданные не этой задачей, не удаляются |

## Frame Production

### Способ (DEC-005, воспроизводится)

Кадры вырезаются из Idle того же направления: рука или лапы по полигону, поворот и сдвиг, дорисовка дыры, наклоны корпуса. Целиковые трансформации спрайта (поворот вокруг ступней, сжатие, растяжение, прозрачность) — для реакции, смерти и рывка. Следы и ледяное копьё рисуются кодом. Работа идёт в исходном разрешении 1024 (у врага — после нормализации). Инструмент — C#-скрипт в подключённом Editor, запуск `unity command script run --file <путь> --project-path D:/Repositories/TroughGame` (как в spike).

- **Где хранится скрипт.** `.ai/features/tg-22-combat-system/subtasks/FEAT-013/Generate-CombatFrames.cs`: вне `Assets`, в проект не компилируется, коммитится вместе с записями подзадачи. Это собственный инструмент FEAT-013. Он пишется заново по образцу `git show e9b0d09:.ai/features/tg-22-combat-system/subtasks/FEAT-003/Generate-PilotFrames.cs` (полигоны, заливка `Fill`, премультиплицированная выборка `Sample`, `Compose`, `Trail`, `ApplyImport`, `BuildClip`). Ветка spike не сливается и не cherry-pick-ается; пилотные кадры, клипы, preview prefab и controller не переносятся. Если координатор сочтёт хранение в записях фичи противоречащим DEC-005 п. 3, запасной вариант — игнорируемый `.ai/evidence/tg-22-combat-system/FEAT-013/`. Тогда воспроизводимость остаётся только локальной, это нужно записать.
- **Входы.** Idle игрока — уже в `Assets` (`Frames/Idle<Dir>/…_000.png`). Idle врага — `git show cc9495a:Assets/ProjectCore/Contexts/TechnicalPrototype/Features/Enemy/Assets/Sprites/Sprite_Enemy_Idle_<Down|Up><Left|Right>.png` во временную папку `.ai/evidence/tg-22-combat-system/FEAT-013/source/`. Исходники `cc9495a` в `Assets` не добавляются.
- **Точки входа** (`--entry`): `PlayerSword`, `PlayerSpin`, `PlayerIce`, `PlayerHit`, `PlayerDeath`, `EnemyIdle`, `EnemyAttack`, `EnemyDash`, `EnemyHit`, `EnemyDeath`, `Clips`, `Controllers`. Каждая пишет PNG, применяет импорт, печатает самопроверку и сохраняет контактный лист в `.ai/evidence/tg-22-combat-system/FEAT-013/` (кадры рядом с Idle, контур hitbox профиля на кадрах Active).

### Список кадров (на каждое из 4 направлений)

| Владелец / действие | Кадры P/A/R | Как | След (`Trail`) |
| --- | --- | --- | --- |
| Игрок `AttackSword` | 2/2/2 | Предплечье с мечом поворачивается вокруг локтя (позы пилота). NorthWest — клинок из NorthEast (DEC-004, временно) | `AttackSwordTrail`, 3 кадра: A0, A1, R0 (гаснет). Сталь, белый край. Холст 512, PPU 25 |
| Игрок `AttackSpin` | 2/4/2 | P — замах. A — 4 кадра: тела Idle направлений «своё → +90° → +180° → +270°» с вытянутой рукой и мечом (вырез из Idle каждого направления; для NW — клинок NE). R — возврат к своему направлению | `AttackSpinTrail`, огненное кольцо 90°/180°/270°/360° на кадрах Active плюс затухание в R0 (5 кадров). Радиус — круг hitbox 0,9. Красно-оранжево-жёлтый градиент. Холст 512, PPU 25 |
| Игрок `AttackIce` | 2/2/2 | Рука вырезается, меч стирается. Копьё рисуется кодом: древко и кристаллический наконечник, голубой градиент, около 1,4 ед. P — отвод, A — выпад вдоль направления (сдвиг руки и корпуса), R — возврат. Склейки NW не нужно: копьё не берётся из другого спрайта | `AttackIceTrail`, морозная полоса вдоль линии 0,1..1,7 со снежинками; A0, A1, R0. Холст 512, PPU 12,5 (дальность 1,7 не помещается в 512 при PPU 25) |
| Игрок `Hit` | 2 | Весь спрайт отклоняется примерно на 10° от направления, поворот вокруг ступней, сдвиг назад; второй кадр — на полпути назад | Нет |
| Игрок `Death` | 5 | Поворот вокруг ступней до примерно 85°, лёгкое оседание и затемнение. Без прозрачности: игрок лежит до Restart | Нет |
| Враг `Idle` | 1 | Перенос `cc9495a`. Белый фон удаляется заливкой от краёв (порог ≥ 245, связность с краем, перо 1–2 px против светлой каймы). Равномерный масштаб 1024/1254 (холст как у игрока). Переименование `DownLeft→SouthWest`, `DownRight→SouthEast`, `UpLeft→NorthWest`, `UpRight→NorthEast` | — |
| Враг `Attack` | 2/2/2 | Передние лапы вырезаются: подъём (P), удар вперёд по направлению (A), возврат (R) | `AttackTrail`, след когтей A0, A1, R0. Холст 512, PPU 25 |
| Dash Enemy `AttackDash` (тот же арт) | 2/2/2 | P — присед (вертикальное сжатие 0,9, наклон назад). A — бросок (растяжение вдоль направления, наклон вперёд). R — восстановление | `AttackDashTrail`, полосы скорости позади тела, 2 кадра Active |
| Враг `Hit` | 2 | Как у игрока | Нет |
| Враг `Death` | 5 | Поворот и падение; кадры 3 и 4 с альфой 0,6 и 0,3 | Нет |

Итого игрок 108 кадров персонажа и 44 кадра следа; враги 4 idle + 76 кадров персонажа + 20 кадров следа.

### Масштаб, pivot, импорт

- **Кадры персонажа:** выход 512×512, PPU 50, pivot центр. В мире это тот же размер, что Idle 1024 при PPU 100, поэтому масштаб `Visual` 0,15 и pivot не меняются. Ступни стоят на строке Idle того же направления (в рабочем разрешении 1024 допуск 4 px). Это уточнение предложения DEC-005 «1024, PPU 100»; причина — в «Decisions». Параметр `OutputSize` позволяет перегенерировать в 1024 без изменения кода и клипов.
- **Импорт** (`ApplyImport`, как у Idle SE): Sprite Single, `alphaIsTransparency`, без mipmaps, bilinear, сжатие как у Idle (override Standalone такой же), `maxTextureSize` 512.
- **Кадры следа:** 512×512 с указанным PPU, pivot центр. Центр холста — точка корня сущности (дочерний `Trail` смещён туда), поэтому дальность следа сверяется прямо с hitbox профиля. Пилот этого смещения не учитывал.

## Key Code or Pseudocode

Наброски, не готовая реализация.

**Кадр по фазе и доле её тиков** (одна чистая функция для игрока и врага):

```csharp
// CombatAnimationTimeUtility
public static float EvaluateActionTime(ActionTimingData t, float elapsedTicks, CombatAnimationClipData c)
{
    int tick = Mathf.Clamp(Mathf.FloorToInt(elapsedTicks), 0, t.TotalTicks - 1);
    // Phase bounds in ticks and the clip frame range of that phase.
    (int start, int length, int firstFrame, int frames) =
        tick < t.PreparationTicks ? (0, t.PreparationTicks, 0, c.PreparationFrames) :
        tick < t.ActiveEndTicks   ? (t.PreparationTicks, t.ActiveTicks, c.PreparationFrames, c.ActiveFrames) :
                                    (t.ActiveEndTicks, t.RecoveryTicks, c.PreparationFrames + c.ActiveFrames, c.RecoveryFrames);
    float fraction = Mathf.Clamp01((elapsedTicks - start) / length);
    int frame = firstFrame + Mathf.Min(frames - 1, Mathf.FloorToInt(fraction * frames));
    return (frame + 0.5f) / c.TotalFrames;   // frame centre: no flicker at key boundaries
}
```

Первый кадр Active показывается ровно с тика, на котором probe начинает бить. Связь «фаза → кадры» не зависит от секунд профиля: при смене баланса в `CombatActionProfileConfig` клипы перерисовывать не нужно.

**Часы в Render и hitstop:**

```csharp
protected override void OnClientRender()
{
    NetworkBehaviour owner = ParentNetworkBehaviour;
    RenderTick = owner.Object.RenderTime / owner.Runner.DeltaTime;   // timeframe of this object
    CombatActionStateModel action = _action.CombatAction;

    if (_timeline.TryGetRunningTimeline(out ActionTimingData timing, out int endTick) &&
        _config.TryGetClip(action.ActionId, out CombatAnimationClipData clip))
    {
        _shown = CombatAnimationClockUtility.Evaluate(_shown, action.ExecutionId, action.ActionId, timing,
            RenderTick - (endTick - timing.TotalTicks), _feedback.IsHitstopActive, clip);
        ActionClipIndex = clip.AnimatorClipIndex;
    }
    else
    {
        _shown = default;   // nothing is carried over a gap
        ActionClipIndex = 0;
    }

    // CombatAnimationClockUtility.Evaluate (MS-04 rework):
    // bool same = executionId == shown.ExecutionId && actionId == shown.ActionId;
    // bool hitstop = same && isHitstopActive;
    // if (hitstop) {
    //     if (shown.IsHeldByHitstop || elapsed < timing.PreparationTicks - HitstopContactToleranceTicks) return shown held;
    //     elapsed = Math.Max(elapsed, timing.PreparationTicks);   // contact pose
    // }
    // float time = CombatAnimationTimeUtility.EvaluateActionTime(timing, elapsed, clip);
    // if (same && time < shown.ActionTime) return shown;          // no rewind within one execution
    // return new pose(executionId, actionId, time, phase of elapsed, hitstop);

    HitTime = Progress(_reaction.CombatHitReaction.HitstunTimer, _hitReaction.HitstunTicks, _config.HitFrames, 1f);
    DeathTime = Progress(_healthState.DeathTimer, _health.DeathTicks, _config.DeathFrames, _config.DeathClipPortion);
}
```

`Progress` — `EvaluateProgressTime(RenderTick − (TargetTick − duration), duration, frames, portion)`, для остановленного таймера 0. Все поля — локальная презентация: в симуляцию не попадают и не откатываются.

**Таймлайн у ESM** (игрок; враг так же через `ActionTimer`):

```csharp
public bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)
{
    timing = default; endTick = 0;
    if (_stateData.CurrentState != PlayerEntityState.Attack) return false;
    return _attackState.TryGetRunningTimeline(out timing, out endTick);   // by networked ActionId; false if the timer stopped
}
```

**Выбор клипа игрока** (mediator, каждый кадр):

```csharp
protected override void OnClientRender()
{
    _playerAnimatorComponent.SetAttackClip(_animationClock.ActionClipIndex);
    _playerAnimatorComponent.SetClipTime(_currentState switch
    {
        PlayerEntityState.Attack  => _animationClock.ActionTime,
        PlayerEntityState.Hitstun => _animationClock.HitTime,
        PlayerEntityState.Dead    => _animationClock.DeathTime,
        _ => 0f,
    });
}
```

## Dependencies on Other Systems and Features

- **FEAT-003 / DEC-004 / DEC-005:** способ, соглашения об именах и числе кадров, NorthWest-склейка. Отступление: разрешение выхода (см. «Decisions»).
- **FEAT-004 / FEAT-009:** `CombatAction.ActionId/ExecutionId`, `EntityStateTimer`, `PlayerAttackSetConfig` (ActionId 1..3), `FacingDirection`, фиксированный с начала Preparation. Логика не меняется, добавляется только чтение таймлайна.
- **FEAT-006:** `CombatHealthComponent.DeathTimer`, удаление врага в `EnemyNetworkEntityComponent.FixedUpdateNetwork` (без изменений), `DeathSeconds` 1,0 у всех.
- **FEAT-008:** `EnemyAttackState`/`EnemyDashState` (`_timing`, `ActionTimer`), профили 100/101, `Visual` как дочерний объект корня (hitbox рывка следует за ним).
- **FEAT-011:** `HitstunTimer`, `IsHitstopActive`, flash-материал на `SpriteRenderer` `Visual`. Меняется контракт «hitstop через `Animator.speed`»: hitstop теперь — остановка времени клипа в часах. Shake по-прежнему двигает `Visual`. Клипы не анимируют transform, поэтому конфликта нет.
- **Fusion 2.0.9:** `NetworkObject.RenderTime`, рамки рендера Local и Remote для `[Networked]` в `Render`, `TickTimer.TargetTick`.
- **Дальше используют:** FEAT-015 (над `Visual`, независимо), FEAT-016 (Restart возвращает состояние в `Idle`, клип следует сам), FEAT-018 (сверка кадров на прокси под `poor`/`standard`).

## Runtime Details

### Authority

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| Состояние, ActionId, ExecutionId, таймеры действия, стана, смерти, `FacingDirection` | Как прежде: Host и предсказывающий владелец игрока, Host у врагов | `[Networked]` на корнях, без изменений |
| Выбор клипа, время клипа, hitstop-удержание, направление врага | Только `Render` каждого пира, локально | Не реплицируется; выводится из состояния в рамке рендера объекта |
| Удаление врага | Host по `DeathTimer` (без изменений) | Despawn Fusion |

- **Tick/Render split.** В `NetworkTick` нового кода нет. Часы, mediator и аниматор врага только читают сетевое состояние в `Render` и пишут параметры `Animator`, `SpriteRenderer` через клипы и локальные поля. Ресимуляция их не затрагивает, `IsForward` не нужен.
- **Сетевая раскладка не меняется**: полей, RPC, input и spawn нет. Меняются контракты C# (`IEntityStateTimerMutator`, `ICombatActionTimelineAccessor`) и prefab.
- **Прокси и владелец.** Прокси считают время от `Object.RenderTime` своей Remote-рамки и показывают атаку с первого кадра. У владельца-клиента стан виден коротко (MS-03-VER-001): клип реакции может начаться с позднего кадра. Flash и shake при этом видны полностью. Это не исправляется здесь.
- **Init, lifetime.** Тайминги на каждом пире (`InitializeStateMachine` в `OnInitialize`, `DeathTicks`, `HitstunTicks`) компилируются при `Init`. Подписок и регистраций нет. `OnResetLocalRuntime` часов, mediator и аниматора врага обнуляет локальную презентацию. Враг может деспавниться посреди клипа, чистить ничего не нужно.
- **UI:** не затрагивается.

## Decisions and Open Questions

Блокирующих вопросов по поведению, владению, сетевой авторитетности и контрактам нет. Выборы агента:

- **Motion Time вместо проигрывания и Animation Events.** Время клипа задаётся параметром `ActionTime` из тиков. Кадры совпадают с фазами при любом FPS, на прокси и после ресимуляции. Клип не обязан совпадать по длине с профилем.
- **Hitstop переносится из `Animator.speed` в часы.** `Animator.speed = 0` не остановил бы состояния с Motion Time (время задаёт параметр), а запись каждый кадр мешала клипам (MS-03-REV-003). Удержание действует только на клип действия: Idle/Walk/Dodge hitstop не останавливает. FEAT-011 тоже применял hitstop к атакующему; атакующий почти всегда в `Attack`.
- **Догон после hitstop, а не сдвиг.** После 0,08 с кадр сразу соответствует тикам. Визуал не отстаёт от hitbox, при этом пауза удара видна.
- **Выход 512 / PPU 50 вместо 1024 / PPU 100** (предложение агента в DEC-005, отдельно не обсуждалось). Около 190 новых кадров персонажа при 1024 — это примерно 55–65 МБ PNG в git и примерно 190 МБ текстур в памяти: контроллер держит все клипы загруженными. При 512 — вчетверо меньше. Мировой размер и pivot те же. На экране персонаж заметно меньше 512 px; это проверяется скриншотом на verification. Обратимо параметром генератора.
- **Хранение генератора** в записях FEAT-013 (см. «Frame Production»). Координатору стоит подтвердить, что это не противоречит DEC-005 п. 3; запасной вариант описан.
- **Направление врага выводится в Render**, без нового сетевого поля: по движению или по направлению действия. Сетевая раскладка не меняется; точность «лицом к игроку» достаточна для placeholder.
- **Смерть растянута на 75 % `DeathSeconds`**, последний кадр держится. Запас 0,25 с покрывает задержку интерполяции прокси, поэтому удаление не обрывает анимацию. Таймер удаления и его длительность не меняются. Тест ассета требует `DeathSeconds × (1 − portion) ≥ 0,2 с`.
- **Различие Enemy и Dash Enemy** — tint (белый и синий (0,6; 0,8; 1)) и собственный клип рывка; набор кадров один (DEC-005). Цвета — тестовые, правятся в prefab.
- **Параметр `MovementState` не переименовывается**, хотя теперь несёт всё состояние сущности (0..5). Значения 0/1/2 прежние: сценарии CASE-001/003 и `PlayerPrefabTests` продолжают читать его.
- **Трейл — дочерний `SpriteRenderer` в том же клипе** (DEC-005 п. 2). Write Defaults включён, `Trail` выключен в prefab, поэтому вне атаки след гаснет без отдельного кода.
- **Риск: рамка рендера `[Networked]`.** Решение опирается на то, что Fusion 2 отдаёт в `Render` значения рамки объекта, а `Object.RenderTime` с ней согласован (Fusion.Runtime.xml: `RenderTimeframe`, `RenderSource`, `NetworkObject.RenderTime`). Проверяется сетевым CASE N1. Если прокси начинают атаку не с кадров 0–1, запасной путь — читать таймер через `TryGetSnapshotsBuffers`. Контракты при этом не меняются.
- **Риск: качество выреза.** NE/SW, кольцо Spin, лапы врага в spike не доказаны (DEC-005, «Не доказано»). Генератор сохраняет контактные листы; явные дыры или швы, которые агент видит на листах, исправляются в той же подзадаче. Оценка вида — разработчик на manual_check (CASE-015).
- **Риск: объём ручной трассировки полигонов** (4 направления × рука, лапы). Поэтому реализация разбита на шаги (ниже).
- **Риск: тесты FEAT-011 опираются на `Animator.speed`.** Нужно обновить `CombatHitReactionPlayModeTests` (`animatorFrozenDuringHitstop`) и `HitReactionConfigTests` (`_animator`), а также `EnemyPrefabTests` (сейчас проверяет, что у `Visual` врага нет `Animator`) и `PlayerPrefabTests` (список параметров контроллера).
- **DEC-004** остаётся: склейка NorthWest (меч из NE) теперь есть в `AttackSword` и `AttackSpin` NorthWest и должна быть заменена до завершения прототипа.

## Planned Verification

Тесты запускаются на этапе реализации; здесь только план.

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `CombatAnimationTimeUtilityTests` (GameCore) | Sword 12/6/18 и кадры 2/2/2: тики 0, 5 → кадр 0; 6 → 1; 12 → 2 (первый тик Active); 17 → 3; 18 → 4; 35 → 5; до 0 → кадр 0, после конца → последний; дробный `elapsed` внутри тика даёт тот же кадр; Spin 15/9/21 с 2/4/2. Прогресс: смерть 60 тиков, 5 кадров, доля 0,75 → кадр 4 с 45-го тика и до конца; стан 24, 2 кадра → смена на 12-м |
| `CombatAnimationValidationTests` (GameCore) | Отклоняет 0 кадров в фазе, дубль или 0 `ActionId`, `AnimatorClipIndex ≤ 0`, `portion` вне (0; 1] |
| `CombatAnimationClockUtilityTests` (GameCore, Milestone Rework MS-04) | Поздняя коррекция старта не откатывает кадр; ранний hitstop не поднимает до контакта; hitstop в пределах 2 тиков поднимает; смена `ActionId` при том же `ExecutionId` начинает заново |
| `EnemyFacingUtilityTests` (TP) | Четыре квадранта → диагональ; вектор меньше порога → fallback |
| `CombatAnimationAssetTests` (TP, новый) | Конфиги: каждый `ActionId` из `Config_TechnicalPrototype_Player_AttackSet` и профилей врага есть в конфиге анимации. 40 клипов существуют; число ключей `m_Sprite` = `TotalFrames`/hit/death; привязки только допустимые; `loopTime` выкл.; у атак `Trail.m_Enabled` true только на кадрах следа. Кадры: 512×512, PPU 50, pivot центр, `alphaIsTransparency`; след — PPU из таблицы. Контроллеры: параметры `{MovementState, DirectionX, DirectionY, AttackClip, ActionTime}` и `{EntityState, DirectionX, DirectionY, ActionTime}`; состояния с Motion Time = `ActionTime`; **Idle/Locomotion/Dodge игрока ссылаются на прежние GUID клипов** (AC-013 «сохранён»); у врага `DeathSeconds × (1 − portion) ≥ 0,2` |
| `PlayerPrefabTests`, `EnemyPrefabTests`, `HitReactionConfigTests` (обновить) | Часы на корне и в `CreateComponents` после feedback и перед mediator или аниматором врага; ссылки часов заданы; `Trail` выключен, смещение корня; у врага `Animator` и `EnemyAnimatorComponent` на `Visual`; tint Enemy и Dash Enemy различны; у feedback нет `_animator` |
| `CombatHitFeedbackComponent` (в существующих тестах feedback) | Без эффекта компонент не перезаписывает `localPosition` `Visual`, изменённую извне (MS-03-REV-003); после shake позиция возвращается один раз |
| `PlayerEntityStateCompositionTests`, `EnemyAttackStateCompositionTests` (расширить) | `TryGetRunningTimeline`: false вне Attack/Dash; в Attack — тайминг выполняемого профиля, а не выбранного; `endTick` = `TargetTick` таймера; после `Exit` — false |

### PlayMode (`Template/Tests/Play/CombatAnimationPlayModeTests.cs`, Solo, тик-драйвер по образцу `CombatHitReactionPlayModeTests`; кадр читается из `SpriteRenderer.sprite.name` `Visual` и `Trail` после каждого кадра рендера)

| AC | Ожидаемое |
| --- | --- |
| AC-010 | Для каждого слота 0/1/2: в `Attack` состояние аниматора `AttackSword`/`AttackSpin`/`AttackIce`, спрайт `Sprite_Player_<Action>_<Facing>_NNN`. Номера кадров не убывают внутри выполнения и проходят все кадры. Кадр из диапазона Active совпадает с `clock.ActionPhase == Active` (допуск ±1 тик). `Trail` включён только на кадрах следа, его спрайт соответствует атаке (Sword/Spin/Ice). Цепочка: `ExecutionId` +1 → кадр снова 000 |
| AC-009/RQ-006 (hitstop виден) | При `IsHitstopActive` атакующего `IsHeldByHitstop`, спрайт `Visual` не меняется весь hitstop, затем продолжается; число тиков атаки прежнее (36 для Sword) |
| AC-012 (враг) | Враг убит: `Dead`, кадры `Sprite_Enemy_Death_<Dir>_000…004` по порядку; кадр 004 виден не меньше 0,2 с до исчезновения объекта; удаление через `DeathTicks` (60) ±1 от тика смерти; кадров атаки после смерти нет |
| AC-012 (игрок) | Игрок убит: кадры смерти по порядку, через 1 с и через 2 с спрайт по-прежнему `…_Death_<Dir>_004`; ввод атаки клип не меняет |
| AC-013 (реакция, рывок, направления) | Удар по врагу: `Hit`, затем после стана снова `Idle`. Два удара с интервалом больше защиты → клип реакции дважды с кадра 000. Рывок Dash Enemy: `AttackDash`; пока корень движется (Active), кадры из диапазона Active, `Trail` включён. Враг, идущий вправо-вниз, показывает `SouthEast`; его атака влево-вверх — `NorthWest`. Idle/Walk/Dodge игрока: состояния аниматора и спрайты прежние |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`, `ideal`; `poor` и `standard` — в FEAT-018; номера присваивает координатор)

| Кейс | Действие | Что видно |
| --- | --- | --- |
| N1 | Host атакует каждым из трёх слотов | На клиенте прокси игрока Host: первый наблюдаемый кадр атаки — 000 или 001, номера кадров не убывают и доходят до последнего. Проверка рамки рендера |
| N2 | Клиент атакует врага Host | У Host прокси клиента проходит те же кадры; у клиента-владельца hitstop удерживает кадр (`IsHeldByHitstop`) |
| N3 | Host убивает врага | На клиенте кадры смерти до 004 и виден 004 перед исчезновением; консоль чистая |
| N4 | Поздний вход после смерти игрока клиента | Вошедший видит мёртвого игрока сразу на кадре `Death_…_004`, без повтора падения |

### Агентский playtest (Solo, I3, со скриншотами на verification MS-04)

Наблюдаемое: `CombatAnimationClockComponent` (`RenderTick`, `ActionTime`, `ActionClipIndex`, `ActionPhase`, `HitTime`, `DeathTime`, `IsHeldByHitstop`); `PlayerAnimatorComponent` (`CurrentAnimationState`, `AttackClip`, `ClipTime`); `EnemyAnimatorComponent` (`CurrentState`, `FacingDirection`, `ClipTime`); `Animator.GetCurrentAnimatorStateInfo(0).IsName("AttackSword")`, `GetCurrentAnimatorClipInfo(0)[0].clip.name` (например `Animation_Player_AttackSword_SouthEast`), `GetFloat("ActionTime")`; `SpriteRenderer.sprite.name` у `Visual` и `Trail`, `Trail.enabled`; рядом debug-канал `Combat/Hitbox` для сверки кадра Active с hitbox. Сценарии: три атаки игрока в 4 направлениях; атаки и рывок врагов; реакция; смерть врага до удаления и смерть игрока. Скриншоты в моменты Active и смерти — для проверки масштаба и pivot относительно Idle. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

Разработчику на manual_check остаются вид и читаемость: перенесённый CASE-015, CASE-035, CASE-036, CASE-037.

## Implementation Order

Подзадача большая. Каждый шаг заканчивается компиляцией и своими тестами; промежуточные коммиты — на усмотрение координатора, как шаг 6 FEAT-006.

1. **Основа в GameCore:** `ICombatActionTimelineAccessor` и реализации в обеих ESM и состояниях; `IEntityStateTimerMutator.EntityStateTimer`; `CombatAnimationClipData`, `CombatAnimationConfig`, `CombatAnimationValidation`/`Errors`, `CombatAnimationTimeUtility`; `DeathTicks` и `CreateFromTicks`, `HitstunTicks`; `CombatAnimationClockComponent`; исправление `CombatHitFeedbackComponent` (REV-003). EditMode-тесты; обновление fake и тестов FEAT-011.
2. **Кадры игрока:** `Generate-CombatFrames.cs` — точки входа `PlayerSword` (с NW по DEC-004), `PlayerIce`, `PlayerSpin`, `PlayerHit`, `PlayerDeath`; импорт; самопроверка ступней и дыр; контактные листы.
3. **Интеграция игрока:** `Clips` и `Controllers` для игрока, `PlayerAnimatorComponent`, `PlayerMediatorComponent`, prefab (часы, `Trail`, ссылки), `Config_TechnicalPrototype_Player_Animation`; ассет- и prefab-тесты; PlayMode игрока (AC-010, hitstop, AC-012 игрока).
4. **Кадры врагов:** `EnemyIdle` (перенос `cc9495a`), `EnemyAttack`, `EnemyDash`, `EnemyHit`, `EnemyDeath`; контактные листы.
5. **Интеграция врагов:** клипы и `AnimatorController_Enemy_Entity`, `EnemyAnimatorComponent`, `EnemyFacingUtility`, оба prefab (Animator, `Trail`, часы, tint), конфиг; тесты; PlayMode врагов (AC-012 врага, реакция, рывок, направления).
6. **Сценарии** агентского playtest и сетевых CASE N1–N4, самопроверка.

## Acceptance

Статус: `waiting_for_approval` (первая архитектура MS-04, класс XL). Это не принятие разработчиком.

Запрашиваемое решение: принять способ выбора кадра (Motion Time из тиков через `CombatAnimationClockComponent` и `Object.RenderTime`), перенос hitstop из `Animator.speed` в удержание времени клипа (исправление MS-03-REV-003), список кадров и их подготовку генератором FEAT-013 по способу DEC-005 с выходом 512/PPU 50, хранение генератора в записях подзадачи и порядок из шести шагов.

Самопроверка по требованиям:

| RQ / AC | Где закрыто |
| --- | --- |
| RQ-008, AC-010 (визуал по типу атаки) | Три клипа по `ActionId` 1/2/3, 4 направления, следы Sword/огонь/мороз; PlayMode AC-010, N1 |
| RQ-009 (атаки врагов, рывок) | `Attack` (100) у обоих, `AttackDash` (101) у Dash Enemy, кадры Active на всём полёте; PlayMode «рывок» |
| RQ-010, AC-012 | Клип `Death` по `DeathTimer` (75 % и удержание), удаление Host по тому же числу тиков; игрок держит последний кадр; PlayMode AC-012, N3, N4 |
| RQ-006 (hitstop анимации атакующего) | Удержание `ActionTime` в часах; PlayMode hitstop, N2 |
| RQ-011, AC-013 (кадры агентом, атаки, реакции, смерть, масштаб, pivot, направления, фазы; idle/walk/dodge сохранены; Enemy и Dash Enemy различимы) | «Frame Production», `CombatAnimationTimeUtility` (границы фаз = границы кадров), ассет-тесты импорта и GUID прежних клипов, tint и клип рывка. HP над персонажами — FEAT-015 |
| RQ-013 (без Animation Events, независимо от FPS) | Время клипа только из тиков и `RenderTime`; событий в клипах нет (ассет-тест) |
| `NETWORK_STANDARD` | `Render` только читает сетевое состояние; новых `[Networked]`, RPC и input нет; поздний вход восстанавливается из состояния |
| Конвенции | Типы по категориям (`Accessor`, `Config`, `Data`, `Validation`, `Errors`, `Utility`, `Component`), ресурсы `Animation_<Feature>_<Action>_<Direction>`, `AnimatorController_<Feature>_<Purpose>`, `Sprite_<Owner>_<Action>_<Direction>_NNN`, `Config_TechnicalPrototype_*`; общая презентация в GameCore, зависимости GameCore → Player/Enemy нет |

Не закрыто здесь по плану: HP над персонажами (FEAT-015), Restart (FEAT-016), проверка кадров на прокси под `poor`/`standard` (FEAT-018), замена склеек NorthWest (DEC-004), финальный арт.
