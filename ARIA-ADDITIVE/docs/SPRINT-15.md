# Спринт 15 — пофактный паспорт кандидата

Принят 25 октября 2026. **Приблизительная готовность расширенного продукта — 34% (25–35%), ориентировочно +1 п. п. к 33%.** Это инженерная оценка без формальной взвешенной шкалы. Закрыта вертикаль host-owned facts → read-only bridge → provenance UI, а не универсальное определение всех физических принтеров.

Комплект: `release/ARIA-Additive-sprint-15/Aria.Additive.Desktop.exe`, вся папка целиком. Требуются .NET 10 Desktop Runtime x64 и WebView2. В --demo нет автоматического сканирования сети. [Полный протокол](EQUIPMENT-FACTS.md).

## Что изменилось

- Отдельное RAM-хранилище шести фактов: модель, технология, firmware платы, сопло, фактический материал и версия управляющего ПО. У каждого значения собственные source/kind/time/expiry. Partial batch не освежает пропущенные поля, null явно отзывает один источник.
- Unknown/reference/reported/confirmed/conflict/stale. Разные актуальные значения блокируют выбор значения; приоритет или новизна не скрывают конфликт. Истечение/withdrawal пересчитывают поле. Operator/qualified branches пока только в host API и tests: native-мастера записи подтверждений ещё нет.
- UTC + monotonic TTL 2 минуты, sticky rollback/expiry, сохранение времени исходного ответа при задержке публикации. Sequence/replay, неизменный kind одного source, атомарность и жёсткие квоты. Новая Generation при записи/истечении; это не print token.
- `equipment.passport` принимает два owned ID, повторно проверяет сеть/срок scope, не делает HTTP. Команд записи facts через bridge нет. Смена сети/configure/dispose очищает паспорта.
- Moonraker `/printer/info` сообщает **версию Klipper host software**, которая попадает только в controller-software-version. Прошивка платы, физическая модель, technology, nozzle и loaded material остаются unknown. Версия OctoPrint не устанавливает аппаратный факт. Новых endpoints/credentials нет.
- В Equipment показаны шесть полей, состояние и раскрываемый источник со временем. Истечение убирает значение и вызывает host refresh. Сохранены dark theme, клавиатура/summary, focus trap/inert и responsive scroll.

## Проверка

291 TS tests в 16 файлах, 228 Core checks и 15 MCP checks — **534, 0 failed**. Добавлено 32 TS + 23 Core. C# typed fixture шести состояний проходит Zod; отдельные tests отсекают подмену state/value/source/time/target и запись facts. TypeScript strict/Vite и .NET Release успешны, 0 предупреждений native. Новых зависимостей нет; catalog suite/security audit заново не выполнялись.

[Development smoke](../artifacts/sprint-15-development-smoke.json) и [packaged smoke](../artifacts/sprint-15-packaged-smoke.json): ok=true. Финальный packaged harness дополнительно проверяет видимость источника внутри scroll-контейнера и keyboard wrap на summary. Собственный synthetic Moonraker отвечает по loopback; один UDP query, два объявления одного endpoint → один candidate → один дополнительный HTTP. К известной версии Klipper добавлены пять unknown-полей, invented hostname не становится моделью. Предыдущий explicit-IP cancel/retry даёт ещё три HTTP, итого четыре. Реальная LAN/железо не опрашивались.

В полном сценарии 7 runs / 5 completions; старые STL/section/orientation/новый hash/stale guards, private MCP → настоящий CLI/export/cancel/retry сохранены. MCP: 3 sessions, 8 successful tools, 13 progress, 2 cancellation, 0 active. Пять размеров/масштабов проверены для workspace, discovery и passport; финальные source/compact кадры визуально просмотрены.

Reference артефакт packaged прогона: 2 629 690 байт, SHA-256 `4c1f6d8afc62acb7527f956e4240bdee36edb12b046071d1a645c928c58b9ac0`, CLI 3664.4456 мс, WebView2 155.0.4283.62. Это измерение одного synthetic run, не benchmark железа.

[Package verification](../artifacts/sprint-15-package-verification.json): 1173 hash-listed файла, 268 721 831 байт, все hashes совпали. [Сводная запись](../artifacts/sprint-15-verification.json), [кадры](../artifacts/portfolio-sprint-15-passport/INDEX.md). Checkpoint: `checkpoints/2026-10-25-sprint-15-equipment-facts`.

## Что дальше

Legacy whole-snapshot EquipmentRegistry и compatibility не потребляют новый candidate passport автоматически. PhysicalIdentityConfirmed/CanStartPrint остаются false даже при confirmed field. Нужны read-only adapters для проверяемых физических facts, разграничение config/фактически установленного оборудования, native подтверждение/разрешение конфликтов и связь с registry, затем qualified profiles/routes и реальные испытания. Не закрыты credentials, USB, реальная multicast-LAN/TLS, AI, production queue, installer/update/support. Настоящий CLI по-прежнему разрешён только для исходной встроенной втулки и закреплённого профиля.
