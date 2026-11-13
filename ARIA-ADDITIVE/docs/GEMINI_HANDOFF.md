# Передача реализации Gemini после сложного ядра

S18 принят: [native one-shot API key](EQUIPMENT-CREDENTIALS.md), 349 TS / 283 Core / 15 MCP и финальный accepted desktop smoke. Нельзя добавлять key/password/headers/allowInsecure в DTO/React/MCP, сохранять ключ между запросами, использовать его для scans/redirects или обходить сертификат. PasswordBox → host-owned disposable reservation → фиксированный GET; real target только HTTPS. Scope/generation/UTC/monotonic/busy/one-shot guards сохраняются. Нет доказанного total memory erase; HTTP API требует managed header string. Далее реальные adapters/identity/profile/registry binding и аппаратная приёмка; общая оценка остаётся около 36%. Предыдущие указания S17 ниже — история; credential pilot S18 заменяет только их пункт «credentials впереди».

S17 принят: [Klipper inspection](EQUIPMENT-INSPECTION.md), passport v2/eight fields, 344 TS / 267 Core / 15 MCP и packaged smoke. Не смешивать v1/v2 assets и configured/installed nozzle; не копировать config автоматически в operator confirmation. Новый reader использует общий PrinterJsonReader, closed endpoints, native consent и one-shot IDs/generation/cancel/terminal seal. Raw settings/macros не передавать AI/renderer и не исполнять. Далее реальные adapters/стенд/credentials и qualified identity/registry/route binding.

S16 принят: [native review](EQUIPMENT-REVIEW.md), 315 TS / 249 Core / 15 MCP и packaged smoke. Не переносить форму в WebView2, не передавать values/ack/source/kind в bridge и не ослаблять exact-generation/network/deadline guard. OperatorSource жёстко задан host, только nozzle/material, partial updates не освежают другие поля. Renderer отображает результат, qualified route/start остаются закрыты. Дальше — реальные adapters/стенд/credentials и registry binding.

S15 принят: [EquipmentFactStore/DTO/UI policy](EQUIPMENT-FACTS.md), 291 TS / 228 Core / 15 MCP и packaged smoke. Не переписывать факты/TTL/merge authority, не путать Klipper host software с MCU firmware, не превращать reported/reference в physical identity. Bridge поддерживает equipment.passport(scopeId,targetId) и native equipment.review(scopeId,targetId,expectedGeneration); запись evidence/source/qualified route из renderer запрещена. Legacy registry ещё не подключён к candidate facts. Дальше — host-owned physical adapters, расширение review и registry/route binding; рутинные UI-задачи отдавать отдельно по закреплённым DTO.

Дата: 25 октября 2026, после спринта 17. После отдельного вопроса пользователя принят новый приблизительный ориентир расширенного продукта около 36% (25–40%), без формальной взвешенной шкалы; прежние 55% относятся к меньшему историческому MVP. Текущий обзор: [PROJECT-SUMMARY-SPRINT-17.md](PROJECT-SUMMARY-SPRINT-17.md). Прочитать [PLAN.md](../PLAN.md), [EQUIPMENT.md](EQUIPMENT.md), [SPRINT-08.md](SPRINT-08.md), [ARCHITECTURE.md](ARCHITECTURE.md), [MCP.md](MCP.md), [DESIGN.md](DESIGN.md) и [GEMINI_PLAYBOOK.md](GEMINI_PLAYBOOK.md). Не пересоздавать desktop, MCP или готовый pipeline.

Сложное ядро спринта 9 уже реализовано: native/Core/EquipmentRegistry.cs (host IDs, canonical fingerprint, snapshot evidence, revision/generation, assessment revocation) и worker 3D-сечения с clipping/camera fit. Прочитать [SPRINT-09.md](SPRINT-09.md) и [GEOMETRY-SECTION.md](GEOMETRY-SECTION.md). Не переписывать эти алгоритмы UI-моками. Реестр пока не подключён к UI/bridge; маршруты не квалифицирует, Evaluate использует route=null.

Спринт 10 реализовал LocalPrinterProber и AxisPlacementPlanner. Прочитать [SPRINT-10.md](SPRINT-10.md), [DISCOVERY.md](DISCOVERY.md), [AXIS-PLACEMENT.md](AXIS-PLACEMENT.md). Prober не выдаёт PrinterObservation и не пишет в registry. Planner не применяет transform. contracts/PlacementContracts.cs и src/placementContracts.ts проверены типизированным C# fixture и native algorithm tests.

Следующий сложный пакет: qualified physical-fact adapters, расширение native review, credentials, registry/route binding и испытания; затем USB/расширение технологий. Пoфактный store/TTL/merge и read-only passport UI приняты в S15; нужна квалификация реальных источников, а не повторная реализация ядра. Первый bounded mDNS resolver и monotonic expiry сетевых областей уже приняты в S14. Native NIC/explicit-IP scope workflow уже принят в S13. Простые задачи Gemini: UI service candidates/placement reports по утверждённым DTO и будущим bridge messages. Не добавлять произвольный URL/матрицу/путь в bridge, не превращать auth-required или server version в подтверждённую модель, не снимать synthetic guard. Учесть normalized source AABB vs центрированный viewer frame перед preview. Evidence enum остаётся host-only, credentials не передаются renderer/AI.

Контракты equipment, текущий bridge/MCP и synthetic engine guard сохранять. SectionResult.status=closed не означает printable; UI сечения не должен разрешать slice/export/queue. Не создавать caps/fill/toolpaths поверх неоднозначного сечения без отдельной приёмки.

Research catalog: 453 metadata-only записи из pinned Orca indexes; скрипт equipment-catalog.mjs выполняет подготовку отдельно от runtime, offline-verify и 10 тестов доступны через npm run equipment:verify/equipment:test. Не подключать research snapshot к исполнительному каталогу, не скачивать/исполнять referenced scripts/settings и не снимать synthetic guard. Для runtime-каталога и публичной поставки нужна отдельная приёмка данных и условий распространения. Common/FFF preflight имеет 19 native tests; canStartPrint=false неизменен. C# equipment fixtures принимаются Zod. Общее текущее число: 259 TS, 205 Core + 15 MCP checks; прежние 10 catalog checks не повторялись в спринте 10. Новые зависимости не добавлялись.

Спринт 11: финальная тема только тёмная, graphite/orange/ice-blue; файл вынесен под холст. Сохранить новую композицию и native --demo, не возвращать зелёный HUD или промежуточную светлую тему. Исправлена race позднего успеха MCP при Dispose: _closing проверяется под тем же lock, что и success counter. [SPRINT-11.md](SPRINT-11.md), [DESIGN.md](DESIGN.md).

Спринт 12 принят: ModelPlacementWorkspace и model.placement/model.rotate; UI/preview/apply работают. Прочитать [MODEL-ORIENTATION.md](MODEL-ORIENTATION.md) и [SPRINT-12.md](SPRINT-12.md). Не переписывать поворот в renderer и не принимать матрицу/путь/bytes от UI. Preview не меняет модель; apply создаёт проверенную STL и отзывает прежний результат. Исходный zero/ASCII double сохраняются. Настоящий CLI по-прежнему принимает только исходный builtin hash. Принятый комплект — sprint-12-accepted; 196 TS / 170 Core / 15 MCP и packaged smoke прошли. Не заменять реальную authority моками.

Спринт 13: NetworkScopeAuthority/DiscoveryWorkspace/WindowsNetworkInventory, native scope picker и EquipmentPanel работают. Прочитать [DISCOVERY-WORKFLOW.md](DISCOVERY-WORKFLOW.md) и [SPRINT-13.md](SPRINT-13.md). Не переносить поля NIC/IP/URL/port/headers/credentials/fixture в renderer payload: configure/state пустые, scan только scopeId/scanId, cancel только scanId. Network change отзывает scope; strict notice инициирует обновление UI, без постоянного polling. Scope не выдаёт физическую identity и не пишет в registry. В штатном запуске нет fixtures/автосканирования; smoke создаёт только собственный loopback server. 230 TS / 185 Core / 15 MCP, packaged smoke и 1173 hashes прошли. Оценка примерно 32%, +1 п. п.; новая сборка sprint-13.

Спринт 14: BoundedDns/MdnsBrowseEngine/MdnsUdpChannel/MdnsWorkspace + native network picker и UI работают. [MDNS.md](MDNS.md), [SPRINT-14.md](SPRINT-14.md). Не заменять DNS parser/TTL/chain policy моком, не передавать адрес/порт/TXT из renderer. Новые mdns.configure/state пустые; browse/cancel/adopt — только IDs. TXT/имена не экспортируются, source=A и sender cohorts обязательны. Legacy mode/IPv4/two service types не равны полной поддержке Bonjour или всех принтеров. 259 TS / 205 Core / 15 MCP, full packaged smoke и hashes прошли. Принятый комплект sprint-14, оценка около 33%.

## Что уже реализовано

| Компонент | Граница ответственности |
| --- | --- |
| native/Desktop | WPF/.NET 10, локальный WebView2, CSP, ограничение навигации/разрешений, native import/save |
| BridgeProtocol | Origin allowlist, строгие DTO, запрет дубликатов полей, лимиты и список команд |
| DesktopBridge | Корреляция requestId, защита от повторных запросов, forwarding событий; нет универсального filesystem/process API |
| SessionModels | Серверные modelId, SHA-256, RAM-квота, дедупликация; очистка byte buffers при закрытии |
| StlModelValidator | Managed binary/ASCII parser без записи STL на диск; потоковый лимит, грани, bounds, exact-coordinate edge topology и честные unknown statuses |
| ProfileCatalog / DemoProfileCatalog | Pinned manifest, strict numeric INI, compatibility/units/size policy и immutable snapshot; данные только учебные |
| RunCoordinator | Владение моделью, запрет параллельного запуска/replay, deadline, sequence и гарантированный terminal вне заполненного канала |
| PipelineEventGuard | Порядок инструментов, ограничения событий/текста, привязка результата к modelId/revision/material/printer |
| IRunPipeline / DemoRunPipeline / ReferenceRunPipeline | Общий контракт; отдельные demo-симуляция и настоящая reference-цепочка через MCP/CLI |
| src/desktopBridge.ts | Runtime validation, RPC correlation, bounded queue, проверка sequence, отмена после acceptance |
| ContainedProcessRunner / WindowsJob | Доверенный gate включается в Job Object до передачи команды; deadline, output/memory/process-count limits, завершение дерева |
| ProgramLease | Проверка хешей и удержание файлов gate bundle открытыми без write/delete sharing до завершения запуска |
| IReferenceToolSession / ReferenceToolSession | Host-owned authority одного запуска; owned geometry/profile, строгий порядок analyze → resolve → slice и повторная проверка профиля перед CLI |
| native/Mcp / ReferenceMcpSessions | Официальные McpClient/McpServer 1.4.1, протокол 2025-11-25, три инструмента и приватный RAM transport с квотами, progress/cancel и lifecycle cleanup |

Приняты ReferenceProfileCatalog/ReferenceRunPipeline/ReferenceDesktopRuntime/ReferenceArtifactExporter: настоящий reference CLI/export из desktop. Есть slice.created и host store binding, revision revocation и atomic export. Спринт 7 проводит этот маршрут через реальный MCP: initialize/initialized, tools/list, tools/call, notifications/progress и notifications/cancelled. Приняты 106 TS, 104 Core и 15 MCP проверок; пакет release/ARIA-Additive-sprint-7 проверен настоящим PrusaSlicer 2.9.6, export/stale denial, отменой наблюдаемого CLI PID и retry. Native SaveFileDialog автоматически не управлялся. Demo отдельно; LLM, production queue, реальные профили/модели и полный sandbox впереди. [SPRINT-07.md](SPRINT-07.md).

## Не нарушать при следующих изменениях

Спринт 6 перенёс выбранный интерфейс в App.tsx/Viewer.tsx/styles.css: холст с карточкой модели, правый инспектор, нижние параметры/G-code/demo queue, реальные modes solid/wire/points и клавиатурные вкладки. Спринт 7 сохранил композицию и подключил reference-маршрут к MCP; подписи явно сообщают «без AI». Спринт 8 добавил отдельные equipment-модули, без UI/bridge-интеграции. Сохранить композицию и guards. При обновлении UI desktop.mjs очищает только проверенный build ui output, чтобы не поставлять старые hashed bundles. В последней оконной приёмке спринта 7 проверены 5 сочетаний размеров/масштаба WebView2 и packaged CLI/export/cancel/retry. Приоритет теперь — equipment registry/discovery/UI; контролируемый Ollama и production queue следуют после появления подтверждённых фактов оборудования.

- Не добавлять bridge-команды shell, exec, read_path, write_path или произвольный URL.
- Не передавать native пути в React и не принимать их от LLM/renderer. UI передаёт ID, подтверждённый host.
- Не переносить sequence и terminal-логику в pipeline. Реализовать IRunPipeline; RunCoordinator оставлять владельцем lifecycle.
- Не заменять bounded channel на unbounded и не включать DropWrite для terminal/команд.
- Не превращать simulated=true в false у демо-результата. Реальный артефакт требует согласованного TS/C# расширения event schema и guard.
- Не запускать PrusaSlicer до назначения gate в Job Object; не менять ArgumentList на shell/строку Arguments.
- Не вычислять «доверенные» хеши из произвольных файлов на старте вместо чтения утверждённого манифеста. Хеш — контроль целостности, не подпись доверенного издателя.
- Не хранить prompts, фото, STL или raw CLI output в обычных логах. Тестовые artifacts содержат только синтетику.
- Не обходить ReferenceToolSession прямым доступом планировщика к engine/catalog; не принимать materialId/printerId/units/profile/paths/flags из MCP tool arguments. Текущие arguments содержат ровно host-bound runId/modelId/revision.
- Не расширять transport до TCP/HTTP/stdio или публичного endpoint без отдельной политики transport/auth/lifecycle. Текущий private stream не требует сетевых credentials; это не multi-user сервер.
- Не освобождать active run/session до завершения authority и cleanup. Повторные DisposeAsync ждут один task; отмена должна доходить по конкретному RPC requestId и run lifetime.

## Пакет 1. Настоящая валидация STL — база реализована

Не переписывать StlModelValidator и SessionModels. IModelValidator принимает modelId и поток, возвращает ValidatedModel/GeometryReport без файлового пути. SessionModels хранит собственные bytes, выдаёт защитные копии, hash вычисляется по собственной копии. Desktop импорт проходит validator до передачи renderer; analyze_geometry выдаёт отчёт с привязкой modelId/hash.

Реализованы binary/ASCII, checked размер, finite/magnitude limits, bounds, degenerate/duplicate rejection и exact-coordinate edge counts. Открытость/nonmanifold/winding дают предупреждения при импорте и блокируют выбор профиля. Единицы assumed-mm требуют UnitsConfirmed; размеры проверяются по учебному каталогу. Watertight/HasSelfIntersections nullable: неизвестность не превращать в false. Реальный CLI требует дополнительных согласованных проверок. Не выполнять молчаливые weld/repair. Materialization принадлежит ISliceEngine с защищённой рабочей областью.

## Пакет 2. Каталог — механизм реализован, реальные данные впереди

Не переписывать ProfileCatalog. Реализованы pinned trust anchor, ID/version/SHA-256/source, разрешённые сочетания, UnitsConfirmed и проверка размеров по осям, read-only catalog.list. Root/paths определяет сервер; UI получает metadata. INI допускает ровно четыре числовых поля, запрещая hooks/sections/unknown keys даже с корректным hash. Все текущие данные учебные.

Получить у команды реальные параметры оборудования, полный профиль/кинематику и источник доверия. Четыре demo INI-поля не являются полным утверждённым профилем. Расширять whitelist/manifest управляемым изменением с ревью и проверками, не принимать произвольный vendor INI. Unit confirmation не заменяет approval на печать. Hash проверки сохранять; LF закреплён в .gitattributes.

## Пакет 3. Доведение reference ISliceEngine до допуска

Не писать движок заново: ReferenceSliceEngine уже проверяет pinned bundle/profile/model, stage/ACL, ArgumentList/datadir, exit/size/grammar/hashes, cleanup и RAM store. Он намеренно разрешает только synthetic model/hash и reference-fff profile; не снимать guard до restricted identity/egress/protected storage и согласованного оборудования. Получить полный утверждённый профиль/кинематику, расширять policy/dialect управляемо. Не заменять manifest hashes вычислением из текущих файлов.

SliceArtifact C#/Zod уже требует modelSha256 и purpose=reference-only. Для нового допуска проектировать явную provenance/purpose policy и реальные pipeline events; не превращать simulated RunResult в настоящий одним флагом. Потребитель очереди обязан отвергать reference-only независимо от текста UI.

VerifiedProgram для gate берётся из доверенного build manifest. Пример вычисления manifest в Core.Tests допустим только для синтетического теста, не для доверия production-компоненту. Для target slicer отдельно проверить и удерживать доверенные файлы; один gate hash не удостоверяет слайсер.

До допуска промышленных моделей: restricted worker identity, сетевой запрет и защищённая рабочая область; ACL synthetic job уже реализована. Job Object контролирует ресурсы/дерево, но не запрещает CLI читать пользовательские файлы или обращаться в сеть. Не заявлять полную изоляцию без этих мер.

Приняты настоящий CLI desktop smoke, наблюдаемый target PID/cancel/retry, argv/tree-kill/deadline/output cap runner, profile/manifest guards и ограниченный Г-код. Остаются реальные CLI timeout/error/flood injection, OS/storage/egress tests и equipment profile. 2.9.6 flags сверены с --help; benchmark сохранён.

## Пакет 4. Локальный MCP и контролируемый AI стык

MCP-часть реализована. Не пересоздавать IRunPipeline, IReferenceToolSession/IReferenceToolSessionFactory, ReferenceToolSession или native/Mcp. ModelContextProtocol.Core закреплён на 1.4.1 в project/lockfiles и подготовительном манифесте; протокол 2025-11-25. ReferenceMcpSessions создаёт McpClient/McpServer на один запуск, проверяет согласование версии и точный список analyze_geometry/resolve_material/slice_engine. Transport — два bounded RAM stream, без HTTP/stdio endpoint. Реальные уведомления progress/cancel проверены, ошибки редактируются, SDK logging отключено. Полная граница и лимиты: [MCP.md](MCP.md).

Следующая задача для Gemini — небольшой Ollama adapter и ограниченный planner, не переписывание MCP. Сначала зафиксировать DTO запроса/ответа planner и bounded JSON schema; идентичность run/model/revision выдаёт host. Модель может предлагать только известный tool name и объяснение по проверенным данным. Все tool calls проходят существующую host policy и строгую последовательность; аргументы конструирует host. Требования технолога и текст ответа модели не дают права менять профиль, units, hardware, путь или CLI flags. Не выдавать LLM произвольную цепочку tools и не строить «оптимальные» параметры без каталога/инженерных ограничений.

Адрес Ollama задаёт host allowlist; не превращать URL из модели/renderer в configurable endpoint. Нужны общий deadline, ограничение размера request/response, отмена, проверенная локальная модель и явный unavailable при её отсутствии. Runtime не скачивает веса и не переключается в облако. Детерминированный reference-маршрут без LLM должен оставаться доступным. Отдельный backend/WS добавлять только через узкий host adapter с аутентификацией и контролем lifecycle; credentials сервиса в renderer не передавать.

Не ослаблять существующие MCP quotas: JSON frame 64 КиБ/depth 16, очередь 8, не более 512 КиБ/64 кадров на направление сеанса; initialize 5 с, analyze/resolve 5 с, slice 85 с при внешнем run deadline 90 с. Не логировать payload. Сохранить отказ на extra arguments, чужие IDs/revision, неправильный порядок/replay, отмену и поздний результат. RAM buffers MCP не устраняют disk-backed CLI staging/WebView2 или системные pagefile/dumps.

Приёмка AI-части: при доступной локальной модели UI → host → bounded planner → существующие MCP tools → проверенный reference артефакт; при недоступной модели — честный статус и сохранённый детерминированный маршрут. Проверить неизвестный tool/лишние поля/prompt injection, oversized или malformed ответ, отмену и timeout. Сохранить единственный terminal, отсутствие пригодного результата после ошибки и запрет reference-only для очереди. Производственная очередь/реальное оборудование в этот пакет не входят.

## Пакет 5. Очередь и тестовый printer driver

Реализовать IPrinterQueue с ownership, artifact SHA binding, idempotencyKey и approvalId. Начать с явно тестового driver. Физический старт — отдельное право/действие. Согласовать durability: RAM-only очередь теряется при перезапуске.

Приёмка: повтор enqueue не создаёт второй job, другой payload с прежним ключом даёт conflict, stale/foreign artifact отклоняется, сбой драйвера не превращается в успех.

## Пакет 6. Дистрибутив и дополнительные функции

Собрать self-contained Windows x64, включить проверенный Fixed Version WebView2, слайсер/профили/согласованные веса, лицензии/SBOM/манифест, инструкцию офлайн-обновления. Текущий development-комплект требует уже установленных .NET Desktop и WebView2 runtime.

Затем — health, bounded telemetry и снимок разрешённой камеры. Голос/RTSP/vision не должны задерживать реальный маршрут. Макет не представлять как аттестованную промышленную систему.

## Проверки перед передачей пакета

```powershell
npm run typecheck
npm test
npm run verify:contracts
npm run mcp:prepare
npm run desktop:build
npm run desktop:test
npm run desktop:smoke
```

`mcp:prepare` — операция подготовки в разрешённой зоне разработки: проверяет SHA-512 четырёх закреплённых NuGet package ZIP и при отсутствии загружает их из официального NuGet в локальный feed. Подготовленный feed позволяет locked restore; приложение при запуске пакеты не скачивает. После восстановления исходников из checkpoint исключённые caches/feed нужно подготовить до сборки. Версии не повышать для устранения compiler error без проверки официального API и lockfiles.

Встроенный desktop smoke использует только синтетическую модель и сам закрывает окно. В агентской песочнице WebView2 не завершает навигацию; проверять в обычной Windows-сессии либо через разрешённый запуск вне песочницы. Не отключать sandbox WebView2 и проверки сертификатов ради прохождения теста.

Для каждого пакета: полный patch, список фактически выполненных проверок, ограничения и обновлённый PLAN.md. Не менять донорские папки, версии и DTO без отдельной причины.
