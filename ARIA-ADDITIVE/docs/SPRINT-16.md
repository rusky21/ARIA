# Спринт 16 — уточнение сведений об оборудовании

Принят 25 октября 2026. **Приблизительная готовность расширенного продукта — 35% (25–40%), ориентировочно +1 п. п. к 34%.** Это инженерный ориентир с широким диапазоном, без формальной взвешенной шкалы. Закрыт полный пользовательский сценарий двух операторских параметров, включая окно, host-политику, UI, проверки и комплект для показа.

Комплект: `release/ARIA-Additive-sprint-16/Aria.Additive.Desktop.exe`, вся папка целиком. Требуются .NET 10 Desktop Runtime x64 и WebView2. --demo запускает учебную подготовку и не сканирует сеть автоматически. [Протокол](EQUIPMENT-REVIEW.md).

## Что работает

- В паспорте кандидата появилась кнопка «Уточнить сведения». Она открывает настоящее тёмное WPF-окно с соплом FFF и кодом фактически загруженного материала.
- Для каждого поля независимы «Не менять», «Подтвердить значение», «Отозвать своё подтверждение». Исходное действие — не менять. Нет догадки о PLA/.4 мм. Отмена/Escape не записывают подтверждения. Сохранение требует допустимого ввода и явной отметки о сверке данных.
- Native parser принимает точку/запятую сопла, ограничивает диапазон и синтаксис; код материала нормализуется без путей/управляющих символов. UI показывает источник «Пользователь», expiry и изменённые значения, при этом не продлевает пропущенные поля.
- Bridge принимает только ScopeId, TargetId, ExpectedGeneration. Values, acknowledgement, source/kind/TTL через JSON не принимаются. Host капсула принадлежит одному workspace, одноразовая, ограничена UTC/monotonic deadline и сроком scope.
- Повторная проверка live network и Generation после окна отклоняет устаревшее подтверждение. Во время окна удерживаются busy и общий modal guard. Cancel/error/network revoke освобождают состояние через cleanup. 64 открытия на сеанс, включая отмены.
- Перезаписать или отозвать можно только свой operator-review источник в двух полях. Другие evidence сохраняются, конфликт не скрывается. Модель, технология, firmware и управляющее ПО через окно не редактируются; physical/start flags=false и qualified route не появляется.

## Проверки и кадры

**315 TS tests / 17 файлов, 249 Core и 15 MCP checks — 579, 0 failed.** Добавлено 24 TS + 21 Core. Typed C# review fixture проходит Zod. Strict TypeScript/Vite/native Release успешны, native 0 warnings. Новых dependencies нет; catalog suite/security audit в S16 не повторялись.

[Development smoke](../artifacts/sprint-16-development-smoke.json) и [packaged smoke](../artifacts/sprint-16-packaged-smoke.json): ok=true. Harness открыл пять настоящих native форм: отмена → подтверждение .6 мм/PLA → частичное изменение материала на PETG → отзыв обоих своих полей → отказ commit после смены сети во время формы. Native controls управляются fixture harness, не человеком и не реальным принтером. Все loopback формы явно помечены тестовыми. Эти уточнения создали **0 HTTP requests**; прежний network сценарий сохранил 1 UDP / 4 HTTP суммарно и отсутствие LAN.

Сохранены 7 runs/5 completions, 3D/STL/section, 24 orientations/preview/new hash/stale, MCP → настоящий PrusaSlicer/export/cancel/retry, keyboard/inert/focus wrap и layout checks пяти размеров/масштабов. Добавлен прогон пяти размеров/масштабов после подтверждения полей. Native form, web-карточка и компактный scroll view визуально просмотрены. [Новые raw кадры](../artifacts/portfolio-sprint-16-review/INDEX.md); прежние galleries и user case/RAR сохранены.

Reference artifact packaged прогона: 2 629 690 bytes, SHA256 `ed1bd92aa0a844b273036bab67427a7bdfc206129c544595f26d8585d35da897`, engine 4563.8465 ms, WebView2 155.0.4283.62. MCP 3 sessions / 8 successful tools / 13 progress / 2 cancellation / 0 active. Это один synthetic reference run, не квалификация оборудования.

[Package hashes](../artifacts/sprint-16-package-verification.json): 1173 hash-listed файла, 268 790 698 bytes, все совпали. [Машинная сводка](../artifacts/sprint-16-verification.json). Checkpoint: `checkpoints/2026-10-25-sprint-16-equipment-review`.

## Граница и следующий этап

Сведения оператора относятся к сетевому кандидату и краткому сеансу. Это не аутентифицированная identity, постоянный профиль или физическая калибровка. Автоматически по-прежнему определяется только Klipper host software version; nozzle/material в S16 задаются человеком, не сканером. Для новых аппаратных параметров нужны bounded adapters и реальный стенд; затем credentials, registry/compatibility/qualified route, реальные профили/форматы, AI, production queue и installer/update/support. Другие технологии печати перечислены в модели данных, но этим спринтом не получают драйвер.

Legacy whole-snapshot registry не подключён автоматически к candidate facts. Reference-only CLI разрешён только для исходной встроенной втулки и pinned profile; новых полномочий для user/rotated STL нет. Disk-backed WebView2/CLI, отсутствие полного OS sandbox/доказанного air-gap/КИИ-сертификации остаются прежними ограничениями.
