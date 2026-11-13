# Точка продолжения — спринт 17 принят

25 октября 2026, Europe/Moscow. Workspace ARIA-ADDITIVE внутри C:/Users/fake_netrunner/Desktop/ARIA. Самостоятельный desktop продукт, broad equipment/catalog как цель, installer/support/portfolio. Пользователь разрешил все типы задач. Donor AI-SUPPORTER-* и его case/RAR не изменены. Subagents не использовались; текущие инструкции не разрешают delegation без явного запроса.

## Новый результат

У Moonraker-кандидата появилась кнопка «Считать параметры Klipper»: native разрешение → один fixed GET `/printer/objects/query?configfile=settings&toolhead=extruder&mcu=mcu_version` → reported facts. Primary mcu version, active extruder/extruder1…999, configured nozzle из секции именно активного extruder. Missing/unsupported name → unknown, без fallback к первому extruder. Raw settings/macros/paths/model/material не копируются в UI и не исполняются. Нет новых endpoint mutations/credentials.

Passport SchemaVersion=2, восемь фиксированных keys. Первые шесть прежние; добавлены configured-nozzle-diameter-mm и active-extruder. Старый v1/six-field packet отвергается. C#/Zod/typed fixtures/host/React обновлены вместе; старые release folders неизменны и содержат согласованные прежние assets. Другие schema/protocol versions не менялись. Firmware-version теперь может содержать reported primary mcu build version, не все MCU/модель/подпись. Controller host software отдельно.

В UI actual/configured nozzles рядом, informational mismatch только для двух свежих reported/confirmed values. Stale/unknown/conflict/reference не сравниваются. Native S16 review показывает config как подсказку, не предзаполняет actual nozzle; явное ручное подтверждение сохраняется. .6 operator vs .4 configured даёт предупреждение, withdrawal actual убирает сравнение. Ни равенство, ни это чтение не дают compatibility/start authority. Legacy registry/qualified route отдельно, physical/start=false.

Transport вынесен в общий PrinterJsonReader для старых service probes и status reader: closed host endpoint enum, literal IP/source bind/default TLS, no DNS/proxy/cookies/auth/redirect/decompression; HTTP1.1, connect2s/request3s/headers16KiB/body64KiB+sentinel, strict UTF8/JSON depth8/duplicates/strings4096/arrays256. Properties128 для status/config, прежние64 для service info. Known fields имеют отдельные types/bounds. Raw buffer очищается finally, не все managed strings/OS swap. Выделение транспорта не ослабило старые probe checks.

equipment.inspect принимает только scope/target/expectedGeneration/inspectionId. Native разрешение не принимается из JSON. Begin резервирует shared busy/CTS до native окна: cancel может отменить и pre-IO этап. Owned reference capsule, single execution/one-shot ID, UTC/monotonic срок min(2min,scope remainder), общий budget128 scan+inspection IDs. До/после IO проверяются live network/time/Generation. ActiveScanId остаётся null для inspection. Abandon только до исполнения; finally ждёт transport cleanup. Terminal Closing ставится под тем же lock, что commit/cancel, поэтому поздняя отмена после commit не возвращает true. Новый modal guard разрешает inspection cancellation, прочие mutations пока окно открыто блокируются.

Source жёстко moonraker-status/device-report, атомарный batch только firmware/configured nozzle/active extruder. Unsuccessful finished reply withdraws эти claims, не трогая operator-review/service-info. Cancel/decline не освежают данные. Scope-changed report без passport; остальные с host-read кандидатом. Усилена Zod-проверка trailing newline/control в identifier/version/extruder (JS `$` недостаточно для exact ending); C# уже запрещал их.

## Проверки и сборка

344 TS tests/18 файлов, 267 Core + 15 MCP, 0 failed, +29 TS/+18 Core. Typed C# v2/inspection reports девяти исходов проходят Zod. Strict frontend/Vite/native Release 0 warnings, новых dependencies нет. Catalog/security audit не повторялись. Все старые prober tests выполнены после transport refactor. Финальный native suite повторён после Closing guard. Development smoke до Closing успешен; packaged smoke после guard успешен.

Smoke: 3 native consent forms (decline HTTP0 → held GET cancel → retry success), 5 native review forms как S16, selected extruder1 config.4 при extruder config.8, primary MCU отдельно от host, config не заполняет installed, .6/.4 mismatch, no raw macro/private data, withdrawal/network revoke. Only own synthetic loopback, без LAN/железа. Суммарно UDP1/HTTP6: explicit3 + mDNS adoption1 + inspection2; reviewHTTP0. Native/card/scroll frames визуально проверены. Пять размеров/масштабов workspace/discovery/passport/review проходят прежние layout checks.

Остальной сценарий сохранён: 7 runs/5 completions, 3D/STL/section/24 orientations/new hash/stale, real private MCP → PrusaSlicer/export/cancel/retry. MCP3 sessions/8 successful tools/13 progress/2 cancellation/0 active. Packaged G-code2629690 bytes, SHA256 aaa5beedf4f2f5d17aec6bab7dc546807c85fa88295f39f7897fb5c5c095e065; engine3682.8178ms; WebView2 155.0.4283.62. Не benchmark реального принтера.

release/ARIA-Additive-sprint-17/Aria.Additive.Desktop.exe: 1173 hash-listed files / 268867375 bytes, hashes повторно проверены после smoke, unlisted files нет (кроме SHA256.json). Не менять accepted folder; новая правка — новое имя/сборка/smoke. Normal --demo отдельно не запускался, smoke закрыл свои окна, старые пользовательские приложения не закрывались.

artifacts/sprint-17-verification.json, package-verification, development/packaged-smoke, native-tests.log (development log); 6 raw PNG + INDEX/SHA256 в portfolio-sprint-17-klipper. Native capture — client visual без DWM frame, не ретушь. Текущие docs: SPRINT-17, EQUIPMENT-INSPECTION, PROJECT-SUMMARY-SPRINT-17; PLAN/README/PROGRESS/VERIFICATION/GEMINI_HANDOFF актуальны. Исторические sprint docs/summary/ZIP/gallery сохранены.

Line count13919 code/134 files, application+tools8923, tests/support4996, markdown3231 отдельно. Физические строки с комментариями/пустыми; excludes donor/deps/builds/artifacts/checkpoints. artifacts/sprint-17-line-count.json. Готовность ~36% (25–40%), +1п.п., нет формальной взвешенной шкалы. Исторические55% — меньший MVP.

## Дальше

Реальная Moonraker/Klipper/LAN/TLS/firewall/routing qualification, большие configs, credentials, остальные adapters/MCU, physical identity и catalog mapping; затем registry/compatibility/qualified route с настоящим стендом/профилем. Нет universal hardware detection, USB drivers, AI, production queue, installer/update/support. Configfile.settings — snapshot startup/restart, не вся runtime-конфигурация и не факт установленного оборудования. Primary mcu может быть виртуальным; не выводить модель из версии/hostname/MCU name/catalog metadata. Чтение metadata не квалифицирует route.

Не переписывать MCP/CLI/geometry и не снимать synthetic guard. Reference CLI только исходная встроенная втулка и pinned profile; user/rotated STL не допущены. Настоящее физическое исполнение по-прежнему закрыто. Disk-backed CLI/WebView2/export, нет полного OS sandbox/RAM-only/доказанного air-gap/КИИ claim. Новые structured facts в RAM, это не обещание обнуления heap/swap.

## Команды и архив

npm run verify:contracts → npm test + npm run build → npm run desktop:test. Не параллелить native restores/builds друг с другом. После frontend changes собрать dist до native copy. npm run desktop:package -- <fresh-name>. --smoke-test <absolute-json> запускать вне агентской песочницы с Start-Process -WindowStyle Hidden, ARIA_RUNTIME_ROOT=.desktop-runtime; CSP/origin/TLS не ослаблять. Пользовательское видимое окно --demo/Normal — по его контексту.

Этот source ZIP содержит исходники/catalog/research/docs, JSON evidence и galleries S11–17; исключает dependencies/bin/obj/dist/release/vendor/runtime/.env*/G-code/исторические checkpoint directories. RESUME отдельно от ZIP. Каждая entry сверена с источником, ZIP SHA256/.sha256/VERIFICATION.json; это не полный environment backup. Прежние checkpoints не редактировать.
