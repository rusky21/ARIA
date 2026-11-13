# Спринт 5 — desktop → настоящий reference G-код

23 октября 2026. **Готовность MVP около 50%, +7 процентных пунктов** от 43% после спринта 4; прежние веса [PROGRESS.md](PROGRESS.md). Принят маршрут собственного WPF-окна через native bridge и ReferenceRunPipeline до PrusaSlicer, RAM-артефакта и экспорта. Обычные пользовательские модели к CLI по-прежнему не допускаются.

## Как пользоваться

1. Запустить `release/ARIA-Additive-sprint-5/Aria.Additive.Desktop.exe`, сохранив всю папку комплекта. Нужны уже установленные .NET 10 Desktop Runtime x64 и WebView2 Runtime. Node/SDK/внешний браузер пользователю не нужны.
2. Над загрузкой STL выбрать «Настоящий CLI · учебная деталь», открыть встроенную втулку и подтвердить миллиметры. Reference FFF/PLA выберется автоматически.
3. Нажать подготовку. Карточки покажут проверку геометрии/профиля и реальные фазы CLI. Проценты — milestones нашего engine, не счётчик обработанных полигонов PrusaSlicer.
4. Получить карточку настоящего G-кода: версия, размер, время engine, SHA-256 результата/модели/профиля. Кнопка G-кода вызывает native SaveFileDialog. Артефакт reference-only, для физической печати не разрешён; кнопка демо-очереди недоступна.

Демо-сценарии сохранены отдельно. Без подготовленного комплекта CLI его режим недоступен; запрос настоящего запуска не заменяется mock. Текст требований и фото не рассчитывают параметры и не анализируются AI.

## Реализация

- ReferenceProfileCatalog описывает фиксированный полный reference FFF-профиль отдельно от DemoProfileCatalog. Допуск требует owned model, точный SHA-256 встроенной втулки, миллиметры и reference-identity. Оба каталога используют simulated=true для учебных данных, что не означает симуляцию CLI.
- ReferenceRunPipeline реализует существующий IRunPipeline. RunCoordinator общий для demo/reference: один активный запуск, общая replay/quota/revision policy и sequence. Каталог независимо разрешается координатором; geometry сверяется с SessionModels. Progress engine передаётся через bounded channel, без сырого stdout и вымышленных таймеров прогресса.
- Новое событие **slice.created** содержит ReferenceSliceResult/SliceArtifact, revision, точные параметры и elapsed. Старое artifact.created/RunResult остаётся simulated=true. C#/Zod содержат 13 типов событий; guard запрещает смешивать режимы, подменять model/run/profile/hash/version/purpose/параметры и объявлять успех без настоящего артефакта. Координатор дополнительно сверяет receipt с metadata собственного RAM store.
- Bridge получил только `reference.status`, `run.invalidate`, `artifact.save`; всего 11 разрешённых команд. Renderer не передаёт путь, argv или G-код: экспорт запрашивается по artifact/run/model IDs и revision. Host status сообщает наличие комплекта; полная проверка его hashes повторяется при запуске engine.
- Изменения входов передаются host как возрастающая revision; TS coalesces быстрые изменения. Invalidate отменяет текущую работу и отзывает экспорт. Новый запуск, failure/cancel/dispose очищают authority; candidate после неуспешного завершения удаляется из store. Поздняя явная отмена отзывает даже уже завершённый результат.
- Экспорт разрешён только для последнего актуального успешного reference-запуска. Проверка до диалога и повторно при commit; host копирует собственные bytes, проверяет hash, пишет sibling temp через CreateNew, затем делает rename под той же блокировкой, что и invalidation. При отмене/устаревании существующий destination сохраняется, temp очищается. Native путь берётся из системного диалога, не из IPC.
- Build step `prepare-desktop-reference.mjs` проверяет 1 119 vendor-файлов, копирует CLI/reference/worker в desktop output и записывает gate build manifest. Приложение не вычисляет ожидаемые hashes при старте и не скачивает зависимости. Это development trust chain, не цифровая подпись поставки.

## Фактическая приёмка

- **106 TypeScript-тестов**, **104 native-проверки**, все прошли. 13 C# event variants serialize/deserialize и принимаются Zod. TypeScript/Vite и Release .NET builds — без ошибок/предупреждений.
- Проверены cross-mode events, fake/missing metadata, wrong IDs/hashes/параметры, duplicate/missing real artifact, coalesced revisions, отсутствие runtime без fallback, отмена после candidate, поздняя отмена после success, устаревание между snapshot и commit, atomic export/cancel и запрет IPC paths/bytes/queue/physical-start.
- [sprint-5-desktop-smoke.json](../artifacts/sprint-5-desktop-smoke.json): **ok=true из упакованной .exe**, 6 запусков / 4 успешных завершения. Пройдены прежние geometry/catalog/units/compatibility/demo queue и новый настоящий reference маршрут. Тест дождался фактического процесса PrusaSlicer из этого комплекта (PID записан), отменил его, проверил отсутствие результата и успешно повторил запуск.
- Host export совпал с receipt: **2 629 690 байт**, SHA-256 `b1e809620ddb99e4ace3a6942886ad0c8c688a43df6d8aed6ebdc965876652f1`, последний engine≈**4,89 с**. Смена требований отозвала серверный экспорт и выключила кнопку. Reference не добавлялся в демо-очередь.
- Встроенный smoke проверил кнопку экспорта и вызвал тот же ReferenceArtifactExporter напрямую для synthetic destination; взаимодействие человека с SaveFileDialog автоматически не проигрывалось. Это не выдаётся за проверку всех вариантов системного диалога.
- Screenshot верхней части и `artifacts/sprint-5-desktop-smoke-result.png` осмотрены: reference-карточка, параметры, активный экспорт и отключённая очередь. Проверены все **1164 package hashes**, лишних файлов нет; размер файлов комплекта 265 986 809 байт. Установка runtime и чистый offline-стенд не проверялись.

Прогон выполнен разрешённым запуском вне агентской песочницы, как раньше для WebView2/ACL. Защитные проверки не отключались. Данные только публичные синтетические. Сырые G-коды в artifacts исключены из Git/source ZIP; JSON/PNG остаются доказательствами.

## Что дальше

Реальные профили/5D/кинематика и промышленная изоляция всё ещё не приняты. Нет restricted identity/AppContainer, запрета сети, hard disk quota, защищённого RAM filesystem и проверки pagefile/dumps/cache. ACL текущего SID не защищает от другого процесса этого пользователя; stage и экспорт пишутся на обычный диск. Native import path и renderer JSON-report сохраняют прежние ограничения архитектуры.

MCP/Ollama, разбор требований, vision, production queue/approval/idempotency/driver не реализованы. Следующий пакет: согласовать профили/ТЗ/допуск и добавить локальный MCP над существующими сервисами с явными reference-ограничениями; AI — отдельный контролируемый стык. Не переписывать engine/bridge/coordinator и не снимать synthetic guard. Перед промышленными моделями закрыть OS/storage/egress policy; перед показом сверить регламент предварительных наработок из JURY_QA.md.
