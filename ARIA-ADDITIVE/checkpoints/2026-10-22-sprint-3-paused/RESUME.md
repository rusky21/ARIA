# Точка продолжения — остановлено по просьбе пользователя

Историческая точка паузы. Позднее пользователь возобновил работу сообщением «доделывай», спринт 3 завершён. Актуальное состояние: [новая точка продолжения](../2026-10-22-sprint-3-complete/RESUME.md). Прежний ZIP оставлен без изменений.

22 октября 2026, 19:38 МСК. Пользователь попросил остановиться из-за остатка лимита и сохранить состояние. Не продолжать разработку без нового сообщения пользователя.

## Последнее завершённое состояние

Спринт 2 завершён: WPF/WebView2 desktop, React/Three.js, typed bridge, SessionModels, managed STL validator, реальный geometry.analyzed, отмена/stale, demo material/slice/queue, ограниченный process runner.

- Последний полный прогон: 28 TypeScript-тестов, 49 native-проверок, 11 C# event fixtures; сборки без ошибок/предупреждений.
- Упакованный desktop smoke: artifacts/sprint-2-desktop-smoke.json, ok=true/serverGeometry=true; PNG рядом.
- Готовый комплект: release/ARIA-Additive-sprint-2/Aria.Additive.Desktop.exe. Сохранять папку целиком. Нужны установленные .NET 10 Desktop Runtime x64 и WebView2 Runtime.
- Manifest 34 файлов проверен; донорские AI-SUPPORTER-* не менялись.
- Главный план: ../../PLAN.md относительно этого документа. Результат: ../../docs/SPRINT-02.md.
- Проект целиком пока untracked относительно root Git; коммит не создан. Сохранение — файлы и source ZIP, не Git-коммит.

## Где остановлен спринт 3

Тема: строгий каталог принтеров/материалов/профилей, подтверждение единиц и build volume, затем настоящий ISliceEngine. Реальных профилей и оборудования нет; все стартовые значения должны оставаться явно учебными.

Было запущено три параллельных подзадачи: profile_catalog, profile_frontend, profile_tests. Все прерваны при запросе пользователя. К моменту остановки на диск успели записаться только черновые src/contracts.ts и native/Core.Tests/Program.cs.

Черновики сохранены в wip/src/contracts.ts и wip/native/Core.Tests/Program.cs. В активных исходниках эти незавершённые изменения отменены: восстановлен совместимый контракт спринта 2. Черновики не подключать к сборке без C# DTO и pipeline-интеграции. ProfileCatalog, его assets, ProfileCatalogChecks и C# DTO спринта 3 ещё не созданы.

После восстановления повторно пройдены npm run typecheck и все 28 TS-тестов. Native-исходники возвращены к API спринта 2; его последний полный native-прогон — 49 passed. Во время остановки desktop/native прогон не повторялся. Полный source checkpoint и WIP включены в source-sprint-2-checkpoint.zip рядом с этим файлом; ZIP не содержит node_modules/runtime/cache/release/bin/obj. Его SHA-256 записан рядом.

## Принятые решения для продолжения

1. ProfileCatalog(root, expectedManifestSha256) реализует IProfileCatalog: GetSnapshot(), ResolveAsync(RunRequest, GeometryReport, CancellationToken). DemoProfileCatalog.Create() использует SHA-256 манифеста, закреплённый в source/build. Нельзя получать «доверенный» hash из произвольного текущего файла на старте.
2. catalog/catalog.json: schemaVersion=1, catalogId, version(string), simulated=true, printers[], materials[], profiles[]. У профиля metadata+fileName вида profiles/<id>.ini; наружу fileName не отдавать. Строгие required/unknown/duplicate/depth/count/byte проверки.
3. Учебные принтеры: demo-fdm-01, 220×220×250 мм, PLA/PETG; demo-fdm-02, 120×120×120 мм, только PLA. Не выдавать за реальные параметры оборудования.
4. Три учебных профиля: demo-pla-fdm-01, demo-petg-fdm-01, demo-pla-fdm-02; version 1.0.0. PLA .2 мм/30%/210/60°C; PETG .2/30%/240/80°C.
5. INI allowlist только layer_height, fill_density, temperature, bed_temperature. Параметры читать из проверенных bytes. Unknown/duplicate/sections/includes/hooks/G-code/scripts/URL отклонять независимо от hash. Профиль перепроверять на каждом Resolve; ограничить bytes, пути и reparse points.
6. Явный UnitsConfirmed в RunRequest (по умолчанию false в C#), checkbox UI сбрасывается при смене модели. Без подтверждения не продолжать. Build volume сравнивать по осям as-imported; автоматического поворота/repair нет. Открытая/nonmanifold/winding сетка не проходит этот маршрут. Self-intersections остаются непроверенными.
7. Новые DTO: PrinterDescriptor, MaterialDescriptor, ProfileDescriptor, CatalogSnapshot и ProfileResolution. Поля черновых TS DTO сохранены в wip/src/contracts.ts; использовать как проект контракта, не как завершённую реализацию.
8. profile.resolved обязателен до завершения resolve_material. Payload связывает modelId/modelSha256, profileId/version/hash, catalogVersion, printer/material, source, unitsConfirmed, buildVolume и параметры. Guard сверяет результат с выбранным профилем; RunResult получает profileId/profileSha256. Artifact по-прежнему simulated=true до реального CLI.
9. Новая узкая read-only bridge-команда catalog.list. Session capability host-catalog-demo. Native UI получает options из catalog snapshot. Browser-only MockAdapter сохраняет явную имитацию.
10. Новые доменные отказы: CATALOG_REJECTED, PROFILE_REJECTED, UNITS_UNCONFIRMED, BUILD_VOLUME_EXCEEDED; GEOMETRY_REJECTED уже есть. Никакого generic filesystem/exec bridge.

## Порядок возобновления

Сначала прочитать этот документ, PLAN.md и docs/GEMINI_HANDOFF.md. Затем согласованно добавить C# DTO → ProfileCatalog/assets/pinned anchor → native проверки → pipeline/guard → bridge → UI. Только после этого переносить части wip. Не пересоздавать готовые validator/desktop/lifecycle и не менять донор.

Перед завершением: npm run build; npm test; npm run verify:contracts; node scripts/desktop.mjs test; новый release-каталог; packaged desktop smoke. В агентской песочнице WebView2 не завершает навигацию, поэтому встроенный smoke ранее выполнялся разрешённым запуском вне песочницы, без ослабления security-настроек.

Оставшиеся большие работы: реальный каталог оборудования, ISliceEngine/PrusaSlicer, restricted worker identity/ACL/network isolation, MCP/Ollama, производственная очередь, полный offline runtime bundle. Полная OS sandbox, air-gap и пригодность печати не подтверждены.
