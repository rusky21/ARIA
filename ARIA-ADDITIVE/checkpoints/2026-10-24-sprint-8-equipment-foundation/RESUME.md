# Продолжение после спринта 8

24 октября 2026. Активная цель пользователя — самостоятельный продукт для других пользователей с установщиком/поддержкой и портфолио-кейсом. Нужны разные модели/технологии, автоматическое обнаружение, выбор оборудования под деталь и настройка точной конфигурации, с объяснением несовместимости. Личный принтер должен определяться будущим сканером; модель заранее не получена. Хакатон/48 часов больше не цель.

**Общий процент и прирост расширенного продукта не рассчитаны.** Исторические 55% после спринта 7 относятся к меньшему MVP, не переносить их в текущие итоги. Перед новой шкалой зафиксировать v1 и матрицу аппаратной поддержки. [PLAN](../../PLAN.md), [PROGRESS](../../docs/PROGRESS.md), [SPRINT-08](../../docs/SPRINT-08.md), [EQUIPMENT](../../docs/EQUIPMENT.md), [GEMINI_HANDOFF](../../docs/GEMINI_HANDOFF.md).

## Что сделано

Исследованы первичные документы Orca/Prusa/Cura, OctoPrint/Moonraker и EOS. Подготовлен source snapshot OrcaSlicer commit a26501c0ed65b3a6546228ce5ab46cf962da00e9: 453 модельных записи в 71 vendor bundle, 70 с непустыми моделями; 72 JSON index + LICENSE.txt = 73 raw файла / 1 726 582 байта. Это не количество принятых аппаратных интеграций, вариантов сопла или уникальных материалов.

scripts/equipment-catalog.mjs: developer capture из pinned GitHub source отдельно от runtime; bounded HTTPS/read/JSON/path policy, стабильные source record IDs, manifest и source lock. Исходные JSON indexes не исполняются; referenced machine/filament/process files, scripts, expressions и bed assets не загружались. Normalized technology=unknown, qualification=metadata-only. Capture не перезаписывает snapshot. Offline verify/test не обращаются в сеть.

Research хранится в research/equipment/orca-2026-10-24; не входит runtime catalog/package. Source license AGPL-3.0 сохранён; условия публичного распространения данных вместе с продуктом ещё не приняты. Normalized SHA-256 277fe83d29e53a2855f238e6e834aaa8e1db1ca6f29f33b167d043aeba7d963c; manifest SHA-256 21d2feb081bcfa09fcd1a2661b3f42b494bd79f2142a439d011163c83bae3fa1. reference/equipment-research-lock.json закрепляет digests. .gitattributes сохраняет raw bytes без EOL conversion и normalized JSON в LF.

contracts/EquipmentContracts.cs + src/equipmentContracts.ts: intent, printer observation, preparation route, compatibility report; IPrinterDiscovery/IPrinterDriver/IEquipmentCompatibility. Endpoints/credentials не передаются в DTO. Actual C# fixtures/equipment.json принимаются Zod. Новые поля не добавлялись в bridge: прежние 11 commands/13 UI event variants сохранены.

native/Core/EquipmentCompatibility.cs: pure preflight по host facts, injected TimeProvider и TTL=2 минуты. Проверки units/identity/freshness/firmware/config, common/FFF, прямоугольная рабочая область текущей ориентации без rotation, материалы/сопло/state, route qualification/model/config/material/technology. Report сохраняет profile hash и engine ID/version; canStartPrint всегда false. Unknown/stale не превращать в доказанную текущую невозможность. Other technologies/cylindrical evaluator пока unsupported.

Это не аппаратная authority: caller должен быть будущим host registry. Строка bench-tested из модели/renderer ничего не квалифицирует. Registry/provenance/fingerprint builder/discovery adapters пока отсутствуют. На реальном оборудовании ничего не опрашивалось и не запускалось.

## Приёмка и сборка

127 TS tests, 123 Core checks (19 новых), 15 MCP checks, 10 Node catalog checks — все прошли, 0 failed. 13 прежних C# event variants + новые equipment fixture types проверены C#/Zod. Typecheck/Vite build и .NET Desktop/Core/WorkerGate/Mcp/Tests Release без ошибок/предупреждений. Dependencies не менялись; vulnerability audit не повторялся.

Новые модули пока не подключены к UI/bridge/MCP. Нового packaged exe или свежего оконного smoke в спринте 8 нет. Последняя принятая оконная сборка — release/ARIA-Additive-sprint-7/Aria.Additive.Desktop.exe; MCP/reference CLI/export/cancel/retry приняты в прошлом спринте. Рабочие .NET build outputs обновлены и проверены unit suites. Не объявлять физическую поддержку 453 моделей на основании этого спринта.

## Следующая работа

Host registry с own IDs, evidence provenance, config fingerprint builder и version binding → read-only adapters с разрешёнными scopes/probes/deadline/auth → UI оборудования/каталога → нормализованные полные реальные профили и маршруты → контролируемый Ollama/queue/approval/driver. Не считать hostname/server version точной идентификацией принтера. Не угадывать материал/сопло из defaults и не исполнять произвольные profile scripts/expressions.

Сохранить engine/coordinator/bridge/MCP и synthetic guard. Основная reference-печать всё ещё разрешена только на public synthetic flange и fixed reference FFF; физический старт закрыт. Нет нового install/update/support lifecycle, полной topology/vision, промышленного sandbox/egress/storage/offline acceptance. Stage/export/WebView2 остаются disk-backed; RAM MCP не гарантирует RAM-only системы.

## Восстановление

Рядом source-sprint-8-checkpoint.zip и .zip.sha256; все записи сверяются с исходниками. Исключаются vendor/cache/runtime/releases/bin/obj/node_modules, предыдущие ZIP, stage и G-code файлы. Снимок research с upstream license включён как исходные исследовательские данные; desktop package — отдельно.

npm ci → npm run slicer:prepare → npm run mcp:prepare → npm run verify:contracts → npm run desktop:build → npm run desktop:test; отдельно npm test и npm run equipment:test/equipment:verify. Первичная подготовка требует официальных dependencies либо заранее проверенного cache/feed; runtime их не скачивает. Для offline research verification достаточно сохранённого snapshot/lock, перезапуск capture не требуется.

Donor AI-SUPPORTER-* не менялся. Git commit не создавался; ARIA-ADDITIVE остаётся untracked в root repository. Новые пользовательские чаты/автоматизации не создавались; subagents в спринте 8 не запускались.
