# Каталог оборудования и проверка совместимости

Срез S18: добавлен [одноразовый native API-ключ Moonraker](EQUIPMENT-CREDENTIALS.md) только для чтения параметров; HTTPS обязателен вне loopback fixture. Discovery/probes остаются без ключей, physical identity/qualified route и реальная аппаратная приёмка не появились. [Приёмка](SPRINT-18.md).

S17: [bounded Moonraker/Klipper read](EQUIPMENT-INSPECTION.md), primary MCU/active extruder/configured nozzle, passport v2 и отображение расхождения с installed nozzle. Physical identity/qualified route всё ещё не установлены.

S16 добавляет [native уточнение сопла/материала](EQUIPMENT-REVIEW.md): explicit acknowledgement, partial update, отзыв собственных evidence, generation/network/deadline guard. Это операторские сведения кандидата, не hardware identity и не qualified route.

Срез S15, 25 октября 2026: [пофактный RAM-паспорт и merge/freshness policy](EQUIPMENT-FACTS.md) связан с discovery/UI через read-only IDs. Автоматический факт — Klipper host software, не firmware платы. Legacy whole-snapshot registry пока отдельно; qualified physical adapters/routes и native подтверждения не реализованы. Исторические основания ниже сохраняются.

24 октября 2026. Спринт 8 создаёт основу нового продукта: исследовательский снимок каталога, C#/TypeScript DTO и детерминированный preflight. Новые модули пока не подключены к UI, MCP или реальному обнаружению устройств. Существующий reference-маршрут не расширяет допуск к печати.

## Исследование источников

| Источник | Что подтверждено | Применение в ARIA |
| --- | --- | --- |
| [OrcaSlicer: профили](https://github.com/OrcaSlicer/OrcaSlicer/wiki/how_to_create_profiles) | Модель, вариант оборудования, filament и process — разные сущности; используются ссылки и наследование | Импортированы только модельные записи и ссылки из vendor indexes |
| [PrusaSlicer: vendor bundles](https://github.com/prusa3d/PrusaSlicer/wiki/Vendor-bundles-and-updating-process) | Есть наследование, условия совместимости и локальные источники | Дальнейший источник; массовый импорт настроек ещё не реализован |
| [Cura: определения машин](https://github.com/Ultimaker/Cura/wiki/Adding-new-machine-profiles-to-Cura) | Отдельные machine/extruder definitions, размеры и G-code settings | Дальнейший источник; выражения и команды не исполняются нашим импортом |
| [OctoPrint: version API](https://docs.octoprint.org/en/main/api/version.html) | Ответ описывает сервер/API | Обнаружение сервиса не считать идентификацией физической модели |
| [Moonraker: printer API](https://moonraker.readthedocs.io/en/latest/external_api/printer/) | printer/info содержит состояние и данные Klippy host | Будущий adapter должен выделять нужные факты; сырые paths/log/config данные не передавать renderer/AI |
| [EOS Build](https://www.eos.info/enablement/software/eos-build) | Промышленная подготовка использует process/material sets и возможности конкретных систем | Основание отдельного adapter/build processor для таких технологий; интеграции нет |

Вывод архитектуры: наличие профиля, обнаружение сервиса и подтверждение точного оборудования являются разными уровнями доказательств. Один ответ /api/version или hostname не устанавливает сопло, материал и модификации принтера.

## Первый воспроизводимый снимок

Источник: [OrcaSlicer resources/profiles](https://github.com/OrcaSlicer/OrcaSlicer/tree/a26501c0ed65b3a6546228ce5ab46cf962da00e9/resources/profiles), commit `a26501c0ed65b3a6546228ce5ab46cf962da00e9`. Снимок в `research/equipment/orca-2026-10-24/`:

- 453 модельных записи в 71 vendor bundle; 70 bundles имеют непустой список моделей. Это не 453 принятых аппаратных интеграции и не гарантированно 453 уникальных физических продукта: в upstream есть шаблоны и близкие варианты.
- 72 исходных JSON index + LICENSE.txt, всего 73 файла / 1 726 582 байта. Blacklist не считается модельным каталогом; пропуск отражён в normalized output.
- В vendor indexes найдены 1 462 ссылки machine, 3 729 process и 8 687 filament. Они включают базовые/общие presets; это не число уникальных материалов или исполняемых профилей ARIA.
- Нормализуются только имя, vendor, source ID, стабильный ID записи, версия index, source paths и hashes. `technology=unknown`, `qualification=metadata-only`: index не заменяет чтение и проверку конкретной конфигурации.
- Machine/filament/process payload, G-code, inheritance expressions, bed assets и scripts не загружались по ссылкам и не исполнялись. Фактические размеры/материал/сопло не выводятся из названия модели.

Raw bytes и upstream LICENSE.txt сохранены без преобразования EOL. В [manifest.json](../research/equipment/orca-2026-10-24/manifest.json) есть SHA-256 каждого исходника; [equipment-research-lock.json](../reference/equipment-research-lock.json) закрепляет manifest/catalog digests. Hashes обеспечивают обнаружение изменения относительно source lock, не являются подписью производителя и не подтверждают технологическую пригодность.

Normalized catalog SHA-256: `277fe83d29e53a2855f238e6e834aaa8e1db1ca6f29f33b167d043aeba7d963c`. Manifest SHA-256: `21d2feb081bcfa09fcd1a2661b3f42b494bd79f2142a439d011163c83bae3fa1`.

У upstream repository указана AGPL-3.0; текст лицензии сохранён. Research snapshot отделён от runtime-каталога и не включается desktop packaging. Решение о публичном распространении каталога, атрибуции и составе лицензируемых компонентов ещё не принято; сохранение LICENSE не объявляется завершённой проверкой условий распространения продукта.

```powershell
npm run equipment:verify
npm run equipment:test
```

Обе команды работают по локальному снимку без сети. `node scripts/equipment-catalog.mjs --capture` — отдельная developer-подготовка из закреплённого commit; существующий snapshot не перезаписывается. Runtime не обращается в GitHub. Подготовка использует HTTPS allowlist, запрет redirects, timeout, четыре параллельных загрузки, лимиты 512 КиБ/file и 8 МиБ payload. Offline reader также ограничивает фактическое чтение до разбора; JSON depth ≤16, UTF-8 проверяется. Импорт отклоняет traversal/Windows path syntax/URL в относительных ссылках, дубликаты моделей внутри index и превышение квот. JSON duplicate-key policy ещё не является production profile loader: raw indexes остаются карантинными данными.

## Контракты

[EquipmentContracts.cs](../contracts/EquipmentContracts.cs) и [equipmentContracts.ts](../src/equipmentContracts.ts) описывают:

| DTO | Назначение |
| --- | --- |
| EquipmentPrintIntent | Owned model/hash, подтверждение мм, размеры текущей ориентации, материал/технология/требуемое сопло |
| PrinterObservation | Host instance ID и revision, model key, свежесть, firmware/config fingerprint, рабочая область, материалы/сопло/state с явными null |
| PreparationRoute | Точная модель/config/material/technology, квалификация, profile SHA-256 и engine ID/version |
| EquipmentCompatibilityReport | Решение и причины с исходными bindings; scope=current orientation и canStartPrint=false |

IPrinterDiscovery и IPrinterDriver пока являются интерфейсами. ObserveAsync принимает host-owned instance ID; endpoints и credentials не входят в DTO. В спринте 9 добавлен host-only EquipmentRegistry; adapters, подключение registry к UI/bridge и scopes обнаружения ещё предстоят. `ObservedAt` назначает host для **полного свежего снимка**, а не копирует часы устройства или освежает старое сопло новым connectivity ping.

JSON fixtures производятся настоящим C# ContractProbe, принимаются строгими TS/Zod schemas. Новые DTO не добавлялись в bridge: прежние 11 commands и 13 событий UI сохранены. Для будущего inbound adapter нужны независимые byte/depth/duplicate/required-field guards; существующий JSON контракт не даёт права автоматически открыть сетевой endpoint.

## Детерминированная политика

[EquipmentCompatibility.cs](../native/Core/EquipmentCompatibility.cs) проверяет ограниченный common/FFF preflight:

1. Структуру и квоты: finite положительные размеры, строгие opaque IDs, hashes, числовые диапазоны, максимум 256 уникальных material IDs. Paths/URL вместо IDs отклоняются.
2. Подтверждение identity/configuration/firmware, timestamp не в будущем и не старше 2 минут по host TimeProvider. Неактуальные или неподтверждённые факты не становятся доказательством текущей физической несовместимости.
3. Технологию и прямоугольную рабочую область без автоповорота. Выход за размеры относится к исходной ориентации; круглый стол и другие формы требуют своего evaluator. Без подтверждённых единиц размер не трактуется как доказанная невозможность.
4. Список допустимых и фактически загруженный материал, установленное/требуемое сопло и готовность. Каталожные defaults не подменяют факты. Busy и отсутствие связи не означают, что деталь нельзя изготовить вообще.
5. Наличие bench-tested route и его совпадение с model/config/material/technology. Report сохраняет profile hash и engine/version. Истинность route qualification должен гарантировать будущий host registry; строка `bench-tested` из AI/renderer не является доказательством.

Решения: compatible, incompatible, insufficient-data, unsupported. Независимые причины сохраняются вместе. При нескольких причинах приоритет — подтверждённая несовместимость, нехватка данных, отсутствие поддержки; информация не блокирует preflight. Соответствие decision/reasons проверяется также в Zod.

Positive preflight означает прохождение перечисленных проверок по переданным host facts. Он не проверяет полный технологический процесс, требования к прочности, placement/toolpath, достоверность произвольной caller-сборки фактов или физическую калибровку. Report всегда `canStartPrint=false`; не используется вместо authority engine/queue/approval. Существующий synthetic guard остаётся в силе.

## Host registry, спринт 9

[EquipmentRegistry.cs](../native/Core/EquipmentRegistry.cs) хранит до 64 экземпляров в памяти, самостоятельно выдаёт UUID, ограничивает и валидирует snapshots, копирует вложенные массивы при записи/чтении. Никакой renderer/LLM endpoint к этому API не добавлен. Источник — bounded opaque ID, не URL/путь/credentials.

Evidence разделяет DeviceReport, OperatorConfirmation и VerifiedAdapter. Ответ сервиса сам по себе оставляет identity=reported. Последние два значения допустимы только из доверенного host workflow после проверки доказательств; enum не является криптографическим доказательством и не должен десериализоваться из renderer/AI. Provenance пока относится ко всему снимку; пофактное объединение источников и их сроков не реализовано. В частности, нельзя объединить давнее ручное подтверждение сопла со свежей телеметрией и поставить всему новый timestamp.

Fingerprint v1 — SHA-256 канонического JSON с фиксированным порядком полей и сортировкой material IDs: model/technology/identity state/firmware/envelope/allowed materials/loaded material/nozzle. Null отличается от пустого списка. Instance ID, readiness, timestamp и source ID в fingerprint не входят. Это идентичность **описанной** конфигурации, не подпись производителя и не доказательство неизменности физического оборудования. Другие параметры, например серийный номер расходника, калибровки и multi-extruder, пока не моделируются.

Изменение fingerprint увеличивает configuration revision; возврат A → B → A сохраняет новый revision. Любое принятое наблюдение увеличивает generation и отзывает прежний assessment, включая readiness-only refresh. Повторные/будущие/устаревшие/reordered snapshots отвергаются без частичного изменения состояния. TTL — 2 минуты по TimeProvider.

Evaluate создаёт host-owned assessment receipt, связанный со всеми полями intent, моделью/hash и текущим снимком. Повторная проверка receipt требует точного совпадения intent, живого устройства registry и свежего снимка; новый assessment/наблюдение/удаление отзывает прежний. Обнаружение истёкшего TTL или отката wall clock отзывает receipt. Это read-only результат; операция проверки не даёт атомарного разрешения на будущую физическую команду.

Registry пока **не принимает PreparationRoute от caller**, всегда оценивает route=null. Поэтому даже положительные аппаратные факты не создают ложный bench-tested маршрут. Квалификация профилей и атомарное связывание будущего задания с текущей конфигурацией остаются отдельной работой. `canStartPrint=false` сохраняется.

## Следующий стык

Безопасные read-only discovery adapters → per-fact provenance и согласование наблюдений → UI оборудования → host-qualified реальные профили и маршруты → контролируемый AI для объяснения/ранжирования. Автоматическое обнаружение по LAN/USB, сопоставление model aliases, загрузка inherited settings и реальная печать ещё не реализованы. [SPRINT-08.md](SPRINT-08.md), [SPRINT-09.md](SPRINT-09.md), [план](../PLAN.md).

## Следующий модуль, спринт 10

Реализованы [bounded service probes](DISCOVERY.md) и [axis placement planner](AXIS-PLACEMENT.md). Probes не являются IPrinterDiscovery/PrinterObservation, не обновляют registry и не идентифицируют железо. Planner получает owned model/registry, но не применяет transform и не квалифицирует маршрут. [Приёмка](SPRINT-10.md).
