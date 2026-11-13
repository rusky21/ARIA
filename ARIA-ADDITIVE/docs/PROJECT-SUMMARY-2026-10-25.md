# ARIA Additive — фактическое состояние на 25 октября 2026

Windows desktop прототип: .NET 10/WPF/WebView2 + React 18/Three.js, тёмная композиция «Холст и инспектор». Отдельная кодовая база; донорские AI-SUPPORTER-* не изменены. Цель — самостоятельный продукт с поддержкой разных моделей/технологий, установщиком и сопровождением. **Ориентир готовности 34% (25–35%), +1 п. п. после S15**, без формальной шкалы. Исторические 55% описывали меньший хакатонный MVP.

Работают локальный STL importer/viewer, ограниченная host-валидация, точное координатное сечение в worker, 24 ориентации/preview/новая проверенная STL и отзыв старых результатов. Учебные профили/чат/очередь обозначены как demo. Настоящий private embedded MCP использует три инструмента и вызывает PrusaSlicer 2.9.6 только для исходной встроенной втулки и фиксированного профиля; host экспортирует принадлежащие ему bytes через native dialog. Это reference-контур без физического старта и без произвольной оптимизации требований.

Оборудование: native разрешение интерфейса, bounded one-shot IPv4 mDNS для OctoPrint/Moonraker, sender/TTL/chain validation, dedup и ID-only adoption перед фиксированным HTTP; есть ручные IP, отмена/retry и сетевой отзыв. Спринт 15 добавил пофактный RAM-паспорт, provenance/conflict/freshness и read-only UI. Автоматически читается только Klipper host software version из уже используемого printer/info. Модель/прошивка платы/технология/сопло/фактический материал остаются unknown. Ни mDNS, ни software version не подтверждают физический экземпляр.

Каталог: карантинное исследование Orca vendor indexes, 453 модельные записи в 71 bundle. Это metadata, не 453 поддержанных или проверенных устройства. Скрипты/полные профили не исполняются и исследовательский каталог не включён в пользовательский комплект. Новые facts пока не переводятся автоматически в legacy compatibility/qualified slicing route.

Приёмка: 291 TS / 228 Core / 15 MCP, 0 failed; strict typecheck/Vite/.NET Release успешны. Development и packaged оконные smoke прошли, включая 3D, orientation/stale, реальные MCP/CLI/export/cancel/retry, network fixtures и паспорт. Реальных LAN/принтеров в испытаниях не было. Пять размеров/масштабов, source/compact кадры просмотрены. Сетевые демонстрации явно подписаны synthetic loopback/тестовый UDP.

Текущий комплект: `release/ARIA-Additive-sprint-15/Aria.Additive.Desktop.exe`, сохранять всю папку; --demo запускает учебную подготовку. .NET 10 Desktop Runtime x64 и WebView2 пока нужны установленными. 1173 hash-listed файла, 268 721 831 байт, hashes проверены. Это portable development build без подписи, не production installer.

Для кейса: [новые кадры S15](../artifacts/portfolio-sprint-15-passport/INDEX.md), [основной тёмный комплект S11](../artifacts/portfolio-sprint-11-dark/INDEX.md), [orientation S12](../artifacts/portfolio-sprint-12-orientation/INDEX.md), [network S13](../artifacts/portfolio-sprint-13-discovery/INDEX.md), [mDNS S14](../artifacts/portfolio-sprint-14-mdns/INDEX.md). Фактическое описание отделять от сохранённого ранее editorial/future-target CASE_PORTFOLIO_SUMMARY. Старые материалы и пользовательский кейс/RAR сохранены.

Дальнейший сложный этап: достоверные hardware facts и native подтверждения, credentials, registry/route binding и испытательный стенд, затем реальные профили/форматы нескольких технологий, AI, production queue, установка/обновление/поддержка. Текущий Job Object/ACL — ограничение процесса, не полный OS sandbox; staging/WebView2/export используют диск. Нет утверждения о RAM-only, доказанном air-gap, КИИ-сертификации или промышленной готовности.

[План](../PLAN.md), [приёмка S15](SPRINT-15.md), [правила facts](EQUIPMENT-FACTS.md), [общая проверка](VERIFICATION.md).
