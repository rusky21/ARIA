# Спринт 2 — настоящая серверная проверка STL

Дата: 22 октября 2026. Цель: заменить геометрический mock проверяемым C#-анализом в существующем desktop-приложении. PrusaSlicer и реальные параметры оборудования в этот спринт не входят.

## Реализованный маршрут

Native import → bounded file read → собственная RAM-копия → SHA-256 → StlModelValidator → регистрация modelId → renderer STL worker. При подготовке analyze_geometry получает кешированный неизменяемый отчёт этой же модели → geometry.analyzed → hash/schema/lifecycle guard → DesktopAdapter → карточка геометрии и JSON-отчёт.

Для импорта не создаётся временный STL на диске. Валидатор управляемый, без стороннего native parser и новых пакетов. Переданные импортом byte buffers очищаются; внутренние bytes не выдаются напрямую. Это не гарантия отсутствия других копий в WebView2/JSON/GPU/pagefile.

## Политика входов

- До 5 МиБ фактически прочитанных байтов и 100 000 треугольников; чтение поддерживает короткие и non-seekable streams.
- Binary: 84 + 50 × triangleCount в checked long, точное совпадение длины. Header `solid` не меняет binary-распознавание; attribute word не интерпретируется как длина/команда.
- ASCII: bounded lexer, 96 байт на token, 256 байт на строку имени, строгий порядок facet/normal/loop/трёх vertex/endloop/endfacet/endsolid. Без NUL, постороннего хвоста и нечислового payload.
- Все координаты/нормали finite и abs<=10000; единицы assumed-mm, подтверждение ещё требуется.
- Degenerate rejection: cross² <= maxEdgeSquared² × 1e-24. Повторные грани обнаруживаются независимо от порядка вершин.
- Deadline 10 с, cancellation во время чтения и циклов разбора. Один import на сеанс одновременно, максимум 8 уникальных моделей.

## Что говорит топология

Сопоставление рёбер по точным координатам, без weld/repair. Отчёт содержит числа открытых рёбер, рёбер с более чем двумя гранями и рёбер с несогласованным направлением двух граней. ClosedEdgeManifold означает только два использования каждого ребра; winding сообщается отдельно.

Watertight=false при boundary/nonmanifold. В остальных случаях Watertight=null. HasSelfIntersections=null во всех результатах этой версии. Нет проверки vertex-manifold, оболочек, объёма, самопересечений и пригодности к конкретному принтеру. Открытость/ориентация отображаются предупреждениями; запрет production slice по этим признакам должен быть явной политикой следующего пакета.

## Контракты и интерфейс

- Новый geometry.analyzed в C# и TypeScript/Zod, общий envelope v1; golden fixture теперь содержит 11 вариантов событий.
- GeometryReport имеет nullable неизвестные свойства, format, units и topology counts.
- IModelValidator.ValidateAsync(modelId, stream, token) возвращает ValidatedModel без InternalPath. Будущий ISliceEngine отдельно материализует данные в защищённой рабочей области.
- PipelineEventGuard требует отчёт до ToolCompleted(analyze_geometry), отвергает чужой modelId/hash, дубли и неправильную стадию.
- DesktopAdapter проверяет model reply geometry/modelId/hash и SHA фактических байтов; stream проверяет отчёт по импортированному hash.
- UI показывает реальный server report, предупреждения и непроверенные свойства. Температуры, material и slice по-прежнему явно демонстрационные; G-код не создаётся.

## Приёмка и передача

Фактические команды, количества тестов и desktop smoke фиксируются в [VERIFICATION.md](VERIFICATION.md). Проверяются синтетические binary/ASCII, malformed/count/NaN/Infinity/oversize, topology corner cases, snapshot/hash/ownership, отмена, контракт C#→Zod и native окно с карточкой geometry.

Итог: 28 TypeScript-тестов, 49 native-проверок, C# golden fixtures с 11 событиями, Release build без ошибок/предупреждений и packaged desktop smoke пройдены. Новый комплект: release/ARIA-Additive-sprint-2; манифест 34 файлов проверен. Результат: artifacts/sprint-2-desktop-smoke.json и PNG.

Новый анализ выявил seam-погрешность у прежней demo детали: 18 открытых рёбер при точном сравнении. Генератор синтетики теперь замыкает последний меридиан теми же координатами, что первый. Для демо добавлена проверка нулевых boundary/nonmanifold/winding counts; пользовательские файлы не исправляются автоматически.

Следующий пакет: утверждённый каталог оборудования/материалов/профилей, подтверждение единиц и build volume; затем ISliceEngine поверх готового runner. Дополнить restricted identity/ACL/network isolation до допуска CLI. Не переписывать native bridge, coordinator или validator без конкретного дефекта.

Офлайн-установка на чистый стенд, интерактивные пользовательские диалоги, полная OS sandbox и физическая печать этим спринтом не подтверждаются.
