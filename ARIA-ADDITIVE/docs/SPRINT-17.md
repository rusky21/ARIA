# Спринт 17 — чтение параметров Klipper

Принят 25 октября 2026. **Ориентир готовности расширенного продукта — около 36% (25–40%), приблизительно +1 п. п. к 35%.** Это не формальная взвешенная шкала. Принят законченный read-only сценарий одного семейства сервисов, не универсальное определение всех принтеров.

Комплект: `release/ARIA-Additive-sprint-17/Aria.Additive.Desktop.exe`, вся папка целиком. Нужны .NET 10 Desktop Runtime x64/WebView2. --demo не сканирует сеть автоматически. [Протокол](EQUIPMENT-INSPECTION.md).

## Изменения

- У Moonraker-кандидата есть «Считать параметры Klipper». Native окно объясняет запрос и требует отдельного разрешения; отказ не отправляет HTTP. Веб-часть передаёт только scope/target/generation/operation IDs, без URL/params/headers/credentials/approved.
- Один фиксированный GET получает версию основного объекта mcu, активный extruder и настроенный nozzle для этого extruder. Отсутствующие поля неизвестны. Модель/технология/фактический материал не угадываются, установленное сопло не заполняется из конфигурации.
- Паспорт v2 содержит восемь полей; старые six-field/v1 packets не принимаются. Установленное и настроенное сопло показаны рядом, расхождение актуальных значений вызывает сообщение для сверки. Это не решение о совместимости и не print permission.
- Service probes и новый reader используют общий bounded HTTP/JSON transport. Сохранены source bind/TLS, отсутствие DNS/proxy/cookies/auth/redirect/decompression, 2s connect/3s request, actual body 64 KiB, strict UTF-8/JSON/duplicate/depth/string/count/type limits. Макросы/сырые настройки не публикуются, не записываются в файл и не исполняются.
- Native reservation удерживает busy до cleanup, связана с exact generation/network/UTC/monotonic lease и одноразовым InspectionId. Cancel работает до начала чтения и во время I/O. Terminal publication запечатывается под lock: поздняя отмена не возвращает успешный ответ отмены после commit.
- Source=moonraker-status/device-report атомарно пишет только три claims; неудачный завершённый read отзывает именно их. Cancel/decline не освежают данные, operator-review/service-info сохраняются. В Zod усилена проверка завершающих control/newline символов в IDs/version/extruder.

## Приёмка

**344 TS tests в 18 файлах, 267 Core и 15 MCP checks — 626, 0 failed.** Добавлено 29 TS + 18 Core. Повторены прежние service-probe tests после выделения общего транспорта. C# typed v2/inspection fixtures проходят Zod. Strict TypeScript/Vite и native Release 0 warnings. Новых dependencies нет; catalog suite/security audit не повторялись.

[Development smoke](../artifacts/sprint-17-development-smoke.json) и [packaged smoke](../artifacts/sprint-17-packaged-smoke.json): ok=true. Финальный packaged run включает closing guard. Три настоящих native consent окна: decline без GET → разрешение/held GET/cancel → retry/параметры. Fixture содержит extruder=.8 и active extruder1=.4, поэтому проверен выбор нужной секции. Сырые macro/private fields не попадают в UI. Затем пять S16 review окон: .6/PLA, partial PETG, withdrawal, network revoke. При .6/.4 показано расхождение, config не скопирован в actual nozzle.

Это собственный synthetic loopback, без LAN и железа. Суммарно 1 UDP / 6 HTTP: три прежних explicit scans, один mDNS adoption probe, два inspection GET (cancel + success). Operator review по-прежнему не отправляет HTTP. Native consent и сообщение о расхождении визуально просмотрены. Пять размеров/масштабов workspace/discovery/passport и подтверждённой карточки проходят layout checks; vertical scroll сохраняется.

Сохранены 7 runs/5 completions, 3D/STL/section, 24 orientations/новая STL/hash/stale, настоящий MCP → CLI/export/cancel/retry, focus/inert/keyboard. MCP: 3 sessions / 8 successful tools / 13 progress / 2 cancellation / 0 active. Packaged reference G-code: 2 629 690 bytes, SHA256 `aaa5beedf4f2f5d17aec6bab7dc546807c85fa88295f39f7897fb5c5c095e065`, CLI 3682.8178ms, WebView2 155.0.4283.62; это один synthetic run, не аппаратный benchmark.

[Package verification](../artifacts/sprint-17-package-verification.json): 1173 hash-listed файла, 268 867 375 bytes, hashes совпали. [Машинная сводка](../artifacts/sprint-17-verification.json), [raw кадры](../artifacts/portfolio-sprint-17-klipper/INDEX.md). Source checkpoint: `checkpoints/2026-10-25-sprint-17-klipper-inspection`.

## Что ещё не готово

Нужны реальные испытания Moonraker/Klipper, больших configs/TLS/firewall/routing и физической identity. Primary MCU version не описывает все контроллеры, бренд или модель принтера. В settings может быть старое/неверное значение; согласие пользователя и API не дают print authority. Новый reader не драйвер всех технологий и не меняет настройки принтера.

Legacy registry/compatibility/qualified route по-прежнему отдельно. Следующие блоки — дополнительные bounded adapters, credentials, physical identity/catalog mapping и связь с проверенными профилями/стендом; затем AI, production queue, installer/update/support. Reference-only CLI всё ещё допускает только исходную встроенную втулку и pinned profile. Disk-backed WebView2/CLI, отсутствие полного OS sandbox/доказанного air-gap/КИИ-сертификации остаются ограничениями.
