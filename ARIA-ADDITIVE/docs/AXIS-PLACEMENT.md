# Поиск ориентаций по осям

В спринте 12 добавлен отдельный учебный desktop workflow: расчёт, preview и применение к новой STL. Он использует те же 24 proper rotations, но не синтезирует физический паспорт оборудования. [MODEL-ORIENTATION.md](MODEL-ORIENTATION.md), [SPRINT-12.md](SPRINT-12.md). Ниже — исходный контракт физического planner S10.

24 октября 2026, спринт 10. [AxisPlacementPlanner](../native/Core/AxisPlacementPlanner.cs) работает на host по SessionModels и EquipmentRegistry. [C# DTO](../contracts/PlacementContracts.cs) и [строгие TypeScript schemas](../src/placementContracts.ts) готовы для следующей UI-интеграции; команды bridge и viewer в этом спринте не расширялись.

## Алгоритм и результат

Вход: собственные modelId/instanceId, подтверждение единиц STL и отступ 0–20 мм. Размеры и SHA-256 получает host из валидированной модели, конфигурацию — из registry. Вызвавший код не подставляет размеры/матрицу/путь к STL.

Перебираются шесть перестановок осей и четыре допустимые комбинации знаков для каждой: 24 ортогональные матрицы с determinant=+1. Отражения исключены. Для подписанной перестановки точные габариты исходного AABB просто переставляются; сканировать сетку 24 раза не требуется. Проверка size + 2 × clearance ≤ bedSize выполняется по каждой оси. Для прошедших вариантов строится rotation и translation: центрирование XY, нижняя грань на высоте clearance, сохранение отступа сверху. Кандидаты сортируются по высоте, затем стабильному ID. Это порядок просмотра, не оптимизация качества или времени печати.

Report хранит model/hash, instance/config revision/fingerprint, observation generation, timestamp, clearance и scope=axis-aligned-24-normalized-bounds. CanStartPrint всегда false. Решения:

| Решение | Значение |
| --- | --- |
| candidate-found | Найдено от 1 до 24 вариантов по внешним прямоугольным габаритам |
| no-axis-aligned-fit | Ни один из этих 24 вариантов не поместился; наклонный поворот может дать другой результат |
| insufficient-data | Не подтверждены units, актуальная конфигурация, область/исключения или поддержанные объёмные bounds |
| unsupported | Форма рабочей области не прямоугольная |

Нужны fresh snapshot ≤2 минуты, confirmed identity/model/firmware/fingerprint, известный envelope и ExclusionsChecked. Применимость к фактическим запретным зонам и столкновениям отдельно не проверяется: в текущем envelope нет геометрии зон. Отдельный reason PROCESS_AND_COLLISIONS_NOT_QUALIFIED сохраняется даже при найденных кандидатах.

## Системы координат и применение

RotationRowMajor — массив 9 целых, строки матрицы. TranslationMm — 3 числа. Формула: pBed = R × pNormalized + translation.

**pNormalized задаётся в исходном bounding box [0,sizeX] × [0,sizeY] × [0,sizeZ].** Это не исходный STL origin, не firmware/machine coordinates и не текущая XY-центрированная система viewer. Для геометрии текущего viewer сначала нужно добавить [sizeX/2,sizeY/2,0]. Исходный STL отдельно требует вычесть его minimum bounds. Сам planner не применяет transform и не создаёт изменённый STL/hash.

Применение будущего выбранного кандидата должно стать отдельной host-owned операцией с повторной проверкой model/hash/config generation и точного candidate ID. Report нельзя принимать обратно из renderer как разрешённый transform; изменение конфигурации может сделать его устаревшим сразу после расчёта. Отдельная атомарная authority применения пока не реализована.

## Проверенные границы

[Native tests](../native/Core.Tests/AxisPlacementChecks.cs): 24 уникальных proper rotations, orthogonality/determinant, fit только после перестановки осей, проверка всех восьми углов для каждого кандидата, clearance boundary, unknown units/identity/exclusions, unsupported cylinder, stale/future, foreign IDs, nonfinite clearance, provenance bindings, детерминизм, отмена и сохранность STL.

TypeScript проверяет сериализованный типизированный C# fixture, матрицы/отражения, finite/ranges, distinct IDs/матрицы, согласованность решения/кандидатов и canStartPrint=false. Fixture синтетический, не результат физической печати; алгоритм отдельно проверяется native tests по настоящему binary STL.

Не реализованы произвольные углы, контакт/опоры, устойчивость, layer adhesion, стены/прочность, brim/support/raft, packing нескольких моделей, BVH/self-intersections и полный process qualification. Геометрическое размещение не заменяет material/nozzle/profile checks. [GEOMETRY-SECTION.md](GEOMETRY-SECTION.md), [SPRINT-10.md](SPRINT-10.md).
