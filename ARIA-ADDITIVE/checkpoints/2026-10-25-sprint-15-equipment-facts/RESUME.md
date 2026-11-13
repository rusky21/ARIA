# Точка продолжения — спринт 15 принят

25 октября 2026, Europe/Moscow. Workspace ARIA-ADDITIVE внутри C:/Users/fake_netrunner/Desktop/ARIA. Отдельное Windows desktop приложение; donor AI-SUPPORTER-* и пользовательские case/RAR не изменены. Не создавать новый проект и не повторять готовые спринты.

## Текущее состояние

- Спринт 15: EquipmentFactStore, шесть ключей, per-fact source/kind/time/TTL, unknown/reference/reported/confirmed/conflict/stale. Partial update/withdrawal, no automatic winner, sticky UTC/monotonic expiration, source/sequence trust binding, atomicity и квоты. Core store host-only; renderer не пишет facts.
- DiscoveryWorkspace ведёт паспорта по owned candidate target IDs. Configure/network revoke/dispose очищают state. equipment.passport(scopeId,targetId) повторно проверяет scope/network и читает без нового HTTP. Эти IDs не идентифицируют физический принтер.
- Moonraker printer/info даёт только controller-software-version (Klipper host). Firmware платы, модель, technology, nozzle, loaded material неизвестны. OctoPrint api/version не устанавливает hardware facts; hostname/TXT/catalog не используются как physical identity. Новых endpoints/credentials нет.
- React показывает поля/источники/expiry, обновляет по host и скрывает локально истёкшее значение. Focus trap учитывает summary. Сохранены dark theme «Холст и инспектор», графит/оранжевый/ледяной синий, 3D/сечение/ориентация и MCP/CLI.
- Legacy whole-snapshot EquipmentRegistry и compatibility остаются отдельными: новый passport не квалифицирует route и не даёт start permission. Operator/verified-adapter kinds пока только host API/tests, native подтверждений нет. All physical/start flags=false.

## Доказательства

291 TS tests/16 файлов, 228 Core + 15 MCP checks, 0 failed. C# fixtures/Zod, strict TypeScript/Vite и native Release 0 warnings. Новых зависимостей нет; catalog suite и security audit повторно не выполнялись. Первичная ошибка tsc касалась inferred JSON union в новом test fixture; расширена только wire-test type, production DTO не ослаблялись.

Development и финальный packaged smoke ok=true. Финальный harness проверяет scroll-visible source и summary keyboard wrap. Только own loopback UDP/HTTP: один query/две advertisements/один endpoint/один дополнительный GET; explicit workflow ещё 3 GET. Никакой LAN и железа. Пять размеров/масштабов passport/workspace/discovery, final source/compact PNG визуально просмотрены.

Полный smoke: 7 runs / 5 completions, orientation/source preservation/new hash/new section/stale, real MCP → CLI/export/cancel/retry. MCP 3 sessions/8 successful tools/13 progress/2 cancellation/0 active. G-code 2 629 690 bytes, SHA256 4c1f6d8afc62acb7527f956e4240bdee36edb12b046071d1a645c928c58b9ac0, engine 3664.4456ms, WebView2 155.0.4283.62.

Комплект release/ARIA-Additive-sprint-15/Aria.Additive.Desktop.exe: 1173 hash-listed files / 268721831 bytes, все hashes совпали. Не менять принятый комплект; новая правка — новый package name и smoke. Normal demo в этой итерации отдельно не запускался; smoke сам закрыл своё окно. Старые пользовательские окна не закрывались.

artifacts/sprint-15-verification.json, sprint-15-package-verification.json, sprint-15-packaged-smoke.json; 3 raw PNG в artifacts/portfolio-sprint-15-passport с INDEX/SHA256. Предыдущие galleries/checkpoints не изменены. docs/SPRINT-15.md, EQUIPMENT-FACTS.md, PROJECT-SUMMARY-2026-10-25.md и PLAN/PROGRESS/VERIFICATION/GEMINI_HANDOFF актуальны.

Измерение исходников после спринта: 12957 физических строк кода в 123 файлах; 8379 приложение/утилиты и 4578 tests/fixtures. 12433 непустых строки; комментарии входят в счёт. Donor/dependencies/builds/artifact captures/checkpoints не включены. artifacts/sprint-15-line-count.json. Счёт строк не измеряет readiness. Ориентировочная готовность расширенного продукта 34% (25–35%), +1 п. п.; формальной шкалы нет. Исторические 55% — меньший MVP.

## Дальше

Следующий сложный пакет: read-only adapters для физических facts, native подтверждения/разрешение конфликтов, credentials и связывание с legacy registry/qualified route; нужен реальный стенд. Не выводить сопло из configfile как доказанное установленное, PLA по умолчанию или модель по hostname. Первичные Moonraker/Klipper docs изучены и связаны в EQUIPMENT-FACTS; дополнительные config endpoints пока не вызываются. Продолжать ограниченные known endpoints, ID-only bridge, отсутствие renderer authority и строгие бюджеты.

Непринятые большие части: hardware identity, real multicast LAN/TLS/routing qualification, USB/другие технологии, qualified printer/material profiles, локальный AI, production queue, installer/update/support. Reference CLI разрешён только для исходной встроенной втулки и pinned PLA profile; rotated/user model не допускается. Не ослаблять synthetic guard ради demo. WebView2/CLI/export disk-backed; Job Object/ACL не полный sandbox и не доказанный air-gap/КИИ.

## Команды и сохранение

npm run verify:contracts → npm test / npm run build → npm run desktop:test. Не запускать native restores/builds одновременно друг с другом. npm run desktop:package -- <new-name>. Собственный smoke --smoke-test <absolute-json> запускать вне агентской песочницы (WebView2 не проходит navigation внутри), Start-Process -WindowStyle Hidden, ARIA_RUNTIME_ROOT=.desktop-runtime. Не менять CSP/TLS/origin ради запуска. Для пользовательского окна --demo/Normal только по контексту.

ZIP этого checkpoint — исходники/каталог/документы + JSON evidence и galleries S11–15, без зависимостей, bin/obj/dist/release/vendor/runtime/секретов/G-code. VERIFICATION.json и .sha256 фиксируют архив и сверку каждой entry. Это не полный backup среды; исторические ZIP/RESUME неизменны. Последние указания требуют не запускать subagents без явного разрешения; в S15 они не использовались.
