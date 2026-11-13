# Продолжение после спринта 13

24 октября 2026. Последний запрос пользователя — продолжать работу; принят мастер разрешённого сетевого опроса. Не создавать подагентов без явной инструкции пользователя/AGENTS. Донорские AI-SUPPORTER-проекты не изменены.

## Готовое состояние

Оценка расширенного продукта около 32% (25–35%), ориентировочно +1 п. п. к 31%. Шкала инженерная, не формальная; старые 55% относились к меньшему MVP. После каждого спринта сообщать готовность и основание изменения.

Принятый комплект: release/ARIA-Additive-sprint-13/Aria.Additive.Desktop.exe. Нужна вся папка, установленный .NET 10 Desktop Runtime x64 и WebView2. --demo запускает обычную учебную подготовку; он не сканирует сеть. Пользователь хочет desktop, только тёмную тему, простой характерный интерфейс и большую поддержку принтеров. Выбрана композиция «Холст и инспектор»; существующую тему/3D не пересоздавать.

NetworkScopeAuthority / DiscoveryWorkspace / WindowsNetworkInventory / DesktopDiscovery / native scope picker / EquipmentPanel реализованы. Выбор сети и до 8 явных IP выполняется в WPF-окне, не renderer. Source IPv4 bind, canonical/subnet/network/broadcast/gateway/self-address checks, TTL/revalidation, cancel/busy/replay/quotas. Отзыв сети доставляет strict discovery.changed notice, UI убирает старые результаты; постоянного polling нет. Сервисы остаются кандидатами: physicalIdentityConfirmed=false, canStartPrint=false, в EquipmentRegistry они не записываются.

Bridge: discovery.configure/state — пустой объект; scan — scopeId/scanId; cancel — scanId. Не добавлять URL/IP/NIC/port/headers/credentials/fixture из renderer. Ни авто-mDNS, ни sweep, ни USB, ни физическая identity пока не реализованы. Native scopes разрешают выбранные активные Ethernet/Wi-Fi RFC1918 IPv4 /8–30. Прочие частные адреса ОС исключены из targets. Bind source IP не равен полноценной ifIndex/routing/egress sandbox. Точная монотонная свежесть перед аппаратной authority ещё требует усиления.

Прежние функции сохранены: 24 proper rotations, preview без изменения STL, host применение в новую валидированную копию/hash с отзывом результата, новое сечение и повторный demo. Настоящий CLI только для оригинального builtin hash; после поворота закрыт. 8 различных STL в сеансе. Три MCP tools и guards не расширялись.

## Приёмка

230 TS в 13 файлах / 185 Core / 15 MCP checks, 0 failed. C# discovery fixture принимается Zod; остальные fixtures сохранены. Typecheck/Vite/.NET Release прошли, .NET без предупреждений. Новых dependencies нет; catalog suite/security audit не повторялись.

artifacts/sprint-13-packaged-smoke.json: ok=true; loopback server получил 3 fixed GET (success/cancel/retry), network change отозвал scope/UI results, keyboard trap/Escape/inert/focus restore прошли, 5 размеров/масштабов панели. Native picker отрисован на синтетическом inventory без одобрения targets/пакетов в изображённую сеть. Реальная LAN/принтеры не опрашивались. TLS certificates, реальные данные в native picker и clean offline installation не квалифицированы.

Прежний полный smoke: 7 runs/5 completions, orientation/section, настоящие MCP/CLI/export/cancel/retry. MCP 3 sessions/8 successes/13 progress/2 cancels/0 active. Все 1173 hash-listed файла (268506654 bytes) проверены. Reference G-code: 2629690 bytes, SHA256 009dd7b78dbda897d8b4d47f2b437144cc0b59ac6ab51b852f229a184bf2b2ac, engine 5174.5505 ms.

## Документы и продолжение

Прочитать docs/SPRINT-13.md, DISCOVERY-WORKFLOW.md, PROGRESS.md, PROJECT-SUMMARY-2026-10-24.md, GEMINI_HANDOFF.md и PLAN.md. Новые кадры: artifacts/portfolio-sprint-13-discovery (6 raw captures, fixture labels сохранены). Старые S11/S12 галереи и ../ARIA-Additive-Case не переписывались. CASE_PORTFOLIO_SUMMARY — редакционный текст о будущем готовом продукте, не фактическая текущая готовность.

Следующий сложный пакет: bounded mDNS выбранного NIC, service-candidate deduplication и per-fact identity/freshness. Затем credentials/native adapter, принятые реальные профили/route и печатные испытания. Пользователь не хочет заранее сообщать модель принтера: продукт должен обнаруживать её сам по надёжным данным. Не выдумывать сопло/материал/firmware из версии OctoPrint/Klippy или каталога. Сохранять unknown/unsupported и synthetic guard.

Нет LLM, production queue/driver, установщика, чистой offline-поставки, полной OS sandbox или сертификации. CLI staging/export и WebView2 disk-backed. Не объявлять RAM-only/КИИ/гостайну или совместимость всех технологий.

Архив source-sprint-13-checkpoint.zip — исходники/контракты/catalog/research/docs и выбранные отчёты/галереи. Исключены node_modules/bin/obj/dist, vendor/caches, release, runtime/jobs, checkpoints и G-code. Комплект и caches сохраняются отдельно; первичное восстановление зависимостей требует сети или готового feed. SHA256 sidecar и VERIFICATION.json рядом. Исторические архивы не переписывались.

В development среде Node/.NET SDK: npm ci; npm run slicer:prepare; npm run mcp:prepare; npm run verify:contracts; npm test; npm run desktop:test; npm run desktop:build. WebView2 smoke требует запуска собственного проверенного приложения вне агентской sandbox через auto-review; CSP/origin/TLS/ACL не ослаблять. --smoke-test создаёт только собственный loopback fixture; normal/--demo его не создают.
