# Поддерживаемые форматы

_Создано Tools/migration/migrate.py REPORT, 2026-11-13 12:22. Источник: C:/Users/andre/Documents/GitHub/BlueMoon-Station. Рабочая папка: D:\BM_migration._

| Категория | Расширения | Файлов | Объём | Обработчик | Что делается |
|---|---|---|---|---|---|
| Audio | .mid, .midi, .mp3, .ogg, .wav | 6999 | 679.1 МБ | Audio Processor | формат, частота, каналы, длительность |
| BYOND Source | .dm | 6743 | 46.7 МБ | DM Analyzer | база типов: родитель, переменные, процедуры, система, ссылки |
| BYOND Sprite | .dmi | 2620 | 118.3 МБ | DMI Parser | каждое состояние → PNG-полоса (кадры по X, направления по Y) + SFSprite JSON |
| Archive | .7z, .gz, .rar, .tar, .zip | 1042 | 67.4 МБ | Resource Converter | только оглавление ZIP и проверка путей — без распаковки |
| BYOND Map | .dmm | 602 | 65.5 МБ | DMM Parser | карта → JSON: ключи, переменные, сетка каждой клетки, счётчик типов |
| JavaScript | .cjs, .js | 571 | 9.8 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Image | .bmp, .gif, .jpeg, .jpg, .png, .tga | 370 | 41.1 МБ | Resource Converter | декодирование PIL: размер, режим |
| Text | .txt | 201 | 0.8 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| CSS | .css, .scss | 138 | 2.2 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| YAML | .yaml, .yml | 132 | 2.1 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| JSON Data | .json | 121 | 0.5 МБ | Resource Converter | разбор JSON |
| TypeScript | .ts, .tsx | 116 | 0.8 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Unknown | (прочие расширения) | 110 | 70.6 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| Script | .bat, .ps1, .sh | 67 | 0.1 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Documentation | .md | 59 | 0.3 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Python Source | .py | 44 | 0.3 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Font | .otf, .ttf, .woff, .woff2 | 31 | 1.4 МБ | Resource Converter | формат по сигнатуре |
| HTML | .htm, .html | 18 | 0.2 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Vector Image | .svg | 14 | 0.1 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| C# Source | .cs | 9 | 0.0 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| SQL | .sql | 8 | 0.1 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Executable | .exe | 8 | 92.6 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| Photoshop | .psd | 6 | 1.7 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| BYOND Project | .dme | 5 | 0.4 МБ | DM Analyzer | порядок #include (tgstation.dme) |
| Library | .dll | 4 | 10.9 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| CSV | .csv | 4 | 0.5 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| TOML | .toml | 3 | 0.0 МБ | Resource Converter | текст: проверка чтения, число строк (код/конфиги BM-сервера, в игру не идут) |
| Debug Symbols | .pdb | 3 | 15.4 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| BYOND Interface | .dmf | 2 | 0.0 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |
| BYOND Resource | .rsc | 2 | 620.2 МБ | — | не поддерживается (см. UNSUPPORTED_RESOURCES.md) |

Категории совпадают с предварительным манифестом (bluemoon_manifest.json); «Unknown» — расширения, которых нет в таблице.
