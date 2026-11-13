# Продолжение после спринта 5

23 октября 2026. **MVP около 50%, +7 п. п. от 43%** после спринта 4. Веса docs/PROGRESS.md прежние: слайсинг 11→17, ИБ/приёмка 7→8; остальные баллы не менялись. Спринт desktop → real reference CLI → host export завершён.

## Принятая сборка

`release/ARIA-Additive-sprint-5/Aria.Additive.Desktop.exe`, вся папка целиком: 1164 hash-listed файла, 265 986 809 байт, включая portable PrusaSlicer 2.9.6/worker/reference. Установленные .NET 10 Desktop Runtime x64 и WebView2 Runtime обязательны. SDK/Node/внешний браузер пользователю не нужны. Старые комплекты сохранены.

Вверху панели входов выбрать «Настоящий CLI · учебная деталь», открыть встроенную втулку, подтвердить мм и запустить. Есть реальные progress milestones, карточка G-кода, hash/provenance, native SaveFileDialog. Reference-only не допускается в демо-очередь и не разрешает физическую печать. Демо остаётся отдельным маршрутом.

## Что добавлено

ReferenceProfileCatalog, ReferenceRunPipeline : IRunPipeline, ReferenceDesktopRuntime, ReferenceArtifactExporter. Общий RunCoordinator для demo/reference; проверка receipt против metadata RAM store. Новое C#/Zod slice.created/ReferenceSliceResult, 13 event types; mock artifact.created/RunResult по-прежнему simulated=true. Units/geometry/profile independently проверяются host.

Bridge commands reference.status/run.invalidate/artifact.save, всего 11. Только IDs/revision, без renderer path/argv/G-code. Host invalidation отменяет и отзывает экспорт; новый run/failure/cancel/dispose очищают authority/старые bytes. Поздняя явная отмена после success тоже отзывает результат. Normal iterator completion не отзывает успешный экспорт. Export пишет собственные bytes через temporary+atomic rename и повторную locked revision check перед commit; существующий destination сохраняется при отмене.

scripts/prepare-desktop-reference.mjs проверяет vendor files и готовит desktop bundle/gate-build-manifest на этапе доверенной сборки. Ожидаемые hashes не генерируются приложением на старте. Нет сетевого download/fallback в runtime. Если vendor не подготовлен, builder сообщает отсутствие CLI; режим недоступен при отсутствии runtime bundle. Существующий stale build output требует осторожности при изменении состава поставки.

## Проверки

106 TS-тестов, 104 native-проверки; 13 C# fixture events; TS/Vite и .NET Release без ошибок/предупреждений. Packaged artifacts/sprint-5-desktop-smoke.json ok=true: 6 runs/4 completions, geometry/catalog/units/compatibility/demo queue, real reference slicing, host export, stale export denial, фактически наблюдаемый CLI PID/его отмена и успешный retry. Последний результат 2 629 690 байт, 4,89 с; SHA-256 b1e809620ddb99e4ace3a6942886ad0c8c688a43df6d8aed6ebdc965876652f1. JSON/PNG/result PNG сохранены; synthetic G-code исключён из source ZIP/Git.

Системный SaveFileDialog реализован; smoke проверял кнопку и тот же host export service напрямую, не автоматизировал выбор пути человеком. Прогон WebView2/ACL выполнен разрешённым запуском вне агентской песочницы. Никакие защитные проверки не отключались. Все 1164 package hashes совпали. Подробности docs/SPRINT-05.md и VERIFICATION.md.

## Следующая работа

Прочитать PLAN.md, docs/SPRINT-05.md, GEMINI_HANDOFF.md и JURY_QA.md. Уточнить полное ТЗ/реальный профиль/5D/допустимость предварительных наработок. Затем локальный MCP поверх существующих сервисов с reference-ограничениями и контролируемый Ollama стык. Production queue/approval/idempotency/driver — отдельный пакет. Не переписывать готовые bridge/coordinator/engine и не превращать demo в настоящий результат одним флагом.

Не снимать synthetic-only guard: нет OS restricted identity/egress deny/hard disk quota/RAM filesystem/secure erase, промышленного профиля, оборудования, офлайн-установки/аудита cache/pagefile/dumps. Stage/export на обычном диске. Старые native import path и renderer JSON-export ограничения остаются. Чистая offline-поставка, SBOM/лицензии/подпись ещё впереди.

Донорские AI-SUPPORTER-* не менялись. ARIA-ADDITIVE всё ещё untracked в root Git, commit не создавался. Source ZIP и SHA-256 рядом исключают caches/vendor/runtime/releases/bin/obj/node_modules/предыдущие ZIP и G-коды. ZIP PrusaSlicer хранится отдельно в .vendor-cache; pinned hashes/manifest и команды восстановления входят в source. Новый чат по вопросам жюри не создавался; прежний id 01a16570-e004-7031-9a59-42da5b3711da сохранён.
