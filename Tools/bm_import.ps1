<#
  Полный импорт BlueMoon в STARFORGE одной командой (запускается через IMPORT_BLUEMOON.bat в корне проекта).

  Шаги (по умолчанию все по порядку; можно выбрать: -Steps extract,import):
    extract  весь BlueMoon (~2 ГБ: каждое состояние каждого .dmi, каждая карта, весь код, все звуки) разбирается
             в рабочую папку вне проекта (-Work, по умолчанию D:\BM_migration), проверяется (контрольные суммы,
             PNG, ссылки) и описывается в отчётах docs\migration\*.md. Проект не меняется. Повторный запуск
             продолжает с места остановки и пропускает уже сделанное.
    library  ВЕСЬ BlueMoon кладётся в проект, в Assets\BM: каждое состояние каждого спрайта (с .meta и данными
             анимации), каждый звук (в его настоящем формате), все карты, вся база типов DM, картинки, шрифты,
             данные, код BM как текст (в Source~, Unity его не компилирует). Не кладутся только программы и
             кэши (.exe .dll .so .dmb .rsc, архивы пакетов) и контент 18+. В git не идёт (больше 1 ГБ).
    import  всё, что игра умеет запускать, конвертируется в её данные (Assets\STARFORGE\Resources): предметы,
             химия, машины, производство, кухня, ботаника, хирургия, конструкции, фауна, звуки, карта станции...
             Всего 35 конвертеров (Tools\import_all.py). Перед этим проверяется, что в Resources нет
             незакоммиченных правок; после — показывается, что изменилось, и как откатить.
    check    копия проекта (-UnityWork, по умолчанию D:\STARFORGE_work\sfp) открывается в Unity в фоне:
             компиляция, тесты станции (StarforgeStationTools) и аудит всех предметов и объектов (StarforgeAudit).
    build    Windows-сборка из этой копии в папку -Out (по умолчанию D:\STARFORGE_bm_import_win64).

  Пример: .\Tools\bm_import.ps1 -BM "C:\Users\andre\Documents\GitHub\BlueMoon-Station"
#>
param(
    [string]$BM = "C:\Users\andre\Documents\GitHub\BlueMoon-Station",
    [string]$Unity = "D:\Unity\Editor\Unity.exe",
    [string]$Work = "D:\BM_migration",
    [string]$UnityWork = "D:\STARFORGE_work\sfp",
    [string]$Out = "D:\STARFORGE_bm_import_win64",
    [string[]]$Steps = @("extract", "library", "import", "check", "build"),
    [switch]$Yes
)
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Project = Split-Path $PSScriptRoot -Parent
if ($Steps.Count -eq 1 -and $Steps[0] -match ",") { $Steps = $Steps[0].Split(",") }
$Steps = $Steps | ForEach-Object { $_.Trim().ToLower() }
$started = Get-Date
$summary = New-Object System.Collections.ArrayList

function Title($t) { Write-Host ""; Write-Host ("=== " + $t + " ===") -ForegroundColor Cyan }
function Ok($t) { Write-Host ("  OK  " + $t) -ForegroundColor Green; [void]$summary.Add("OK    " + $t) }
function Bad($t) { Write-Host ("  ОШИБКА  " + $t) -ForegroundColor Red; [void]$summary.Add("ОШИБКА " + $t) }
function Note($t) { Write-Host ("  " + $t) -ForegroundColor Gray }
function Ask($q) {
    if ($Yes) { return $true }
    $a = Read-Host ($q + " [д/н]")
    return ($a -match "^(д|y|да|yes)")
}
function Finish($code) {
    Title "Итог"
    $summary | ForEach-Object { Write-Host ("  " + $_) }
    Write-Host ("  Время: {0:hh\:mm\:ss}" -f ((Get-Date) - $started))
    exit $code
}

# ---------- проверки окружения ----------
Title "Проверка окружения"
$py = $null
foreach ($cand in @("python", "py")) {
    try {
        $v = & $cand --version 2>&1
        if ($LASTEXITCODE -eq 0 -and "$v" -match "Python 3\.(\d+)") { if ([int]$Matches[1] -ge 8) { $py = $cand; break } }
    } catch { }
}
if (-not $py) { Bad "Python 3.8+ не найден. Установите с python.org (галочка «Add to PATH») и запустите снова."; Finish 1 }
Ok ("Python: " + (& $py --version 2>&1))
& $py -E -c "import PIL" 2>$null
if ($LASTEXITCODE -ne 0) {
    Note "Нет библиотеки Pillow (картинки). Команда установки: $py -m pip install --user pillow"
    if (Ask "Установить Pillow сейчас?") { & $py -m pip install --user pillow; if ($LASTEXITCODE -ne 0) { Bad "pip не смог установить Pillow"; Finish 1 } }
    else { Finish 1 }
}
Ok "Pillow есть"
if (-not (Test-Path (Join-Path $BM "tgstation.dme"))) { Bad "В папке '$BM' нет tgstation.dme — укажите исходник BlueMoon: -BM <путь>"; Finish 1 }
Ok "BlueMoon: $BM"
$git = $null; try { $null = & git --version 2>&1; if ($LASTEXITCODE -eq 0) { $git = "git" } } catch { }
if ($git) { Ok "git есть" } else { Note "git не найден: защита от перезаписи и откат импорта будут недоступны" }
if (($Steps -contains "check" -or $Steps -contains "build") -and -not (Test-Path $Unity)) {
    Bad "Unity не найден: '$Unity'. Укажите -Unity <путь к Unity.exe 5.6.4p2> или уберите шаги check и build"; Finish 1
}
$drive = (Split-Path $Work -Qualifier)
$free = (Get-PSDrive ($drive.TrimEnd(":"))).Free / 1GB
if ($Steps -contains "extract" -and $free -lt 6) { Bad ("На диске {0} свободно {1:N1} ГБ, нужно хотя бы 6" -f $drive, $free); Finish 1 }
Note ("Свободно на {0}: {1:N1} ГБ" -f $drive, $free)

$mig = Join-Path $Project "Tools\migration\migrate.py"
function Mig($mode, $extra) {
    $args2 = @("-E", $mig, $mode, "--bm", $BM, "--work", $Work) + $extra
    & $py $args2 | Out-Host        # printed, not returned: a function returns everything it outputs
    return $LASTEXITCODE
}

# ---------- extract ----------
if ($Steps -contains "extract") {
    Title "1. Разбор всего BlueMoon в $Work (проект не меняется)"
    Note "Первый раз — 10-20 минут; повторный запуск пропускает сделанное."
    if ((Mig "SCAN" @()) -ne 0) { Bad "SCAN"; Finish 1 }
    if ((Mig "EXTRACT" @("--retry-failed")) -ne 0) { Bad "EXTRACT"; Finish 1 }
    if ((Mig "VALIDATE" @()) -ne 0) { Bad "VALIDATE"; Finish 1 }
    $val = Get-Content (Join-Path $Work "validation.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($val.ok) { Ok ("Разбор и проверка: {0} PNG состояний, контрольные суммы совпали" -f $val.png_verified) } else { Bad "VALIDATE нашёл проблемы — см. $Work\validation.json" }
    if ((Mig "DEPS" @()) -ne 0) { Bad "DEPS" }
    if ((Mig "REPORT" @()) -ne 0) { Bad "REPORT" } else { Ok "Отчёты: docs\migration\MIGRATION_REPORT.md" }
}

# ---------- library ----------
if ($Steps -contains "library") {
    Title "2. Весь BlueMoon в проект (Assets\BM)"
    if ($Project.Length -gt 120) { Note "Путь к проекту длинный ($($Project.Length) символов): часть путей BM будет сокращена под лимит Unity в 260 символов (карта соответствий — Assets\BM\index.json). В короткой папке вроде D:\STARFORGE все файлы сохранят имена BM." }
    $lib = Join-Path $Project "Assets\BM"
    $extra = @()
    if ((Test-Path $lib) -and -not (Test-Path (Join-Path $lib "index.json"))) {
        Note "Папка $lib уже есть, но сделана не этим скриптом."
        if (Ask "Писать в неё всё равно?") { $extra = @("--force") } else { Finish 1 }
    }
    if ((Mig "LIBRARY" $extra) -ne 0) { Bad "LIBRARY (см. сообщение выше)"; Finish 1 }
    $idx = Get-Content (Join-Path $lib "index.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    $c = $idx.counts
    Ok ("Assets\BM: спрайтов {0} (листов {1}), звуков {2}, карт {3}, типов DM {4}, файлов данных {5}, исходников {6}" -f $c.sprite, $c.'sprite sheets', $c.sound, $c.maps, $c.types, $c.file, $c.source)
    Note ("Не положено: 18+ — {0}, программы/кэши/архивы/пустые — {1} (список в Assets\BM\index.json)" -f $idx.adult_left_out, @($idx.left_out.PSObject.Properties).Count)
    Note "Первое открытие проекта в Unity после этого шага — импорт ~95 тысяч файлов, это может занять час и больше."
}

# ---------- import ----------
if ($Steps -contains "import") {
    Title "3. Импорт в игру (Assets\STARFORGE\Resources)"
    $head = $null
    if ($git) {
        $head = (& git -C $Project rev-parse --short HEAD 2>$null)
        $dirty = & git -C $Project status --porcelain -- "Assets/STARFORGE/Resources" "Tools"
        if ($dirty) {
            Note "В Resources или Tools есть незакоммиченные изменения:"
            $dirty | Select-Object -First 10 | ForEach-Object { Note ("    " + $_) }
            if (-not (Ask "Импорт может их перезаписать. Продолжить?")) { Finish 1 }
        }
    }
    & $py -E (Join-Path $Project "Tools\import_all.py") $BM
    $rc = $LASTEXITCODE
    if ($rc -eq 0) { Ok "Все конвертеры отработали (журнал: $(Split-Path $Project -Parent)\import_all.log)" } else { Bad "Часть конвертеров упала — см. import_all.log (остальные шаги выполнены)" }
    & $py -E (Join-Path $Project "Tools\asset_check.py") $BM | Select-Object -Last 3
    if ($git) {
        $changed = @(& git -C $Project status --porcelain -- "Assets/STARFORGE/Resources")
        Ok ("Изменено и добавлено файлов в Resources: " + $changed.Count)
        Note "Посмотреть изменения:   git -C `"$Project`" status"
        Note "Откатить импорт:        git -C `"$Project`" checkout -- Assets/STARFORGE/Resources ; git -C `"$Project`" clean -fd Assets/STARFORGE/Resources"
        if ($head) { Note "Импорт сделан поверх коммита $head" }
    }
}

# ---------- check / build in a copy of the project ----------
function SyncCopy {
    Note "Копирую проект в $UnityWork (ваш открытый Unity не трогается)"
    New-Item -ItemType Directory -Force $UnityWork | Out-Null
    robocopy "$Project\Assets" "$UnityWork\Assets" /MIR /XF *.meta /XD Scenes /NFL /NDL /NJH /NJS | Out-Null
    robocopy "$Project\Assets" "$UnityWork\Assets" *.meta /S /XD Scenes /NFL /NDL /NJH /NJS | Out-Null
    if (-not (Test-Path "$UnityWork\Assets\Scenes\Station.unity")) { robocopy "$Project\Assets\Scenes" "$UnityWork\Assets\Scenes" /E /NFL /NDL /NJH /NJS | Out-Null }
    robocopy "$Project\ProjectSettings" "$UnityWork\ProjectSettings" /MIR /NFL /NDL /NJH /NJS | Out-Null
}
function RunUnity($method, $log, [switch]$Quit) {
    $ua = @("-batchmode", "-nographics", "-projectPath", $UnityWork, "-executeMethod", $method, "-logFile", $log)
    if ($Quit) { $ua = @("-quit") + $ua }
    $p = Start-Process -FilePath $Unity -ArgumentList $ua -PassThru -Wait
    return $p.ExitCode
}
if ($Steps -contains "check" -or $Steps -contains "build") { Title "Копия проекта для Unity"; SyncCopy }
if ($Steps -contains "check") {
    Title "4. Проверка в Unity (первый запуск копии с Assets\BM — импорт ~95 тысяч файлов, час и больше)"
    $log = "$UnityWork\unity_station.log"
    $rc = RunUnity "StarforgeStationTools.RunBatch" $log
    $errs = @(Select-String $log -Pattern "error CS" | ForEach-Object Line | Select-Object -Unique)
    if ($errs.Count) { Bad "Ошибки компиляции:"; $errs | Select-Object -First 10 | ForEach-Object { Note $_ } }
    $fails = @(Select-String $log -Pattern "STATION TEST FAIL" | ForEach-Object Line | Select-Object -Unique)
    if ($rc -eq 0 -and -not $fails.Count) { Ok "Тесты станции пройдены" } else { Bad ("Тесты станции: провалов {0} (журнал $log)" -f $fails.Count); $fails | Select-Object -First 10 | ForEach-Object { Note $_.Substring(0, [Math]::Min(300, $_.Length)) } }
    $alog = "$UnityWork\unity_audit.log"
    $rc = RunUnity "StarforgeAudit.RunBatch" $alog
    $res = Select-String $alog -Pattern "AUDIT RESULT" | Select-Object -Last 1
    if ($rc -eq 0 -and "$res" -match "PASS") { Ok "Аудит всех предметов и объектов пройден" } else { Bad "Аудит: $res (журнал $alog)"; Select-String $alog -Pattern "AUDIT FAIL" | Select-Object -First 10 | ForEach-Object { Note $_.Line.Substring(0, [Math]::Min(300, $_.Line.Length)) } }
    # .meta files Unity made for the new assets go back into the project (stable ids)
    $n = 0
    Get-ChildItem "$UnityWork\Assets" -Recurse -Filter *.meta | ForEach-Object {
        $t = "$Project\Assets" + $_.FullName.Substring("$UnityWork\Assets".Length)
        if (-not (Test-Path $t) -and (Test-Path ($t -replace '\.meta$', ''))) { Copy-Item $_.FullName $t; $n++ }
    }
    if ($n) { Note "Новых .meta возвращено в проект: $n" }
}
if ($Steps -contains "build") {
    Title "5. Windows-сборка"
    $rc = RunUnity "StarforgeBuild.BuildWindows" "$UnityWork\unity_build.log" -Quit
    if ($rc -ne 0 -or -not (Test-Path "$UnityWork\Build\STARFORGE.exe")) { Bad "Сборка не удалась — см. $UnityWork\unity_build.log"; Finish 1 }
    New-Item -ItemType Directory -Force $Out | Out-Null
    robocopy "$UnityWork\Build" $Out /MIR /XF *.png /NFL /NDL /NJH /NJS | Out-Null
    Ok "Сборка: $Out\STARFORGE.exe"
}
$bad = @($summary | Where-Object { $_ -like "ОШИБКА*" }).Count
Finish ([int]($bad -gt 0))
