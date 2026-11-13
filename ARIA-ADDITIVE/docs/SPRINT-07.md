# Спринт 7 — настоящий MCP в reference-маршруте

23 октября 2026. Спринт завершён. Готовность MVP **около 55%, +4 п. п.** от 51%. По фиксированной шкале изменился только блок MCP/AI: 0→4 из 10 за работающий протокол и инструменты. Ollama и интеллектуальный выбор параметров ещё не зачтены. [PROGRESS.md](PROGRESS.md).

## Что реализовано

- Отдельный native/Mcp с официальным ModelContextProtocol.Core 1.4.1. Встроенные SDK client/server согласуют протокол 2025-11-25, выполняют initialize/discovery и три инструмента. Транспорт — два ограниченных private RAM stream; внешних HTTP/stdio endpoints нет.
- ReferenceToolSession сохраняет host authority: только owned runId/modelId/revision, порядок analyze_geometry → resolve_material → slice_engine, запрет replay/параллельного вызова, повторная проверка каталога перед slice. Пути/flags/profile/units из MCP не принимаются.
- Bounded framing до SDK: 64 КиБ/frame, 512 КиБ и 64 frames на направление/сеанс, очередь 8, depth 16; отказ по malformed/batch/duplicate fields и backpressure. NullLogger, ограниченные RAM diagnostics и redaction исключений.
- Настоящие progress/cancellation notifications, отдельный бюджет отправки cancel, единый Dispose task и ожидание authority cleanup. Существующие RunCoordinator, WorkerGate, artifact/provenance/export/revision guards сохранены. 13 событий UI и 11 bridge commands не изменены.
- Подготовка четырёх pinned NuGet ZIP по SHA-512, lockfiles, сборка/поставка SDK вместе с desktop. UI уточняет «MCP → CLI» и «без AI»; композиция спринта 6 сохранена.

Подробная схема, ограничения и будущий AI-стык: [MCP.md](MCP.md).

## Приёмка

| Проверка | Результат |
| --- | --- |
| TypeScript | npm test: 106 passed, 5 файлов |
| Native Core | 104 passed, 0 failed |
| Native MCP | 15 passed, 0 failed |
| DTO | 13 C# event variants serialize/deserialize, принимаются Zod |
| Сборка | TS/Vite и .NET Release: 0 ошибок/предупреждений |
| Итоговый packaged smoke | ok=true; 6 runs / 4 completions |
| Комплект | 1171 hash-listed файл, 268 104 712 байт; все hashes совпали, extras нет |

Release: `release/ARIA-Additive-sprint-7/Aria.Additive.Desktop.exe`, переносить всю папку. Установленные .NET 10 Desktop Runtime x64 и WebView2 Runtime обязательны; SDK/Node пользователю не нужны. Portable PrusaSlicer 2.9.6/reference/worker и MCP SDK включены. Полная self-contained/offline-установка ещё не принята.

[Итоговый smoke JSON](../artifacts/sprint-7-desktop-smoke.json) фиксирует три MCP-сеанса: initialize=3, discovery=3, successfulTools=8, progressNotifications=13, cancellationNotifications=2, activeSessions=0 после cleanup. Один reference-run отменён, два завершились успешно; уведомления cancel могут дублироваться без повторного действия. Проверены фактический PrusaSlicer PID 11092, его отмена и успешный retry. Geometry/catalog/units/compatibility/stale/demo queue, запрет reference enqueue и stale export сохранены.

Последний host export: **2 629 690 байт**, engine **4 868,6556 мс**, SHA-256 `dd16bf7ac8b9519900fc1ff3458ced55d58bbfd72287f84290ee4b8ce39432b5`. Model SHA-256 `1f51b10e42b397aa96eb77bb3ed5c99a92cc24df7dfd166d24b27b59df746c86`, profile SHA-256 `df2702c8561cea10674b9a2894b285212c3202dbc0e22a9db4525a9c0bdc67b3`, purpose=reference-only. Экспортированный файл повторно сверен с receipt. Время расчёта зависит от стенда; это не длительность печати.

Пять прежних сочетаний размера WPF/WebView zoom, вкладки/клавиатура/solid-wire-points также прошли. Осмотрены снимки [параметров](../artifacts/sprint-7-desktop-smoke-parameters.png) и [G-кода](../artifacts/sprint-7-desktop-smoke-result.png). Native SaveFileDialog не проверялся человеком в smoke: проверена кнопка и тот же host exporter напрямую. WebView2/ACL smoke выполнен разрешённо вне агентской песочницы; защитные проверки не отключались.

Независимое ревью выявило риск преждевременного завершения Dispose и повторного Dispose. Исправлено ожидание authority и единая задача cleanup; добавлена проверка инструмента, который задерживает отмену. Финальная повторная проверка не выявила существенных проблем в этом стыке; это ограниченное ревью, не полный аудит промышленной системы.

## Новые зависимости

Закреплены ModelContextProtocol.Core 1.4.1, Microsoft.Extensions.AI.Abstractions 10.5.2, Logging.Abstractions/DependencyInjection.Abstractions 10.0.7. Все четыре package ZIP сверены с pinned SHA-512; версии lockfile совпадают. Наличие AI.Abstractions в графе SDK не означает подключение LLM.

Штатный dotnet vulnerability audit не завершился из-за ошибки Windows TLS credentials. Защита TLS не отключалась. Отдельный HTTPS-запрос официальных NuGet VulnerabilityInfo base/update, проверенных **2026-10-23 02:27:39 UTC**, не нашёл записей по четырём новым пакетам. [Результат и URL наборов](../artifacts/sprint-7-mcp-dependency-audit.json). Это ограниченная сверка опубликованных advisory records, а не гарантия отсутствия уязвимостей или успешный native audit. npm-зависимости не менялись.

## Остаток и точка продолжения

Следующий функциональный стык — контролируемый локальный Ollama для требований/объяснений. Затем допущенные реальные профили и очередь/approval/idempotency/driver. Промышленные модели и 5D не поддержаны; ограничение встроенной синтетики не снимать без отдельной приёмки. Фото пока только отображаются.

Нет полного restricted identity/egress deny/hard disk quota/RAM filesystem/secure erase/чистой offline-установки. CLI staging/export/WebView2 disk-backed; MCP RAM transport не превращает всю систему в RAM-only. Физическая печать закрыта. [GEMINI_HANDOFF.md](GEMINI_HANDOFF.md), [контрольная точка](../checkpoints/2026-10-23-sprint-7-complete/RESUME.md).
