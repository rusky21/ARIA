# Точка продолжения — спринт 16 принят

25 октября 2026, Europe/Moscow. Workspace ARIA-ADDITIVE внутри C:/Users/fake_netrunner/Desktop/ARIA. Цель — самостоятельный продукт с broad equipment/catalog support, installer/support и честным кейсом; хакатон больше не ограничивает разработку. User разрешил в следующих спринтах все виды задач, не только сложное ядро. Donor AI-SUPPORTER-* и пользовательские case/RAR не изменены. Subagents в S16 не запускались; текущие инструкции требуют явного разрешения на delegation.

## Что принято

Нативное уточнение сопла FFF и фактически загруженного материала: EquipmentPanel → equipment.review(scopeId,targetId,expectedGeneration) → тёмное WPF окно → guarded host commit → обновлённый паспорт. Values/ack/source/kind/TTL не принимаются из renderer. Каждое поле отдельно: no change / confirm / withdraw own evidence. Default=no change; Save требует допустимого ввода и явной native отметки. Native parser принимает comma/dot в мм и нормализует material code. Cancel/Escape/X ничего не записывают. Partial update не освежает другое поле.

HostEquipmentReview — owned reference capsule, detached display arrays, exact generation, min(2min,scope remainder) UTC/monotonic lease; перед commit live network revalidation. Busy удерживается до cleanup даже при network revoke. Commit one-shot, 64 openings включая cancel на сеанс; configure не обнуляет квоту. Общий DesktopBridge modal guard блокирует mutations при открытой форме; остаются только scope/passport read и network cancellation.

Источник жёстко operator-review/operator-confirmation, whitelist nozzle/material. Чужие claims не изменяются/не удаляются. Conflict сохраняется по S15 policy, пользователь может исправить/отозвать только свою сторону. Модель/technology/firmware/controller нельзя редактировать этим окном. PhysicalIdentityConfirmed/CanStartPrint=false. Legacy registry и qualified route всё ещё отдельно; manual claims не подтверждают аутентифицированный physical instance.

S15 facts/TTL/merge и S14 mDNS/S13 scopes сохранены. Автофакт по-прежнему только Klipper host software из существующего printer/info; это не MCU firmware и не Moonraker version. No extra HTTP от review, no credentials. Обнаружение — bounded known services/candidates, не универсальный hardware detection.

## Проверки

315 TS tests (17 файлов), 249 Core + 15 MCP checks, 0 failed; +24 TS/+21 Core. Typed C# equipment-review fixture проходит Zod. Strict TypeScript/Vite и .NET Release 0 warnings; dependencies не добавлены. Catalog suite/security audit заново не запускались. Первичная ошибка compile была в двух target-typed new() с params в новых tests; указаны explicit EquipmentFactInput, production contract не ослаблялся. Final full native tests успешны. Последняя frontend правка только уточнила тексты отмены/остаточных требований; strict build и packaged smoke после неё прошли.

Development и финальный packaged smoke ok=true. Пять настоящих native окон, контролируемых --smoke-test fixture: cancel → .6/PLA → partial PETG → withdraw own fields → network change inside dialog denies commit. Explicit acknowledgement необходим; физического человека/железа в тесте нет. Native формы помечены synthetic loopback. UDP1/HTTP4 как раньше, от review HTTP0. Layouts пяти размеров/масштабов для workspace/discovery/passport и подтверждённой карточки; native/card/compact PNG визуально просмотрены. Компактная карточка — обычный vertical scroll, не весь контент одновременно в viewport.

Полный сценарий 7 runs/5 completions, source preservation/orientation/new hash/new section/stale и настоящий MCP → CLI/export/cancel/retry сохранён. MCP 3 sessions/8 successful tools/13 progress/2 cancellation/0 active. Packaged G-code 2629690 bytes, SHA256 ed1bd92aa0a844b273036bab67427a7bdfc206129c544595f26d8585d35da897, CLI 4563.8465ms, WebView2 155.0.4283.62. Не считать одним synthetic run аппаратный benchmark.

Принятый комплект release/ARIA-Additive-sprint-16/Aria.Additive.Desktop.exe: 1173 hash-listed files / 268790698 bytes. Hashes повторно проверены после smoke, unlisted files нет (кроме самого SHA256.json). Принятые release folders не менять. Normal --demo в S16 отдельно не запускался; smoke сам закрыл свои окна, старые пользовательские окна не закрывались.

artifacts/sprint-16-verification.json, package-verification, packaged/development-smoke; 6 raw PNG + INDEX/SHA256 в portfolio-sprint-16-review. Native captures — WPF client visual без DWM frame, не ретушированы. Новые документы: docs/SPRINT-16.md, EQUIPMENT-REVIEW.md, PROJECT-SUMMARY-SPRINT-16.md; PLAN/PROGRESS/VERIFICATION/README/GEMINI_HANDOFF актуальны. Старые sprint docs/ZIP/gallery и historical date summaries сохранены.

Строки: 13439 физических строк кода/127 файлов, из них 8667 приложение/утилиты и 4772 tests/test support; markdown3114 отдельно. Комментарии/пустые строки входят, donor/dependencies/builds/artifact captures/checkpoints исключены. artifacts/sprint-16-line-count.json. Оценка расширенного продукта ~35% (25–40%), +1 п. п., без формальной взвешенной шкалы; исторические 55% — меньший MVP.

## Следующий спринт

Bounded read-only physical-fact adapters и реальный стенд; нужно различать configured и фактически установленное оборудование, не угадывать model/nozzle/material по версии ПО/hostname/catalog. Затем credentials, native review других параметров, registry/compatibility/qualified route binding, реальные profiles/formats; AI/production queue/installer/update/support остаются большими блоками. Existing MCP/CLI/geometry не переписывать и synthetic guard не снимать. Продукт охватывает несколько технологий как цель, перечисление DTO technology не создаёт drivers.

Не переносить acknowledgement/форму в WebView2 и не добавлять renderer write values. Не делать force-winner conflict policy. Квалификация physical identity, multicast LAN/TLS/routing, USB и material provenance ещё не выполнена. Confirmations краткоживущие в RAM текущего scope, не постоянный профиль. WebView2/CLI/export по-прежнему disk-backed; нет complete OS sandbox/RAM-only/доказанного air-gap/КИИ claim. Reference CLI только исходная встроенная втулка и pinned profile, rotated/user files туда не допускаются.

## Команды

npm run verify:contracts → npm test и npm run build → npm run desktop:test. Не запускать параллельно native restores/builds друг с другом. После frontend changes заново собрать dist до native copy. npm run desktop:package -- <fresh-name>. Собственный --smoke-test <absolute-json> вне агентской песочницы, Start-Process -WindowStyle Hidden, ARIA_RUNTIME_ROOT=.desktop-runtime. Не ослаблять CSP/TLS/origin из-за WebView2 sandbox navigation. Normal --demo/видимое окно — по контексту пользователя.

Этот checkpoint: source ZIP + per-entry hash comparison, .sha256 и VERIFICATION.json. Исключены dependencies/bin/obj/dist/release/vendor/runtime/.env*/G-code/старые checkpoint dirs; включены source/catalog/research/docs, JSON evidence и galleries S11–16. RESUME лежит отдельно от ZIP. Это не полный backup среды. Сохранённые архивы/RESUME предыдущих спринтов не редактировать.
