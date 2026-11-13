# Отчёт о миграции BlueMoon → STARFORGE

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 12:22. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

## Сканирование

Файлов: **20052**, объём **1.72 ГБ**, групп дубликатов по содержимому: **280**, ошибок чтения: **0**.

Сверка с предварительным манифестом (20052 файлов): добавлено 0, пропало 0, изменилось 0.

## Этапы

| Этап | Состояние | Обработано | Ошибок |
|---|---|---|---|
| dmi | выполнен | 2620 | 0 |
| dmm | выполнен | 602 | 0 |
| dm | выполнен | 1 | 0 |
| audio | с ошибками | 6992 | 7 |
| other | выполнен | 3088 | 0 |
| import | не запускался | 0 | 0 |

Аудио: 6992 файлов, 13.9 ч звука; кодеки: vorbis 6279, midi 534, pcm 96, mp3 83.

## Проверка (VALIDATE)

| Проверка | Итог |
|---|---|
| Выходных файлов с контрольной суммой | 3227 |
| Несовпадение суммы | 0 |
| Пропавшие выходные файлы | 0 |
| PNG состояний декодировано | 83306 |
| Битые PNG | 0 |
| Состояния без PNG | 0 |
| Исходники, пропавшие после сканирования | 0 |

Итог проверки: **пройдена**.

## Дефекты исходников BM (7)

Файлы, повреждённые в самом репозитории BlueMoon (пустые) — переносить нечего, они перечислены и пропущены:

- `modular_bluemoon/portal/sound/Звуки турелей/Включение.ogg` (audio)
- `modular_bluemoon/portal/sound/Звуки турелей/Гибель.ogg` (audio)
- `modular_bluemoon/portal/sound/Звуки турелей/Отключение.ogg` (audio)
- `modular_bluemoon/portal/sound/Звуки турелей/Сирена.ogg` (audio)
- `modular_bluemoon/portal/sound/Звуки турелей/Сканирование.ogg` (audio)
- `modular_bluemoon/portal/sound/Звуки турелей/Тревога.ogg` (audio)
- `sound/items/modsuit/ballin.ogg` (audio)

## Вывод

Извлечение и анализ всех ресурсов BM завершены и проверены. Перенос в игру — по таблице STARFORGE_INTEGRATION.md: доля типов, уже работающих в игре, указана по системам; остальное доступно в промежуточном формате и перечислено в UNSUPPORTED_RESOURCES.md под своими идентификаторами.

Отчёты: [SUPPORTED_FORMATS](SUPPORTED_FORMATS.md) · [UNSUPPORTED_RESOURCES](UNSUPPORTED_RESOURCES.md) · [DM_ANALYSIS](DM_ANALYSIS.md) · [DMI_ANALYSIS](DMI_ANALYSIS.md) · [DMM_ANALYSIS](DMM_ANALYSIS.md) · [DEPENDENCIES](DEPENDENCIES.md) · [STARFORGE_INTEGRATION](STARFORGE_INTEGRATION.md). Журнал операций — `log.txt` в рабочей папке.
