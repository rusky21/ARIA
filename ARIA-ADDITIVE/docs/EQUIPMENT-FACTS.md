# Паспорт кандидата и происхождение отдельных фактов

S17 расширил паспорт до v2/eight fields и добавил [native-approved read Klipper](EQUIPMENT-INSPECTION.md): primary MCU version, active extruder, configured nozzle. Это reported данные; установленное сопло остаётся отдельным. Базовые merge/TTL/ownership rules S15 ниже сохранены, описания первоначального среза исторические.

Срез спринта 15, 25 октября 2026. Это RAM-хранилище сведений о **кандидате сетевого сервиса**, а не аутентифицированный паспорт физического принтера. `PhysicalIdentityConfirmed=false` и `CanStartPrint=false` закреплены в DTO/Zod. Legacy `EquipmentRegistry` и его whole-snapshot compatibility остаются отдельной основой; автоматической передачи нового паспорта в оценку или в слайсер нет.

## Поля и значения

Контракт `EquipmentPassportContracts.cs` / `equipmentPassportContracts.ts` с S17 содержит восемь фиксированных ключей (SchemaVersion=2): model-key, technology, firmware-version, nozzle-diameter-mm, loaded-material-id, controller-software-version, configured-nozzle-diameter-mm, active-extruder. У каждого поля собственные evidence, timestamp и expiry. Значение — ровно один text или number; единица сопла закреплена в ключе, диапазон (0;10] мм. Идентификаторы/технологии/версии валидируются по отдельным правилам. Отсутствующий факт представлен null, без подстановки PLA/.4 мм или первой модели из каталога.

Evidence хранит source ID, kind, значение, ObservedAt, ExpiresAt и IsCurrent. Source ID — ограниченный код адаптера, не адрес, hostname или произвольное сообщение устройства. Значения передаются React как текст. Сырые JSON, пути, credentials и hostname не сохраняются в паспорте. Сетевой буфер по-прежнему ограничен и очищается после разбора; это не гарантия удаления всех строк из managed heap.

## Правила объединения

- `unknown`: evidence отсутствует. `stale`: evidence есть, но ни одного актуального; верхнее value=null.
- `reference`: актуальные совпадающие сведения только из каталога. Это справочная запись, не подтверждение установленного оборудования.
- `reported`: одинаковые актуальные значения, есть ответ устройства/сервиса, нет подтверждения.
- `confirmed`: актуальные значения согласованы и хотя бы один host-owned источник — оператор или qualified adapter. С S16 operator-confirmation для двух полей вводится через [native review](EQUIPMENT-REVIEW.md); verified-adapter по-прежнему только host API/tests.
- `conflict`: два актуальных источника дают разные значения. Value=null, все evidence доступны для разбора. Приоритет/новизна/AI не выбирают победителя.

Истёкший источник больше не участвует в выборе. Если конфликт исчез после его истечения или явного отзыва, поле пересчитывается по оставшимся evidence. Частичный batch обновляет только названные ключи; connectivity/версия ПО не освежают сопло, материал и модель. Null в host batch — явный отзыв одного источника для одного ключа. Другие источники сохраняют исходное время.

## Свежесть, replay и память

TTL каждого наблюдения — 2 минуты. Используются одновременно UTC и TimeProvider monotonic timestamp. Задержка публикации вычитается из оставшегося TTL: ObservedAt исходного ответа не заменяется временем завершения общего scan. Граница expiry исключительная; frozen UTC не продлевает срок. Откат UTC до ObservedAt или отрицательный monotonic age навсегда отзывают конкретный claim. Возврат часов не оживляет его; требуется новое наблюдение. UI прячет отображаемое value при локальном expiry/rollback и запрашивает host-пересчёт; authority остаётся на host.

Внутри каждого target/source положительная sequence строго возрастает, в том числе после withdrawal; по тому же source ID нельзя сменить evidence kind. Timestamp старше прежнего значения того же ключа или из будущего отклоняется. Batch валидируется целиком до записи. Любая запись и обнаруженное истечение увеличивают Generation; повторное чтение уже истёкших evidence его не меняет. Generation не является print token.

Лимиты одного хранилища: 64 target IDs, 8 source IDs на target, 8 ключей, 4096 принятых batches на target; withdrawn sources продолжают занимать квоту, поэтому циклический отзыв не обходит лимит. Максимум 64 claims на target. В production workspace сейчас до 8 target, до 128 scan IDs за сеанс. Возвращаемые массивы отсоединены от внутреннего состояния. Configure/revoke/network change/dispose очищают хранилище. Дискового сохранения нового паспорта нет; приложение в целом по-прежнему имеет disk-backed WebView2/CLI/export.

## Read-only интеграция

Успешно завершённый scan публикует сведения под owned target ID текущего scope. Отменённый scan не записывает промежуточные данные. Неуспешный завершённый повторный ответ отзывает прежнее сообщение этого источника о версии ПО. Configure создаёт новые IDs и unknown-поля, а не переносит сведения по похожему IP.

`equipment.passport` принимает **только ScopeId и TargetId**. Host проверяет существование target в текущем scope, живую NIC/IPv4-конфигурацию и обе шкалы времени. Команд, принимающих значения facts/смену kind/произвольный fetch из renderer, нет. S16 equipment.review принимает лишь IDs/Generation и открывает native форму. Renderer дополнительно проверяет target, интервалы scope, типы и согласованность state/value/evidence. Чтение паспорта не создаёт сетевой запрос. Фокус/сетевой notice/срок evidence вызывают обновление UI. После отзыва сети сведения удаляются.

Исходный автоматический факт S15: Moonraker `GET /printer/info` → `result.software_version` → `controller-software-version`, kind=device-report. Это версия работающего **Klipper host software**, не версия Moonraker и не firmware подключённого MCU. В S15 firmware-version оставался unknown; S17 публикует только reported версию основного mcu через отдельное native-approved чтение. У OctoPrint `GET /api/version` описывает сам OctoPrint; он не устанавливает ни один аппаратный факт. Новых сетевых endpoints и credentials в S15 не добавлено. `hostname`, TXT model/vendor, похожий catalog key, API ready и заполненный software version не устанавливают модель, technology, готовность печатать, nozzle или loaded material.

## Проверка и дальнейшая работа

Core tests проверяют partial updates, независимый TTL, конфликты/согласие/withdrawal, монотонное истечение и sticky rollback, delayed observations, type/sequence/source/size limits, atomicity, copy ownership и запрещённую запись bridge. Workspace fixtures реально обслуживают loopback HTTP и проверяют разные значения OctoPrint/Klipper, игнорирование invented model/nozzle/material, отзыв на retry и network change. C# сериализует все шесть состояний в общий fixture; Zod/bridge проверяют их и подмены. Оконный smoke использует явный synthetic fixture, без LAN и железа.

В S16 принято native подтверждение/отзыв двух операторских полей без удаления чужих evidence. Следующий шаг — отдельные bounded read-only adapters для физических facts, расширение native review, затем связь с registry и qualified route. Нужно отдельно проверить semantics configfile/settings (значение конфигурации не доказывает установленное сопло), material provenance и поддержку нескольких MCU/extruders. Перечисление всех технологий в DTO не означает наличие соответствующих adapters. Credentials, TLS/LAN qualification, USB и физическая identity остаются задачами.

Первичные источники, проверены 25 октября 2026: [Moonraker printer/info и определение software_version](https://moonraker.readthedocs.io/en/latest/external_api/printer/); [Klipper status reference: configfile/settings отражает запуск, не все runtime-изменения](https://github.com/Klipper3d/klipper/blob/master/docs/Status_Reference.md); [Moonraker objects: configfile может быть большим](https://moonraker.readthedocs.io/en/latest/printer_objects/). Эти endpoints конфигурации исследованы, но в runtime пока не вызываются.
