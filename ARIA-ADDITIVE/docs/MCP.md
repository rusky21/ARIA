# Встроенный MCP — принятый объём спринта 7

23 октября 2026. Reference-маршрут desktop использует официальный `ModelContextProtocol.Core` **1.4.1** и протокол **2025-11-25**. Client и server находятся внутри процесса host и обмениваются настоящими JSON-RPC сообщениями через два ограниченных RAM-потока. Это рабочая интеграция протокола с существующими сервисами. Внешние HTTP/stdio endpoints, отдельный backend-процесс и подключение стороннего MCP-клиента не реализованы.

Версия SDK закреплена, её актуальность относительно всех новых релизов не заявляется. Основание: [NuGet 1.4.1](https://www.nuget.org/packages/ModelContextProtocol.Core/1.4.1), [исходники SDK v1.4.1](https://github.com/modelcontextprotocol/csharp-sdk/tree/v1.4.1), спецификации [transport](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), [lifecycle](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle) и [tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools).

## Где проходит граница доверия

```mermaid
flowchart LR
    UI[React / DesktopAdapter] --> Bridge[Native bridge / RunCoordinator]
    Bridge --> Pipeline[ReferenceRunPipeline]
    Pipeline --> Client[MCP client]
    Client <-->|Private bounded RAM streams| Server[MCP server]
    Server --> Policy[ReferenceToolSession / host policy]
    Policy --> Geometry[Owned geometry]
    Policy --> Catalog[Verified reference catalog]
    Policy --> Engine[ReferenceSliceEngine / WorkerGate / PrusaSlicer]
    Engine --> Store[RAM artifact / host export]
```

MCP не добавляет renderer полномочий. Bridge по-прежнему имеет 11 разрешённых команд; пути, произвольные инструменты, CLI flags и физический старт через него недоступны. Прикладные события UI и MCP JSON-RPC — отдельные протоколы. 13 вариантов событий C#/TypeScript сохранены.

`ReferenceMcpSessions` создаёт новый сеанс для каждого принятого RunRequest. Авторитетная `ReferenceToolSession` получает request, SessionModels, каталог, внутренний путь профиля и delegate engine от host. В аргументах MCP только `runId`, `modelId`, `revision`; server независимо проверяет точное совпадение всех трёх с привязанным запуском. Лишние поля и неверные типы отклоняются до вызова authority. `additionalProperties: false` в JSON Schema дополняет эту проверку, но не заменяет её.

## Три инструмента

| Инструмент | Источник результата | Ограничения |
| --- | --- | --- |
| analyze_geometry | Отчёт managed validator из owned SessionModels | Не принимает STL/path или отчёт клиента |
| resolve_material | ProfileCatalog по host request и owned geometry | Подтверждение мм и совместимость; параметры учебные |
| slice_engine | ReferenceSliceEngine → настоящий PrusaSlicer 2.9.6 | Только pinned встроенная втулка и фиксированный FFF-профиль |

Порядок задаёт authority: analyze → resolve → slice. Повтор, перестановка и параллельное выполнение отклоняются. Начатая операция при ошибке или отмене расходует сеанс: повтор возможен отдельным запуском. Перед slice профиль заново разрешается по owned geometry. Клиент не может изменить material/printer/units, подложить прежний profile result или передать путь профиля.

Возвращаются `structuredContent` и текстовое JSON-представление. Client строго десериализует DTO с required constructor parameters, запретом лишних полей и глубиной 16. Host provenance/revision guards проверяют итог независимо от MCP. Ошибки политик имеют ограниченные коды; неожиданные исключения не раскрывают пути, stdout и stack trace.

## Лимиты транспорта и времени

| Ограничение | Значение |
| --- | --- |
| JSON frame до завершающего LF | 64 КиБ |
| Байты за сеанс, на каждое направление | 512 КиБ |
| Frames за сеанс, на каждое направление | 64 |
| Очередь на направление | 8 frames, backpressure |
| Глубина JSON | 16 |
| Initialize / analyze / resolve | 5 с |
| Вызов slice | 85 с; внешний RunCoordinator — 90 с |
| Отправка explicit cancel notification | Отдельный бюджет 2 с |

`BoundedMcpStream` проверяет frame до передачи в SDK: UTF-8/JSON object, запрет batch и повторяющихся имён полей на всех уровнях, лимиты незавершённой строки/сеанса. Ошибка или закрытие будит ожидающие read/write. Owned byte buffers очищаются после чтения/при закрытии. Это не secure erase всех копий: строки SDK/managed heap, pagefile и дампы требуют отдельной политики рабочего места.

Client/server используют NullLoggerFactory; диагностика — только RAM-счётчики сеансов, discovery, инструментов и уведомлений. Payload на диск не логируется этим модулем. Слайсер, export staging и профиль WebView2 по-прежнему используют диск; гарантия RAM-only всего приложения не заявляется.

## Progress, отмена и cleanup

Slice сообщает ограниченные стадии прогресса; это этапы подготовки/исполнения, не точный процент внутренней работы PrusaSlicer. SDK отправляет `notifications/progress` с progressToken; значения монотонны, total=100, сообщение не длиннее 240 символов. Client сверяет типы/границы. Спецификация: [progress](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/progress).

У каждого tools/call собственный request ID. При отмене wrapper ожидает отправку `notifications/cancelled` с независимым бюджетом до разборки транспорта. SDK также может отправить уведомление, поэтому два уведомления на одну отмену допустимы; они не означают два запуска. Handler объединяет токены MCP, run lifetime и shutdown. Спецификация: [cancellation](https://modelcontextprotocol.io/specification/2025-11-25/basic/utilities/cancellation).

Все вызовы DisposeAsync ожидают одну общую задачу. Закрытие запрещает новые authority-вызовы и ждёт завершения текущего handler/cleanup, даже если инструмент задержал обработку отмены. Внутреннего таймера, который преждевременно объявляет сеанс свободным, нет; внешний coordinator сохраняет свои бюджеты run/shutdown. Это fail-closed поведение: зависший некорректный инструмент может удержать busy, но не освободить полномочия для параллельного запуска. Для настоящего CLI сохранены Job Object и завершение дерева процессов.

## Сборка и проверка

`npm run mcp:prepare` готовит четыре pinned NuGet-пакета по SHA-512 ZIP из reference/mcp-packages.json. Hash ZIP не следует приравнивать к нормализованному NuGet contentHash в lockfile. Runtime ничего не скачивает; source checkpoint не содержит prepared feed. `npm run desktop:build` использует locked restore; `npm run desktop:test` запускает Core.Tests и Mcp.Tests.

15 MCP-проверок покрывают framing/квоты/backpressure/закрытие, SDK negotiation/discovery, ownership и лишние поля, progress до завершения, доставку cancel до Dispose, отсутствие позднего success, redaction, общий Dispose task, порядок/replay и повторную host-проверку профиля. Fake authority используется для управляемых отказов; настоящий PrusaSlicer принят отдельно внутри packaged desktop smoke. Фактические результаты: [SPRINT-07.md](SPRINT-07.md), [VERIFICATION.md](VERIFICATION.md).

## Следующий стык: локальный AI

Сегодня инструменты вызывает детерминированный ReferenceRunPipeline. Ollama и разбор требований не подключены; фото не анализируются. Будущий planner может предложить только ограниченный план, а server policy останется владельцем IDs, порядка и допустимых параметров. Недостаточные инженерные данные должны приводить к уточнению, отсутствие локальной модели — к явной недоступности AI и сохранению ручного маршрута. Облачный fallback и автоматическое скачивание весов не добавлять. Внешний MCP transport, если потребуется, проектировать отдельно с аутентификацией и новой моделью угроз.
