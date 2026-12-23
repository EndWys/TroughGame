# FEAT-015 — Отображение здоровья над персонажами

Статус: `agent_passed` (Automatic; не первая архитектура MS-04). Всё ниже — предложение. Код, ассеты и prefab не менялись и не проверялись. Факты о текущем коде проверены чтением файлов ветки `feature/tg-27-combat-system` (HEAD `d3c3cac`, шаги 1–2 FEAT-013 уже в истории).

## Subtask and Scope

- **Результат:** над каждым игроком и каждым врагом (Enemy, Dash Enemy) всегда видна полоска текущего HP. Она одинакова у Host и клиентов, у поздно вошедших сразу показывает текущее значение и обновляется после урона, смерти и (позже) Restart.
- **Покрытие:** RQ-011 (часть «над игроками и врагами отображается здоровье»), AC-013 (часть «в сцене видны актуальные HP над персонажами»).
- **Не входит:** финальный дизайн полоски, числа HP, анимация убывания, различие своего и чужого игрока, боевой HUD, окно матча (FEAT-016), восстановление HP при Restart (FEAT-016: полоска следует за HP сама), новые сетевые поля.

## Expected Behavior

| Тема | Сейчас | Будет |
| --- | --- | --- |
| HP в сцене | Только в debug visualization (FEAT-006), по умолчанию выключено | Над персонажем всегда видна полоска: тёмная подложка и заливка, пропорциональная `Health / MaxHealth` |
| Цвет заливки | — | Игроки — зелёная, враги (оба вида) — красная. Тестовые значения в prefab |
| Урон | Меняется только `CombatHealth` | Заливка укорачивается к левому краю в кадре, где у этого пира отрисовалось новое HP. Прокси — в своей рамке рендера, вместе со flash |
| Смерть | — | HP 0 → заливки нет, подложка остаётся. Враг исчезает вместе с полоской при despawn через 1 с. Мёртвый игрок держит пустую полоску до Restart |
| Restart (FEAT-016) | — | HP возвращается к максимуму → полоска снова полная, без отдельного кода |
| Поздний вход | — | Первый `Render` после `Spawned` ставит текущее значение |
| Shake, клипы | — | Полоска не трясётся и не анимируется: она не дочерняя для `Visual` |

## Key Execution Chains

1. **Урон → полоска (каждый пир).** Host: `CombatHealthComponent.TryApplyDamage` → `SetCombatHealth` → `[Networked] CombatHealth` на корне (FEAT-006, без изменений). Каждый пир в `Render`: корень → `ClientRenderComponents` → `CombatHealthBarComponent.OnClientRender` читает `ICombatHealthAccessor.Health`. Если значение отличается от последнего применённого, вычисляет долю `CombatHealthBarUtility.Fraction(health, _health.MaxHealth)` и раскладку `LayoutFill` и пишет `localScale`/`localPosition` у `Fill`. Без изменения HP компонент ничего не пишет.
2. **Поздний вход и повторный spawn.** `Spawned` → `Init` компонента: проверка ссылок, запоминание полной раскладки `Fill`, `_appliedHealth = -1`. Первый `Render` всегда применяет текущее HP. `Despawned` → `OnResetLocalRuntime` возвращает полную раскладку и сбрасывает кэш.
3. **Restart (FEAT-016, будущий).** Host восстанавливает `CombatHealth.Health = MaxHealth` → цепочка 1 → полоска полная.

## Entities

Пути: `GC` = `Assets/ProjectCore/Contexts/GameCore/Features/Combat`, `TP` = `Assets/ProjectCore/Contexts/TechnicalPrototype/Features`. Полоска — общая боевая презентация HP любой сущности с `CombatHealthComponent`, поэтому тип и спрайт живут в GameCore Combat. Конкретный вид (размер, цвет, высота) задаётся в prefab TechnicalPrototype. Зависимость только TP → GC.

### Scripts and Types

| Entity | State | Concrete Role / Change | Owner / Key Contract |
| --- | --- | --- | --- |
| `CombatHealthBarComponent` (`GC/Scripts/Components`) | new | `BaseNetworkEntityComponent`, только Render (цепочки 1–2). DI: `ICombatHealthAccessor` (корень уже привязан через `BindInterfacesTo`). Сериализуемые поля: `_health` (`CombatHealthComponent`, для `MaxHealth`), `_fill` (`Transform` заливки). Для чтения (тесты, playtest): `DisplayedHealth` (int, −1 до первого Render), `DisplayedFraction` (float). Сеть не пишет | GameCore Combat |
| `CombatHealthBarUtility` (`GC/Scripts/Static/Utilities`) | new | `float Fraction(int health, int maxHealth)`: `Clamp01`, при `maxHealth <= 0` → 0. `void LayoutFill(float fraction, Vector3 fullScale, Vector3 fullPosition, out Vector3 scale, out Vector3 position)`: ширина `fullScale.x × fraction`, левый край на месте (сдвиг центра на `−fullScale.x × (1 − fraction) / 2`). Чистая, без Unity-времени | GameCore Combat; EditMode |
| `PlayerNetworkEntityComponent` | change | `+ [SerializeField] CombatHealthBarComponent _combatHealthBarComponent`; **последним** элементом `CreateComponents`. Сетевых полей нет | Player |
| `EnemyNetworkEntityComponent` | change | То же: поле и последний элемент `CreateComponents` | Enemy |
| `CombatHealthComponent`, `ICombatHealthAccessor`, корни как `ICombatHealthMutator` | reuse | `Health`, `MaxHealth` (FEAT-006) | GameCore Combat |
| Installers игрока и врага | reuse | Не меняются: `ICombatHealthAccessor` и `INetworkBehaviourAccessor` уже резолвятся от корня в `GameObjectContext` prefab | — |

Валидация ссылок — в `OnInitialize` через `InvalidOperationException`, как у `CombatHitFeedbackComponent` и часов FEAT-013. Отдельный `*Validation` не нужен: конфига нет.

### Prefabs

Prefab YAML текстом не правится. Изменения идут через Unity CLI (`--project-path D:/Repositories/TroughGame`), по одному prefab, с проверкой сохранения GUID. Затрагиваются **только** перечисленные ниже prefab. Сцены не меняются.

| Entity | State | Change | Key References |
| --- | --- | --- | --- |
| `TP/Player/Assets/Prefabs/Prefab_Player_NetworkEntity.prefab` | change | Новый дочерний объект корня `HealthBar` (рядом с `Visual` и `Movement`, **не** под `Visual`): `localPosition (0; 1,2; 0)`, масштаб 1, компонент `CombatHealthBarComponent` (`_health` → `CombatHealthComponent` корня, `_fill` → `Fill`). Дети: `Background` (`SpriteRenderer`, `Sprite_Combat_HealthBar`, `localScale (0,64; 0,11; 1)`, цвет (0,1; 0,1; 0,1; 0,75), `sortingOrder` 20) и `Fill` (`SpriteRenderer`, тот же спрайт, `localScale (0,6; 0,07; 1)`, цвет (0,35; 0,85; 0,35; 1), `sortingOrder` 21). Материал обоих — `Sprite-Unlit-Default` URP (как у прочих `SpriteRenderer` сцены). На корне — ссылка `_combatHealthBarComponent`. Больше в prefab ничего не меняется | `Sprite_Combat_HealthBar` |
| `TP/Enemy/Assets/Prefabs/Prefab_Enemy_NetworkEntity.prefab` | change | То же поддерево `HealthBar`; цвет `Fill` (0,9; 0,3; 0,3; 1). Высота подбирается по кадрам врага FEAT-013 (начально 1,2) | `Sprite_Combat_HealthBar` |
| `TP/Enemy/Assets/Prefabs/Prefab_Enemy_Dash_NetworkEntity.prefab` (вариант) | reuse | Не меняется: `HealthBar` наследуется от базового. `MaxHealth` берётся из `CombatHealthComponent`, у которого вариант уже переопределяет `_config`. Проверить, что CLI не добавил переопределений | — |

Числа размера, высоты и цветов — заглушка агента. Высота 1,2: `Visual` на 0,4 при масштабе 0,15, холст 1024 при PPU 100 → верх холста около 1,17. Точное значение подбирается скриншотом на реализации, чтобы полоска не перекрывала голову и не отрывалась от неё больше чем примерно на 0,15 ед. При `orthographic size` 3,53 и 1080p ширина 0,6 ед. — примерно 90 px, высота 0,07 — примерно 11 px.

`sortingOrder` 20/21 выше `Visual` (10) и `Trail` (9/11 у FEAT-013): полоска рисуется поверх всех персонажей.

### Other Assets

| Entity | State | Change |
| --- | --- | --- |
| `GC/Assets/Sprites/Sprite_Combat_HealthBar.png` (+ `.meta`) | new | Белый квадрат 4×4 px. Импорт: Sprite Single, PPU 4 (ровно 1 ед.), pivot центр, Point, без mipmaps, без сжатия. Цвет задаёт `SpriteRenderer.color`. Временный ресурс фичи, не CommonUI |

Конфиг полоски не создаётся. Размер — это масштаб `Background`/`Fill` в prefab, цвет — `SpriteRenderer.color`, высота — `localPosition` у `HealthBar`. Компоненту нужны только доля и полная раскладка `Fill`.

## Key Code or Pseudocode

Набросок, не готовая реализация.

```csharp
// CombatHealthBarComponent
protected override void OnInitialize()
{
    if (_healthState == null) throw new InvalidOperationException("Health bar requires an injected health state.");
    if (_health == null || _fill == null) throw new InvalidOperationException("Health bar requires health and fill references.");
    _fullScale = _fill.localScale;
    _fullPosition = _fill.localPosition;
    DisplayedHealth = -1;                       // the first Render always applies (late join)
}

protected override void OnClientRender()
{
    int health = _healthState.Health;           // render timeframe of this object
    if (health == DisplayedHealth) return;      // no per-frame transform writes (lesson of MS-03-REV-003)

    DisplayedHealth = health;
    DisplayedFraction = CombatHealthBarUtility.Fraction(health, _health.MaxHealth);
    CombatHealthBarUtility.LayoutFill(DisplayedFraction, _fullScale, _fullPosition, out Vector3 scale, out Vector3 position);
    _fill.localScale = scale;
    _fill.localPosition = position;
}

protected override void OnResetLocalRuntime()
{
    DisplayedHealth = -1;
    DisplayedFraction = 1f;
    if (_fill != null) { _fill.localScale = _fullScale; _fill.localPosition = _fullPosition; }
}
```

- Сравнение `int` в кадре — единственная постоянная работа. Без аллокаций, подписок и поиска: годится для массового боя (RQ-013, AC-016).
- Чтение своего корня через DI-контракт `ICombatHealthAccessor` повторяет практику `CombatHitFeedbackComponent` и часов FEAT-013. Чужие сущности не читаются.
- `OnChangedRender` и mediator не нужны. У врага mediator нет, а начальное значение `OnChangedRender` не вызывает (`NETWORK_STANDARD`, «Change Detection and Presentation»). Сравнение с кэшем закрывает и поздний вход, и изменения.

## Dependencies on Other Systems and Features

- **FEAT-006:** `[Networked] CombatHealth` на корнях, `ICombatHealthAccessor.Health`, `CombatHealthComponent.MaxHealth` (из `CombatHealthConfig`, одинаковый на всех пирах одной сборки), despawn врага по `DeathTimer`. Контракты не меняются.
- **FEAT-001:** жизненный цикл `BaseNetworkEntityComponent` (`Init`, `ClientRender`, `ResetLocalRuntime`), DI в `GameObjectContext` prefab.
- **FEAT-011 / FEAT-013:** `Visual` трясётся (`CombatHitFeedbackComponent`) и анимируется клипами. Поэтому полоска — сосед `Visual`, а не его ребёнок, и FEAT-013 её не задевает. FEAT-013 меняет те же файлы корней и prefab, порядок работ ниже.
- **FEAT-016:** восстановление HP при Restart автоматически обновляет полоску.
- **FEAT-018:** сверка полоски на прокси под `poor`/`standard`.

### Отделимость от параллельной работы FEAT-013

FEAT-013 шаг 3 меняет `PlayerNetworkEntityComponent.cs`, `Prefab_Player_NetworkEntity.prefab` и `PlayerPrefabTests`. Шаг 5 меняет `EnemyNetworkEntityComponent.cs`, оба prefab врага и `EnemyPrefabTests`. Чтобы правки не пересекались:

| Шаг FEAT-015 | Файлы | Когда |
| --- | --- | --- |
| 1. Основа | новые `CombatHealthBarComponent.cs`, `CombatHealthBarUtility.cs`, `Sprite_Combat_HealthBar.png`, EditMode-тесты в `GameCore/Tests/Editor` | Сразу, параллельно FEAT-013: общих файлов нет |
| 2. Игрок | `PlayerNetworkEntityComponent.cs` (поле и последняя строка `CreateComponents`), `Prefab_Player_NetworkEntity.prefab` (поддерево `HealthBar` и одна ссылка на корне), `PlayerPrefabTests.cs` | После коммита шага 3 FEAT-013 |
| 3. Враги | `EnemyNetworkEntityComponent.cs`, `Prefab_Enemy_NetworkEntity.prefab`, `EnemyPrefabTests.cs` | После коммита шага 5 FEAT-013 (там же подбирается высота над новыми кадрами врага) |
| 4. Проверки | `Template/Tests/Play/CombatHealthBarPlayModeTests.cs`, сценарии playtest | После шагов 2–3 |

Правки prefab в шагах 2–3 добавочные: новое поддерево и одна ссылка на корне. Существующие объекты и компоненты, включая `Visual` и `Trail`, не трогаются. Сцены, installers, конфиги и `Prefab_Enemy_Dash_NetworkEntity` не меняются.

## Runtime Details

| Факт / действие | Кто решает и пишет | Как доходит до других |
| --- | --- | --- |
| HP | Только Host (FEAT-006, без изменений) | `[Networked] CombatHealth` на корне |
| Доля, раскладка заливки | `Render` каждого пира, локально | Не реплицируется; выводится из HP в рамке рендера объекта |

- **Tick/Render split.** В `NetworkTick` нового кода нет. Ресимуляция компонент не затрагивает, `IsForward` не нужен. Сетевая раскладка не меняется: полей, RPC, input и spawn нет. Меняются только prefab и списки компонентов корней.
- **Роли пиров.** Host и прокси видят HP в своей рамке рендера. Клиент-владелец видит урон по себе с сетевой задержкой: HP не предсказывается (FEAT-006). Это ожидаемо.
- **Lifetime.** Подписок, регистраций и асинхронной работы нет. `OnResetLocalRuntime` возвращает полную раскладку, поэтому повторное использование объекта (pool, rejoin) начинается с чистого вида.
- **UI.** Runtime UI Toolkit не используется, `UI_TOOLKIT_STANDARD` к полоске не применяется (см. «Decisions»). PanelSettings, UIDocument, UXML/USS и ViewModel не создаются.

## Decisions and Open Questions

Блокирующих вопросов по поведению, владению, сетевой авторитетности и контрактам нет. Выборы агента:

- **Мировая полоска из двух `SpriteRenderer` вместо UI Toolkit (риск 7 плана).** Полоска — презентация сущности того же рода, что flash и trail: живёт в prefab, получает lifecycle корня, исчезает с despawn и не требует сцены. UI Toolkit-вариант потребовал бы `UIDocument` и новый PanelSettings в `TechnicalPrototype` (их там нет), реестр сущностей для оверлея и проекцию мир → панель каждый кадр для каждого персонажа. Это больше кода и ресурсов без выигрыша для AC-013. `UI_TOOLKIT_STANDARD` охватывает runtime-экраны, popup и виджеты UI Toolkit. Правила «весь экранный UI только на UI Toolkit» в `docs/` нет, поэтому это не отклонение от стандарта.
- **Источник дизайна: не блокер.** Требования задают только «видны актуальные HP над персонажами» (RQ-011, AC-013), финальный арт явно вне объёма, остальная визуальная часть фичи — placeholder. Поэтому достаточно placeholder-полоски: подложка, заливка, тестовые цвета и размеры в prefab. Это не debug-индикатор: в отличие от FEAT-009 полоска видна всегда, без включения debug HUD, иначе AC-013 не закрыт. Остановка «UI без источника дизайна» относится к runtime UI Toolkit (`unity-ui-toolkit`), а здесь UI Toolkit нет. Оценку вида полоски координатору стоит добавить разработчику как `pending_developer`-кейс на manual_check. Риск: карточка Notion «Создать минимальный UI Technical Prototype» (источник RQ-011) могла содержать вид полоски, но в требования он не перенесён. Если разработчик укажет такой вид, правятся только prefab и спрайт, контракты не меняются. Если координатор всё же считает полоску «UI без источника дизайна», это его mandatory stop. Тогда до решения разработчика можно выполнить только шаг 1.
- **Полоска видна всегда, в том числе при полном HP и после смерти (пустая).** Так в сцене видно актуальное HP каждого персонажа, а мёртвый игрок отличим до Restart. Скрытие при полном HP или смерти — отдельное решение, если разработчик его захочет.
- **Без конфига.** Размер, цвет и высота — данные prefab. Конфиг ради трёх визуальных чисел дублировал бы Transform и SpriteRenderer.
- **Цвет по виду существа, без отличия «свой/чужой».** RQ-011 различие четырёх игроков не требует.

## Planned Verification

Тесты запускаются на этапе реализации; здесь только план.

### EditMode

| Тест | Что проверяет |
| --- | --- |
| `CombatHealthBarUtilityTests` (GameCore) | `Fraction`: 100/100 → 1; 95/100 → 0,95; 40/50 → 0,8; 0 → 0; health > max → 1; отрицательное → 0; max ≤ 0 → 0. `LayoutFill`: при 1 раскладка равна полной; при 0,5 ширина половинная и левый край на месте (`position.x − scale.x/2 == fullPosition.x − fullScale.x/2`); при 0 ширина 0; y/z не меняются |
| `CombatHealthBarComponentTests` (GameCore, по образцу `CombatHitFeedbackComponentTests`) | С fake `ICombatHealthAccessor`: первый Render применяет текущее HP (`DisplayedHealth` с −1); без изменения HP `localScale` `Fill`, изменённый извне, не перезаписывается; смена HP применяется один раз; `ResetLocalRuntime` возвращает полную раскладку; отсутствие ссылок → исключение в `Init` |
| `PlayerPrefabTests`, `EnemyPrefabTests` (обновить) | `HealthBar` — прямой ребёнок корня, не под `Visual`; `CombatHealthBarComponent` на нём, ссылки `_health` (компонент корня) и `_fill` заданы; компонент — последний в `CreateComponents`; оба `SpriteRenderer` со `Sprite_Combat_HealthBar` и `sortingOrder` выше `Visual`; у Dash Enemy полоска унаследована, `_health.MaxHealth` равен его конфигу |

### PlayMode (`Template/Tests/Play/CombatHealthBarPlayModeTests.cs`, Solo, тик-драйвер по образцу `CombatDamagePlayModeTests`)

| AC | Ожидаемое |
| --- | --- |
| AC-013 (HP над персонажами) | После spawn: у игрока и обоих видов врагов `DisplayedHealth == MaxHealth`, `DisplayedFraction == 1`. Удар фронтальной атакой по Enemy → `DisplayedHealth` 40, доля 0,8, ширина `Fill` 0,8 от полной, левый край на месте. `TryApplyDamage(5)` по игроку на Host → доля 0,95. Добивание врага → доля 0 до despawn, после despawn объекта нет. Мёртвый игрок: доля 0 через 1 и 2 с. Мировая позиция `HealthBar` выше корня на заданную высоту и не меняется во время shake `Visual` |

### Сетевые CASE (Host + Client, `Invoke-Playtest.ps1 -Network`, `ideal`; номера присваивает координатор)

| Кейс | Действие | Что видят оба пира |
| --- | --- | --- |
| N1 | Клиент бьёт Enemy | `DisplayedHealth` врага у Host и клиента совпадает с `CombatHealth.Health` после каждого удара (50 → 40 → …) |
| N2 | Host наносит урон игроку клиента | У обоих полоска игрока клиента показывает одинаковое HP; у Host-игрока полоска полная |
| N3 | Поздний вход после урона по врагу и по игроку | Вошедший с первого Render видит текущие доли, а не полные |
| N4 | Смерть врага | На клиенте доля 0, затем полоска исчезает вместе с объектом; консоль чистая |

### Агентский playtest (Solo, со скриншотами на verification MS-04)

Наблюдаемое: `CombatHealthBarComponent.DisplayedHealth`, `DisplayedFraction`; `Fill.localScale.x`, `Fill.localPosition.x`; мировая позиция `HealthBar` относительно корня и `Visual`; `SpriteRenderer.enabled` и `sortingOrder` у `Background`/`Fill`; рядом `CombatHealth.Health` корня и `CurrentState`/`CurrentEntityState`. Скриншоты: игрок и оба врага рядом при полном HP, после урона и мёртвый игрок — для проверки, что полоска над головой, читаема и не перекрывает персонажа. Плюс `validate-unity.ps1` и `Validate-Architecture.ps1 -Mode Strict`.

Разработчику на manual_check: вид и читаемость полоски (новый `pending_developer`-кейс).

## Acceptance

Статус: `agent_passed` (не первая архитектура MS-04 класса XL). Это не принятие разработчиком.

Самопроверка:

| RQ / AC / стандарт | Где закрыто |
| --- | --- |
| RQ-011 «над игроками и врагами отображается здоровье» | Поддерево `HealthBar` на prefab игрока и Enemy, Dash Enemy наследует; всегда видно |
| AC-013 «видны актуальные HP» | Цепочка 1: HP из `[Networked] CombatHealth` в Render с применением по изменению; поздний вход — цепочка 2; PlayMode AC-013, N1–N4 |
| RQ-013 (массовый бой, независимость от FPS) | Только сравнение `int` в Render, без аллокаций; gameplay-времени не касается |
| `NETWORK_STANDARD` | Render только читает свою сущность через контракт; новых `[Networked]`, RPC и input нет; начальное значение без `OnChangedRender` |
| `CONVENTIONS` / `ARCHITECTURE_RULES` | `*Component` в `Components`, `*Utility` в `Static/Utilities`, `Sprite_Combat_HealthBar` в `Assets/Sprites` фичи; ссылки на prefab — сериализуемые поля, сервисы — DI; зависимость TP → GameCore |
| `UI_TOOLKIT_STANDARD` | Не применяется: runtime UI Toolkit не используется (обоснование в «Decisions») |

Не закрыто здесь по плану: финальный вид полоски, восстановление HP при Restart (FEAT-016), проверка на прокси под `poor`/`standard` (FEAT-018).
