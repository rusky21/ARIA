# Спринт 4 — настоящий CLI на синтетическом стенде

23 октября 2026, Windows x64. Готовность MVP: **около 43%, +8 процентных пунктов** относительно 35% после спринта 3. Веса [PROGRESS.md](PROGRESS.md) сохранены.

Результат: `SessionModels → ReferenceSliceEngine : ISliceEngine → verified stage → WorkerGate/Job Object → PrusaSlicer 2.9.6 → проверка G-кода → ReferenceArtifactStore`. Это отдельный developer benchmark. Основное desktop-окно продолжает использовать DemoRunPipeline и simulated=true. Промышленные модели и физическая печать в новом маршруте не допускаются.

## Реализация и границы доверия

- `npm run slicer:prepare` готовит portable ZIP из [официального release 2.9.6](https://github.com/prusa3d/PrusaSlicer/releases/tag/version_2.9.6): 106 598 059 байт, pinned archive SHA-256. Проверяются пути/размеры ZIP и все 1 119 файлов по manifest из проверенного архива. Установщик не запускался; npm/NuGet dependencies не менялись.
- Хеш manifest `reference/prusaslicer-2.9.6-files.json` закреплён в C# и prepare script. Ожидаемые хеши не вычисляются из текущего vendor-каталога. Engine отвергает лишние файлы/reparse points, проверяет bundle и держит файлы открытыми без write/delete sharing до завершения процесса. Системные DLL и гонки каталогов полностью не изолированы.
- `reference/reference-fff.ini`: фиксированная FFF-конфигурация для стенда, 220×220×250 мм, сопло .4, PLA 210/60°C, слой .2, infill 30%. Пустой post_process/остальные hooks, собственные фиксированные startup/shutdown команды. Это не утверждённый профиль оборудования. Numeric whitelist DemoProfileCatalog не расширялся.
- Engine разрешает только owned flange.stl с точным SHA-256 и фиксированную identity/path/hash профиля. Перед stage повторно проверяет bytes SessionModels и удерживаемого профиля. Имена model.stl/profile.ini/result.gcode, флаги и локальные пути формирует host; renderer/LLM их не задают.
- Job-папка с ACL текущего SID и SYSTEM, запрет UNC/network drive/ADS/reparse. Флаги сверены с реальным `--help`: отдельный `--datadir`, config compatibility disable, threads 2. ArgumentList, gate в Job Object до передачи команды: 90 секунд, 768 МиБ, 4 процесса, 256 КиБ stdout+stderr.
- После exit=0: regular file, ASCII, максимум 16 МиБ/500 000 команд/2 048 символов строки. Narrow allowlist G0/G1/G21/G90/G92/M82/M104/M109/M140/M190/M106/M107; строгие числовые параметры без повторов, mm/absolute modes, стендовые XYZ/F/E/temperature bounds, нагрев до движения, конечное выключение и маркеры завершения. Это не универсальная проверка firmware/траектории.
- До публикации артефакта job-папка удаляется после проверки boundary/reparse. stdout/stderr и временные byte arrays очищаются в RAM. ReferenceArtifactStore хранит защитные копии: максимум 4 артефакта/32 МиБ, ownership/replay checks и wipe при Dispose. SliceArtifact связывает artifact/model/run IDs, model/profile/output SHA-256 и slicerVersion, purpose=reference-only. Путь в DTO не передаётся.
- C#/Zod получили обязательные modelSha256/purpose для SliceArtifact; старый simulated RunResult не переименован в настоящий. Bridge не получил универсальную exec/path-команду.

## Фактическая приёмка

```powershell
npm run slicer:prepare
npm run slicer:benchmark
npm run verify:contracts
npm test
npm run desktop:build
npm run desktop:test
```

Настоящий итоговый прогон: [sprint-4-slicer-benchmark.json](../artifacts/sprint-4-slicer-benchmark.json). **2 629 690 байт, 90 519 команд, 89 863 движения, max Z=30 мм, engine elapsed≈3,52 с**, stagedFilesRemoved=true. Явный developer export: `artifacts/sprint-4-reference.gcode` (исключён из Git). SHA-256 в JSON; timestamp заголовка меняет bytes между запусками, побитовая воспроизводимость не заявляется.

**85 TS-тестов, 89 native-проверок**, 12 C# event fixtures; Release/production builds без ошибок и предупреждений. Новые проверки: G-code grammar/режимы/бюджеты/нагрев/координаты/завершение, RAM ownership/quota/replay, отказ по чужой/неучебной модели, произвольному профилю и изменённому manifest до stage. Общие runner tests по argv, deadline, output cap и kill дочернего дерева также прошли. Timeout/cancel/flood внутри настоящего PrusaSlicer отдельно не инжектировались.

Проверки выявили и исправили конфликт конечного выключения нагрева с прежней проверкой его включённого состояния. После исправления повторены native tests и реальный CLI. Desktop package smoke и checkpoint описаны в [VERIFICATION.md](VERIFICATION.md).

## Ограничения и следующий шаг

Job Object/ACL не заменяют restricted identity/AppContainer, запрет сети, hard disk quota и изоляцию системных DLL. Поэтому допускается только публичная синтетика с известным hash. Stage/export пишут STL/INI/G-code на обычный диск; удаление не является secure erase. RAM-only, физический air-gap, промышленная пригодность и 5D не подтверждены. Gate manifest создаётся доверенным локальным build script для benchmark, это ещё не production trust/distribution chain.

Engine не подключён к IRunPipeline/desktop/MCP. Нет утверждённого профиля Стереотек, аппаратного driver, production queue, Ollama и чистой офлайн-установки. Далее: согласовать профиль/кинематику/условия кейса, реальные artifact events/guard/adapter, затем подключить CLI к desktop с сохранением reference-ограничений. Не снимать synthetic-only guard ради произвольной модели без закрытия изоляции.

Подготовка к защите: [JURY_QA.md](JURY_QA.md), срез спринта 3. В нём 25 предполагаемых вопросов для репетиции и подтверждённые источники, а не опубликованные вопросы реального жюри. Этот отчёт подтверждает новый CLI benchmark отдельно; ответы про оборудование/ИБ/AI остаются ограниченными.
