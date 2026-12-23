# Run Card: tg-22-combat-system (FEAT-001..018)

## Task

| Field | Value |
| --- | --- |
| Request | Боевая система прототипа: фазы атак, урон, реакции, смерть, три атаки игрока, атаки врагов, матч со Start/Restart |
| Class and reason; reclassified? | XL: целая игровая система с сетью; класс не менялся |
| Mode; `mode_authorization` | Automatic; ответ разработчика при старте (`state.yaml`) |
| Permission mode | auto |
| Milestones and subtasks delivered | MS-01..MS-05; FEAT-001, 002, 003 (spike), 004, 006, 008, 009, 011, 013, 015, 016, 018 |
| Base commit → last commit; branch | `d04b32a` → `3bd4346` (merge PR 24); `feature/tg-22-combat-system`, `feature/tg-27-combat-system` (PR 23), `feature/tg-22-attack-reactions` (PR 24) |
| Process snapshot | `981957e` |

## Executors

Runs — из отчёта Run-Report; он включает и tooling-работу `tg-23`..`tg-28` из тех же сессий.

| Role | Agent | Model / effort (actual) | Runs | Substitutions and why |
| --- | --- | --- | --- | --- |
| Coordinator | main session | sonnet-5-5, opus-5-5, opus-5-6; effort unknown (старт: medium) | 10 сессий | Opus выбран разработчиком 22.12 и 23.12 |
| Planning / architecture | `unity-planner` | opus-5-5, sonnet-5-5 | 13 | |
| Implementation | main session, `unity-implementer` | sonnet-5-5, sonnet-5-6 | 18 | доработку реакций делал координатор |
| Review | `unity-code-reviewer` | sonnet-5-5, sonnet-5-6 / high | 15 | |
| Agent playtest | `unity-playtester` | haiku-5-5 (с 21.12), раньше sonnet-5-5 | 17 | последний прогон CASE-062 сделал координатор |
| Coverage | `unity-acceptance` | haiku-5-5 | 1 | |
| PR review | `unity-pr-reviewer` | sonnet-5-5, sonnet-5-6 | 10 | |

Число вызовов playtest: MS-04 — 29 (повторов 13), MS-05 — 20 (повторов 9), остальные этапы — unknown.

## Results

- **Commits:** FEAT-001 `39d14b8`, FEAT-002 `04e80c1`, FEAT-004 `0efbb94`, FEAT-006 `8c1c5fe`, FEAT-008 `3849fb3`, FEAT-009 `62628f5`, FEAT-011 `a9c3d55`, FEAT-013 `3599c73`..`8ac6a54`, FEAT-015 `680606d`, FEAT-016 `51accf8`, FEAT-018 `1fd1428`; доработка реакций `3cc9eb0`, `0d6e6ad`.
- **Review milestone:** 41 находка: P2 — 4 (исправлены), P3 — 37 (7 исправлены, 30 отложены); P0 и P1 не было. Доработка реакций: 6 находок (1 P2, 5 P3), все исправлены.
- **Review PR:** PR 23 — 5 P3 (4 закрыты, 1 отозвана); PR 24 — 4 P3 (3 закрыты, 1 принята как свойство задержки).
- **Verification:** 6 отложенных находок: 1 P2 (`MS-05-VER-001`, долгий кадр в начале массового боя), 5 P3.
- **Agent playtest, итоговые статусы:** 44 кейса `agent_passed` до доработки; в доработке 5 `agent_passed` и CASE-044 `inconclusive`. До разработчика агент нашёл: полоску здоровья после reset (CASE-042) и смену позы цели внутри hitstop (CASE-060).
- **Developer playtest:** 15 кейсов `passed`; ручная проверка доработки принята 23.12. Агент пропустил: невидимый hurtbox врага и неотображаемое попадание в debug-отрисовке (CASE-017).
- **Checks unavailable:** проверка в сборке, кадр Restart в сети, H2 (наложение Active) и буфер в сети не проверялись, отложены решением разработчика 23.12.
- **Acceptance:** accepted 23.12.

## Rework

| Round | Remarks: defect / misread / new | Extra stages repeated |
| --- | --- | --- |
| 1 (реакции боя по обновлённым карточкам Notion) | 0 / 0 / 3 | implementation, review, playtest, ручная проверка, PR |

Кроме того, Milestone Rework: MS-04 — 2, MS-05 — 1.

## Costs

| Metric | Value |
| --- | --- |
| Wall time / active time | 186 h 5 min / 14 h 42 min (pauses over 10 min excluded) |
| Developer turns | 172 (завышено: считаются и служебные сообщения, и tooling-сессии) |
| Developer interventions | не меньше 4: чекпоинт playtest MS-02, ответ по CASE-018, остановки в Automatic, карточки Notion |
| Mandatory stops in Automatic | лимит раундов review MS-04; решения по бюджетам FEAT-018; `manual_check` |
| Repeated stages | сетевая verification MS-03 (недействительный общий прогон), verification MS-04 (правка во время прогона), verification MS-05 (3 раунда) |
| Usage before → after: 5-hour % / weekly % | 20 % / 95 % (16.12, начало MS-02) → 1 % / 67 % (23.12); между ними были сбросы лимитов, разница не показывает расход |
| Limit hit or model switch | модель сменена разработчиком 22.12 и 23.12; достигался ли лимит — unknown |

### Tokens

**By model**

| Model | Requests | Input | Cache write | Cache read | Output | Total |
|---|--:|--:|--:|--:|--:|--:|
| claude-sonnet-5-5 | 2,278 | 4,618 | 12,735,572 | 368,295,402 | 2,625,297 | 383,660,889 |
| claude-haiku-5-5 | 569 | 1,168 | 3,778,488 | 87,458,898 | 1,024,739 | 92,263,293 |
| claude-sonnet-5-6 | 323 | 658 | 3,083,778 | 42,989,260 | 437,598 | 46,511,294 |
| claude-opus-5-5 | 380 | 762 | 2,072,567 | 68,205,296 | 359,501 | 70,638,126 |
| claude-opus-5-6 | 203 | 406 | 2,213,860 | 53,099,567 | 243,154 | 55,556,987 |

**By agent**

| Agent (runs) · models | Requests | Input | Cache write | Cache read | Output | Total |
|---|--:|--:|--:|--:|--:|--:|
| unity-playtester (17) · claude-sonnet-5-5, claude-haiku-5-5 | 853 | 1,758 | 4,751,681 | 123,152,136 | 1,356,272 | 129,261,847 |
| main session (10) · claude-sonnet-5-5, claude-opus-5-6, claude-opus-5-5 | 1,201 | 2,402 | 8,274,738 | 280,520,988 | 1,110,726 | 289,908,854 |
| unity-implementer (18) · claude-sonnet-5-5, claude-sonnet-5-6 | 835 | 1,694 | 4,082,091 | 121,911,892 | 993,936 | 126,989,613 |
| unity-planner (13) · claude-sonnet-5-5, claude-opus-5-5 | 486 | 978 | 2,603,271 | 62,207,729 | 707,090 | 65,519,068 |
| unity-code-reviewer (15) · claude-sonnet-5-5, claude-sonnet-5-6 | 223 | 456 | 2,165,391 | 18,459,497 | 289,380 | 20,914,724 |
| unity-pr-reviewer (10) · claude-sonnet-5-6, claude-sonnet-5-5 | 133 | 280 | 1,532,759 | 12,784,164 | 167,430 | 14,484,633 |
| web-fetch (2) · claude-haiku-5-5 | 8 | 16 | 182,882 | 423,420 | 23,387 | 629,705 |
| unity-acceptance (1) · claude-haiku-5-5 | 3 | 6 | 86,379 | 90,225 | 21,164 | 197,774 |
| notion-requirements (1) · claude-sonnet-5-6 | 4 | 8 | 73,982 | 100,262 | 12,922 | 187,174 |
| notion-finalizer (1) · claude-sonnet-5-6 | 7 | 14 | 131,091 | 398,110 | 7,982 | 537,197 |

## Observations

1. Требования взяты из октябрьских карточек Notion; карточки изменились 11.12, расхождение найдено только перед записью в Notion и дало дополнительный круг доработки и второй PR.
2. Повторы playtest часто вызваны сценарием или состоянием сессии, а не кодом: MS-03 (около 1,5 часа), CASE-052, 053, 062.
3. Больше всего токенов вне основной сессии израсходовали `unity-playtester` и `unity-implementer`.
