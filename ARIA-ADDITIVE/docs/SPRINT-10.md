# Спринт 10 — границы обнаружения и расчёт ориентаций

24 октября 2026. Завершён в объёме сложного ядра. Общий процент расширенного продукта и прирост не рассчитаны; прежние 55% относятся к историческому MVP.

## Реализовано

1. [LocalPrinterProber](../native/Core/LocalPrinterProber.cs): host-approved RFC1918 IPv4 endpoints, максимум 8 входов / 2 одновременных запроса / 1 scan. Только GET /api/version и GET /printer/info. Прямой IP socket, без DNS/proxy/cookies/ambient credentials/redirect; обычная TLS validation сохранена. Probe deadline 3 с, scan 15 с, body 64 КиБ, bounded UTF-8/JSON/depth/duplicates. Возвращаются только bounded service version/status и opaque target ID, без hostname/paths/raw diagnostics. Существующий EquipmentRegistry не получает выдуманных hardware facts. [DISCOVERY.md](DISCOVERY.md).
2. [AxisPlacementPlanner](../native/Core/AxisPlacementPlanner.cs): owned model/hash из SessionModels и снимок EquipmentRegistry; 24 proper axis rotations без отражений, точные AABB размеры и clearance, нормализованные translations, model/config/generation bindings. Решения candidate-found / no-axis-aligned-fit / insufficient-data / unsupported. Отказ при unknown/stale/future/foreign/unsupported inputs. Исходный STL не изменяется, canStartPrint=false. [AXIS-PLACEMENT.md](AXIS-PLACEMENT.md).
3. [PlacementContracts.cs](../contracts/PlacementContracts.cs), [placementContracts.ts](../src/placementContracts.ts) и типизированный C# fixture: проверяемые матрицы, диапазоны, согласованность решения, bounds и запрет физического старта для дальнейшей UI-интеграции. Fixture синтетический; сам алгоритм проверяется на binary STL native tests.

## Проверки

- 168 TypeScript tests, 9 файлов, 0 failed; typecheck и Vite production build прошли. Новых runtime imports в App/Viewer нет.
- 160 Core checks (23 новых: 13 discovery и 10 placement), 15 MCP checks — 175 native, 0 failed. Все .NET Release проекты собраны без ошибок и предупреждений.
- C# contract probe: прежние 13 UI event variants, equipment fixtures и новый placement fixture; TS принимает его строгой схемой. Существующие bridge commands и MCP tools не расширялись.
- Discovery tests используют настоящий HTTP/TCP loopback server: fixed GET, deduplication, отсутствие auth/cookie headers, неисполненный redirect target, malformed/deep/duplicate/invalid Unicode, oversized chunked и Content-Length, чужой content type/encoding, deadline, busy/cancel/retry, precancel и максимум двух активных запросов. В RFC1918 LAN и к физическим принтерам запросов не было. TLS/certificate integration отдельно не испытывалась.
- Placement tests: 24 уникальные ортогональные матрицы с determinant=+1, fit после перестановки осей, все восемь углов каждого кандидата в clearance, точная граница отступа, unknown/stale/future/foreign inputs, generation/revision/hash binding, отмена, детерминизм и неизменность STL.
- Каталог и dependencies не менялись; catalog suite и vulnerability audit в этом спринте не повторялись (10 catalog checks были приняты в спринте 9).

## Граница результата

Оба новых блока — работающие host modules, пока отдельно от bridge/UI. Автоматического поиска адресов/mDNS/USB, credential workflow, определения точной физической модели, per-fact merge, нового профиля оборудования и physical print нет. ServiceDetected не подтверждает железо и не выдаёт VerifiedAdapter. Planner проверяет только 24 ориентации внешних прямоугольных bounds; не проверяет опоры, прочность, стены, точные exclusion zones, произвольные углы или toolpaths. Применение выбранного transform потребует отдельной host authority и повторной проверки bindings.

Новая packaged release и оконный smoke не выполнялись: UI не менялся. Последняя принятая оконная сборка — release/ARIA-Additive-sprint-9/Aria.Additive.Desktop.exe с интерактивным сечением, MCP/reference CLI/export/cancel/retry. В development build Core обновлён; research metadata не становится исполнительным каталогом.

## Следующее действие

Host scope workflow на разрешённых NIC/mDNS → кандидаты сервисов → credentials/физическая идентичность → пофактные источники и сроки → registry; отдельно host-owned выбор/применение ориентации с новой моделью/hash и route qualification. Gemini можно поручить UI отображения новых DTO после утверждения bridge-сообщений, не подменяя алгоритмы моками. Сохранить existing synthetic guard.

[Точка продолжения](../checkpoints/2026-10-24-sprint-10-discovery-placement/RESUME.md). Донорские проекты не менялись; commit, новые чаты и subagents не создавались.
