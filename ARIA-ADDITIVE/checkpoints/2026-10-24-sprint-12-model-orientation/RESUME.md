# Продолжение ARIA Additive после спринта 12

24 октября 2026. Последний запрос пользователя — продолжать работу; завершён один сложный спринт ориентации. Донорские AI-SUPPORTER-проекты не изменены. Не создавать подагентов без явной инструкции пользователя/AGENTS.

## Текущее состояние

Готовность расширенного продукта приблизительно 31% (25–35%), ориентировочно +1 п. п. к 30%. Шкала не формальная; старые 55% — исторический MVP. После каждого спринта сообщать готовность и объяснять delta.

Принятый комплект: release/ARIA-Additive-sprint-12-accepted/Aria.Additive.Desktop.exe, сохранять папку целиком. Требуются .NET 10 Desktop Runtime x64 и WebView2. --demo запускает обычный demo-маршрут; default показывает модель до подготовки. Не использовать промежуточные sprint-12 и sprint-12-final как принятый комплект.

Работают host model.placement/model.rotate, 24 proper rotations, preview без изменения STL, применение к проверенной копии, новые modelId/hash, отзыв старого результата, section новой сетки и повторный demo. Host выбирает матрицу по собственному receipt: renderer отправляет только IDs/revision. Учебные области не являются подтверждёнными физическими принтерами. Исходный STL остаётся в SessionModels, до восьми разных моделей в сеансе. Истинный CLI по-прежнему только для оригинального builtin hash; после поворота закрыт.

196 TS / 170 Core / 15 MCP checks, 0 failed; C# fixtures, typecheck, Vite и .NET Release прошли, .NET без предупреждений. Packaged smoke ok=true: 7 runs/5 completions, orientation/section/stale/demo/reference denial и настоящие MCP/CLI/export/cancel/retry. MCP 3 sessions/8 successes/13 progress/2 cancels/0 active. Все 1173 hash-listed файла комплекта (268379777 bytes) проверены.

Смотреть docs/SPRINT-12.md, MODEL-ORIENTATION.md, PROGRESS.md, PROJECT-SUMMARY-2026-10-24.md и GEMINI_HANDOFF.md. Дополнен отсутствовавший отчёт docs/SPRINT-11.md. Архивы S10 и старые папки кейса не переписывались. docs/CASE_PORTFOLIO_SUMMARY.md — редакционный будущий completed-product текст, не фактическая готовность.

Три новых PNG: artifacts/portfolio-sprint-12-orientation; основной кейс S11: artifacts/portfolio-sprint-11-dark и отдельная ../ARIA-Additive-Case. Только raw captures настоящего приложения, без ретуши.

## Следующий сложный пакет

Host workflow разрешённых NIC/mDNS/USB scopes, service candidates, credentials, точная physical identity и per-fact freshness. Затем реальный adapter/профили/route qualification/испытание принтера. Пользователь не сообщает модель принтера заранее и ожидает сканирования; не подменять это выдуманным устройством. Prober сейчас выполняет только ограниченные fixed GET к host-approved IP, не создаёт физический паспорт. Фактический LAN scan и печать не выполнялись.

Не снимать synthetic hash guard, не принимать CLI flags/матрицу/путь/bytes из renderer, не выдавать canStartPrint=true. Нет локальной LLM, production queue/driver, готового установщика, полной OS sandbox/air-gap/storage certification. Disk-backed CLI/WebView2 остаются.

## Восстановление

Архив source-sprint-12-checkpoint.zip содержит исходники/контракты/catalog/research/docs и выбранные отчёты/галереи. Он исключает dependencies, bin/obj, dist, vendor/download caches, release, runtime profiles/jobs, другие checkpoints и G-code. Packaged комплект хранится отдельно; это не резервная копия всей среды. SHA-256 sidecar и проверка содержимого ZIP — рядом. Первичная подготовка зависимостей требует сети или сохранённых локальных caches.

В development окружении с Node/.NET SDK: npm ci; npm run slicer:prepare; npm run mcp:prepare; npm run verify:contracts; npm test; npm run desktop:test; npm run desktop:build. Для WebView2 smoke агентская sandbox ранее не завершала startup: запускать собственный проверенный комплект вне неё через approval auto-review, не ослабляя CSP/origin/TLS/ACL.
