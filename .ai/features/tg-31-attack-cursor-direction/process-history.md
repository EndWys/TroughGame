# Process History

## Editor не компилирует из-за падения сборщика

- **Stage / subtask:** implementation, FEAT-01.
- **Fact:** 23.12.2026 в 18:06:15 и 18:08:59 `bee_backend.exe` завершился с кодом `0xc0000005`. После второго падения свободно было 68–98 МБ виртуальной памяти Windows; больше всего занимали Unity и Path of Exile. Связь с памятью вероятна, но не доказана.
- **Impact:** компиляция, EditMode- и PlayMode-тесты FEAT-01 недоступны; `validate-unity.ps1` сообщил «Connected Editor compilation failed» с пустым списком ошибок.
- **Resolution:** разработчик закрыл Path of Exile и перезапустил Unity; компиляция и тесты FEAT-01 прошли в 18:17–18:28.
- **Source:** `.ai/evidence/validation/20261223-180515-355-f7d6e571-Compile`, журнал событий Windows, `Editor.log`.
