# Продолжение после спринта 6

23 октября 2026. **MVP около 51%, +1 п. п. от 50%.** Веса прежние: desktop/интерфейс 13→14, остальные блоки без изменений. Спринт переноса выбранного дизайна завершён. [План](../../PLAN.md), [SPRINT-06](../../docs/SPRINT-06.md), [DESIGN](../../docs/DESIGN.md), [PROGRESS](../../docs/PROGRESS.md).

## Принятая сборка

`release/ARIA-Additive-sprint-6/Aria.Additive.Desktop.exe`, вся папка целиком. 1164 hash-listed файла, 266 000 075 байт. Требуются установленные .NET 10 Desktop Runtime x64 и WebView2; SDK/Node/внешний браузер пользователю не нужны. Portable PrusaSlicer 2.9.6/reference/worker включены. Старые комплекты сохранены; промежуточный вариант UI — sprint-6-preview.

Композиция «Холст и инспектор» основана только на трёх последних референсах пользователя: автомобильная телеметрия, System Performance и SurveilTrack. Ранний Deerflow исключён. Самостоятельный эскиз в разговоре не был реализацией; после команды «продолжаем работу» UI перенесён в настоящий desktop.

## Что изменилось

App.tsx/Viewer.tsx/styles.css: большой холст, карточка модели с import/units/photo, правый inspector route/material/printer/requirements/run/cancel, раскрываемые отчёты и нижние параметры/G-code/demo queue. Solid/wire/points используют настоящую geometry STL, ресурсы освобождаются; OrbitControls сохранены. Вкладки доступны с клавиатуры. Малые окна/масштабирование перестраивают layout и используют вертикальную прокрутку. Температуры подписаны как профиль, время как расчёт; физическая печать закрыта.

desktop.mjs очищает только проверенную build/ui перед MSBuild, исключая старые hashed assets из поставки. package README обновлён. Native MainWindow smoke расширен проверкой размеров/режимов/вкладок и screenshot capture; app background совпадает с renderer. Прежняя SSR guard-проверка не зависит от порядка option-атрибутов. Зависимости/DTO/11 bridge commands/C# pipeline/authority guards прежние.

## Доказательства

106 TS / 104 native checks / 13 C# event variants, все прошли. TS/Vite/.NET Release без ошибок/предупреждений. Итоговый packaged artifacts/sprint-6-desktop-smoke.json ok=true: 6 runs / 4 completions, реальный reference slice/export, stale denial, наблюдаемый CLI PID 4532 и его отмена, успешный retry, demo queue, units/catalog/geometry.

Последний G-код 2 629 690 байт, 5 356,9959 мс; SHA-256 `8d890e91d5b215b28ce5e614262858ba122b5b1afbbda9eebc93500ecbabf1ca`, совпадает с host receipt. Файл synthetic-only и исключён из source ZIP. Все package hashes повторно проверены; extras нет, assets совпали с dist, index с подготовленным CSP host UI.

Пять сочетаний WPF size / WebView zoom приняты без horizontal overflow. CSS viewports 1466×923, 1266×763, 886×614, 1173×738, 977×615; Windows display scale 125%, отдельный системный DPI не переключался. Нативные диалоги человеком не проверялись. WebView/ACL smoke выполнялся разрешённо вне агентской песочницы, защиты не отключались. JSON/PNG/parameters/result/points/layout PNG в artifacts.

## Следующий функциональный спринт

Локальный MCP поверх существующих services/coordinator с текущими reference-ограничениями; далее контролируемый Ollama стык. Production queue с approval/idempotency/driver отдельно. Получить ТЗ/профиль оборудования/5D и согласование использования предварительных наработок. Прочитать GEMINI_HANDOFF.md/JURY_QA.md; не переписывать готовые engine/bridge/coordinator и не подменять реальную работу mock-флагом.

Нет промышленного профиля, оборудования, MCP/LLM, production queue, полного OS restricted identity/egress deny/hard disk quota/RAM filesystem/secure erase/clean offline installation. Stage/export/WebView2 disk-backed. Ограничения native import path и renderer JSON report сохранены. UI нуждается в ручной приёмке диалогов и расширенной accessibility/DPI-матрице.

Донорские AI-SUPPORTER-* не менялись. Git commit не создавался; ARIA-ADDITIVE остаётся untracked в root Git. Source ZIP и SHA-256 рядом; исключены caches/vendor/runtime/releases/bin/obj/node_modules, предыдущие ZIP, stage-файлы и G-коды. Для восстановления CLI нужен отдельно подготовленный vendor/cache по pinned manifest. Другой чат/автоматизация не создавались. Чат вопросов жюри прежний: 01a16570-e004-7031-9a59-42da5b3711da.
