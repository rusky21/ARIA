# Продолжение после спринта 14

24 октября 2026. Запрос пользователя — следующий спринт. Принят первый автоматический mDNS путь без ввода IP. Не создавать подагентов без явной инструкции пользователя/AGENTS. Донорские AI-SUPPORTER-проекты не изменены.

Оценка расширенного продукта около 33% (25–35%), ориентировочно +1 п. п. к 32%. Шкала не формальная; старые 55% относятся к меньшему MVP. После каждого спринта сообщать готовность и основание delta. Пользователь хочет продукт для других пользователей с установщиком/поддержкой, desktop, только тёмную тему и композицию «Холст и инспектор». Модель личного принтера заранее не сообщает: программа должна получать надёжные сведения сама.

## Принятый комплект

release/ARIA-Additive-sprint-14/Aria.Additive.Desktop.exe. Нужна вся папка, .NET 10 Desktop Runtime x64 и WebView2. --demo запускает обычную учебную подготовку, без автосканирования сети. Сетевой поиск начинается только после выбора разрешённого интерфейса пользователем.

259 TS в 15 файлах / 205 Core / 15 MCP, 0 failed. Typecheck/Vite/.NET Release успешны, .NET без предупреждений. C# mDNS fixture принимается Zod, прежние fixtures сохранены. Новых dependencies нет; catalog suite и security audit не повторялись.

artifacts/sprint-14-packaged-smoke.json: ok=true. Собственный UDP query получил два объявления одного HTTP endpoint, UI объединил их в один candidate; ID-only adoption привело к одному fixed HTTP GET; network change убрал результат. Прежний explicit-IP маршрут дал ещё 3 HTTP requests (success/cancel/retry). Реальная LAN и принтеры не опрашивались; actual multicast/firewall/VPN/TLS/real-NIC picker interaction не квалифицированы.

Прежние 7 runs/5 completions, STL rotation/new hash/section/stale, настоящие MCP/CLI/export/cancel/retry сохранены. MCP 3 sessions/8 successes/13 progress/2 cancellation/0 active. Все 1173 hash-listed файла (268662105 bytes) проверены. Reference G-code: 2629690 bytes, SHA256 19aec42354d539cee4f8ad06cf6513b526a7a1be00012393043c8aaff7ca52e4, engine 3632.7849 ms.

## Что реализовано

BoundedDns / MdnsUdpChannel / MdnsBrowseEngine / MdnsWorkspace, native NIC picker для поиска, frontend mdns DTO/bridge/EquipmentPanel. Только one-shot legacy-unicast IPv4 mDNS двух типов: _octoprint._tcp.local и _moonraker._tcp.local. Socket source-bound, исходящий multicast interface задан, ephemeral port !=5353, destination224.0.0.251:5353, TTL255. Ответы source port5353 и expected ID/questions. Нет системного DNS resolver или TCP fallback.

PTR→SRV→A chain раздельно по sender; A address обязан совпасть с sender. Нет delegated/proxy host admission. Missing SRV/A получают ограниченные follow-up вопросы .local. TXT credentials/path/model/vendor не извлекаются; имена не экспортируются в bridge. Полная аппаратная identity неизвестна, physicalIdentityConfirmed=false / canStartPrint=false. В registry эти результаты не пишутся.

Лимиты: 2с, DNS body9000 bytes, до64 обработанных пакетов/128KiB (65-й фиксирует limit), records64/packet, name255 expanded bytes/32labels/label63, decoder64 steps + backward known-boundary pointers, senders32/cache256, unique questions16/до15send, candidates16. TTL каждого RR capped10sec, goodbye TTL0 удаляет запись. Partial/flooded cohort не публикуется. Monotonic expiry введена для DNS TTL и обеих network scopes (5min), совместно с UTC checks. Legacy режим не равен полному Bonjour stack.

Bridge mdns.state/configure пустые, browse scopeId/browseId, cancel browseId, adopt scopeId/browseId/candidateId. Endpoint/TXT/port/headers/credentials/fixture не принимаются из renderer. Adopt потребляет candidate ID, revalidates TTL/NIC/exclusions и создаёт HTTP scope по собственной tuple; HTTP сейчас без TLS для автоматически найденного endpoint. Для HTTPS/особых портов есть ручной путь; TXT reverse-proxy path не используется.

Network change отзывает обе области, отменяет работу и уведомляет UI через discovery.changed. Нет постоянного polling. Desktop facade дополнительно проверяет busy после закрытия native modal, чтобы nested message loop не ослаблял сериализацию.

20 новых Core checks включают 2500 random +1500 mutational DNS samples, all-prefix truncation, compression/bounds/UTF8, настоящий UDP loopback с follow-ups, dedup, delegated/foreign rejection, TTL/goodbye, IDs/replay, cancel/cleanup и limits. 29 новых TS tests проверяют C# fixtures/correlation/adoption/cancellation. Один ранний negative test разделён на отдельные cohorts: разные сервисы одного host могут законно разделять A record; запрещён именно переход к адресу, отличному от sender.

## Что читать и делать дальше

Прочитать docs/MDNS.md, SPRINT-14.md, PLAN.md, PROGRESS.md, PROJECT-SUMMARY-2026-10-24.md и GEMINI_HANDOFF.md. Новые raw captures: artifacts/portfolio-sprint-14-mdns (4PNG). Старые S11/S12/S13 галереи и ../ARIA-Additive-Case не переписывались. CASE_PORTFOLIO_SUMMARY — редакционный будущий текст, не фактическая готовность.

Следующий сложный пакет: per-fact identity/provenance/freshness и безопасные read-only adapters/credential workflow, затем реальные профили/route и печатные испытания. Не считать TXT model/vendor, hostname или server version моделью станка, соплом или материалом. USB/другие типы/технологии, real multicast qualification, физическая identity, LLM, production queue/driver, установщик/offline support ещё впереди. Не снимать synthetic CLI hash guard и не давать canStartPrint=true.

24 rotations/preview/host STL copy/revalidation и section работают; до8 разных STL в сеансе. Настоящий CLI только для исходной встроенной втулки. Новые сетевые actions не меняют учебный printer/material/run revision. Все физические действия по-прежнему закрыты. Нет полной OS sandbox/egress/RAM-only/КИИ certification; CLI/WebView2 используют диск.

Архив source-sprint-14-checkpoint.zip содержит исходники/контракты/catalog/research/docs и выбранные отчёты/галереи. Исключены dependencies/bin/obj/dist, vendor/caches, release, runtime/jobs, checkpoints/G-code. Packaged комплект и caches хранятся отдельно; SHA256 sidecar и verification рядом. Первичная подготовка требует сети или готовых caches/feed. Не переписывать исторические архивы.

Development: npm ci; npm run slicer:prepare; npm run mcp:prepare; npm run verify:contracts; npm test; npm run desktop:test; npm run desktop:build. Native smoke WebView2 запускать вне агентской sandbox через auto-review, не ослабляя CSP/origin/TLS/ACL. --smoke-test создаёт собственные loopback TCP/UDP fixtures; normal/--demo их не создают.
