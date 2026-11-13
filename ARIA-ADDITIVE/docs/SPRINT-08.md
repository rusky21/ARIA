# Спринт 8 — каталог и основа совместимости оборудования

24 октября 2026. Спринт завершён в объёме foundation-модулей нового продукта. **Процент расширенного продукта и прирост в п. п. не рассчитаны:** исторические 55% относились к прежнему хакатонному MVP. Состав первого публичного выпуска и матрица поддержки ещё требуют фиксации. [PROGRESS.md](PROGRESS.md).

## Реализовано

- Исследованы первичные источники профилей OrcaSlicer/PrusaSlicer/Cura, OctoPrint/Moonraker API и отдельный промышленный маршрут EOS. Источники и выводы: [EQUIPMENT.md](EQUIPMENT.md).
- Подготовлен закреплённый OrcaSlicer snapshot: **453 модельных записи, 71 vendor bundle, 73 исходных файла / 1 726 582 байта**. Сохранены source commit, license, raw hashes и отдельный lock. Это каталог metadata-only, без аппаратного допуска и без загруженных process/filament settings.
- Реализованы reproducible normalizer и offline verifier; developer capture отделён от runtime. Ограничены источники/redirects/время/байты/JSON depth, отвергаются опасные относительные пути и неоднозначные модельные записи. Upstream raw bytes сохраняются без EOL-конверсии.
- Созданы C# records/interfaces и строгие TS/Zod schemas для intent, observation, preparation route и compatibility report. Actual C# fixtures принимаются TS-тестами. Report связывает model/hash, instance/revision/config, profile hash и engine/version.
- Написана common/FFF preflight policy: единицы, актуальность/identity/config, размеры текущей ориентации, материалы, сопло, состояние и квалификация route. Четыре разных исхода; отсутствие данных не превращается в ложное разрешение или доказанную невозможность. `canStartPrint` всегда false.

## Фактические проверки

| Проверка | Итог |
| --- | --- |
| npm test | 127 passed, 6 файлов: прежние 106 + 21 новый TS тест |
| Core.Tests | 123 passed: прежние 104 + 19 equipment checks |
| Mcp.Tests | 15 passed; итого 138 native checks |
| equipment:test | 10 passed, offline snapshot и отрицательные parser cases |
| verify:contracts | Прежние 13 C# event variants + equipment intent/observation/route/4 decision fixtures |
| npm run build / typecheck | Пройдены |
| .NET Desktop/Core/WorkerGate/Mcp/Tests Release | 0 ошибок и предупреждений |

Проверены stale/future timestamp и точная TTL-граница, неизвестные единицы и конфигурация, материал/nozzle mismatch, круглая рабочая область, неподдержанная технология, metadata-only route, неверные bindings и malformed input. Тесты policy используют синтетические host facts. Никаких запросов к реальному принтеру или аппаратных команд в этом спринте не отправлялось.

Каталог воспроизводится без сети с SHA-256 `277fe83d29e53a2855f238e6e834aaa8e1db1ca6f29f33b167d043aeba7d963c`. Manifest SHA-256 `21d2feb081bcfa09fcd1a2661b3f42b494bd79f2142a439d011163c83bae3fa1`. Числа vendor/model/reference не выдаются за уникальные принтеры/материалы или аппаратную совместимость.

Npm/NuGet dependencies и версии не менялись, добавлены только developer commands; vulnerability audit в спринте 8 не повторялся. Donor AI-SUPPORTER-* не менялся. Прежние UI/bridge/MCP/reference authority guards сохранены.

Машинная сводка результатов и границ: [sprint-8-equipment-verification.json](../artifacts/sprint-8-equipment-verification.json).

## Границы поставки

Новые модули компилируются и проверены, но пока не подключены к desktop bridge/MCP/UI. Новый packaged `.exe` в спринте 8 не выпускался; последняя принятая оконная сборка — sprint 7. Её PrusaSlicer/экспорт/отмена приняты ранее; свежий оконный/hardware smoke в спринте 8 не заявляется. Research snapshot не включается в desktop package, решение о его публичном распространении не принято.

Не реализованы discovery/registry/fingerprint builder, реальные driver/profile execution для новых моделей, чтение наследуемых настроек, resin/powder evaluator, Ollama, production queue и установщик. Нельзя снять reference-only guard или запустить реальную печать на основании catalogue/preflight. [Контрольная точка](../checkpoints/2026-10-24-sprint-8-equipment-foundation/RESUME.md).

Следующий спринт: host-owned registry/provenance/fingerprint, read-only adapter boundary и интерфейс оборудования. Поддержку конкретных методов обнаружения выбирать по официальной документации и доступному стенду; не угадывать модель по одному названию сервиса.
