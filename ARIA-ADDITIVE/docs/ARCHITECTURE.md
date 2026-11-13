# Промышленная архитектура ARIA Additive

## Сервисы и геометрический planner — спринт 10

LocalPrinterProber читает только фиксированные endpoints из host-approved RFC1918 IPv4 scopes, с прямым IP socket и bounded HTTP/JSON. Результат — service candidate, а не PrinterObservation; registry не обновляется по версии сервиса. Scope enumeration, credentials и physical identity ещё впереди. [DISCOVERY.md](DISCOVERY.md).

AxisPlacementPlanner получает own model geometry и registry snapshot, рассчитывает 24 proper axis rotations и normalized placement по внешним bounds. Report сохраняет hash/config/revision/generation и всегда canStartPrint=false. Выбор/применение transform — будущая отдельная host authority; DTO нельзя вернуть из renderer как разрешённую матрицу. [AXIS-PLACEMENT.md](AXIS-PLACEMENT.md), [SPRINT-10.md](SPRINT-10.md).

## Сложное ядро — спринт 9

EquipmentRegistry — host-only владелец instance IDs, полных snapshots/evidence, config fingerprint v1, revision/generation и assessments. Нет входа для caller-qualified routes: Evaluate использует route=null. Наблюдение/свежесть/intent проверяются повторно; receipt не является разрешением запуска. Реестр не подключён к bridge/MCP/сканеру. Per-fact provenance, защищённое discovery и квалификация маршрутов остаются следующими границами. [EQUIPMENT.md](EQUIPMENT.md).

3D: исходный STL/hash и server geometry не меняются; отдельный worker получает копию нормализованных координат для сечения Z. Renderer связывает результат с моделью/высотой, отменяет устаревший worker, отображает clipping и диагностические линии. Геометрические статусы preview не используются серверной политикой как доказательство printability. [GEOMETRY-SECTION.md](GEOMETRY-SECTION.md), [SPRINT-09.md](SPRINT-09.md).

## Основа универсального оборудования — спринт 8

24 октября 2026. Цель расширена до пользовательского продукта с каталогом, auto-discovery, подбором оборудования и поддержкой. Исторические 55% MVP не являются готовностью этого объёма. Реализованы отдельные EquipmentContracts / equipmentContracts.ts и EquipmentCompatibility: current-orientation common/FFF preflight по host facts, четыре разных решения и постоянный canStartPrint=false. Новые DTO/политика пока не подключены к bridge/MCP/UI.

Equipment intent отделён от физического PrinterObservation и PreparationRoute. Observation хранит host instance/revision, nullable факты, время наблюдения и config fingerprint; route — model/config/material/technology, qualification, profile hash и engine/version. Снимок старше 2 минут/из будущего или неподтверждённая конфигурация не служат доказательством текущей несовместимости. Unknown material/nozzle не подменяется каталогом. Круглые области и другие технологии честно получают отсутствие evaluator. Profile qualification должен подтверждать будущий host route registry; registry наблюдений спринта 9 маршруты ещё не квалифицирует и не заменяет engine/queue authority.

Исследовательский Orca snapshot содержит 453 модельных записи в 71 vendor bundle, source commit/raw hashes/license и отдельный lock. Это metadata-only, technology=unknown, без импортированных settings/наследования/команд. Research отделён от runtime-каталога и desktop package. Source hashes не являются аппаратной квалификацией или подписью производителя. Источники, квоты и границы: [EQUIPMENT.md](EQUIPMENT.md), [SPRINT-08.md](SPRINT-08.md). Реальные discovery/driver и установка пользовательского продукта впереди; остальная архитектура ниже описывает существующее ядро и целевые промышленные меры.

## Настольное приложение

Целевой продукт запускается как Windows desktop `.exe` с собственным окном. Оболочка .NET 10/WPF + WebView2 и DesktopAdapter реализованы; React/Three.js используются как renderer. Общий порядок и оставшиеся критерии: [PLAN.md](../PLAN.md), этап 5.

Production UI загружается из включённой в комплект папки через virtual host mapping с фиксированной origin. DesktopAdapter передаёт узкие типизированные сообщения host; host проверяет origin, schema и квоты. Универсальные filesystem/process host objects не предоставляются. Нативный host управляет lifecycle локальных сервисов; backend и worker не требуют ручного запуска. Внешний браузер, Vite и Node.js не нужны пользователю установленного приложения.

Поставку планировать с проверенным WebView2 Fixed Version Runtime и self-contained .NET host; обновления runtime обслуживать вместе с дистрибутивом. Размещение WebView2 profile/cache подчиняется политике защищённого хранения; использование WebView2 не гарантирует отсутствие записей на диск. Основания: [Microsoft — distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution), [local content](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content), [security](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security).

## Реализованное сложное ядро

Development-host не требует HTTP listener. UI вызывает 11 разрешённых bridge-команд, в том числе reference.status/run.invalidate/artifact.save; общий RunCoordinator выбирает DemoRunPipeline или ReferenceRunPipeline. В спринте 7 reference-маршрут подключён к настоящему MCP client/server внутри host через приватные ограниченные потоки RAM. Отдельный backend, HTTP/stdio endpoint, WS, LLM и multi-user auth не подключены. Host проверяет origin/version/requestId/byte budget/duplicate fields/schema/replay. SessionModels хранит до 8 моделей × 5 МиБ, managed validation до регистрации, hash по собственной копии, одна проверка одновременно и wipe buffers при закрытии. Подробности протокола: [MCP.md](MCP.md).

StlModelValidator читает поток с лимитом 5 МиБ независимо от Length/CanSeek, разбирает binary по checked exact size и ASCII bounded lexer, ограничивает 100 000 треугольниками и 10-секундным deadline. Проверяет finite/abs<=10000 для normals/coordinates, bounds, относительную вырожденность cross² <= maxEdgeSquared² × 1e-24 и orientation-independent duplicate triangles. Топология сопоставляется по точным координатам без сварки: boundary/nonmanifold/winding counts. Открытая оболочка получает Watertight=false; closed edge graph получает null, поскольку vertex-manifold/solid/self-intersection не проверены. Units=assumed-mm требует подтверждения перед production CLI. Валидатор не записывает вход на диск и не вызывает native parser. Это ограниченная геометрическая проверка, не технологический допуск.

geometry.analyzed — типизированное событие с owned modelId и SHA-256. Guard требует его до завершения analyze_geometry и сверяет hash с SessionModels; DesktopAdapter повторно проверяет принадлежность/hash. Результат виден в UI и JSON-отчёте. ValidatedModel больше не содержит InternalPath: materialization для reference CLI выполняет движок отдельно в ACL job-области.

RunCoordinator допускает один активный запуск и до 256 уникальных запусков за сеанс, назначает sequence и 90-секундный deadline. PipelineEventGuard ограничивает порядок инструментов, уникальность toolCallId, числовые диапазоны, объём событий/текста и привязку результата. Nonterminal events используют bounded channel на 32 записи; terminal хранится отдельно и выдаётся после дренирования канала. IRunPipeline — точка расширения для реальных сервисов.

ContainedProcessRunner запускает доверенный WorkerGate, назначает его Windows Job Object и только затем передаёт команду по stdin. Gate использует ProcessStartInfo.ArgumentList; дочерние процессы наследуют Job Object. Реализованы совокупный memory limit, process-count limit, wall-clock timeout, общий byte budget stdout/stderr и kill-on-close. ProgramLease проверяет exe/DLL/config gate bundle и удерживает их без write/delete sharing. По умолчанию: 768 МиБ на job, 4 процесса, 256 КиБ вывода; timeout задаётся сервисом в пределах 10 минут. Проверено на синтетических процессах.

Runner пока не является полной OS sandbox: нет restricted token/AppContainer, изолированной учётной записи и запрета сети. ReferenceSliceEngine проверяет target bundle и фиксированный профиль по pinned hashes, удерживает leases и задаёт ACL синтетической job-папки. Renderer не может вызывать runner. В спринте 5 reference CLI подключён к desktop; demo остаётся отдельным режимом. Хеши development-комплекта не заменяют цифровую подпись. Комплект использует установленные runtime; Fixed Version/self-contained ещё предстоит.

## Принятый synthetic-only CLI маршрут спринта 4

ReferenceSliceEngine : ISliceEngine разрешает только owned bytes учебного flange.stl с фиксированным hash, reference-fff identity и pinned INI. Это отдельная policy, она не расширяет DemoProfileCatalog и не разрешает пользовательские INI/hooks. Slicer ZIP 2.9.6 и manifest 1 119 файлов закреплены; проверка не создаёт ожидаемые hashes из текущей vendor-папки. ProgramLease удерживает bundle и staged inputs без write/delete sharing. Сервер формирует пути/argv, datadir/temp локальны в ACL job-папке, gate запускает CLI после включения в Job Object.

Exit=0, regular output, byte/line/command quotas, ограниченная grammar и стендовые bounds проверяются до публикации. Job-папка удаляется до Add в session ReferenceArtifactStore (4 артефакта/32 МиБ). Метаданные связывают run/model/profile/output/version; C#/Zod SliceArtifact требуют modelSha256 и purpose=reference-only. Производственная очередь этот store не потребляет. В спринте 5 добавлен отдельный slice.created; mock RunResult остаётся simulated=true. Действующий экспорт benchmark содержит только публичную синтетику.

ACL не защищает от другого процесса того же пользователя. Нет hard disk quota, egress deny и полного контроля системных DLL/каталожных race; stage/export остаются disk-backed, wipe SSD не обещается. Поэтому допуск произвольных промышленных моделей закрыт. G-code validator проверяет конкретный reference dialect, а не пригодность реального станка/5D, траекторию столкновений или прочность. Подробности и измерения — [SPRINT-04.md](SPRINT-04.md).

## Desktop reference и экспорт после спринта 5

ReferenceProfileCatalog — отдельная фиксированная policy для синтетики. ReferenceRunPipeline использует прежний coordinator/engine; status сообщает наличие файлов, а engine повторно проверяет hashes перед CLI. slice.created/ReferenceSliceResult — 13-й C#/Zod event type, с model/run/profile/output/version/purpose/revision и точными параметрами. Guard запрещает cross-mode и forged data; coordinator сверяет receipt с собственным RAM store. Настоящий progress передаётся bounded milestones channel, без raw stdout.

Renderer сообщает run.invalidate с возрастающей revision; host отменяет работу, отзывает export authority и очищает старые bytes. Новый запуск/failure/cancel/dispose также отзывают её. Поздний явный cancel после success отзывает результат, нормальное завершение iterator — сохраняет. artifact.save принимает только IDs/revision; host повторно проверяет последнее успешное актуальное reference состояние до и после native SaveFileDialog. Собственные bytes проверяются hash, пишутся в sibling temp/CreateNew, rename выполняется под lock с повторной проверкой revision. При отказе существующий destination сохраняется. Гонки каталогов/злоумышленник того же пользователя полностью не устранены.

Packaged desktop smoke подтвердил настоящее создание/export, stale denial, отмену наблюдаемого PrusaSlicer PID и retry. Dialog interaction человеком автоматически не проверялась; smoke использовал тот же host export service напрямую. Reference не включается в demo queue и не разрешает физический старт; native queue/start commands отсутствуют. Параметры фиксированы, AI не используется. [SPRINT-05.md](SPRINT-05.md).

## Встроенный MCP после спринта 7

ReferenceRunPipeline получает IReferenceToolSession через IReferenceToolSessionFactory. Desktop использует ReferenceMcpSessions: для каждого принятого запуска создаются официальный McpClient и McpServer из закреплённого ModelContextProtocol.Core 1.4.1. Они согласуют протокол 2025-11-25, выполняют initialize/initialized и tools/list, затем tools/call. Передача идёт через два приватных BoundedMcpStream; отдельного процесса сервера, сетевого listener и общедоступного endpoint нет. Это реальный MCP с собственным stream transport; подключение стороннего клиента по HTTP/stdio ещё не реализовано. Основания для выбранного SDK и transport: [NuGet 1.4.1](https://www.nuget.org/packages/ModelContextProtocol.Core/1.4.1), [MCP transports](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports).

Доступны ровно analyze_geometry, resolve_material и slice_engine. Схема каждого принимает только runId/modelId/revision, запрещает дополнительные поля; обработчик повторно сверяет все три значения с захваченным host RunRequest. IReferenceToolSession остаётся границей полномочий: ReferenceToolSession читает owned geometry, разрешает профиль по host materialId/printerId/UnitsConfirmed и перед slice повторяет разрешение по собственному snapshot. Файловый путь профиля задаёт host. Порядок analyze → resolve → slice обязателен, повтор и параллельная операция отклоняются; ошибка или отмена начатой операции расходует сеанс. MCP не ослабляет reference-only ограничения движка и не даёт модели менять paths, flags, INI или параметры оборудования.

Приватный transport ограничивает JSON frame до 64 КиБ, глубину до 16, очередь до 8 кадров, направление сеанса до 512 КиБ и 64 кадров. До передачи SDK проверяются JSON object, UTF-8 и отсутствие повторных полей. Заполнение очереди создаёт backpressure; собственные byte buffers очищаются после чтения/при закрытии. На обеих сторонах используется NullLoggerFactory, диагностируются только счётчики. Это ограничения MCP buffers, а не гарантия RAM-only всего приложения: SDK создаёт managed strings, CLI staging/export и WebView2 остаются disk-backed; pagefile/dumps зависят от политики ОС.

Инициализация ограничена 5 с, analyze/resolve — 5 с на вызов, slice — 85 с; внешний RunCoordinator сохраняет deadline 90 с. Прогресс slice передаётся настоящими notifications/progress с корреляцией progressToken и проверкой диапазона/объёма. Отмена адресует конкретный RPC requestId через notifications/cancelled, дополнительно связана с run lifetime. DisposeAsync возвращает общий task всем вызывающим, закрывает доступ к новым операциям и ждёт завершения authority/cleanup до освобождения активного сеанса. Ошибка отмены или SDK dispose не пропускает очистку; поздний результат после cancel не становится success. Нельзя считать transport cancellation доказательством остановки станка: CLI по-прежнему завершает host Job Object, физический принтер не подключён.

Подтверждены 104 Core, 15 MCP и 106 TypeScript проверок; packaged smoke прошёл через три MCP-сеанса, восемь успешных tools/call, реальный PrusaSlicer 2.9.6, export/stale denial и отмену наблюдаемого CLI PID с retry. После smoke activeSessions=0. Нативный SaveFileDialog не автоматизировался. Текущий пакет — release/ARIA-Additive-sprint-7; для его запуска пока требуются установленные .NET Desktop и WebView2 runtime. Общая готовность 55% (+4 п. п.), баллы добавлены только за реализованный MCP-стык. Ollama, промышленная очередь, реальные профили и полный OS sandbox остаются следующими этапами. [SPRINT-07.md](SPRINT-07.md).

## Граница MVP

В спринте 3 добавлены ProfileCatalog и DemoProfileCatalog: pinned SHA-256 manifest в C#, профили с version/hash/source, ограниченные JSON/INI, повторная проверка выбранного файла и defensive copies. Параметры берутся из проверенных bytes. Catalog.list не отдаёт пути. UnitsConfirmed обязателен; несовместимые пары, открытые/несогласованные рёбра и превышение размеров по исходным осям блокируют выбор. Нет автоповорота и расчёта позиции в координатах станка. Демо-данные и RunResult имеют simulated=true; четыре demo INI-поля не образуют полного утверждённого профиля оборудования. Отдельный reference-маршрут использует полный фиксированный учебный профиль и настоящий slice.created с purpose=reference-only.

Coordinator сверяет geometry с owned snapshot и независимо повторяет ResolveAsync на profile.resolved; guard требует профиль до завершения resolve_material и связывает artifact с точными параметрами/profileId/SHA. При клиентском timeout/раннем закрытии TS stream ограниченный observer ждёт late acceptance в течение min(timeout,30s) и отправляет cancel; по истечении этого окна остаётся deadline host. Полный маршрут и ограничения: [SPRINT-03.md](SPRINT-03.md).

JSON-экспорт текущего UI не является подписанным host-аудитом: report.save сохраняет объект renderer после native-диалога. Production-отчёт следует формировать по каноническому host snapshot с отдельной политикой целостности. Native импорт выбирается пользователем через диалог; помимо запрета UNC/final reparse для строгого закрытого контура ещё нужен запрет mapped network drives/ancestor junctions на этом пути. Проверки самого каталога эти пути уже отклоняют.

За 48 часов целевой результат — воспроизводимая цепочка STL → проверка → обоснованный профиль → реальный PrusaSlicer CLI → проверенный G-код → очередь с подтверждением технолога. Многокоординатную печать «Стереотек» нельзя обещать на основании обычного FDM G-кода: потребуется подтверждённый кинематический профиль, постпроцессор и контракт оборудования.

«Оптимальность» требует целевой функции и ограничений. MVP предлагает допустимый профиль из проверенного каталога по материалу, оборудованию и требованиям с указанием источника. Время/масса появляются только из слайсинга. Прочность, термостойкость и ресурс детали не выводятся из текста LLM без инженерных данных и испытаний. При недостатке данных система задаёт вопрос или блокирует маршрут.

Следующая схема описывает целевую архитектуру с отдельными сервисами и оборудованием. Сейчас reference-цепочка работает внутри desktop host через приватный MCP stream; HTTP, Ollama, WS и printer driver на схеме ещё не реализованы.

```mermaid
flowchart LR
    UI[React + Three.js внутри WebView2] --> HOST[WPF desktop host / DesktopAdapter]
    HOST --> API[Локальный API / BFF]
    API --> ORCH[Оркестратор + политика доступа]
    ORCH --> LLM[Локальный Ollama / VLM]
    ORCH --> MCP[MCP tools по локальному HTTP]
    MCP --> VALID[Изолированный STL validator]
    MCP --> CATALOG[Проверенный каталог материалов и профилей]
    MCP --> SLICE[Изолированный PrusaSlicer worker]
    SLICE --> ART[Проверка G-кода + хеш артефакта]
    ART --> QUEUE[Очередь + подтверждение технолога]
    QUEUE --> DRIVER[Адаптер конкретного принтера]
    ORCH --> EVENTS[Шина событий по сессии и runId]
    EVENTS --> HOST
    HOST --> UI
```

React не вызывает CLI и не принимает производственные решения. В browser-only режиме MockAdapter воспроизводит события; desktop demo остаётся симуляцией. В desktop reference C#-отчёт геометрии, выбор фиксированного профиля и реальный slice проходят через встроенный MCP, затем типизированные события bridge; G-код привязан к host-owned RAM store и экспортируется host. Bounds просмотрщика остаются визуальной функцией. Будущие MCP HTTP transport и пользовательский WS event stream требуют отдельных контрактов и политики доступа.

## Зоны доверия и полномочия

Ниже зафиксированы также требования будущего промышленного допуска. Они не означают, что текущий reference-стенд уже имеет multi-user auth, запрет сети, защищённый том или физический printer driver; реализованные ограничения перечислены выше.

- STL, фото, имена, текст требований и ответы LLM недоверенные. Инструкции в них не изменяют политику инструментов.
- Desktop renderer работает с локальным host через проверяемые сообщения; текущий MCP-сеанс принадлежит одному принятому запуску и недоступен renderer напрямую. При выделении backend нужны серверная сессия в RAM, TTL, квоты, аутентификация и авторизация host-to-backend WS; startup credentials передаются через защищённый IPC без URL/argv. Если позднее появится отдельный сетевой клиент, его BFF требует TLS, Secure/HttpOnly/SameSite cookie, CSRF-защиты и Origin-проверок; это не основной desktop-транспорт.
- Текущие MCP arguments проверяются против host-owned run/model/revision; ID сам по себе не даёт право создавать новую authority. Будущий отдельный MCP endpoint должен быть доступен оркестратору с сервисной идентичностью и проверять роль/владельца. Renderer не получает универсальные credentials MCP; multi-user роли ещё не реализованы.
- LLM предлагает типизированный вызов только из allowlist. Политика проверяет схему, диапазоны, каталог профилей, права и состояние задания. LLM не получает shell, произвольные пути, URL, scripts, plugin install или административные MCP tools.
- Будущий printer adapter должен иметь отдельные credentials и сетевые права только к явно зарегистрированным устройствам. Для промышленного допуска требуется запрет сети слайсеру/валидатору средствами ОС; текущий Job Object такого запрета не реализует. Автосканирование производственной сети исключается из MVP.

## Защита вызова PrusaSlicer

1. Исполняемый файл выбирается серверной конфигурацией: абсолютный путь к закреплённому бинарнику, проверенные версия и SHA-256. Не использовать cmd.exe, powershell, bash, PATH lookup или shell script. Отключить runtime update и post-processing.
2. Создавать ProcessStartInfo с UseShellExecute=false, CreateNoWindow=true, абсолютным WorkingDirectory, RedirectStandardOutput/Error=true и **ArgumentList**. Каждый ключ и значение — отдельный элемент; Arguments не задавать. ArgumentList экранирует передачу argv, но не делает разрешёнными опасные опции самого слайсера. См. [Microsoft ArgumentList](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.processstartinfo.argumentlist?view=net-10.0).
3. Аргументы строятся только сервером из allowlist. Пример ожидаемой формы: `--load <approved-profile.ini> --export-gcode --output <internal-output.gcode> <internal-input.stl>`. Фактические флаги берутся из `--help` закреплённого бинарника и проверяются интеграционным тестом. Prusa подтверждает возможность CLI-автоматизации в [README проекта](https://github.com/prusa3d/PrusaSlicer/blob/master/README.md); этот факт не подтверждает совместимость конкретной версии и оборудования.
4. Имя клиента хранить только как displayName. Физические имена: сгенерированные UUID с фиксированным расширением. API не принимает файловые пути, flags, произвольный INI, start/end G-code или post_process. Материал и printerId разрешаются через серверный каталог с хешами профилей.
5. Канонизация пути + проверка нахождения внутри job-root с правильным разделителем и учётом ОС. Запрет UNC, device paths, ADS, symlink/reparse points и пересечения файлов между заданиями. Защититься от TOCTOU: закрытая рабочая область, ACL только worker, staged input immutable, безопасное создание файлов. Одной проверки строки StartsWith недостаточно.
6. Конфигурации считать исполняемо значимыми: поля post_process и пользовательские G-code/macro hooks исключить из пользовательского ввода. Стартовые команды принтера — только из проверенного профиля. Расширения формата входа на 3MF/AMF требуют отдельного анализа архивов, embedded configs и zip bombs.
7. Ограничить CPU, память, число процессов и объём файлов worker. Windows: restricted token/AppContainer там, где совместим, Job Object для лимитов и завершения дерева, файловые ACL и firewall. Linux: отдельный uid, namespaces, cgroups, seccomp, no-new-privileges, без сети, read-only бинарники. ProcessStartInfo не является sandbox.
8. Дедлайн слайсинга, например 90 с, задаётся политикой и проверяется на целевом железе. На timeout/cancel/ошибке убить всё дерево; дочитать stdout/stderr параллельно в bounded buffers, ожидать завершения и очистить область. Ненулевой exit code, пустой файл, превышение размера, выходные пути вне job-root — ошибка. Не логировать сырые stdout/stderr с пользовательскими данными.

## STL и изображения

Реализованные лимиты managed STL validator: 5 МиБ, 100 000 граней, координаты конечны и по модулю до 10 000, deadline 10 с. Для промышленного импорта значения выбираются измерениями; размер файла, расширение и MIME не заменяют структурную проверку. Базовые меры согласуются с [OWASP File Upload](https://cheatsheetseries.owasp.org/cheatsheets/File_Upload_Cheat_Sheet.html).

- Проверять размер во время чтения потока до полного выделения памяти. Binary STL: минимум 84 байта, checked arithmetic для `84 + 50*N`, лимит N до allocation; политика запрещает лишние хвостовые байты. ASCII: строгая грамматика, ограниченные токены, конечные числа и лимиты количества граней. `solid` в первых байтах не доказывает ASCII: бинарный header тоже может его содержать.
- Геометрические проверки в изолированном процессе: пустая/вырожденная сетка, ограничение bounds и радиуса координат, топология, незамкнутые рёбра, дубли, самопересечения по ресурсно ограниченному алгоритму. Нельзя запускать неограниченный O(N²) на произвольном файле.
- STL не содержит единиц; выбрать/подтвердить мм при импорте. Проверить build volume, посадку на стол, конфликты профиля. Автоматический repair — отдельный производный артефакт с отчётом изменений и повторной проверкой; не менять вход молча.
- Native parsers остаются подвержены ошибкам памяти. Managed precheck уменьшает поверхность атаки, но не доказывает отсутствие buffer overflow в STLLoader/PrusaSlicer/декодере. Нужны изоляция, обновления, fuzz corpus и лимиты ОС.
- PNG/JPEG: лимит encoded bytes, сигнатура, dimensions/pixel budget до декодирования, изолированный decoder, удаление EXIF при нормализации. SVG и архивы исключены. Браузерный просмотр в прототипе не заменяет серверную проверку.

## Zero External Cloud

В deployment-профиле ClosedContour нет cloud provider, API-ключей, скачивания весов на лету, внешней аналитики, CDN, шрифтов и runtime package installs. Сетевой egress запрещён средствами ОС/сегмента, не только UI-тумблером. Разрешены заранее заданные адреса внутренних сервисов; localhost должен быть выбран явно, чтобы не превратить configurable URL в SSRF.

В offline bundle входят runtime, браузерные assets, PrusaSlicer, профили, Ollama model weights, лицензии, SBOM, SHA-256 manifest и инструкции установки. Всё готовится в разрешённой зоне разработки; внутрь контура переносится по установленной процедуре. Веса и зависимости хешируются; startup health ничего не скачивает.

Минимум не требует эмбеддингов: локальный JSON-каталог и детерминированные фильтры. Если нужен поиск по документации — локальная embedding-модель с закреплёнными весами и локальный индекс. При её отсутствии использовать лексический поиск/каталог, при отсутствии LLM — формы требований и rule engine. При отсутствии vision — честный статус недоступности. Никогда не переключаться в облако. Закрытые модели деталей, фото, документацию и секреты не передавать Gemini/Claude при кодогенерации; использовать синтетику.

## RAM, журналы и артефакты

Логи и телеметрия: bounded RAM storage с отдельными квотами по пользователю/заданию, TTL и лимитом байтов, а не только количества записей. Стартовая политика: 16 МиБ на session telemetry, TTL 30 мин, 32 одновременные сессии; параметры проверяются нагрузкой. Записывать коды событий, длительность и технический correlationId. Сырые STL, фото, prompts, ответы модели, G-код, пароли и tokens в logs не включать. Для errors — redacted metadata, без exception.ToString клиенту.

Сессии: серверные записи RAM+TTL+revocation; браузер не пишет token/контент в localStorage, sessionStorage, IndexedDB или service-worker cache. На выходе убрать ссылки на объекты, отменить worker и revoke blob URLs. Обнуление managed strings/GC памяти надёжно не гарантируется; для особо чувствительных буферов использовать контролируемые byte buffers с очисткой. XSS предотвращать экранированием и CSP, не выводить Markdown через непроверенный HTML.

RAM-only на уровне приложения не гарантирует отсутствие незашифрованных следов на носителе. Для строгого режима нужны утверждённые настройки рабочего места: политика pagefile/swap, hibernation, crash/core dumps, Windows Error Reporting, browser disk cache и сбора консоли; шифрование носителей и контроль доступа по требованиям владельца контура. Не изменять эти политики приложением автоматически. Ограничения VirtualLock/mlock и privileged memory следует оценивать отдельно.

PrusaSlicer CLI работает с файлами: input, INI, output и возможные temp должны находиться в защищённой рабочей области. Для требования «без plaintext на диск» — управляемый RAM filesystem/volume с заданной политикой swap и temp; альтернатива — одобренный зашифрованный том, если это допустимо требованиями. Исключить fallback в обычный %TEMP%. Удаление обычного файла не обеспечивает стирание на SSD. Результат печати/долговечный аудит требуют отдельного решения о хранении и ключах; RAM-only очередь теряется при отказе питания.

## События, очередь и физическая печать

Envelope v1: schemaVersion, eventId, runId, revision, sequence, timestamp, type, payload. UUID — строки, время UTC ISO-8601, числа с явно заданными единицами; camelCase. Демо-контракт — src/contracts.ts и contracts/Contracts.cs. Схемы и примеры проверяются автоматически; C# records сами по себе не проверяют диапазоны и значения materialId/toolName: сервер обязан выполнять эквивалентную валидацию.

- Один terminal event на запуск; после него события игнорируются. Клиент отбрасывает чужие runId/revision и sequence <= lastSequence. В live-режиме пробел sequence вызывает получение snapshot; reconnect восстанавливает состояние по серверному курсору в пределах TTL. При истёкшем TTL запуск считается неизвестным и не повторяется автоматически.
- Очередь независима от WS. Enqueue требует artifactId+SHA256, verified printerId, idempotencyKey и действующее approval технолога; server проверяет владение, revision, статус, совместимость и реальный validated artifact. Повтор того же idempotency key возвращает прежний jobId, новый payload с прежним ключом — conflict.
- G-код может управлять нагревом и движением. После слайсинга проверяются допустимые команды, envelope координат, температуры, extruder/kinematics profile, объём и целостность артефакта. Это не универсальное доказательство безопасности G-кода; профиль валидируется для конкретного оборудования.
- Подготовка, постановка в очередь и старт печати — отдельные полномочия и состояния. После enqueue не запускать машину от ответа LLM. Аварийная остановка и штатные interlocks оборудования независимы от UI/LLM.

## Критерии приёмки промышленного следующего этапа

1. Реальный CLI на синтетическом STL: exit=0, непустой G-код, подтверждённые версия, профиль и хеши.
2. Имена с пробелами, кавычками и metacharacters не изменяют argv; неизвестные flags/пути не принимаются. Проверены traversal, UNC, ADS, reparse points, malicious INI hooks.
3. Усечённые, огромные, NaN и топологически проблемные STL дают bounded failure; worker не может писать вне job-root и обращаться в сеть.
4. Timeout/cancel убивает дерево, не создаёт пригодный артефакт и не ставит задание в очередь.
5. Технолог A не читает модели, фото, события и задания B через API, MCP, WS или подбор UUID. Проверена авторизация повторного скачивания артефакта.
6. Запуск после физического отключения внешней сети с заранее подготовленными assets; packet trace подтверждает отсутствие внешних попыток, а не только успешность UI.
7. Проверка writes на целевом стенде: app logs, stdout collector, %TEMP%, DB/JSON, browser caches, dumps. Утверждён профиль ОС и хранения.
8. Повтор enqueue, reconnect, stale revision, пропуск событий и аварийное завершение не дублируют физический запуск.

КИИ, гостайна и air-gap — разные требования. Эта архитектура задаёт технические границы; допуск к эксплуатации, категорирование, применимость нормативных мер, сертифицированные средства и режим обращения с данными определяются владельцем системы и специалистами ИБ. Хакатонный стенд не следует представлять как аттестованную систему.
