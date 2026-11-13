# Результаты проверок

Текущий срез: 25 октября 2026, S18. **349 TS / 283 Core / 15 MCP — 647, 0 failed**; typed fixtures/Zod, strict frontend и финальный native Release 0 warnings. Accepted packaged smoke ok=true: HTTPS/HTTP native policy forms, masked key/decline/invalid/cancel/retry, прежние geometry/MCP/CLI/export и 5 operator forms. Только own loopback, UDP1/HTTP6. Все 1173 package hashes проверены после smoke. [S18](SPRINT-18.md), [политика](EQUIPMENT-CREDENTIALS.md), [машинная сводка](../artifacts/sprint-18-verification.json). Новых dependencies нет; catalog/security audit не повторялись.

История: 25 октября 2026, S17. **344 TS / 267 Core / 15 MCP, 0 failed**, C# typed v2/inspection fixtures и Zod, strict frontend/native Release 0 warnings. Development/packaged smoke ok=true: 3 consent forms, decline/cancel/retry, selected extruder, config/installed difference, 5 operator forms и прежние geometry/MCP/CLI/export/cancel/retry. Только loopback, total UDP1/HTTP6. 1173 package hashes проверены. [S17](SPRINT-17.md), [policy](EQUIPMENT-INSPECTION.md), [машинный отчёт](../artifacts/sprint-17-verification.json). Catalog/security audit не повторялся.

История: 25 октября 2026, спринт 16. **315 TS / 249 Core / 15 MCP, 0 failed**. C# review fixture/Zod, strict frontend и .NET Release 0 warnings. Development и packaged smoke ok=true: 5 native forms, acknowledgement/cancel/partial/withdraw/network denial, прежние 3D/MCP/CLI/export/cancel/retry. Только own loopback, 0 новых HTTP от review, без LAN и принтера. 1173 package hashes проверены. [S16](SPRINT-16.md), [review policy](EQUIPMENT-REVIEW.md), [машинная сводка](../artifacts/sprint-16-verification.json). Catalog suite/security audit заново не выполнялись.

История: 25 октября 2026, спринт 15. **291 TS tests / 228 Core / 15 MCP, 0 failed**, C# fixture/Zod, strict TypeScript/Vite и .NET Release 0 warnings. Development и packaged smoke ok=true; паспорт/источник/5 layouts, прежние 3D/MCP/CLI/export/cancel/retry сохранены. Только own loopback, без LAN/принтера. 1173 package hashes проверены. [Подробности S15](SPRINT-15.md), [facts policy](EQUIPMENT-FACTS.md), [машинная сводка](../artifacts/sprint-15-verification.json). Catalog suite/security audit в этом спринте не повторялись. Ниже сохранена история.

Актуализировано 24 октября 2026 (МСК), Windows, Node 20.18.0 / npm 10.8.2, .NET SDK 10.0.201.

## Спринт 14 — bounded mDNS discovery

259 TS (15 файлов), 205 Core + 15 MCP, 0 failed; C# mDNS fixture/Zod согласованы, typecheck/Vite/.NET Release прошли, .NET без предупреждений. 4000 random/mutational DNS samples и all-prefix truncation включены в Core checks. Packaged smoke ok=true: loopback UDP → dedup → native adoption → fixed HTTP → network revocation; прежние orientation и настоящие MCP/CLI/export/cancel/retry сохранены. 1173 hashes (268 662 105 байт) проверены. [Приёмка](SPRINT-14.md), [машинный отчёт](../artifacts/sprint-14-verification.json). Real multicast/LAN/hardware/firewall/TLS/чистая offline-поставка не испытывались; dependencies не менялись, catalog suite/security audit не повторялись.

## Спринт 13 — network scope workflow

230 TS (13 файлов), 185 Core + 15 MCP checks, 0 failed; C# discovery fixtures/Zod согласованы, typecheck/Vite/.NET Release прошли, .NET без предупреждений. Packaged smoke ok=true: explicit-IP UI, 3 собственных loopback HTTP requests, отзыв/notice/cancel/retry, focus trap, native picker с синтетическим inventory и 5 размеров/масштабов панели. Прежние orientation и настоящие MCP/CLI/export/cancel/retry сохранены. 1173 hashes (268 506 654 байта) проверены. [Приёмка](SPRINT-13.md), [машинный отчёт](../artifacts/sprint-13-verification.json). LAN/физическое оборудование/TLS certificates/чистая offline-установка не испытывались; новых зависимостей нет, catalog suite и vulnerability audit не повторялись.

## Спринт 12 — desktop orientation

196 TS (11 файлов), 170 Core + 15 MCP checks, 0 failed. C# fixtures и строгий Zod согласованы, typecheck/Vite/.NET Release успешны, .NET без предупреждений. Packaged smoke ok=true: 7 runs/5 completions, preview/apply/new STL/section/stale/demo/reference denial и прежние настоящие MCP → CLI/export/cancel/retry. Все 1173 hash-listed файла (268 379 777 байт) проверены. [Приёмка](SPRINT-12.md), [машинный отчёт](../artifacts/sprint-12-verification.json). Новых зависимостей нет; catalog suite и vulnerability audit заново не выполнялись. Hardware/clean offline installation не проверялись.

## Спринт 11 — дизайн и демонстрация

168 TS, 160 Core + 15 MCP прошли; final packaged smoke ok=true, 1173 hashes проверены. Исправлена race позднего успеха MCP при закрытии; MCP suite дополнительно трижды прошла. 14 PNG настоящего окна сохранены. [Приёмка](SPRINT-11.md).

## Спринт 10 — bounded probes и axis placement

168 TS (9 файлов), 160 Core + 15 MCP — 0 failed; typecheck/Vite и .NET Release builds успешны, .NET без предупреждений. C# contract probe сохраняет прежние 13 событий/equipment и новый placement fixture. Реальные HTTP tests только на собственных loopback fixtures, без LAN/принтеров. Новый UI/window/package smoke не выполнялся, последний принятый комплект — sprint 9. Каталог/dependencies не менялись, catalog suite и security audit не повторялись. [Приёмка](SPRINT-10.md), [summary artifact](../artifacts/sprint-10-verification.json).

## Спринт 9 — registry и 3D-сечение

157 TS, 137 Core + 15 MCP, 10 catalog checks прошли; builds и contract probe успешны. Финальный packaged window smoke ok=true: сечение/worker/clipping, пять размеров/масштабов, MCP/reference CLI/export/cancel/retry. Все 1173 hash-listed файла комплекта проверены. [Полная приёмка и ограничения](SPRINT-09.md), [машинный отчёт](../artifacts/sprint-9-packaged-smoke.json). Первая sandbox-попытка не завершила запуск WebView2; повтор вне песочницы успешен без изменения CSP/authority. Нового hardware/installer/security certification нет.

## Спринт 8 — equipment foundation и исследовательский каталог

- `npm test`: **127 passed**, 6 файлов; `npm run typecheck` и production Vite build пройдены. Core.Tests: **123 passed**, включая 19 equipment checks; Mcp.Tests: **15 passed**, итого **138 native**, 0 failed. .NET Desktop/Core/WorkerGate/Mcp/Tests Release: 0 ошибок/предупреждений.
- `verify:contracts`: прежние 13 C# event variants + новые equipment intent/observation/route/4 decisions, сериализованные C# и принимаемые строгими Zod schemas. Прежние 11 bridge commands и событийный pipeline не расширялись.
- `equipment:test`: **10 passed**. Offline snapshot reproduces: **453 модельных записи / 71 vendor bundle / 73 raw files**, 1 726 582 байта, normalized SHA-256 `277fe83d29e53a2855f238e6e834aaa8e1db1ca6f29f33b167d043aeba7d963c`. Source commit/license/raw digests и отдельный lock сохранены. Непустых model bundles 70; количества references не означают число уникальных материалов/поддержанных принтеров.
- Preflight проверен на freshness/future/TTL, units/identity/config/material/nozzle/state, неподдержанную технологию/форму стола, route qualification/binding и malformed IDs/числа/квоты. Unknown не подменяется default, stale не даёт доказанного текущего mismatch. Report всегда canStartPrint=false и сохраняет profile hash/engine version. Сценарии синтетические; registry/discovery/реальных driver пока нет.
- Новые модули не подключались к UI/MCP/bridge; нового packaged exe и оконного smoke в этом спринте нет. Последняя принятая оконная сборка — sprint 7. Runtime не использует research snapshot. Реальный принтер/порты/локальная сеть не опрашивались. Внешняя сеть использовалась только для исследования первичных документов и подготовки pinned GitHub snapshot.
- Версии npm/NuGet dependencies не менялись; добавлены только scripts. Vulnerability audit не повторялся. Условия публичного распространения нового каталога ещё не приняты; source LICENSE сохранён. Общий процент расширенного продукта не рассчитан. [EQUIPMENT.md](EQUIPMENT.md), [SPRINT-08.md](SPRINT-08.md), [точка продолжения](../checkpoints/2026-10-24-sprint-8-equipment-foundation/RESUME.md).
- [Машинная сводка](../artifacts/sprint-8-equipment-verification.json) фиксирует проверенные counts и отдельно отсутствие UI/discovery/hardware integration в этом спринте.

## Спринт 7 — встроенный MCP и настоящий CLI

- `npm test`: **106 passed**, 5 файлов. Core.Tests: **104 passed**, Mcp.Tests: **15 passed**, 0 failed; всего **119 native checks**. `verify:contracts`: 13 C# event variants, C#/Zod согласованы. TS/Vite/.NET Release: 0 ошибок/предупреждений. Новые MCP tests проверяют SDK negotiation/discovery, framing/квоты/закрытие/backpressure, ownership/порядок/replay, progress, cancel до Dispose, late result/redaction и совместное ожидание cleanup.
- [sprint-7-desktop-smoke.json](../artifacts/sprint-7-desktop-smoke.json): **ok=true из release/ARIA-Additive-sprint-7/Aria.Additive.Desktop.exe**. 6 runs / 4 completions; настоящий MCP/PrusaSlicer 2.9.6, host export, stale/revoke, фактический CLI PID 11092 и его отмена, успешный retry; прежние geometry/catalog/units/compatibility/demo queue сохранены.
- MCP protocol **2025-11-25**; sessions=3, initialized=3, discoveries=3, successfulTools=8, progressNotifications=13, cancellationNotifications=2, activeSessions=0. Это встроенный SDK client/server по private RAM streams, без внешнего HTTP/stdio endpoint. Ollama/LLM не подключён.
- Synthetic host export **2 629 690 байт**, engine **4 868,6556 мс**, SHA-256 `dd16bf7ac8b9519900fc1ff3458ced55d58bbfd72287f84290ee4b8ce39432b5`; хеш файла повторно совпал с receipt. Purpose=reference-only. Native SaveFileDialog не автоматизировался: проверена кнопка и тот же host exporter напрямую.
- Все **1171 package hashes** совпали; **268 104 712 байт**, extras нет. UI assets совпадают с dist. Сохранены приёмка вкладок/клавиатуры/3D-режимов и пять размеров/масштабов без горизонтальных выходов проверяемых элементов. Осмотрены снимки параметров/G-кода. .NET Desktop/WebView2 runtime по-прежнему должны быть установлены. Smoke вне агентской песочницы, защитные проверки сохранены.
- Четыре новых NuGet package ZIP сверены по SHA-512 и pinned версиям. Штатный `dotnet list ... --vulnerable` завершился ошибкой Windows TLS credentials; он не засчитан как пройденный. Отдельная HTTPS-сверка официальных NuGet VulnerabilityInfo base/update **2026-10-23T02:27:39.455Z** не обнаружила advisory records для этих четырёх пакетов. [JSON](../artifacts/sprint-7-mcp-dependency-audit.json). TLS validation не отключалась; отсутствие записей не доказывает отсутствие уязвимостей. npm-зависимости не менялись.
- Готовность **около 55%, +4 п. п.**: MCP/AI 0→4 за принятый MCP; остальные блоки без прироста. [SPRINT-07.md](SPRINT-07.md), [MCP.md](MCP.md), [PROGRESS.md](PROGRESS.md), [точка продолжения](../checkpoints/2026-10-23-sprint-7-complete/RESUME.md). Ниже сохранены исторические результаты предыдущих спринтов.
- Проверены 102 локальные ссылки в 20 актуальных Markdown-документах; ошибок нет. Сумма фиксированных весов 100, зачтено 55. Package index совпадает с подготовленным host UI и содержит CSP. Донорские папки не менялись; Git commit не создавался.

## Спринт 6 — выбранный интерфейс в desktop

- `npm test`: **106 passed**, 5 файлов; **104 native checks passed**, 13 C# event variants. TS/Vite и .NET Release: 0 ошибок/предупреждений. Новых зависимостей нет; vulnerability audit не повторялся.
- [sprint-6-desktop-smoke.json](../artifacts/sprint-6-desktop-smoke.json): **ok=true из release/ARIA-Additive-sprint-6/Aria.Additive.Desktop.exe**. 6 runs / 4 completions, прежний geometry/catalog/units/compatibility/stale/demo queue и настоящий reference CLI/export/cancel/retry сохранены. Наблюдался target PID 4532; его отмена и успешный retry подтверждены.
- Приняты новые нижние вкладки, стрелки/Home/End/Tab-модель навигации (автопроверка ArrowRight с переходом focus), solid/wire/points. Пять сочетаний WPF size / WebView ZoomFactor без горизонтальных выходов проверяемых контролов/значений и без общего horizontal overflow; canvas имеет ненулевой размер. Точные CSS-размеры и devicePixelRatio есть в JSON. Системный DPI отдельно не переключался; это не полная DPI/accessibility-приёмка.
- Последний synthetic export **2 629 690 байт, 5 356,9959 мс**, SHA-256 `8d890e91d5b215b28ce5e614262858ba122b5b1afbbda9eebc93500ecbabf1ca`, совпадает с host receipt. Native SaveFileDialog не проходил интерактивный smoke: использован тот же host exporter напрямую. Reference-only и запрет физической печати сохранены.
- Все **1164 hashes** комплекта совпали; **266 000 075 байт**, лишних файлов нет. Assets совпадают с dist; index соответствует подготовленному host UI с CSP. Устаревшие hashed UI bundles не входят в новый комплект. Smoke вне агентской песочницы с сохранением защитных проверок. Снимки параметров/G-code/points и размеров сохранены в artifacts.
- Готовность **около 51%, +1 п. п.** за desktop UX/приёмку 13→14. MCP/AI, реальные профили, production queue и ИБ-блок не получили новых баллов. [SPRINT-06.md](SPRINT-06.md), [DESIGN.md](DESIGN.md), [PROGRESS.md](PROGRESS.md).

## Спринт 5 — desktop reference CLI и host export

- `npm test`: **106 passed** в 5 файлах. `node scripts/desktop.mjs test`: **104 native checks passed, 0 failed**. `npm run verify:contracts`: **13 C# event variants**, включая новый slice.created; C#/Zod согласованы. `npm run desktop:build`: TS/Vite и Desktop/Core/WorkerGate/Tests Release без ошибок/предупреждений. npm/NuGet dependencies не менялись, vulnerability audit не повторялся.
- Новые проверки: cross-mode/forged/missing artifact, receipt против RAM store, model/run/profile/hash/revision/parameter binding, обязательный reference artifact до terminal, coalesced invalidations, отсутствие runtime без mock fallback, cancel после candidate и после success, server stale/atomic commit, сохранение существующего файла при отмене, запрет renderer paths/bytes и bridge physical-start/queue commands.
- [sprint-5-desktop-smoke.json](../artifacts/sprint-5-desktop-smoke.json): **ok=true из release/ARIA-Additive-sprint-5/Aria.Additive.Desktop.exe**. 6 запусков / 4 завершения: прежние geometry/catalog/units/compatibility/stale/demo cancellation/queue и real reference slicing/export. Наблюдался фактический процесс PrusaSlicer из этой папки (PID 17696); он отменён, результат недоступен, повторный запуск успешен. При изменении требований UI export disabled и host authority отозвана.
- Synthetic host export: **2 629 690 байт**, последний engine **4 893,94 мс**, SHA-256 `b1e809620ddb99e4ace3a6942886ad0c8c688a43df6d8aed6ebdc965876652f1`. Экспортированный artifacts/sprint-5-desktop-smoke.gcode совпал с receipt; purpose=reference-only. Сохраняется собственной host service по IDs/revision, не из renderer bytes. Native SaveFileDialog реализован; smoke проверял кнопку и вызывал тот же exporter напрямую, не автоматизировал взаимодействие человека с диалогом.
- Все **1164 package hashes** совпали, лишних файлов нет; сумма размеров hash-listed файлов **265 986 809 байт**. Включены проверенные PrusaSlicer/reference/worker. Установленные .NET Desktop/WebView2 runtimes по-прежнему обязательны. Development и packaged smoke выполнены разрешённым запуском вне агентской песочницы; sandbox/проверки origin/сертификатов не отключались.
- Осмотрены screenshots карточки G-кода и результата: artifacts/sprint-5-desktop-smoke.png / sprint-5-desktop-smoke-result.png. Экспорт активен, reference queue button disabled, параметры/границы режима видны. Исторический development smoke сохранён отдельно. Source checkpoint: [RESUME.md](../checkpoints/2026-10-23-sprint-5-complete/RESUME.md), архив/SHA рядом.
- Проверены 53 локальные ссылки в 15 Markdown-документах и сумма фиксированных весов: 100 / зачтено 50. SHA-256 экспортированного packaged G-кода повторно совпал с receipt. Донорские папки и зависимости не менялись; Git commit не создавался.

Готовность по прежним весам — **около 50%, +7 п. п.**. Настоящий CLI принят только для pinned public synthetic STL/reference FFF; остальные модели не допущены. Нет промышленного профиля/5D/оборудования/MCP/Ollama/production queue. Нет полного OS sandbox/egress deny/hard disk quota/RAM filesystem/secure erase/чистой offline-установки и проверки всех диалогов/DPI. Renderer JSON-report и native import path сохраняют прежние ограничения. Реальная CLI cancellation принята; timeout/error/flood fault injection именно в PrusaSlicer ещё впереди. [SPRINT-05.md](SPRINT-05.md), [PROGRESS.md](PROGRESS.md).

## Спринт 4 — настоящий PrusaSlicer на синтетике

- `npm run slicer:prepare`: официальный portable ZIP 2.9.6, 106 598 059 байт, SHA-256 `5aaf22e42f95accecfa122d23a835911f289ecc2ff606db3e83d637ddcc0a209`. Проверены 1 119 файлов по pinned manifest `cc6c7dbde778c83babe27a261c23b6a0438e84a8473230f5f34299ce10aa92e0`. Установщик не запускался. Флаги подтверждены собственным `--help` закреплённого binary.
- `npm run slicer:benchmark`: настоящий ReferenceSliceEngine/WorkerGate/Job Object и PrusaSlicer, exit=0. [sprint-4-slicer-benchmark.json](../artifacts/sprint-4-slicer-benchmark.json): ok=true, simulated=false, purpose=reference-only, **2 629 690 байт, 90 519 команд, 89 863 движения, maxZ=30 мм, 3 516 мс**. Output SHA-256 `9d55c022d354f0e6d8b46dc0fcfdc4a6b2791b505e735b6bb419e854708d6ae2`; model/profile hashes и IDs в JSON. StagedFilesRemoved=true; synthetic export artifacts/sprint-4-reference.gcode сохранён явно.
- `npm test`: **85 passed**, 4 файла; `npm run verify:contracts`: 12 C# events + обновлённый SliceArtifact fixture с обязательными modelSha256/purpose, принимается Zod, неверный purpose/отсутствующие hashes/пути отклоняются. Схема mock result прежняя.
- `npm run desktop:test`: **89 native checks passed, 0 failed**. Новые grammar/моды/бюджеты/координаты/температуры/финальное выключение, RAM copies/ownership/quota/replay, foreign/nonreference model/profile/manifest guards. Существующие runner deadline/output/tree-kill проверки также прошли. В самом настоящем PrusaSlicer timeout/cancel/flood отдельно не инжектировались.
- `npm run desktop:build`: TS strict/Vite и Desktop/WorkerGate/Core.Tests Release — 0 ошибок и предупреждений. Ошибка нового validator в финальном состоянии нагрева обнаружена тестами и исправлена; после неё повторены native tests и настоящий CLI benchmark.
- Новый development-комплект release/ARIA-Additive-sprint-4; предыдущие сохранены. [sprint-4-desktop-smoke.json](../artifacts/sprint-4-desktop-smoke.json): ok=true из упакованного WPF exe, WebGL/bridge/serverGeometry/catalog/units/compatibility/stale/cancel/demo queue; 3 host runs, 2 completions, runtime 155.0.4283.62. PNG рядом. Desktop smoke по-прежнему проверяет demo slicing; настоящий CLI принят отдельным benchmark.
- Все **42 release hashes** совпали, лишних файлов нет; SHA-256 экспортированного G-кода совпал с receipt. Проверены 43 локальные ссылки в 14 Markdown-документах, ошибок нет. LF reference manifest/INI подтверждён git check-attr. Актуальный source checkpoint: [RESUME.md](../checkpoints/2026-10-23-sprint-4-complete/RESUME.md), ZIP/SHA-256 рядом; vendor/cache/runtime/build outputs исключены.
- ACL job-папки заблокировалась в агентской песочнице; benchmark выполнен разрешённым запуском вне неё с сохранением всех проверок. WebView2 smoke также вне неё. Никаких отключений sandbox WebView2/проверок origin/сертификатов не делалось.

Ограничения: только pinned public synthetic STL/reference FFF. Нет оборудования/5D/production queue/Ollama/MCP, desktop real slice пока не подключён. ACL текущего пользователя и Job Object не равны restricted identity/egress deny/hard disk quota; stage и export — обычный диск, не RAM-only/secure erase. Дистрибутив UI не включает PrusaSlicer/веса/runtimes. Зависимости не менялись; vulnerability audit не повторялся. Подробности: [SPRINT-04.md](SPRINT-04.md), [PROGRESS.md](PROGRESS.md).

## Спринт 3 — каталог и политика профилей

- `npm run build`: TypeScript strict и production Vite build пройдены. `npm test`: **84 теста в 4 файлах**, все прошли. Проверены catalog refs/counts/types/duplicates, profile/model/hash/source/version/parameter binding, units/compatibility и stale. Fake-timer проверки покрывают timeout до acceptance, поздний cancel, early return, observer TTL/capacity/dispose.
- `node scripts/desktop.mjs test`: **76 native-проверок**, все прошли; Desktop/WorkerGate/Core.Tests Release build — 0 ошибок и предупреждений. Добавлены manifest/profile tamper, JSON budgets/schema, safe INI даже с matching hash, root/UNC/ADS/reparse, units, build volume, geometry policy, deep copies и подделка geometry/profile/результата. Отрицательная проверка symbolic directory реально выполнялась, без пропуска.
- `node scripts/verify-contracts.mjs`: 12 вариантов событий C# serialize/deserialize; geometry/profile и отдельный catalogSnapshot принимаются текущими Zod-схемами.
- `artifacts/sprint-3-desktop-smoke.json`: **ok=true** из `release/ARIA-Additive-sprint-3/Aria.Additive.Desktop.exe`. Подтверждены nativeWindow, WebGL, bridge, serverGeometry, verifiedCatalog, unitsConfirmation, compatibilityGuard, stale, cancellation и queue; 3 запуска, 2 успешных завершения. PNG сохранён рядом, осмотрен: checkbox масштаба и учебный профиль PLA/FDM-02 показаны.
- Проверен SHA-256 всех **42 файлов** нового development-комплекта; лишних файлов относительно manifest нет. Manifest каталога совпал с source trust anchor. LF для catalog JSON/INI подтверждён `git check-attr`. Проверка локальных ссылок 10 основных Markdown-документов не нашла ошибок.
- Донорские папки не менялись; зависимости не менялись. npm/NuGet vulnerability audit повторно в этом спринте не выполнялся.

Профили только учебные, четыре INI-поля не являются полным профилем принтера. Self-intersections/vertex-manifold/координаты станка/G-код и физическое оборудование не проверены. Настоящие CLI, Ollama/MCP, production queue, полный offline runtime и OS sandbox остаются впереди. Экспорт renderer JSON не является host-аудитом; ограничения native import path описаны в ARCHITECTURE.md.

## Спринт 2 — серверная геометрия

- `npm test`: 28 TypeScript-тестов. Добавлены geometry DTO, C# fixture с 11 вариантами событий, привязка geometry к modelId/SHA-256, stale/foreign report и запрет ложного self-intersection/watertight claim.
- Core.Tests: 49 native-проверок. Новый managed STL parser проверен на binary/ASCII, binary header solid, malformed length/count, empty/oversize, NaN/Infinity, culture-invariant numbers, BOM/NUL/длинных tokens/names, degenerate/duplicate triangles, открытых/nonmanifold/winding рёбрах, signed zero, пересекающихся оболочках и vertex-touching shells. Независимые snapshots, hash/ownership, отмена чтения и required geometry event также проверены.
- Результат native-проверок: 49 passed, 0 failed; сборки Release с TreatWarningsAsErrors: 0 ошибок и предупреждений.
- `artifacts/sprint-2-desktop-smoke.json` и PNG: настоящий упакованный WPF `.exe`, WebGL/STL → host validator → geometry.analyzed → карточка отчёта, затем stale, отмена и демо-очередь. `serverGeometry=true`, 3 запуска, 2 успешных завершения. Внешние AI/CLI в сценарии не участвуют.
- Новый development-комплект: `release/ARIA-Additive-sprint-2`. Предыдущий комплект первого спринта сохранён.
- После исправления demo seam итоговый desktop smoke повторно пройден именно из новой упакованной сборки. SHA-256 совпали для всех 34 файлов; лишних файлов относительно манифеста нет, в 9 Markdown-документах не найдено битых локальных ссылок.
- Тестовая деталь выявила 18 открытых рёбер по точным координатам на seam вращения. Исправлен только генератор синтетического demo STL: последний меридиан использует те же координаты, что первый. Regression требует closed edge graph, 0 boundary/nonmanifold/winding; пользовательские модели не изменяются.
- Проверка отмены детерминированная до обработки и во время чтения; отдельный timing-тест прерывания посреди CPU parse не заявляется.

Валидатор не создаёт временный STL и не использует native parser. HasSelfIntersections остаётся null; closed edge graph не подтверждает watertight/vertex-manifold/printability. Единицы assumed-mm требуют подтверждения перед реальным CLI. Material/slice и очередь по-прежнему демонстрационные.

## Desktop и сложное ядро — предыдущий спринт

- WPF net10.0-windows, WorkerGate и Core собираются в Release с TreatWarningsAsErrors: 0 ошибок и предупреждений.
- `npm test`: 20 TypeScript-тестов, включая bridge correlation, timeout, cancel-before-acceptance, sequence gaps, overflow и обязательное итоговое событие.
- `npm run desktop:test`: 20 native-проверок: origin/DTO/replay/ownership, порядок и terminal при backpressure, ошибочный pipeline/артефакт, argv, изменённый gate DLL, блокировка записи в проверенный файл, output cap, deadline и завершение настоящего дочернего процесса.
- `artifacts/desktop-smoke.json`: настоящий WPF/WebView2 прогон на синтетике — nativeWindow, WebGL/STL, bridge, два завершённых host-запуска, отмена, stale guard и демо-очередь. Runtime стенда: 155.0.4283.62. PNG сохранён рядом.
- `artifacts/release-smoke.json`: тот же сценарий пройден именно из `release/ARIA-Additive/Aria.Additive.Desktop.exe`. SHA-256 проверены для всех 34 файлов development-комплекта; локальные Markdown-ссылки проверены без ошибок. Проверка целостности не является проверкой подписи издателя.
- В агентской песочнице WebView2 создавался, но не завершал навигацию. Прогон выполнен с разрешённым запуском вне песочницы без отключения security-проверок WebView2. Найден и исправлен повторный Close во время WPF Closing.
- Ранняя проверка дерева процессов выявила гонку чтения тестового PID-файла до завершения записи. Fixture исправлен на atomic publish; проверяется окончательный выход потомка.

Development-комплект требует установленных .NET 10 Desktop Runtime x64 и WebView2 Runtime; self-contained/offline-поставка не подготовлена. Native-диалоги импорта/сохранения реализованы, но их интерактивный ручной прогон и чистая установка без SDK не выполнены. Полная OS sandbox, реальные профили/PrusaSlicer, G-код, MCP/AI и физические принтеры не проверялись. NuGet vulnerability audit для offline native restore отключён и не выдаётся за выполненную проверку.

## Автоматические проверки

| Проверка | Результат |
| --- | --- |
| npm run typecheck | Пройдено: TypeScript strict, включая worker и тесты |
| npm run build | Пройдено: production dist, локальные assets и отдельный STL worker |
| npm run verify:contracts | Пройдено: C# compile с TreatWarningsAsErrors, serialize/deserialize 13 вариантов событий; generation production fixtures |
| npm test | Пройдено: 127 тестов |
| native/Core.Tests | Пройдено: 123 проверки |
| native/Mcp.Tests | Пройдено: 15 проверок; всего 138 native |
| npm run equipment:test / equipment:verify | Пройдено: 10 проверок и воспроизводимый offline metadata snapshot |
| Новые NuGet packages | 4 ZIP hashes совпали; отдельная сверка NuGet advisory records описана в спринте 7, native audit TLS error не засчитан |
| npm audit | Исторический результат первого спринта: 0 известных уязвимостей; в спринте 7 npm-зависимости не менялись, аудит не повторялся |
| npm audit --omit=dev | Исторический результат первого спринта: 0 известных runtime-уязвимостей |
| HTTP preview | 200 от http://127.0.0.1:5174/ |
| git diff по папкам донора | Нет изменений в AI-SUPPORTER-BACKEND / AI-SUPPORTER-FRONTEND |

Тесты покрывают: успешный порядок инструментов и профиль PETG; material_error; slice_timeout; отмену до ожидания и внутри ожидания; фильтрацию дублей/чужих runId/старых revision; C# event fixtures → Zod; C# real artifact/queue DTO → Zod; нормальный binary STL; переполнение/усечение счётчика и пустой файл; NaN; строгий ASCII и отсутствующую вершину.

## Браузерная проверка production-сборки

- Локальный STL отображается, bounds 72 × 72 × 30 мм, 1728 треугольников.
- Успешная цепочка трёх инструментов показывает 0,20 мм, 30%, PETG 240/80 °C; PLA 210/60 °C.
- Добавление в демо-очередь создаёт одну запись и блокирует повторное добавление того же артефакта.
- Изменение материала помечает прежний результат как устаревший и блокирует экспорт/добавление.
- Немедленная отмена отображает «Отменено» и оставляет результат недоступным.
- Ошибка материала и таймаут слайсинга отображаются в соответствующем инструменте; артефакт для очереди отсутствует.
- Проверен интерфейс в доступной области браузера шириной 862 px: входы и просмотрщик в двух колонках, чат ниже. Полноценный прогон на физических мобильных устройствах не выполнялся.

## Границы проверки

Desktop-оболочка реализована; её проверки описаны выше. Браузерные результаты относятся к первоначальному renderer-прототипу. Оставшиеся критерии offline-поставки перечислены в [PLAN.md](../PLAN.md).

Бэкенд донора, Ollama и физические принтеры не запускались. Настоящий PrusaSlicer принят на synthetic-only benchmark и внутри packaged desktop; в спринте 7 reference-инструменты прошли через встроенный MCP SDK. Полная топология STL, дефекты на фото и технологическая пригодность не реализованы. Температура/скорость/кинематика оборудования не подтверждены. Параметры reference фиксированы; параметры mock — учебная константа.

Физическое отключение интернета, packet trace, пентест, fuzzing native parsers, проверка pagefile/dumps/cache на целевом стенде и соответствие регуляторным требованиям не проводились. Статический код прототипа не обращается к внешним AI/CDN и не использует persistent browser storage; это не доказывает отсутствие следов данных на диске ОС.

Краткий ручной маршрут и оставшаяся подготовка offline-стенда — в SPRINT.md. Архитектурные требования к промышленному контуру — в ARCHITECTURE.md.
