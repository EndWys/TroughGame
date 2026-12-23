# Run Card: tg-22-combat-system (MS-02 и далее)

Черновик: заполняется полностью перед retrospective. Пока записаны только стартовые значения.

## Start values (начало MS-02, FEAT-003, 16.12.2026)

| Metric | Value |
| --- | --- |
| Usage before: 5-hour % / weekly % | 20 % / 95 % |
| Permission mode | auto |
| Coordinator model / effort | claude-sonnet-5-5 / medium |
| Значения для MS-01 | unknown |

## Models (эксперимент с 21.12.2026)

| Role | Model / effort | Where recorded |
| --- | --- | --- |
| unity-planner | opus / high (только планирование и архитектура) | CLAUDE.md |
| unity-code-reviewer | sonnet / high | `models` в state.yaml |
| unity-playtester | haiku / medium | `models` в state.yaml |

Критерий возврата playtester на Sonnet: в MS-04 больше двух сценариев переписаны из-за ошибок компиляции или логики
сценария, либо два кейса закончились `inconclusive` по вине сценария. Значения MS-03: `unknown`.
