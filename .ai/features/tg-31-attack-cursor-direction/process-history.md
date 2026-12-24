# Process History

## Editor не компилирует из-за падения сборщика

- **Stage / subtask:** implementation, FEAT-01.
- **Fact:** 23.12.2026 в 18:06:15 и 18:08:59 `bee_backend.exe` завершился с кодом `0xc0000005`. После второго падения свободно было 68–98 МБ виртуальной памяти Windows; больше всего занимали Unity и Path of Exile. Связь с памятью вероятна, но не доказана.
- **Impact:** компиляция, EditMode- и PlayMode-тесты FEAT-01 недоступны; `validate-unity.ps1` сообщил «Connected Editor compilation failed» с пустым списком ошибок.
- **Resolution:** разработчик закрыл Path of Exile и перезапустил Unity; компиляция и тесты FEAT-01 прошли в 18:17–18:28.
- **Source:** `.ai/evidence/validation/20261223-180515-355-f7d6e571-Compile`, журнал событий Windows, `Editor.log`.

## Набор PlayMode-тестов длиннее предела ожидания

- **Stage / subtask:** review, MS-01.
- **Fact:** `validate-unity.ps1 -Mode PlayMode -Filter ProjectCore.TechnicalPrototype` остановил ожидание через 300 с и сообщил «The Editor is likely hung: do not start another run; restart the Editor». Editor не завис: набор из 57 тестов закончился через 322 с.
- **Impact:** результат взят из `TestResults.xml` вручную. Перезапуск Editor по этому сообщению был бы лишним.
- **Resolution:** дождались конца прогона; для такого набора можно задать `-TimeoutSeconds`.
- **Source:** `.ai/evidence/validation/20261223-183807-124-bc3c007a-PlayMode`.

## Повторы сетевого кейса CASE-007

- **Stage / subtask:** verification, MS-01.
- **Fact:** первые прогоны не дошли до проверки игры: сценарий искал `PlayerNetworkInputComponent` по `InputAuthority`, а это единственный объект сцены. После правки сценария профиль `ideal` не начался: Editor не вошёл в Play Mode за 240 с. Отдельный повтор прошёл.
- **Impact:** лишние прогоны; вся игровая проверка заняла около часа.
- **Resolution:** исправлен поиск компонента в сценарии, ожидаемые результаты не менялись; оба профиля прошли.
- **Source:** `.ai/evidence/playtest/tg-31-attack-cursor-direction/MS-01/`.
