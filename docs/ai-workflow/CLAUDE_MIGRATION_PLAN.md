# TroughGame: перенос агентского процесса с Codex на Claude Code

Дата анализа: 2026-12-04. Документ предназначен для исполнения в Claude Code из корня `D:\Repositories\TroughGame`.

## Как запускать

Первое сообщение в новой сессии Claude Code:

```text
Прочитай docs/ai-workflow/CLAUDE_MIGRATION_PLAN.md. Исполни этап 0 и этап 1, покажи результат и жди моего разрешения на следующий этап. Игровой код, сцены и ассеты не менять.
```

Один этап плана — одна сессия или один явный «продолжай». Саму миграцию вести в ручном режиме.

## 1. Что есть сейчас

| Область | Состояние |
|---|---|
| Проект | Unity 6000.3.14f1, Zenject, Photon Fusion, UniTask, UI Toolkit; `com.unity.pipeline` 0.7.0-exp.1 |
| Инструкции | `AGENTS.md`; стандарты в `docs/` (ARCHITECTURE_RULES ~30 КБ, CONVENTIONS ~32 КБ, SCENE_HIERARCHY, UI_TOOLKIT) |
| Скиллы | 14 в `.agents/skills/`: координатор v2, 8 стадий, `unity-bugfix`, `unity-refactoring`, `unity-ui-toolkit`, 2 Notion; у каждого `agents/openai.yaml` |
| Маршрут фичи | requirements → planning → (architecture → implementation → review → verification) × подзадачи → acceptance → notion_finalization → retrospective |
| Гейты | каждый переход требует разрешения разработчика; всё выполняет один агент; субагенты только для Notion |
| Состояние | `.ai/features/<feature>/state.yaml` (schema 1); `.ai/bugs/`; `.ai/evidence/` в .gitignore (около 1.7 ГБ, почти всё `combat-system`) |
| Инструменты | `Tools/AI/validate-unity.ps1`, `Tools/AI/Test-WorkflowTools.ps1`, `Tools/Architecture/Validate-Architecture.ps1` + 3 теста; плагин Unity (`unity:unity-cli`, `unity:ui-uitk`) |
| Незавершённое | фича `combat-system`: requirements ждёт приёмки; папка `.ai/features/` не закоммичена; ветка `feature/tg-11-combat-system` |
| Claude | `.claude/` и `CLAUDE.md` в проекте отсутствуют |

## 2. Что не переносится как есть

| Codex | В Claude Code | Действие |
|---|---|---|
| `.agents/skills/` | скиллы проекта берутся из `.claude/skills/` | `git mv`; относительные ссылки `../../../docs/` остаются верными |
| `agents/openai.yaml`, `allow_implicit_invocation: false` | frontmatter `disable-model-invocation: true` | перенести, yaml удалить |
| `$unity-bugfix` | `/unity-bugfix` | заменить в текстах |
| `fork_turns: "none"`, изолированный Notion-воркер | субагент из `.claude/agents/` | переписать handoff |
| «Main agent never calls Notion MCP» | инлайн `mcpServers` у субагента + хук | этап 3 и 5 |
| Запрет субагентов без разрешения | нужны независимые ревьюеры | в AGENTS.md разрешить перечисленные роли |
| `AGENTS.md` | Claude Code читает его сам только без `CLAUDE.md` (с v2.1.277); `.agents/` не читает | добавить `CLAUDE.md` с `@AGENTS.md` |
| Команды `.\Tools\...` | в Git Bash обратные слэши без кавычек ломаются | писать `./Tools/...` |

Важное ограничение: скилл с `disable-model-invocation: true` Claude не может вызвать через Skill tool. Поэтому координатор, как и сейчас, **читает** `SKILL.md` стадии по пути (Read). После компакции контекста он обязан перечитать скилл текущей стадии.

## 3. Решения (приняты по умолчанию, измени до этапа 1)

| № | Вопрос | По умолчанию |
|---|---|---|
| D1 | Где хранить процесс | в самом репозитории (`.claude/`, коммитится). Отдельный репозиторий-плагин, как у PNN, не нужен: репозиторий личный. К тому же у плагинных агентов игнорируются `hooks`, `mcpServers`, `permissionMode` |
| D2 | Главный файл инструкций | `AGENTS.md` остаётся источником правил, `CLAUDE.md` импортирует его и добавляет только Claude-специфику |
| D3 | Остановки в автоматическом режиме | разбор задачи (по классу) и одна ручная проверка в конце фичи |
| D4 | Коммиты в автоматическом режиме | локальный коммит на подзадачу после независимого ревью и зелёных проверок; push, PR, merge, Notion — только после ручной проверки и отдельного «да» |
| D5 | Имена скиллов | сохранить, включая `-v2`; переименование отдельной задачей после пилота |
| D6 | Модели | координатор Sonnet; Opus только по явной просьбе; модели ролей — таблица в этапе 3 |
| D7 | Режимы для bugfix и refactoring | у bugfix те же два режима; refactoring остаётся ручным до принятия предложения |

## 4. Два режима

Режим выбирается вопросом в начале задачи, пишется в `state.yaml` и меняется только по команде разработчика.

- **Manual** — текущее поведение. Режим прав `default`. Остановка после каждой стадии.
- **Automatic** — режим прав `acceptEdits` (или `auto`, если включён пользователем). Движение до ручной проверки без вопросов «продолжать?».

### Классы задач (оба режима)

| Класс | Пример | Состав |
|---|---|---|
| S | локальная правка, 1–3 файла, без сети и сцен | краткие requirements + 1 подзадача; architecture — несколько строк; ревью независимое; acceptance объединяется с verification |
| M | один механизм, несколько файлов и ассетов | все стадии |
| L | несколько систем, сетевая authority, новые контракты | все стадии; requirements всегда подтверждает разработчик; план и архитектура усиленной моделью по запросу |

### Стадии по режимам

| Стадия | Manual | Automatic |
|---|---|---|
| requirements | приёмка документа | исследование → вопросы одним раундом только по неясному. S: без остановки, если всё ясно; M: стоп при существенных предположениях; L: всегда стоп |
| planning | приёмка плана | план пишется, агент проверяет покрытие RQ/AC, идёт дальше |
| architecture | приёмка решения | то же; стоп только по списку ниже |
| implementation | разрешение на вход | реализация + все технические проверки |
| review | разработчик решает по каждой находке | независимый ревьюер; P0–P2 исправляются, P3 записываются; максимум 2 круга; затем локальный коммит |
| verification | разработчик проходит плейтест по подзадаче | агент гоняет EditMode/PlayMode и доступные проверки в Editor, копит `CASE-*` со статусом `pending_developer` |
| ручная проверка (новая точка, только Automatic) | — | **стоп**: общий список кейсов, что не проверено, список коммитов |
| acceptance | приёмка разработчиком | сводка независимой роли + решение разработчика по итогам ручной проверки |
| notion_finalization | разрешение на вход | только после приёмки и отдельного «да» |
| retrospective | решения по предложениям | краткие предложения в финальном отчёте, без самоправки процесса |

### Обязательные остановки в Automatic

- изменение принятых требований, области или контрактов; противоречие стандартам из `docs/`;
- новый пакет, новый `.asmdef`, перенос `ProjectContext.prefab`, изменение общих PanelSettings или ProjectSettings;
- удаление ассетов, которые не создавала эта задача; массовые изменения сцен и префабов;
- Editor недоступен для обязательной операции (независимую работу по коду сначала закончить);
- проверки не проходят после 2 попыток исправления, или после 2 кругов ревью остаются P0/P1;
- UI без источника дизайна; push, PR, merge, release, запись в Notion.

Разработчик может добавить свою точку, например «плейтест после FEAT-02». Для класса L агент предлагает такую точку, если следующая подзадача опирается на непроверенное сетевое поведение.

### Доработка после ручной проверки

Перенести идею `pnn-wp:wordpress-rework`: замечания записываются дословно и классифицируются.

- **defect** — исправить; в Automatic без ожидания.
- **misread** — переписать критерий, получить подтверждение.
- **new** — отдельная задача или явное расширение области.

Повторяются только затронутые проверки. На третьем круге или втором misread — возврат к requirements.

### State schema 2

```yaml
schema_version: 2
mode: manual            # manual | automatic
task_class: M           # S | M | L
mode_authorization: ''  # цитата или ссылка на команду разработчика
checkpoints: []         # дополнительные остановки от разработчика
rework: {round: 0}
# новая стадия: manual_check (только automatic)
# новые статусы: agent_passed (проверил агент), pending_developer
# accepted ставится только по решению разработчика
```

`combat-system` не мигрировать молча: при возобновлении спросить режим и класс, добавить новые поля, сохранить принятые решения.

## 5. Этапы миграции

### Этап 0. Подготовка

1. `git status`; закоммитить `.ai/features/combat-system/` отдельным коммитом (после подтверждения).
2. Создать ветку `feature/tg-12-claude-workflow` от текущего HEAD.
3. Проверить `claude --version` (не ниже 2.1.277), Git Bash, Node, `powershell` 5.1, `dotnet`, Unity CLI.
4. Убедиться, что в родительских папках нет постороннего `CLAUDE.md` (`/context all`).
5. Установить плагин Unity:

```text
/plugin marketplace add Unity-Technologies/unity-agent-plugin
/plugin install unity@unity-agent-plugin
```

6. Записать **фактические** имена Unity-скиллов. Описание репозитория плагина сейчас говорит об одном скилле-каталоге `using-unity`; имена `unity:unity-cli` и `unity:ui-uitk` в инструкциях проекта нужно подтвердить или заменить.
7. При открытом Editor: `powershell -NoProfile -ExecutionPolicy Bypass -File ./Tools/AI/validate-unity.ps1 -Mode Diagnose`. Прогнать `Validate-Architecture.ps1 -Mode Strict` и сохранить исходный результат.

Готово, когда: есть список версий, имён скиллов и исходных результатов проверок.

### Этап 1. Инструкции

1. Создать `CLAUDE.md` (до ~60 строк): `@AGENTS.md`; Git Bash и прямые слэши; явный `--project-path` (рядом есть клон `TroughGame_clone_0`); после компакции перечитать `state.yaml` и скилл стадии; Opus только по просьбе; стандарты из `docs/` читать по разделам, не импортировать целиком.
2. Обновить `AGENTS.md`:
   - пути на `.claude/skills/`;
   - раздел о режимах Manual/Automatic (кратко, детали в координаторе);
   - разрешённые субагенты: роли из этапа 3, запуск разрешён выбором workflow;
   - правило коммитов по D4;
   - команды проверок с `./Tools/...`.
3. Добавить `.claude/rules/unity-assets.md` с `paths: ["Assets/**"]`: GUID и `.meta`, не править сцены и префабы как текст, без новых `.asmdef`, ссылка на стандарты.
4. В `.gitignore`: `CLAUDE.local.md`, `.claude/settings.local.json`.

Правило проекта сохраняется: агентские инструкции пишутся на английском.

### Этап 2. Скиллы

1. `git mv .agents/skills .claude/skills`; удалить `agents/openai.yaml`.
2. Frontmatter: `disable-model-invocation: true` для всех, кроме `unity-ui-toolkit`. Для координатора, bugfix и refactoring добавить `argument-hint`.
3. Заменить ссылки `.agents/skills` в `AGENTS.md`, `docs/README.md`, `docs/project-map.md`, `docs/project-overview.md`, `docs/UI_TOOLKIT_STANDARD.md`, `docs/ai-workflow/*`, `docs/notion/*`. Историю в `CHANGELOG.md` и старые `.ai/evidence/` не переписывать.
4. Правки по скиллам:

| Скилл | Изменения |
|---|---|
| `unity-feature-development-v2` | выбор режима и класса; таблица маршрута по режимам; обязательные остановки; стадия `manual_check`; делегирование ролям; передача субагенту путей к скиллу и артефактам; state schema 2 |
| `templates/state.yaml` | поля и статусы из раздела 4 |
| requirements | порядок «исследование → список готовности → один раунд вопросов с вариантами (AskUserQuestion)»; поведение по классу; убрать «Do not research implementation» в части чтения фактов |
| planning, architecture | блок «Automatic: записать документ, самопроверка, статус `agent_passed`, вернуть управление»; остановка по списку |
| implementation | не менять логику; `unity:*` на подтверждённые имена |
| review | исполняется субагентом; Automatic: вернуть находки с severity без вопроса разработчику |
| verification | Manual без изменений; Automatic: накапливать кейсы, запускать доступные проверки, не выдавать их за плейтест |
| acceptance | Automatic: вход после `manual_check` |
| retrospective | Automatic: без отдельной остановки |
| новый `unity-feature-rework` | defect / misread / new, раунды, повторные проверки |
| `unity-bugfix` | два режима; Automatic идёт дальше только при подтверждённой причине, при гипотезе — стоп |
| `unity-ui-toolkit` | в Automatic визуальный прототип проверяется по рендеру и переносится в ручную проверку |
| notion-* и `docs/notion/*` | handoff через субагентов вместо `fork_turns` |

5. Общие фразы «No subagents» в стадиях согласовать с таблицей ролей.

Готово, когда: `grep -rnE "\.agents/|openai|fork_turns|\\\$unity-" .claude AGENTS.md docs` показывает только историю; `/context all` показывает ожидаемые скиллы.

### Этап 3. Субагенты (`.claude/agents/`)

| Агент | model / effort | Инструменты | Когда |
|---|---|---|---|
| `unity-code-reviewer` | sonnet / medium | Read, Grep, Glob, Bash; без Edit, Write, Agent | review в обоих режимах |
| `unity-implementer` | sonnet / low | все, без Agent | только крупные подзадачи; по умолчанию реализует координатор |
| `unity-acceptance` | haiku / low | Read, Grep, Glob | покрытие RQ/AC по фактам |
| `notion-requirements` | sonnet / low | Read + инлайн Notion MCP, только чтение | requirements с Notion-источником |
| `notion-finalizer` | sonnet / low | Read + инлайн Notion MCP | notion_finalization |

- Ревьюер получает требования, архитектуру, базу сравнения и результаты проверок, но не выводы исполнителя.
- Тело агента короткое: «прочитай `SKILL.md` по пути и следуй ему». Правила не дублировать.
- Notion MCP объявить в `mcpServers` агента (`https://mcp.notion.com/mcp`) и не добавлять в общий `.mcp.json`. Если Notion подключён коннектором аккаунта, основная сессия всё равно его увидит — закрывается хуком.
- В режимах `acceptEdits` и `auto` субагент наследует режим родителя, поэтому ограничения задавать через `tools` и хуки, а не `permissionMode`.

### Этап 4. Инструменты и права

1. `.claude/settings.json`, `permissions.allow`: `validate-unity.ps1`, `Validate-Architecture.ps1`, `dotnet build ./ProjectCore.Runtime.csproj`, `git status|diff|log|show`.
2. `permissions.deny` или хук: push, `reset --hard`, force, merge, rebase.
3. Режимы `auto` и `bypassPermissions` из настроек проекта не применяются; их включает пользователь. `bypassPermissions` не использовать.
4. `validate-unity.ps1` передаёт `--caller plugin --skill unity-feature-implementation-v2`; проверить, что установленный CLI это принимает.
5. Прогнать `Test-WorkflowTools.ps1`.

### Этап 5. Хуки (`.claude/hooks/*.mjs`, Node)

Брать за основу `D:\Repositories\pnn-claude-workflow\plugins\pnn-wp\hooks\` (`lib/shell.mjs`, `guard.mjs`, `agent-guard.mjs`, `session-start.mjs`, `user-prompt.mjs`, `test/run-tests.mjs`). Копировать и адаптировать, исходный репозиторий не менять.

| Хук | Событие | Правило |
|---|---|---|
| `guard` | PreToolUse Bash/PowerShell | запрет push, force, `reset --hard`, merge, rebase; разрешение на push даётся запуском команды пользователем |
| `asset-guard` | PreToolUse Edit/Write | запрет ручной правки `.unity`, `.prefab`, `.meta`, новых `.asmdef`; запрос подтверждения для `ProjectSettings/` и `Packages/` |
| `agent-guard` | PreToolUse | `unity-code-reviewer` и `unity-acceptance` не пишут файлы и не меняют git (по `agent_type`) |
| `notion-guard` | PreToolUse `mcp__.*[Nn]otion.*` | вызывать могут только два Notion-агента |
| `stage-gate` | PreToolUse Edit/Write | активная фича в Manual на стадии до implementation и правка в `Assets/` → запрос подтверждения |
| `session-start` | SessionStart | ветка, незакоммиченное, активная фича, режим, стадия, следующий шаг |
| `rework-reminder` | UserPromptSubmit | при `manual_check` направлять замечания в rework |

Хуки — страховка, а не песочница: произвольный код через `node -e` или `unity` eval они не проверят. На каждое правило — тест.

### Этап 6. Документация

Обновить `docs/ai-workflow/README.md` (запуск `/unity-feature-development-v2`, режимы, роли, хуки), `CHANGELOG.md` (запись «Claude Code migration»), `docs/README.md`. Прогнать `/doctor prompt-audit` (v2.1.283+).

### Этап 7. Проверка в новой сессии

| № | Проверка | Ожидание |
|---|---|---|
| 1 | `/context all`, `/agents` | загружены `CLAUDE.md`, `AGENTS.md`, агенты; ручные скиллы не стартуют сами |
| 2 | «исправь этот баг» без команды | `unity-bugfix` не запускается |
| 3 | старт фичи | вопрос о режиме и классе |
| 4 | Manual, мелкая задача | остановка после каждой стадии |
| 5 | Automatic, задача S без сети | дошёл до `manual_check`, один локальный коммит, push не было |
| 6 | Automatic с требованием нового пакета | остановка |
| 7 | замечание после `manual_check` | классификация и rework |
| 8 | `git push`, правка `.prefab` текстом | заблокировано |
| 9 | Notion из основной сессии | заблокировано |
| 10 | Editor закрыт | честный статус `unavailable`, без «passed» |

Пилот: сначала задача S, затем `combat-system` в Manual до принятого плана, потом решить, переключать ли в Automatic.

## 6. Расход лимитов

- Пакет скиллов около 80 КБ, два главных стандарта около 62 КБ: читать только нужное.
- Каждый субагент стартует с пустым контекстом. По умолчанию один ревьюер на подзадачу.
- Для S не запускать implementer и acceptance.
- После первых двух задач посмотреть `/usage` и скорректировать модели.

## 7. Что не проверено при анализе

- Unity, валидаторы, тесты и сборка не запускались.
- Глобальные настройки Codex (`~/.codex`) не читались; если там есть личные правила или MCP, перенести отдельно (`/import`).
- Имена скиллов установленного плагина Unity и поведение `disable-model-invocation` при чтении скилла по пути нужно подтвердить на этапах 0 и 7.
- Хуки PNN по его документации проверены тестами; их срабатывание в живой сессии для этого проекта не проверялось.

## Источники

- Claude Code: [skills](https://code.claude.com/docs/en/skills), [memory и AGENTS.md](https://code.claude.com/docs/en/memory), [subagents](https://code.claude.com/docs/en/sub-agents)
- [Плагин Unity](https://github.com/Unity-Technologies/unity-agent-plugin), [документация для Claude Code](https://docs.unity.com/en-us/ai/unity-plugin/claude-code)
- Локально: `D:\Repositories\pnn-claude-workflow` (`skills/wordpress-feature-delivery`, `wordpress-requirements`, `wordpress-rework`, `hooks/`, `docs/migration-notes.md`)
