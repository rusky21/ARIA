# Спринт 18 — одноразовый API-ключ Moonraker

Принят 25 октября 2026. Необязательный ключ в настоящем системном окне позволяет выполнить ограниченное чтение параметров Klipper. Ключ не проходит через React, bridge JSON, MCP или чат; для следующей операции нужен новый ввод. Принятая сборка: `release/ARIA-Additive-sprint-18-accepted`.

**Общая готовность остаётся около 36% (25–40%), дельта 0 п. п.** Это приблизительный ориентир без взвешенной шкалы. Закрыт ещё один ограниченный протокол доступа; квалифицированный реальный принтер, identity/profile binding, AI, производственная очередь, установка и поддержка остаются крупными незавершёнными блоками. Число проверок не переводится в процент продукта.

## Реализовано

- Native PasswordBox, маскировка, доступное имя поля, проверка 1–256 printable ASCII без whitespace/control, ошибка без отражения ввода, очистка при закрытии. Пустое поле сохраняет прежнее чтение без ключа.
- Host-only PrinterApiKey: disposable/read-only copy, redacted ToString, без сериализуемого значения. Attach только к собственной свежей reservation до выполнения; binding scope/target/generation/UTC/monotonic/cancel, один ключ на capsule. Копия consent освобождается после подготовки, host copy — после I/O cleanup/abandon либо отмены ещё не выполняемой операции.
- X-Api-Key только в фиксированном GET KlipperStatus. Вне explicit 127.0.0.1 test harness необходим HTTPS со стандартной проверкой сертификата. Native HTTP поле disabled, независимые Core/transport guards. Нет bypass сертификата, redirect/retry/login или сохранения ключа для scans/следующих reads.
- Ответ с полным ключом внутри decoded JSON string отвергается до публикации facts, включая Unicode escapes. Это защита от прямого отражения, без обещания универсальной DLP.
- Паспорт v2/восемь полей и inspection DTO сохранены; renderer может передавать только прежние IDs/generation. Проверки дополнены API-key/password/authorization/insecure forged fields.
- Исправлен захват native client visuals для скриншотов: размеры клиентского содержимого, фон и обычный Render без растягивания. Это изменение smoke harness; сама геометрия окон/основной дизайн не менялась.

Полные правила: [EQUIPMENT-CREDENTIALS.md](EQUIPMENT-CREDENTIALS.md). Протокол bounded read: [EQUIPMENT-INSPECTION.md](EQUIPMENT-INSPECTION.md).

## Приёмка

**349 TS tests / 18 файлов, 283 Core, 15 MCP — всего 647, 0 failed.** Добавлено 5 TS + 16 Core. Typed C# fixtures/Zod проверены; контракт не расширялся секретами. Strict TS/Vite и финальные .NET Release builds прошли без предупреждений/ошибок. Новых dependencies нет. Catalog suite и vulnerability audit не повторялись.

Core fixtures принимают настоящие loopback TCP requests: fixed GET/header/source, успешный/неверный ключ, отсутствие переноса в scan/retry, redirect, plain/escaped reflection, native-decline/pre-cancel/abandon, owned/fresh/one-time attachment, UTC/monotonic expiry, отмена I/O и отзыв сети. TLS fail fixture использует self-signed/name-mismatched сертификат в памяти; сервер не получает HTTP-запрос, trust store и validation не подменяются. Production/private HTTP запрещён даже при fixtures=true.

[Development smoke](../artifacts/sprint-18-development-smoke.json) и [финальный accepted smoke](../artifacts/sprint-18-accepted-smoke.json): ok=true. Между ними исправлен только доступный label поля и захват кадров; финальный run включает оба изменения. Промежуточный `sprint-18-packaged-smoke.json`/комплект без accepted сохранены как история проверки кадров, для запуска использовать accepted.

Финальный оконный сценарий: две native формы HTTP-disabled/HTTPS-enabled без сети; затем masked key → decline без GET → held authenticated GET/cancel → invalid input остаётся в окне → исправление/retry/success. Два GET содержат synthetic key; DOM не содержит его. Прежние пять operator review форм/.6 actual vs .4 configured, отсутствие autofill, partial/withdrawal/revoke сохранены. Все данные стенда синтетические, без LAN и физического принтера; итого UDP1/HTTP6.

Сохранены 7 runs/5 completions, STL/section/24 orientations/new STL/hash/stale, реальные embedded MCP → PrusaSlicer → export/cancel/retry, focus/keyboard и пять layout sizes/zooms. MCP: 3 sessions / 8 successful tools / 13 progress / 2 cancellation / 0 active. Финальный reference G-code: 2 629 690 bytes, SHA256 `7f466568734342c37d2840fdc918aa2c3145b7dc9ec0eaea7ca7628e84a79701`, CLI 3835.2385 ms, WebView2 155.0.4283.62. Это synthetic reference run, не аппаратный benchmark.

[Проверка комплекта](../artifacts/sprint-18-package-verification.json), [машинная сводка](../artifacts/sprint-18-verification.json), [кадры](../artifacts/portfolio-sprint-18-api-key/INDEX.md). Source checkpoint: `checkpoints/2026-10-25-sprint-18-api-key`.

## Следующая граница

Нужна приёмка настоящего HTTPS Moonraker, сертификатов/IP matching, routing/firewall и больших конфигураций. Нет authenticated OctoPrint/service scanning, JWT/password/refresh, vault и долгоживущего credential workflow. Ключ не устанавливает physical identity и не квалифицирует реальный профиль. Реальные adapters/каталог/registry binding и испытательный стенд остаются следующими задачами.

Managed HTTP header требует строку; SecureString/Dispose не гарантируют обнуление всех копий, отсутствие OS dumps/pagefile или защиту от скомпрометированной ОС. WebView2 и CLI staging остаются disk-backed. Полный OS sandbox, доказанный air-gap и соответствие КИИ не заявляются. Физическая печать отключена; reference CLI ограничен исходной встроенной втулкой/pinned профилем.
