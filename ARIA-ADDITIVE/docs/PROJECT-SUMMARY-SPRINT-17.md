# ARIA Additive — фактическое состояние после S17

25 октября 2026. Windows desktop прототип .NET 10/WPF/WebView2 + React 18/Three.js, dark-only «Холст и инспектор». Цель — самостоятельный продукт для разных принтеров/технологий с установщиком и поддержкой. Ориентир **36% (25–40%), +1 п. п.** после S17; формальной шкалы нет. Donor AI-SUPPORTER-* и пользовательский case/RAR сохранены.

Готовы локальные STL importer/viewer, bounded host validation, worker-сечение, 24 осевые ориентации/preview/отдельная проверенная STL и stale revocation. Есть учебные профили/чат/очередь и настоящий private MCP с тремя tools → PrusaSlicer 2.9.6 для исходной встроенной втулки/фиксированного профиля → host export. Requirements ещё не оптимизируют параметры через AI; физическая печать закрыта.

Оборудование: native-approved explicit IP либо bounded one-shot mDNS OctoPrint/Moonraker, source/chain/TTL checks, dedup/ID-only adoption, HTTP probe, cancel/retry/network revoke. RAM-паспорт теперь v2/eight fields, per-fact provenance/freshness/conflict. Native review позволяет явно подтвердить/отозвать своё сопло и материал. Это кандидат сервиса, не аутентифицированный physical instance.

S17: отдельный native-approved read Moonraker/Klipper. Один fixed bounded GET извлекает primary mcu version, active extruder и configured nozzle для него. Controller host version по-прежнему отдельно. Configured nozzle не копируется в installed; свежие различные значения дают сообщение о сверке. Raw config/macros не публикуются и не исполняются. Decline/cancel/malformed/timeout/auth/replay/stale states учтены; credentials ещё нет.

Исследовательский каталог: 453 Orca model records в 71 bundle, quarantined metadata; это не 453 аппаратно поддержанных принтера. Runtime его не исполняет/не пакует как квалифицированные profiles. Legacy registry/compatibility и candidate facts не образуют qualified route автоматически.

Приёмка: 344 TS / 267 Core / 15 MCP, 0 failed; typed C#/Zod fixtures, strict frontend/native Release 0 warnings. Development и packaged smoke ok=true: native consent/cancel/retry, параметры, .6/.4 warning, пять operator review forms, прежние 3D/MCP/CLI/export/cancel/retry. Только synthetic loopback, без LAN/железа. Новый HTTP transport общий со старым prober, старые проверки повторены. Новых dependencies нет; catalog/security audit заново не выполнялись.

Комплект: `release/ARIA-Additive-sprint-17/Aria.Additive.Desktop.exe`, вся папка. 1173 hash-listed files / 268 867 375 bytes. .NET 10 Desktop Runtime x64/WebView2 пока отдельно установлены. Это portable development build без production installer/подписи. --demo не сканирует сеть автоматически.

[Кадры S17](../artifacts/portfolio-sprint-17-klipper/INDEX.md) и прежние galleries S11–16 сохранены. Тестовые устройства помечены synthetic. Фактическое описание не смешивать с editorial future-target CASE_PORTFOLIO_SUMMARY.

Дальше: реальный стенд, credential handling, другие adapters/MCU/identity/catalog mapping, registry/compatibility/qualified routes и реальные profiles/formats; AI, production queue, installer/update/support. Disk-backed staging/WebView2/export остаются; нет RAM-only/complete OS sandbox/доказанного air-gap или КИИ-сертификации.

[План](../PLAN.md), [S17](SPRINT-17.md), [inspection policy](EQUIPMENT-INSPECTION.md), [проверки](VERIFICATION.md).
