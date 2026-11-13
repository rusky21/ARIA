# Спринт 9 — сложное ядро и 3D

24 октября 2026. Завершён; остановка по просьбе пользователя. Готовность расширенного продукта и дельта в процентах не рассчитаны. Исторические 55% относятся к прежнему MVP.

## Реализовано

- Host-only EquipmentRegistry: собственные IDs, до 64 экземпляров, bounded snapshots, происхождение целого снимка, canonical SHA-256 конфигурации, revision/generation, защита A → B → A, TTL 2 минуты, отзыв assessments при обновлении/удалении. Intent привязан по всем полям; вложенные массивы копируются. Неверный UTF16 не попадает в fingerprint через замену символов.
- Реестр не принимает квалификацию маршрута от caller; route=null. Нет сетевого сканирования, UI оборудования или допуска к физической печати. Evidence enum — внутренний API доверенного host, не доказательство из renderer/LLM. Подробности: [EQUIPMENT.md](EQUIPMENT.md).
- Интерактивное сечение Z настоящего STL: clipping в solid/wire/points, отдельный worker, debounce 120 мс, deadline 3 с, отмена устаревших расчётов, диагностика открытых/неоднозначных контуров. Лимит 100 000 граней проверен на предельном массиве. Исходные данные модели и server pipeline не меняются.
- Камера учитывает оба угла обзора и размер модели. Высота сечения отсчитывается от нормализованного основания; до подтверждения единиц показываются единицы STL. Closed не означает printable; самопересечения, площадь заполнения, толщина стенок и траектории не вычисляются. [GEOMETRY-SECTION.md](GEOMETRY-SECTION.md).

## Приёмка

157 TypeScript tests (8 файлов), 137 Core checks + 15 MCP checks, 10 catalog checks — все прошли. TypeScript/Vite и .NET Release build без ошибок; .NET без предупреждений. C# contract probe: 13 событий и equipment fixtures. Пакеты зависимостей не изменены; vulnerability audit не повторялся.

[Оконный тест финального комплекта](../artifacts/sprint-9-packaged-smoke.json): ok=true. Сечение closed → ambiguous → closed, последняя высота после быстрых изменений, три режима просмотра, пять размеров/масштабов и клавиатурные вкладки. 6 runs / 4 completions, настоящий MCP → reference CLI → host export, отмена CLI и retry. MCP: 3 sessions, 8 successful tools, 13 progress, 2 cancellations, active=0. Физические принтеры не подключались. Native Save dialog вручную не проходился; export authority проверена существующим host test flow.

Первый запуск внутри агентской песочницы завершился DESKTOP_STARTUP_TIMEOUT до навигации WebView2. Повторный build-output и финальный packaged smoke прошли вне песочницы; CSP/origin/sandbox приложения не ослаблялись. Снимки section и layout 125% просмотрены.

Комплект: release/ARIA-Additive-sprint-9/Aria.Additive.Desktop.exe; все 1173 файла SHA256.json проверены, 268 222 421 байт. Research catalog в комплект не включён. Требуются установленные .NET 10 Desktop Runtime и WebView2; это development-комплект, не готовый установщик.

## Продолжение

Сложные следующие блоки: read-only discovery scopes/identity/auth, per-fact provenance/freshness; host route qualification; BVH/intersections и host-bound orientation/placement. Простую UI-интеграцию можно передать Gemini по [GEMINI_HANDOFF.md](GEMINI_HANDOFF.md). Не объявлять 453 модели аппаратно поддержанными и не снимать synthetic guard.

[Точка продолжения](../checkpoints/2026-10-24-sprint-9-hard-foundation/RESUME.md). Доноры не менялись; commit и новые чаты не создавались; subagents не использовались.
