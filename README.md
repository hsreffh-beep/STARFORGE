# STARFORGE

Двумерная игра о жизни космической станции по мотивам SS13 BlueMoon (BM): профессии, экипаж‑боты, атмос,
энергосети, СБ, РНД, медицина, строительство руками, глубокий космос с руинами. Этот файл — для программиста,
который открывает проект впервые.

- **Движок:** Unity **5.6.4p2**, C# 4 (без новых языковых фич: нет `?.`, `$""`, `=>`‑свойств и т. п.).
- **Интерфейс:** IMGUI (`OnGUI`), uGUI не используется.
- **Сцена:** одна, `Assets/Scenes/Station.unity`. Она генерируется кодом, руками её не редактируют.
- **Данные:** конвертируются из исходника BlueMoon Python‑скриптами в `Tools/`, результат лежит в `Assets/STARFORGE/Resources`.

## Быстрый старт

1. Откройте папку проекта в Unity 5.6.4p2.
2. **STARFORGE → Создать сцену Station** (пересоздаёт `Assets/Scenes/Station.unity`).
3. **Play**. Главное меню → «Персонаж» → «Начать смену».

Сборка Windows: **STARFORGE → Собрать Windows-версию** (или в пакетном режиме `-executeMethod StarforgeBuild.BuildWindows`).
Результат — `Build/STARFORGE.exe`.

## Структура

```
Assets/
  Editor/                      инструменты редактора (не попадают в сборку)
    StarforgeStationTools.cs   создание сцены + самопроверка (≈ 300 автопроверок, RunBatch)
    StarforgeAudit.cs          часовой прогон смены с метриками (RunBatch), пишет AUDIT.md
    StarforgeBuild.cs          сборка Windows
    StarforgePixelArtImporter  настройки импорта пиксель‑арта
  Scenes/Station.unity         генерируется StarforgeStationTools.CreateScene
  STARFORGE/
    Resources/                 всё, что грузится в рантайме (Resources.Load)
      Data/*.json              предметы, рецепты, реагенты, профессии, сектора… (из Tools/)
      Stations/BoxStation/     карта (station.json), атласы спрайтов, HD‑рендеры (hd_*.png)
      Characters/ Items/ Sprites/ FX/ Sounds/ UI/ Shaders/
    Scripts/
      Core/Int2.cs             целочисленная точка клетки
      Net/                     мультиплеер по локальной сети (NetPeer, NetSync, GIn — виртуальный ввод)
      UI/UITheme*.cs           стили IMGUI
      View/                    общее: настройки, звук, библиотека спрайтов
      Station/
        Simulation/            ВСЯ игровая логика — без Unity‑сцены (StationSim, partial‑классы по темам)
        Data/                  модели данных и загрузка JSON (StationData, ContentDB, профессии, внешность)
        Game/                  MonoBehaviour‑«клей»: ввод игрока → симуляция, камера, сеть (StationGame)
        UI/                    окна и HUD (StationUI, partial‑классы по окнам)
        View/                  отрисовка (StationRenderer и отдельные View‑классы, шейдеры в Resources/Shaders)
        Dev/                   демо‑режимы для скриншотов и сетевого теста (флаги командной строки -sf…)
Tools/                         конвертеры из BlueMoon (Python 3 + Pillow) и Blender‑скрипт HD‑рендеров
docs/                          справка по портированию механик BM (BM_PORT.md, BM_REFERENCE.md, MECHANICS.md…)
MODLOG.md                      журнал изменений по версиям — почему сделано именно так
```

## Архитектура в одном абзаце

`StationSim` — чистая симуляция станции. Она хранит карту (`StationMap`), атмосферу (`AtmosGrid`), экипаж
(`CrewMember`), предметы (`ItemEntity`) и машины (`Machine`), а также раз в кадр вызывает `Tick(dt)`.
Unity‑объектов она не создаёт, поэтому тесты гоняют её в редакторе без сцены.

`StationGame` (MonoBehaviour) читает ввод, вызывает методы симуляции (`MoveCrew`, `SprayAt`, `PlanBuild`…)
и держит `StationRenderer` и `StationUI`.

`StationRenderer` подписан на события симуляции (`ObjectsChanged`, `ItemsChanged`…) и перестраивает
меши по чанкам. Динамические вещи рисуют отдельные `*View`‑классы: `PawnView`, `ChargerView`,
`ConstructionView`, `ParallaxView` и другие.

`StationUI` рисует HUD и окна через IMGUI. В сетевой игре хост гоняет симуляцию, а клиенты получают
снимки (`StationSim.Mirror`, `StationGame.Net`).

## Как добавить механику

1. **Логика.** Новый файл `Station/Simulation/StationSim.<Тема>.cs`, `public partial class StationSim`.
   Рядом с формулами — ссылка на файл BM, откуда они взяты (так принято во всём коде).
2. **Данные из BM.** Если нужны данные, напишите `Tools/import_<тема>.py`: он читает исходник BM и пишет
   `Resources/Data/<тема>.json`. Загрузка в C# идёт через `JsonUtility` (поля‑приёмники оберните в
   `#pragma warning disable 0649`).
3. **Ввод.** Клик или клавиша — в `Station/Game/StationGame*.cs`. Взаимодействие «инструментом по объекту»
   идёт через `StationSim.PlanBuild` → `BuildStep` (метка, время, действие), полосу прогресса рисует игра.
4. **Окно.** `Station/UI/StationUI.<Окно>.cs`, `public partial class StationUI`, и вызов `Draw<Окно>(sim)` в `StationUI.cs`.
5. **Отрисовка.** Если у объекта есть собственная анимация или накладки, заведите отдельный
   `Station/View/<Тема>View.cs` с методом `Refresh()`. Создавайте и обновляйте его в `StationRenderer`
   (рядом с `ChargerView`).
6. **Тест.** Метод `Run<Тема>(StationSim sim)` в `Assets/Editor/StarforgeStationTools.cs` с вызовом `Check(условие, "описание")`.

### Соглашения

- Порядок отрисовки задают константы `StationRenderer.Order*` (пол 0, декали 1, объекты 5, предметы 7,
  двери 8, люди 20, свет 40, туман 44). Объекты карты рисуются по слоям BM (`layer`).
- `.cs` с кириллицей — в UTF‑8 с BOM (Unity 5.6/Mono иначе портит строки).
- У каждого ассета есть `.meta`: при переносе файла переносите и `.meta`, иначе Unity сменит GUID.
- Генератор случайных чисел смены (`sim.Random01`) — общий. Если новый код тянет из него числа там,
  где раньше не тянул, сдвигается весь сценарий смены и меняются результаты аудита. Для косметики
  (внешность и т. п.) берите отдельный `System.Random`.

## Проверки

| Что | Как |
|---|---|
| Самопроверка (≈ 300 проверок: двери, бой, атмос, строительство, КПК, сектора…) | меню **STARFORGE → Самопроверка станции** или `-executeMethod StarforgeStationTools.RunBatch` |
| Часовой аудит смены (свет, питание, воздух, экипаж, ошибки рантайма) | `-executeMethod StarforgeAudit.RunBatch` → `AUDIT.md` |

В пакетном режиме результат пишется в лог Unity строками `STARFORGE STATION TEST …` и `STARFORGE AUDIT …`.

## Данные из BlueMoon (Tools/)

Нужны исходник BlueMoon, Python 3 и Pillow (`pip install pillow`). Аргументы почти у всех одинаковые:
`<корень BlueMoon> <Assets/STARFORGE/Resources>`. Порядок важен:

1. `import_station.py <BM> <BM>/_maps/map_files/BoxStation/BoxStation.dmm Assets/STARFORGE/Resources/Stations/BoxStation "NTSS Box Station - Erida"`.
   Создаёт карту, атласы, машины, двери, трубы, кабели, руины глубокого космоса, сектора и шаттлы BM на их доках.
   После переимпорта: `remap_hd.py <старая папка станции> <новая> <hd.json>` переносит HD-кадры на новые номера спрайтов.
2. `import_characters.py`, `import_content.py` (предметы, `items.json`).
3. Всё, что дописывает `items.json`, идёт после `import_content.py`: `import_stacks.py`, `import_crafting.py`,
   `import_spray.py`, `import_chargers.py`, `import_inhands.py`, `import_construction.py`.
4. Остальные импортёры независимы. Это реагенты, хирургия, ботаника, кухня, слаймы, MOD, почта, языки,
   звуки, эффекты, анимации, внешность и другое.
5. HD‑рендеры дверей и машин (нужен Blender 5): `python Tools/doors_hd.py extract WORK`, затем
   `blender -b --factory-startup -P Tools/doors_hd.py -- render WORK`, затем `python Tools/doors_hd.py pack WORK`.
   Новые кадры рендерятся, готовые пропускаются.

Сверочные скрипты: `check_pipes.py` и `check_power.py` (трубы и энергосети по `station.json`),
`preview_station.py` (PNG карты без Unity), `bm_coverage.py` (покрытие механик BM → `docs/BM_PORT.md`).

## Управление (кратко)

WASD — ходьба · ЛКМ — действие (инструментом в руке — строить/разбирать) · ПКМ — меню клетки · Shift+ЛКМ — осмотр ·
1–4 — интенты · Z — предмет в руке (КПК, баллончик, дубинка…) · E — надеть/действие рядом · X — сменить руку ·
Q — бросить · G — кинуть · T — сказать · F2 — админ‑панель · Esc — пауза.

## Лицензии

- **Код STARFORGE** — [GNU AGPL v3](LICENSE). Проект производный от SS13 BlueMoon, поэтому код и всё, что из него
  сконвертировано (`Resources/Data`, карты), распространяется на тех же условиях: изменения и форки тоже должны быть
  открыты под AGPL v3, в том числе если игра запускается как сетевой сервис.
- **Арт и звуки** из BlueMoon, /tg/station и SierraBay12 — [CC BY‑SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/),
  авторы указаны в `Assets/STARFORGE/ART_CREDITS*.md`. Часть ассетов SS13 происходит из Goonstation и распространяется
  под CC BY‑NC‑SA 3.0 (только некоммерческое использование); при сомнениях в происхождении спрайта считайте его NC.
- Данные в `Resources` получены конвертерами из локальной копии исходника BlueMoon.

Источники: [BlueMoon‑Station](https://github.com/BlueMoon-Labs/BlueMoon-Station),
[/tg/station](https://github.com/tgstation/tgstation), [SierraBay12](https://github.com/SierraBay/SierraBay12).

## Как помочь

Проект открыт: берите задачу из `NIGHTLY_BACKLOG.md` или предлагайте свою, присылайте pull request.
Перед PR прогоните самопроверку (раздел «Проверки») и опишите изменение в `MODLOG.md`.
Портированный арт добавляйте в `ART_CREDITS*.md` с автором и лицензией.
