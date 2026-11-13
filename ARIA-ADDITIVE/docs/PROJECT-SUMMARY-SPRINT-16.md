# ARIA Additive — фактическое состояние после S16

25 октября 2026. Самостоятельный Windows desktop прототип: .NET 10/WPF/WebView2 + React 18/Three.js, dark-only композиция «Холст и инспектор». Донорские AI-SUPPORTER-* и пользовательские материалы кейса не изменены. Цель — продукт с несколькими технологиями печати, установщиком и поддержкой. Приблизительный ориентир **35% (25–40%), +1 п. п.** после S16; формальной шкалы нет. Исторические 55% относились к меньшему хакатонному MVP.

Работают локальные STL importer/viewer, bounded host-валидация, точное координатное сечение в worker, 24 осевые ориентации/preview/отдельная проверенная STL и отзыв старого результата. Учебные профили, чат и очередь обозначены demo. Настоящий private embedded MCP с тремя tools вызывает закреплённый PrusaSlicer 2.9.6 только для исходной встроенной втулки/фиксированного профиля; G-код экспортируется host через native dialog. Это reference-only маршрут, без AI-оптимизации и физического старта.

Оборудование: native-approved интерфейс и явные IP либо bounded one-shot mDNS OctoPrint/Moonraker; sender/chain/TTL validation, dedup, ID-only adoption перед фиксированным HTTP, cancel/retry/network revoke. Пофактный RAM-паспорт различает unknown/reference/reported/confirmed/conflict/stale и сохраняет источник/время каждого значения. Автоматический факт пока только Klipper host software version; hostname/software/catalog не подтверждают физическую модель.

S16 добавил «Уточнить сведения»: настоящее системное тёмное окно для подтверждения сопла/материала и отзыва собственных evidence. Независимые действия полей, native validation, явная отметка сверки, отмена без записи, UTC/monotonic/generation/network guards и ID/generation-only bridge. Подтверждения действуют до 2 минут в текущем scope, не удаляют чужие evidence и не дают print authority. Legacy registry/route qualification пока отдельно.

Исследовательский каталог: 453 Orca model records в 71 bundle, только карантинная metadata с источниками/лицензиями. Это не 453 подключённых/поддержанных принтера; полные scripts/settings не импортируются в authority и каталог не включён в пользовательский комплект.

Приёмка: 315 TS / 249 Core / 15 MCP, 0 failed, C# fixtures/Zod/strict frontend/native Release 0 warnings. Development и packaged smoke прошли: пять native review forms на synthetic loopback, без LAN/железа и без новых HTTP; прежние geometry/MCP/CLI/export/cancel/retry сохранены. Новые native/card/compact кадры просмотрены. Новых dependencies нет, catalog suite/security audit не повторялись.

Текущий комплект: `release/ARIA-Additive-sprint-16/Aria.Additive.Desktop.exe`, вся папка; .NET 10 Desktop Runtime x64/WebView2 пока установлены отдельно. 1173 hash-listed files / 268 790 698 bytes, hashes проверены. Это portable development build без production installer/подписи. --demo не сканирует сеть автоматически.

Для кейса: [raw кадры S16](../artifacts/portfolio-sprint-16-review/INDEX.md), [основной dark комплект S11](../artifacts/portfolio-sprint-11-dark/INDEX.md), [3D orientation S12](../artifacts/portfolio-sprint-12-orientation/INDEX.md), [сетевые S13](../artifacts/portfolio-sprint-13-discovery/INDEX.md), [mDNS S14](../artifacts/portfolio-sprint-14-mdns/INDEX.md), [provenance S15](../artifacts/portfolio-sprint-15-passport/INDEX.md). Тестовые устройства явно отмечены; редакционный future-target CASE_PORTFOLIO_SUMMARY не выдавать за фактическую аппаратную готовность.

Далее: bounded physical-fact adapters и стенд, credentials, native review других параметров, registry/compatibility/qualified routes, реальные профили/форматы нескольких технологий; затем AI, production queue, installer/update/support. Полного OS sandbox/RAM-only/доказанного air-gap и КИИ-сертификации нет: staging/WebView2/export используют диск. Физическая печать отключена.

[План](../PLAN.md), [S16](SPRINT-16.md), [native review policy](EQUIPMENT-REVIEW.md), [проверка](VERIFICATION.md).
