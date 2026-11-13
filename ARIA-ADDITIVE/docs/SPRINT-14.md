# Спринт 14 — автоматический mDNS поиск

Принят 24 октября 2026. **Готовность расширенного продукта — приблизительно 33% (25–35%), ориентировочно +1 п. п. к 32%.** Закрыт первый путь обнаружения сервисов без ручного ввода IP: выбор сети → bounded mDNS/DNS-SD → candidate IDs → HTTP-проверка. Это инженерный ориентир без формальной взвешенной шкалы; физический принтер пока не подтверждён.

Комплект: `release/ARIA-Additive-sprint-14/Aria.Additive.Desktop.exe`. Сохранять всю папку, требуются .NET 10 Desktop Runtime x64 и WebView2. --demo запускает учебную подготовку, без автоматического сетевого поиска.

## Сложные части спринта

- Собственный ограниченный DNS codec: PTR/SRV/A, compression с проверкой label boundaries, UTF-8, header/counts/RDATA bounds и защита от malformed packets. TXT credentials/path/model не извлекаются.
- One-shot legacy mDNS transport: выбранный source IPv4/interface, multicast query, query IDs, проверка sender/subnet/port, capped TTL и ограниченные follow-up SRV/A. Нет зависимости от DNS сервера или нового внешнего SDK.
- Раздельные sender cohorts, полный chain, source=A binding, endpoint dedup и отказ от неоднозначного SRV. Partial/flooded cohort не становится частичным успешным списком.
- Native network scope и одноразовое adoption по IDs. Перед HTTP повторно проверяются сеть и monotonic TTL; renderer не передаёт endpoint, путь или credentials. Физические факты остаются unknown.
- Оба сетевых workspace используют monotonic expiry; network change отзывает UI-кандидаты. Сохранены ручные IP, cancel, keyboard/inert, геометрия и прежние guards.

[Полный протокол и ограничения](MDNS.md).

## Проверки

259 TypeScript tests в 15 файлах, 205 Core + 15 MCP checks, 0 failed. Добавлено 29 TS и 20 Core checks. В один native check входит 4000 random/mutational DNS samples; отдельно проверены все truncated prefixes валидного пакета. C# mDNS fixture принимается Zod. Typecheck/Vite/.NET Release успешны; .NET без предупреждений. Новых dependencies нет, catalog suite и vulnerability audit заново не выполнялись.

[Packaged smoke](../artifacts/sprint-14-packaged-smoke.json): ok=true. Один собственный UDP query получил два объявления одного endpoint; UI показал один candidate, adoption по IDs привёл к одному дополнительному настоящему HTTP GET, network change убрал результат. Это loopback fixtures, без реальной LAN. Сохранён прежний explicit-IP success/cancel/retry — три HTTP requests; суммарно fixture обработал четыре HTTP requests.

Полный прежний сценарий также прошёл: 7 runs/5 completions, ориентация/новая STL/hash/сечение/stale, настоящий MCP → CLI/export/cancel/retry. MCP: 3 sessions, 8 successful tools, 13 progress, 2 cancellation, 0 active. Проверены пять размеров/масштабов основного окна и оборудования, focus/keyboard/tabs и viewer modes. Новый mDNS-экран визуально просмотрен.

Reference G-код этого запуска: 2 629 690 байт, SHA-256 `19aec42354d539cee4f8ad06cf6513b526a7a1be00012393043c8aaff7ca52e4`, engine 3632.7849 мс. Это параметры конкретного стендового запуска.

[Hash manifest](../artifacts/sprint-14-package-verification.json): 1173 файла, 268 662 105 байт, все hashes проверены. [Общая запись](../artifacts/sprint-14-verification.json), [четыре новых кадра](../artifacts/portfolio-sprint-14-mdns/INDEX.md). Исходники/RESUME — `checkpoints/2026-10-24-sprint-14-mdns-discovery`.

## Граница результата

Первый resolver поддерживает только IPv4 и два известных service types, короткие legacy unicast replies и простые root HTTP endpoints. Он не является полным Bonjour stack и не проверен на реальной multicast-LAN/железе. Нет USB, credentials, достоверной модели/firmware/nozzle/material, production queue, установщика и допуска к физической печати. mDNS не даёт CanStartPrint и не пишет аппаратные facts в registry. Настоящий CLI остаётся ограничен исходной встроенной втулкой.

Следующий сложный пакет — provenance/freshness каждого факта и безопасные adapters для точной physical identity, затем credentials/реальные профили и стендовые испытания. Не считать имя объявления, TXT model/vendor или версию сервера паспортом принтера.
