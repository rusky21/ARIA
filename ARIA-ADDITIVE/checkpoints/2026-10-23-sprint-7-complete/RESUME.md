# Продолжение после спринта 7

23 октября 2026. **MVP около 55%, +4 п. п. от 51%.** Фиксированные веса сохранены: MCP/AI 0→4 из 10 за настоящий MCP; desktop 14, геометрия 7, профили 4, слайсинг 17, очередь 1, ИБ 8 без изменений. Спринт завершён. [План](../../PLAN.md), [SPRINT-07](../../docs/SPRINT-07.md), [MCP](../../docs/MCP.md), [PROGRESS](../../docs/PROGRESS.md), [GEMINI_HANDOFF](../../docs/GEMINI_HANDOFF.md).

## Принятый комплект

`release/ARIA-Additive-sprint-7/Aria.Additive.Desktop.exe`, вся папка целиком. 1171 hash-listed файл, 268 104 712 байт, все SHA-256 совпали, extras нет. Нужны установленные .NET 10 Desktop Runtime x64 и WebView2 Runtime; SDK/Node/внешний браузер пользователю не нужны. Portable PrusaSlicer 2.9.6/reference/WorkerGate/MCP SDK включены. Старые release-папки сохранены.

Запуск в UI: выбрать «MCP → CLI · учебная деталь», открыть встроенную втулку кнопкой «Демо» на карточке модели, подтвердить мм, «Подготовить», затем «Сохранить G-код». Слайсинг reference разрешён только для pinned synthetic flange и фиксированного FFF-профиля. Физическая печать и reference enqueue закрыты. В браузерном renderer native MCP/CLI отсутствуют; там остаётся явно обозначенный mock.

## Реализация

Core содержит IReferenceToolSession/IReferenceToolSessionFactory и авторитетную ReferenceToolSession с порядком analyze → resolve → slice, запретом replay и host-only профилем. ReferenceRunPipeline использует фабрику; desktop подставляет ReferenceMcpSessions. Непосредственный Core fallback нужен старым тестам/benchmark и не выдаётся за MCP-маршрут desktop.

native/Mcp использует ModelContextProtocol.Core 1.4.1, protocol 2025-11-25. На каждый run — SDK client/server, initialize/initialized, tools/list и три tools/call, structuredContent, настоящие progress/cancel notifications. Два private RAM streams: 64 КиБ/frame, 512 КиБ и 64 frames на направление/сеанс, очередь 8, depth 16, проверка JSON/UTF-8/duplicates до SDK. NullLogger, RAM counters, redaction, exact runId/modelId/revision; paths/flags/material/printer/units из MCP не принимаются. Внешнего HTTP/stdio endpoint нет.

Cancel отправляется с конкретным RPC ID и отдельным бюджетом 2 с. Повторные DisposeAsync ждут одну задачу; closing/idle синхронизированы, authority cleanup ожидается до освобождения сеанса. Не возвращать внутренний таймер, позволяющий объявить busy завершённым до остановки инструмента. Внешний RunCoordinator/WorkerGate сохраняют свои бюджеты. При ревью этот стык исправлен и покрыт проверкой задержанной отмены.

DTO/13 UI events/11 bridge commands не изменены. Прежние guards provenance/revision/export/Job Object сохранены. UI спринта 6 по трём последним референсам сохранён, уточнены MCP/CLI/без AI подписи. Донорские папки AI-SUPPORTER-* не менялись.

## Доказательства

106 TS / 104 Core + 15 MCP = 119 native checks / 13 C# event variants, все прошли. TS/Vite/.NET Release без ошибок/предупреждений. Финальный [packaged smoke](../../artifacts/sprint-7-desktop-smoke.json) ok=true: 6 runs / 4 completions; geometry/catalog/units/compatibility/stale/demo queue и настоящий reference slice/export/cancel/retry.

MCP sessions=3, initialized=3, discoveries=3, successfulTools=8, progress=13, cancellation notifications=2, activeSessions=0. Дублирование cancel от SDK/wrapper не означает два действия. Наблюдался фактический PrusaSlicer PID 11092: отменён, следующий run успешен. Последний G-код 2 629 690 байт, engine 4 868,6556 мс, SHA-256 `dd16bf7ac8b9519900fc1ff3458ced55d58bbfd72287f84290ee4b8ce39432b5`; экспортированный файл совпал с receipt.

Пять прежних сочетаний размеров/масштаба, keyboard tabs и solid/wire/points прошли; осмотрены parameters/result PNG. Native SaveFileDialog автоматически не управлялся: проверены кнопка и тот же host exporter напрямую. Smoke выполнялся разрешённо вне агентской песочницы с сохранением защитных проверок.

Все четыре MCP package ZIP совпали с pinned SHA-512 и версиями lockfile. `dotnet ... --vulnerable` не прошёл из-за Windows TLS credentials. Вместо него отдельная официальная NuGet VulnerabilityInfo HTTPS-сверка 2026-10-23T02:27:39.455Z не нашла записей для этих четырёх пакетов. Это не полный vulnerability audit и не гарантия отсутствия уязвимостей. [JSON](../../artifacts/sprint-7-mcp-dependency-audit.json).

## Следующий спринт

Контролируемый локальный Ollama adapter/planner для разбора требований и объяснений. Сначала DTO/bounded schema/deadline/cancel и честный unavailable; модель не выдаёт host IDs, paths/flags и полномочия. Tool arguments собирает host, вызовы проходят существующую authority/policy. Детерминированный reference-маршрут сохраняется; cloud fallback/скачивание весов в runtime запрещены. Затем реальные допущенные профили и очередь/approval/idempotency/driver. Не переписывать coordinator/engine/bridge/MCP, не снимать synthetic guard.

Нет локального AI/vision, промышленных моделей/5D/оборудования, production queue, полного OS restricted identity/egress deny/hard disk quota/RAM filesystem/secure erase/clean offline installation. CLI staging/export и WebView2 disk-backed; RAM transport MCP не даёт RAM-only всему приложению. Ручные диалоги и полная accessibility/DPI-матрица впереди. Регламент и список неизвестных по оборудованию — в JURY_QA.md.

## Восстановление исходников

Рядом сохранены `source-sprint-7-checkpoint.zip` и `.zip.sha256`. Архив сверяется с текущими исходниками по каждой записи; ZIP не включает vendor/cache/runtime/releases/bin/obj/node_modules, прежние ZIP, stage-файлы и G-коды. JSON/PNG содержат только синтетические тестовые данные. Это source checkpoint; готовый desktop комплект хранится отдельно.

Для пересборки на разрешённом стенде: npm ci → npm run slicer:prepare → npm run mcp:prepare → npm run desktop:build → npm run desktop:test. Первичная подготовка требует официальных пакетов/архива или их заранее проверенного локального кэша; locked restore не заменяет перенос dependency feed для offline. WebView2 SDK feed также готовится desktop-скриптом. Runtime и веса локального AI не входят в source ZIP.

Git commit не создавался, ARIA-ADDITIVE остаётся untracked в root Git. Другой пользовательский чат/автоматизация в этом спринте не создавались. Чат подготовки к жюри прежний: 01a16570-e004-7031-9a59-42da5b3711da; его исходные Q&A гипотетические.
