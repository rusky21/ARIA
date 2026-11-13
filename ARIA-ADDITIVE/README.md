# ARIA Additive — настольный прототип

Спринт 18: необязательный API-ключ Moonraker в системном окне для одного чтения параметров. HTTPS обязателен вне явного loopback test harness; ключ не проходит через React/чат/JSON и не наследуется повтором или scan. 647 checks и финальный packaged smoke прошли на синтетическом стенде. [Приёмка](docs/SPRINT-18.md), [политика](docs/EQUIPMENT-CREDENTIALS.md), [кадры](artifacts/portfolio-sprint-18-api-key/INDEX.md), [актуальный обзор](docs/PROJECT-SUMMARY-SPRINT-18.md). Общий ориентир остаётся около 36% (25–40%).

Спринт 17: «Считать параметры Klipper» у Moonraker-кандидата запрашивает native разрешение и получает primary MCU version/active extruder/configured nozzle через bounded read-only GET. Установленное сопло отдельно, расхождение показано; physical identity/print authority не появляется. [S17](docs/SPRINT-17.md), [протокол](docs/EQUIPMENT-INSPECTION.md), [кадры](artifacts/portfolio-sprint-17-klipper/INDEX.md).

Спринт 16: «Уточнить сведения» открывает настоящее системное окно для выбранных подтверждений/отзыва сопла и материала. Renderer передаёт только IDs/Generation; stale/network change отклоняют commit. Это операторские сведения, не автоматическое определение оборудования или разрешение печати. [Приёмка](docs/SPRINT-16.md), [протокол](docs/EQUIPMENT-REVIEW.md), [кадры](artifacts/portfolio-sprint-16-review/INDEX.md).

Спринт 15: пофактный паспорт кандидата с источником/сроком/конфликтами и read-only bridge. Из Moonraker автоматически сохраняется только версия Klipper host software; физическая модель, firmware платы, сопло и материал остаются unknown. [Приёмка](docs/SPRINT-15.md), [протокол](docs/EQUIPMENT-FACTS.md), [кадры](artifacts/portfolio-sprint-15-passport/INDEX.md).

Windows desktop `.exe` на .NET 10/WPF + WebView2, React 18/Three.js. Встроенный MCP связывает проверку STL, учебный каталог и настоящий PrusaSlicer 2.9.6 для встроенной втулки; host экспортирует проверенный G-код. Demo сохранён отдельно. Цель расширена до самостоятельного продукта; новая приблизительная инженерная оценка — около 36% (25–40%). Прежние 55% относятся к историческому MVP: [оценка](docs/PROGRESS.md), [план](PLAN.md).

Спринт 14 добавил «Найти в сети»: native-выбор интерфейса, ограниченный one-shot IPv4 mDNS для OctoPrint/Moonraker, dedup, adoption по IDs и HTTP-проверка без ввода IP. Объявление не подтверждает физический принтер. [Протокол](docs/MDNS.md), [приёмка](docs/SPRINT-14.md), [кадры](artifacts/portfolio-sprint-14-mdns/INDEX.md). USB/credentials/physical identity и настоящие профили остаются впереди.

Спринт 13 добавил мастер разрешённого сетевого опроса: native-выбор NIC/до 8 IP, реальные probes, отмена и отзыв старых результатов при смене сети. Это кандидаты сервисов; физические сведения пока неизвестны. [Протокол](docs/DISCOVERY-WORKFLOW.md), [приёмка](docs/SPRINT-13.md), [новые кадры](artifacts/portfolio-sprint-13-discovery/INDEX.md). Первый mDNS-путь добавлен в S14; USB/credentials и автоматическое определение физической модели остаются впереди.

Спринт 12 связал расчёт 24 ориентаций с desktop: предпросмотр, применение к новой проверенной STL и отзыв старого результата. Используются учебные рабочие области; физическая identity/печать не подтверждены. [Протокол](docs/MODEL-ORIENTATION.md), [приёмка](docs/SPRINT-12.md), [новые кадры](artifacts/portfolio-sprint-12-orientation/INDEX.md). Тёмная тема и основной комплект кейса сохранены: [дизайн](docs/DESIGN.md), [кадры S11](artifacts/portfolio-sprint-11-dark/INDEX.md). Мастер явных IP уже подключён; физическая identity и квалификация маршрута ещё нет.

Отдельное приложение; исходные AI-SUPPORTER-FRONTEND и AI-SUPPORTER-BACKEND не изменены. React 18, TypeScript strict, Vite, Tailwind CSS, Three.js. Сервер ARIA, Ollama и PrusaSlicer для демонстрации не нужны.

Подробное состояние проекта и порядок кадров для скриншотов: [PROJECT-SUMMARY-2026-10-25.md](docs/PROJECT-SUMMARY-SPRINT-17.md).

## Настольное приложение

```powershell
npm ci
npm run slicer:prepare
npm run mcp:prepare
npm run desktop:build
npm run desktop:test
npm run desktop:smoke
npm run desktop:package
```

Для показа выполненного демо запустить с аргументом --demo: встроенная учебная модель проходит обычный демонстрационный маршрут, без физической печати.

Запуск: `release/ARIA-Additive-sprint-18-accepted/Aria.Additive.Desktop.exe`, вся папка целиком. Уже установленные .NET 10 Desktop Runtime x64/WebView2 обязательны; SDK/Node/внешний браузер пользователю не нужны. Portable PrusaSlicer/reference/worker/MCP SDK включены. В правом инспекторе выбрать «MCP → CLI · учебная деталь», открыть встроенную втулку кнопкой «Демо» на карточке модели, подтвердить мм, запустить и сохранить кнопкой «Сохранить G-код». Нижние вкладки показывают параметры, metadata G-кода и демо-очередь. Физическая печать и добавление reference в demo queue закрыты. Полная self-contained/offline-поставка ещё впереди.

Первое восстановление SDK-пакета WebView2 использует официальный NuGet, сверяет SHA-512 с каталогом и сохраняет локальный feed. `mcp:prepare` подготавливает четыре закреплённых MCP-пакета по SHA-512 из reference/mcp-packages.json; скачивание происходит только при отсутствии пакета в feed. Дальнейшие native restores используют подготовленный feed и lockfiles. NuGet vulnerability audit в этом offline restore отключён; отдельная сверка четырёх новых пакетов описана в [VERIFICATION.md](docs/VERIFICATION.md). `desktop:package` создаёт новый каталог и не удаляет предыдущие комплекты.

`desktop:smoke` запускает настоящее WPF-окно, проверяет WebGL/STL, native bridge, успех, stale, отмену и демо-очередь, сохраняет JSON/PNG в artifacts и закрывает приложение. В агентской песочнице WebView2 не завершал навигацию; прогон выполнен вне песочницы на этом же стенде. Обычный запуск из пользовательского терминала не требует этого агентского разрешения.

Demo-профиль WebView2 находится в `%LocalAppData%/AriaAdditive/DemoRuntime`; переменная `ARIA_RUNTIME_ROOT` перенаправляет его в специально подготовленную папку. В тестах используется `.desktop-runtime` внутри проекта. Это disk-backed профиль: гарантии RAM-only для всего приложения нет.

## Подготовка CLI и дополнительный developer benchmark

Из ARIA-ADDITIVE, на Windows с Node/.NET SDK и подготовленными native зависимостями:

```powershell
npm run slicer:prepare
npm run slicer:benchmark
```

Prepare скачивает официальный portable ZIP 2.9.6 только при отсутствии локального архива, проверяет pinned SHA-256 и 1 119 файлов bundle. После подготовки эти команды не нуждаются в скачивании слайсера. Benchmark использует исключительно public/demo/flange.stl и pinned reference/reference-fff.ini; выдаёт artifacts/sprint-4-slicer-benchmark.json и явный synthetic export sprint-4-reference.gcode. Политика engine запрещает другие модели/профили. Папки vendor/cache/jobs не входят в Git; исходный checkpoint не включает 106-МБ архив.

Benchmark спринта 4 получил 2 629 690 байт за ≈3,52 с. В спринте 5 engine подключён к desktop; в спринте 7 reference-инструменты проходят через настоящий встроенный MCP. Итоговый packaged smoke получил 2 629 690 байт за ≈4,87 с и подтвердил export/stale/cancel/retry. Размер/время/hash видны в UI. Артефакт reference-only, физическая печать не разрешена. Локальный AI, реальное оборудование и production queue впереди; stage/export disk-backed, полного sandbox/air-gap/RAM-only нет.

В агентской песочнице установка ACL закрытой job-папки отклоняется ОС; фактический benchmark пройден разрешённым запуском вне неё. ACL не пропускалась и защитные проверки не отключались.

## Запуск текущего renderer-прототипа для разработки

Из папки ARIA-ADDITIVE:

```powershell
npm ci
npm run dev
```

Адрес: http://127.0.0.1:5174/. При занятости порта сервер завершится с ошибкой, не переключаясь незаметно на другой порт. Зависимости устанавливаются из npm на этапе подготовки. Для изолированного стенда заранее перенесите проверенную сборку `dist` и локальный HTTP-сервер; повторный `npm ci` без подготовленного кэша требует сети.

```powershell
npm run typecheck
npm test
npm run build
npm run preview
```

`dist/index.html` открывайте через локальный HTTP-сервер: file:// не поддерживает загрузку worker и модулей. Продакшен-сборка не содержит Vite HMR. Шрифты, скрипты и тестовый STL локальные; внешних CDN нет.

## Что работает

1. Локальный STL автоматически загружается в Three.js. Большой холст с карточкой детали, правый инспектор и нижние вкладки реализуют выбранную композицию по трём референсам. Вращение, панорамирование, масштабирование, поверхность/рёбра/точки, автовращение и сброс камеры. Точки — настоящие вершины STL. Вкладки поддерживают стрелки, Home/End и Tab.
2. Загрузка собственного binary/ASCII STL до 5 МиБ и 100 000 треугольников. Разбор в worker с таймаутом 5 с. Отказ по NaN/Infinity, ошибкам структуры, выходу координат за лимит. Это предварительная проверка для просмотра; замкнутость и самопересечения не проверяются.
   В desktop перед передачей модели renderer выполняется независимая C#-проверка структуры, чисел, вырожденных/повторных граней, bounds и точной смежности рёбер. Отчёт содержит boundary/nonmanifold/winding counts; самопересечения и манифолдность вершин не проверены. В browser-only режиме этой host-проверки нет.
3. Приложение PNG/JPEG до 5 МиБ, 4096 px по стороне, 12 Мп. Фото отображается локально; распознавание дефектов отсутствует.
4. Desktop: managed geometry и учебный каталог, плюс настоящий reference CLI для встроенной втулки. Reference-маршрут вызывает analyze_geometry → resolve_material → slice_engine через MCP SDK, включая progress и отмену. Это детерминированная оркестрация без AI. Выбор маршрута справа; отсутствие CLI не подменяет его mock. В браузерном prototype все инструменты имитируются. Подтверждение миллиметров обязательно; оно находится на карточке модели.
5. Сценарии успеха, недоступного материала и таймаута слайсинга выбираются в правом инспекторе. Отчёты проверки, фото и ограничения раскрываются по необходимости. При узком окне/масштабировании инспектор переходит под холст; доступна вертикальная прокрутка.
6. Изменение входов увеличивает revision, отменяет запуск и делает прежний результат устаревшим. Добавление в очередь и экспорт разрешены только для актуального завершённого результата.
7. Демо-очередь до 20 заданий, удаление, защита от повторного добавления одного артефакта. Очередь живёт в памяти вкладки. Новое задание не очищает очередь; перезагрузка очищает всё.
8. Desktop экспортирует reference G-код через native dialog по host-owned bytes, IDs и актуальной revision, с atomic commit/revalidation; прежний renderer JSON-report не является host-аудитом. Физические принтеры не подключены. Requirements/фото не оптимизируют фиксированный профиль.

STL не хранит единицы: принято 1 единица = 1 мм. Desktop требует явного подтверждения перед запуском; без него каталог/reference-маршрут отклоняют операцию. Подтверждение не доказывает корректность исходного масштаба детали.

## Структура

| Файл | Назначение |
| --- | --- |
| src/contracts.ts, src/productionContracts.ts | DTO событий и будущих реальных артефактов/очереди; строгая runtime-валидация Zod |
| src/mockAdapter.ts | Асинхронный поток типизированных событий |
| src/state.ts | Применение событий, защита от старых ревизий и дублей |
| src/stlValidation.ts, src/stl.worker.ts | Проверка STL до STLLoader, разбор вне UI-потока |
| src/Viewer.tsx | Жизненный цикл Three.js, OrbitControls, освобождение GPU-ресурсов |
| src/App.tsx | Рабочее пространство и локальное состояние |
| public/demo/flange.stl | Сгенерированная учебная втулка 72 × 72 × 30 мм |
| scripts/generate-demo.mjs | Воспроизводимое создание учебной геометрии |
| contracts/ | Компилируемые C# records, interfaces и golden fixtures |
| src/desktopBridge.ts | DesktopAdapter, корреляция RPC, ограниченный поток событий и отмена |
| native/Desktop/ | WPF/WebView2, allowlist навигации и сообщений, нативные диалоги |
| native/Core/ | Сеанс моделей, RunCoordinator, IRunPipeline, guard событий, процессный runner |
| native/Mcp/, native/Mcp.Tests/ | MCP client/server, ограниченные private RAM streams, политика инструментов и 15 проверок |
| native/Core/StlModelValidator.cs | Независимый bounded binary/ASCII parser, SHA-256, bounds, проверка граней и смежности рёбер без записи STL на диск |
| native/WorkerGate/ | Доверенный gate: запускает дочерний CLI после включения в Windows Job Object |
| native/Core.Tests/ | Исполняемые проверки native-ядра и настоящих дочерних процессов |
| docs/ | Аудит, промышленная архитектура, задания для Gemini и план |

## Контракты C# ↔ TypeScript

Equipment foundation проверяется отдельно: `npm run equipment:verify` и `npm run equipment:test` используют локальный snapshot, без сетевого обнаружения принтеров. `equipment.json` в fixtures содержит новые C# DTO и четыре исхода preflight; новый report не является разрешением подготовки или физического старта.

```powershell
npm run verify:contracts
npm test
```

Probe сериализует и читает 13 вариантов событий через System.Text.Json, включая `geometry.analyzed`, `profile.resolved` и `slice.created`; также выдаёт fixtures для SliceArtifact, EnqueueRequest и QueueReceipt. TS-тест проверяет реальные C# JSON Zod-контрактами. Ветка `RunResult` версии 1 описывает демонстрацию (`simulated: true`); настоящий `SliceArtifact` передаётся отдельным событием `slice.created` и отображается в UI. MCP JSON-RPC и прикладные события UI — разные контракты. Спринт 7 сохранил DTO и 11 команд native bridge.

Скрипт проверки запускает dotnet с рабочими DOTNET_CLI_HOME/APPDATA в `.dotnet-home` только для дочернего процесса, отключает telemetry и использует локальный NuGet.Config без package sources. Системный профиль пользователя не изменяется. Пакетный граф фиксируется package-lock.json. Точные версии и результаты проверок — в docs/VERIFICATION.md.

## Переход к бэкенду

DesktopAdapter реализует AdditiveAdapter и декодирует события через mcpEventSchema. RunCoordinator принимает IRunPipeline: DemoRunPipeline имитирует слайсинг, ReferenceRunPipeline использует настоящий MCP и ReferenceSliceEngine. MCP client/server работают внутри host по ограниченным RAM-потокам; внешнего HTTP/stdio endpoint и отдельного backend-процесса нет. Исполнительные данные каталога учебные; research snapshot оборудования отделён от них. Следующие пакеты: per-fact identity/registry, credentials/real adapters, допущенные реальные профили, контролируемый Ollama и очередь/approval/driver. Детальные задания и границы неизменяемого ядра: [GEMINI_HANDOFF.md](docs/GEMINI_HANDOFF.md).

ContainedProcessRunner управляет процессами через Job Object, проверку gate bundle, deadline и лимиты. Через него проверен настоящий PrusaSlicer на pinned synthetic STL/reference-профиле; рабочая job-папка имеет ограниченный ACL. Полная OS sandbox с restricted token/AppContainer, запретом сети и дисковой квотой ещё не реализована. Вызывать runner напрямую из renderer запрещено; в bridge нет такой команды.

Прототип не обеспечивает гарантию отсутствия следов на физическом диске: память браузера может попасть в pagefile, дамп или hibernation. JSON-экспорт выполняется пользователем намеренно. Требования к защищённому рабочему месту вынесены в архитектуру.
