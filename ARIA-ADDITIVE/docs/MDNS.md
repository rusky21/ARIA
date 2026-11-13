# Ограниченный mDNS / DNS-SD поиск

24 октября 2026, спринт 14. «Найти в сети» позволяет искать объявления OctoPrint/Moonraker без ввода IP. Физическая модель принтера, сопло и материал остаются неизвестными. Результат поиска — недоверенный endpoint сервиса; он не регистрируется как подтверждённое оборудование и не получает права печати.

## Путь пользователя и authority

Первый поиск открывает native-выбор сетевого интерфейса. Выбирается активный частный IPv4 Ethernet/Wi-Fi в рамках существующей сетевой политики. Разрешение на mDNS и отдельную read-only проверку найденного сервиса действует до пяти минут. Ручной IP-путь сохранён отдельно; прежнее разрешение на конкретные IP не подменяет разрешение на multicast-запрос.

Поиск длится две секунды. UI показывает адрес, порт и объявленный протокол; имена экземпляров/хостов и содержимое TXT наружу не передаются. «Проверить» передаёт host только IDs. Host проверяет актуальность scope/receipt/candidate, источник и срок записи, повторно применяет сетевую политику, потребляет candidate ID и создаёт обычную HTTP-область из собственного endpoint. Затем выполняется прежний fixed GET без credentials.

HTTP-проверка подтверждает только ограниченный формат ответа сервиса. Auth-required не доказывает ни OctoPrint/Moonraker, ни конкретную модель. Попытки отправить файлы, G-код или команды управления здесь отсутствуют. Выбор материала/принтера в учебном pipeline не меняется от просмотра объявления.

| Команда | Payload |
| --- | --- |
| mdns.state | Пустой объект |
| mdns.configure | Пустой объект; native-выбор NIC |
| mdns.browse | scopeId, browseId |
| mdns.cancel | browseId |
| mdns.adopt | scopeId, browseId, candidateId |

IP/порт/URL/hostname/TXT/headers/credentials/fixture не принимаются из renderer. C# records: [MdnsContracts](../contracts/MdnsContracts.cs); строгие TypeScript schemas: [mdnsContracts](../src/mdnsContracts.ts). Расширение не открывает новый MCP endpoint и не меняет три инструмента reference pipeline.

## Транспорт и поддерживаемый режим

Используется one-shot legacy-unicast режим: запрос к 224.0.0.251:5353 с выбранного IPv4 и ephemeral UDP port, отличный от 5353. Исходящий multicast-интерфейс задаётся явно, IP multicast TTL=255; сокет не подписывается на общий порт 5353. Ответ должен прийти с responder port 5353, содержать ожидаемый query ID и известные вопросы. Это ограниченный resolver, не полная реализация continuous mDNS/Bonjour. Правила режима и короткого TTL описаны в [RFC 6762, §§5.1/6.7](https://www.rfc-editor.org/rfc/rfc6762.html#section-6.7).

Запрашиваются только `_octoprint._tcp.local` и `_moonraker._tcp.local`. Тип OctoPrint указан в [официальной документации Discovery](https://docs.octoprint.org/en/main/bundledplugins/discovery.html), Moonraker — в [первичном zeroconf source](https://github.com/Arksine/moonraker/blob/master/moonraker/components/zeroconf.py). Общий `_http._tcp` не означает принтер и не исследуется.

Из PTR получается instance, из SRV — host/port, из A — IPv4. Недостающие SRV/A запрашиваются только через тот же multicast-канал для уже связанных `.local` names. Системный DNS resolver, TCP fallback, IP sweep, SSDP и USB не используются. Схема связей DNS-SD — в [RFC 6763](https://www.rfc-editor.org/rfc/rfc6763.html). Данные TXT, включая возможные path/u/p/model/vendor, не декодируются и не используются. В частности, поле model объявления OctoPrint нельзя считать моделью подключённого станка.

Ответы собираются раздельно по sender IPv4. Полная PTR/SRV/A цепочка должна принадлежать одному отправителю; A address должен совпадать с sender. Delegated/proxy endpoints с другим IP отбрасываются. Перед обработкой проверяется принадлежность отправителя разрешённой подсети, исключения gateway/self/network/broadcast и responder port. Несколько противоречивых SRV для одной instance не выбираются наугад. Одинаковые address/port/protocol объединяются, даже если instance names разные. Два протокола на одном IP не становятся двумя подтверждёнными физическими устройствами.

## Ограничения и срок жизни

| Ресурс | Предел |
| --- | --- |
| Окно запроса | 2 секунды |
| DNS body | 9000 байт; overflow отклоняется |
| Datagram cohort | До 64 обработанных пакетов / 128 КиБ; 65-й фиксирует limit |
| Questions / records одного ответа | До 8 / 64 |
| Имя | До 255 expanded wire bytes, 32 labels, label до 63 байт |
| Переходы декодера имени | До 64; pointers только назад к уже разобранным label boundaries |
| Cache | До 32 senders и 256 entries |
| Вопросы сеанса | До 16 уникальных PTR/SRV/A; не более 15 отправок |
| Выход | До 16 уникальных endpoint candidates |
| Candidate TTL | Минимум оставшихся PTR/SRV/A сроков, каждый ограничен 10 секундами |

Legacy reply не может продлить cache чрезмерным TTL. TTL=0 удаляет соответствующую запись. Сроки кандидатов считаются через TimeProvider timestamps, а не только UTC. Пятиминутный scope проверяется и по monotonic elapsed, и по UTC; аналогичное усиление внесено в прежний explicit-IP workspace. Перевод или остановка wall clock не продлевает разрешение. UI отключает истёкшие candidates и предлагает повторить поиск; нового native-выбора в пределах действующего scope не требуется.

Пределы данных возвращают limited с пустым списком, отмена — cancelled, отзыв сети — scope-changed. Частичный cohort не публикуется. Busy снимается после socket cleanup. Есть собственные IDs и квоты scope/browse; повторный browse ID или уже потреблённый candidate ID не принимается. Network change отзывает обе области поиска/опроса и через существующее локальное уведомление убирает UI-результаты.

## Парсер и приватность

[BoundedDns](../native/Core/BoundedDns.cs) проверяет header/counts/ID/flags/classes, границы RDATA, UTF-8 names, compression pointers, truncated/trailing data. Literal dots внутри instance label не смешиваются с разделителями DNS names. PTR/SRV/A читаются структурно; TXT проверяется по length framing без извлечения значений. Неподдержанные записи не становятся endpoints. Сырые receive/query buffers очищаются; raw packets/имена/TXT не логируются и не сериализуются в bridge. Это не гарантия стирания всех GC/OS буферов или RAM-only всей программы.

## Приёмка и реальные ограничения

20 новых Core checks проверяют wire codec, every-prefix truncation, compression, malformed UTF-8, 2500 random + 1500 mutational samples, follow-up queries на настоящем UDP loopback, deduplication, delegated/foreign-type rejection, goodbye, TTL, IDs/replay, cancel/cleanup, network revocation и limits. 29 TS tests проверяют C# fixtures, strict DTOs, lease/candidate binding и cancellation. [Приёмка S14](SPRINT-14.md).

Packaged UI прошёл маршрут UDP advertisement → dedup → native adoption по IDs → настоящий HTTP fixed GET → отзыв сети. UDP и HTTP были собственными loopback fixtures. Реальная multicast-LAN, конкретные принтеры, firewall/VPN, real-NIC/native-picker interaction и TLS не квалифицированы. Сокет source-bound и multicast interface выбран, но это не полноценная routing/ifIndex/OS sandbox policy; входящий IP TTL отдельно не проверяется. IPv6, proxies с отличающимся sender/A, responders без legacy reply support и reverse-proxy TXT paths могут не обнаруживаться/не проверяться. Пустой поиск не доказывает отсутствие принтера.

Следующий шаг — пофактная identity и защищённые credential adapters; только после них можно связывать наблюдения с EquipmentRegistry и квалифицированным маршрутом подготовки. mDNS сам по себе не является доказательством производителя, аппаратной конфигурации или готовности к печати.
