# Продолжение после спринта 4

23 октября 2026. Готовность MVP **около 43%, +8 п. п.** от 35% после спринта 3, прежние веса docs/PROGRESS.md. Спринт 4 принят как отдельный synthetic-only CLI benchmark; основной UI slice_engine всё ещё simulated.

## Новое

- Официальный portable PrusaSlicer 2.9.6 подготовлен в vendor/prusaslicer-2.9.6/PrusaSlicer-2.9.6. ZIP .vendor-cache/PrusaSlicer-2.9.6.zip: 106 598 059 байт, SHA-256 5aaf22e42f95accecfa122d23a835911f289ecc2ff606db3e83d637ddcc0a209. В Git/source ZIP сам vendor/cache не включён; prepare повторно проверяет архив и все 1 119 файлов. Не скачивать повторно при наличии кэша.
- ReferenceSliceEngine : ISliceEngine, ReferenceGcodeValidator, ReferenceArtifactStore, native/SlicerProbe, scripts/prepare-slicer.mjs и slicer-benchmark.mjs. Pinned model/profile/bundle, verified leases/stage, ACL SID+SYSTEM, host argv/datadir, WorkerGate/Job Object. Вывод проходит bounded reference grammar и cleanup до RAM-публикации.
- Только exact public flange.stl и reference-fff.ini. Не снимать synthetic-only guard и не подменять его любым STL. Fixed source hashes в C#; .gitattributes закрепляет LF reference assets. Полный реальный equipment profile не получен.
- SliceArtifact C#/Zod: обязательные modelSha256, purpose=reference-only; mock RunResult и 12 типов событий прежние. Не превращать demo result в настоящий одним simulated=false.
- Документы PLAN/ARCHITECTURE/README/VERIFICATION/PROGRESS/GEMINI_HANDOFF обновлены, docs/SPRINT-04.md описывает приёмку.

## Проверено

85 TS-тестов, 89 native-проверок; C# fixtures и Release/TS builds без ошибок/предупреждений. Новый validator имел ошибку конечного нагрева, пойманную тестами: исправлена, тесты и настоящий CLI повторены после исправления.

artifacts/sprint-4-slicer-benchmark.json: ok=true, simulated=false, reference-only, 2 629 690 байт, 90 519 команд, 89 863 движения, maxZ=30 мм, engine≈3,52 с, stagedFilesRemoved=true. Hash G-кода: 9d55c022d354f0e6d8b46dc0fcfdc4a6b2791b505e735b6bb419e854708d6ae2. Явный synthetic export artifacts/sprint-4-reference.gcode игнорируется Git/source ZIP. Timestamp меняет bytes между запусками.

release/ARIA-Additive-sprint-4/Aria.Additive.Desktop.exe — новый development UI-комплект, вся папка нужна целиком. Уже установленные .NET 10 Desktop Runtime x64/WebView2 обязательны; PrusaSlicer в UI-комплект не включён. Packaged smoke: artifacts/sprint-4-desktop-smoke.json/png, ok=true, 3 host runs/2 completions, runtime 155.0.4283.62. Desktop smoke использует demo slicing, реальный CLI принят отдельным benchmark.

## Следующий спринт

1. Прочитать PLAN.md, docs/SPRINT-04.md, docs/GEMINI_HANDOFF.md и docs/JURY_QA.md. Уточнить полное ТЗ/equipment profile/5D и допустимость предварительных наработок по регламенту, не представлять старый код новым.
2. Спроектировать реальные artifact events/guard/adapter с purpose/provenance. Подключать существующий ISliceEngine через IRunPipeline, не пересоздавать bridge/coordinator/validator/catalog. Для reference-режима запрет физической печати остаётся независимым от UI.
3. До произвольных моделей закрыть restricted identity/egress/protected storage и полный профиль/диалект. ACL/Job Object не заменяют sandbox. Затем MCP/Ollama, server queue/approval/idempotency и driver, офлайн-дистрибутив.

Команды: npm run slicer:prepare; npm run slicer:benchmark; npm run verify:contracts; npm test; npm run desktop:build; npm run desktop:test. В агентской песочнице изменение ACL рабочей job-папки отклоняется; benchmark и WebView2 smoke реально пройдены разрешённым запуском вне неё, защитные проверки не отключались.

Не выполнены: полная OS sandbox/egress/hard disk quota, реальная CLI fault injection, RAM filesystem/secure erase/air-gap/disk audit, чистая offline-установка, физическое оборудование/5D/прочность. Stage/export synthetic STL/INI/G-code на обычном диске. Старые ограничения native import path и renderer report.save описаны в архитектуре.

## Отдельный чат и сохранение

Создан локальный чат «ARIA Additive — вопросы жюри и ответы для защиты», id 01a16570-e004-7031-9a59-42da5b3711da. Он завершил docs/JURY_QA.md: 25 предполагаемых вопросов/ответов с источниками и честными ограничениями среза спринта 3; настоящие опубликованные технические ответы жюри не найдены. Результат CLI спринта 4 описан отдельно и не означает готовность оборудования/ИИ/ИБ.

Донорские AI-SUPPORTER-* не менялись, Git commit не создавался, ARIA-ADDITIVE всё ещё untracked. Source ZIP и SHA-256 рядом; исключены cache/vendor/runtime/releases/bin/obj/node_modules и предыдущие ZIP. Прежние контрольные точки и комплекты сохранены. Ни проверенный архив PrusaSlicer, ни 106-МБ download в source ZIP не вложены; их версии/хеши/команды восстановления сохранены в source.
