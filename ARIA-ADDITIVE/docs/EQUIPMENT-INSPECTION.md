# Чтение параметров Moonraker/Klipper

S18: необязательный API-ключ теперь вводится только в native окне и используется для одного чтения; HTTPS обязателен вне явного loopback fixture. [Политика ключей и ограничения памяти](EQUIPMENT-CREDENTIALS.md). Остальной протокол S17 ниже сохранён.

Срез S17, 25 октября 2026. Equipment → паспорт выбранного Moonraker-кандидата → «Считать параметры Klipper» → native разрешение → один ограниченный GET → reported evidence. Это получение параметров сервиса, не установление физической модели/identity и не квалификация маршрута. Физическая печать остаётся отключённой.

## Что именно получаем

Фиксированный запрос: `GET /printer/objects/query?configfile=settings&toolhead=extruder&mcu=mcu_version`. Адрес/порт/TLS/source берутся из host-owned текущего scope, не из renderer/AI. Runtime не вызывает restart, gcode/script, print/start или конфигурационные mutations.

Из `result.status` копируются только три значения:

- `mcu.mcu_version` → firmware-version: сообщённая версия сборки Klipper для основного объекта mcu. Это не инвентаризация остальных MCU, не binary hash/подпись и не модель платы; основной объект может быть виртуальным.
- `toolhead.extruder` → active-extruder: стандартное имя extruder или extruder1…extruder999. Другие имена не подставляются и не используются для новых сетевых запросов.
- `configfile.settings[active-extruder].nozzle_diameter` → configured-nozzle-diameter-mm. Выбор соответствует активному extruder, а не первой секции. Это настройка, прочитанная на старте/restart Klipper; она не доказывает установленное сопло и не отражает все runtime-изменения.

Первичные источники, проверены 25 октября 2026: [Moonraker query API и GET query-string](https://moonraker.readthedocs.io/en/latest/external_api/printer/), [Klipper status reference](https://github.com/Klipper3d/klipper/blob/master/docs/Status_Reference.md?plain=1), [Moonraker MCU/configfile descriptions и предупреждение о размере](https://github.com/Arksine/moonraker/blob/master/docs/printer_objects.md).

Модель, технология, материал, состояние физической печати и установленное сопло из этого ответа не выводятся. Settings могут содержать макросы/пути и другие поля: они не исполняются и не сохраняются в паспорт/файл/лог. Размер всего ответа ограничен, поэтому большие допустимые конфигурации могут быть отклонены без частичного успешного паспорта. Это пилот для части Klipper setups, не универсальный driver.

## Контракт v2 и представление

EquipmentPassport.SchemaVersion=2 и восемь фиксированных ключей; к шести S15 добавлены configured-nozzle-diameter-mm и active-extruder. Старый v1/six-field packet отвергается, не достраивается догадками. Host/React/typed fixtures обновляются вместе; старые accepted packages содержат свои согласованные v1 assets. Остальные protocol/schema versions, включая bridge v1 и compatibility v1, этим не меняются.

В UI установленное сопло и конфигурационное значение показаны рядом. Сравнение только информационное: при двух актуальных reported/confirmed числах и их различии выводится сообщение о сверке оборудования и настроек. Unknown/stale/conflict/reference не дают сравнения. Равенство не означает совместимость/качество или допуск к печати. Native review S16 показывает настройку как подсказку, но не предзаполняет ею подтверждение фактически установленного сопла.

Новые facts публикуются атомарно с host source=moonraker-status, kind=device-report и исходным временем получения ответа. Null/missing поля остаются unknown. Успешный повторный read может заменить только эти три claims этого источника. Неуспешный завершённый запрос отзывает прежние claims источника, сохраняя operator-review и service-info; отмена/отказ в разрешении ничего не освежают и не записывают. Все независимые TTL/merge/conflict rules S15 сохранены. Максимум теперь 64 claims на target (8 keys × 8 sources), остальная квота без изменений.

## Разрешение, привязки, отмена

equipment.inspect принимает только ScopeId, TargetId, ExpectedGeneration, InspectionId. Только Moonraker target текущей native-approved области. Values, URL/path/query/headers/credentials/approved/TTL из JSON запрещены. Native окно отдельно объясняет чтение настроек и выбор параметров; разрешение приходит из host UI. Тестовые окна явно подписаны loopback.

Host резервирует busy/CTS и одноразовую capsule **до** native окна, так что cancel по InspectionId может отменить ещё не начатое чтение. Reservation связана с точной Generation и min(2 минуты, остаток scope), UTC/monotonic. После окна повторно проверяются сеть/срок/base generation; неподтверждённое или устаревшее разрешение не отправляет GET. Прочие mutations во время native окна блокирует modal guard; equipment.inspect.cancel разрешён. После разрешения UI получает возможность отменить I/O.

Один instance capsule выполняется один раз; параллельное повторное выполнение/чужой instance отвергаются. InspectionId делит общий replay/session budget 128 с scan IDs. Пока HTTP завершается, shared active busy запрещает configure/scan/review/другое inspection. ScanId остаётся null: State.ActiveScanId описывает только discovery scan, не все виды busy. Finally освобождает lease/CTS после HTTP cleanup. Abandon допускается только до начала выполнения, если native dialog завершился исключением. Dispose/network change отменяют запрос. В конце снова проверяются сеть, generation и время; отозванный ответ не публикуется.

Report различает completed, declined, cancelled, scope-changed, authentication-required, not-recognized, response-rejected, unavailable, timed-out. Scope-changed не содержит passport; остальные содержат свежий host-read текущего кандидата. Report привязан к scope/target/operation и времени; completed увеличивает Generation. Missing поля не превращаются в подтверждённые значения. В S17 авторизация отсутствовала. В S18 доступен one-shot native API-ключ; 401/403 по-прежнему дают authentication-required, без автоматического повтора и без передачи ключа в браузер.

## HTTP и JSON budgets

Service probes и новый reader используют один PrinterJsonReader. Closed endpoint enum, literal IP, source bind, default TLS validation, no DNS/proxy/redirect/cookies/ambient credentials/decompression, GET HTTP/1.1. Connect 2 s, весь запрос 3 s, headers 16 KiB, actual body 64 KiB + один sentinel byte, bounded chunked read. Buffer очищается finally, JsonDocument уничтожается. Это не гарантия обнуления всех managed strings/OS swap и не полный OS sandbox.

Strict UTF-8, JSON depth 8, duplicate properties rejected; массивы до 256, property names ≤100 chars, string values ≤4096. Object limit 128 для settings, прежние 64 для service info. Known fields проходят дополнительные типы/диапазоны: finite nozzle (0;10] мм, ограниченная ASCII version, bounded standard extruder name. Malformed известное поле отвергает весь ответ. Unsupported extruder name даёт unknown без fallback к extruder. Сырые сообщения API/ошибки/макросы не уходят в UI.

## Проверка и дальнейшая работа

Core fixtures реально принимают loopback TCP, проверяют fixed GET/source/no credentials, выбор extruder1 при другой настройке extruder, отсутствие fake model/material и raw macro в DTO. Отдельно проверены decline/pre-cancel/cancel-retry, busy/foreign/replay capsule, generation expiry до IO, UTC/monotonic/rollback, network revoke, auth/redirect, malformed/Unicode/overflow/depth/count/size/chunked/media/encoding и 3-second timeout. Старые probe tests повторены после выделения общего транспорта. C# typed reports девяти исходов проходят Zod; frontend проверяет binds/cancel/unsupported protocol/v1 denial, newline controls и display-only сравнение сопел.

Оконный smoke использует synthetic Moonraker: отказ в native разрешении без GET, согласие + held GET + отмена, retry с параметрами; затем native review .6 мм при config .4 мм показывает расхождение и не копирует конфиг в установленное сопло. Без LAN и реального принтера. Нужны испытания настоящего Moonraker/Klipper, TLS/firewall/routing и больших конфигураций; затем дополнительные adapters/MCU/identity/catalog mapping, расширение credential workflows и registry/qualified routes. Считать этот протокол аппаратной квалификацией нельзя.
