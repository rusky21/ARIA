# Ограниченный опрос локальных сервисов

В спринте 13 добавлен native NIC/explicit-IP scope workflow, source bind, UI и отзыв при смене сети. [DISCOVERY-WORKFLOW.md](DISCOVERY-WORKFLOW.md), [SPRINT-13.md](SPRINT-13.md). Ниже — исходная основа S10; её задачи будущего стыка частично закрыты новым workflow.

24 октября 2026, спринт 10. Реализованы [LocalPrinterProber](../native/Core/LocalPrinterProber.cs) и [проверки на настоящем локальном TCP/HTTP-сервере](../native/Core.Tests/LocalPrinterProbeChecks.cs). Это host-only основа будущего обнаружения оборудования; автоматическое перечисление адресов, mDNS/USB и UI мастера пока отсутствуют.

## Контракты и доверие

Доверенный host создаёт LocalPrinterProbeScope из заранее одобренных endpoint tuples: IPAddress, port, TLS, protocol. URL, путь, query, DNS-имя, credentials или команда не принимаются. Scope выдаёт собственные opaque target IDs и дедуплицирует одинаковые tuples. TargetId идентифицирует endpoint/protocol внутри scope, а не физический принтер; один хост с двумя протоколами не становится двумя подтверждёнными устройствами.

PrinterServiceProbe возвращает только TargetId/protocol/status/service version/host timestamp. Статусы: ServiceDetected, AuthenticationRequired, NotRecognized, ResponseRejected, Unavailable, TimedOut. AuthenticationRequired говорит о требовании авторизации endpoint, но не подтверждает продукт или оборудование. ServiceDetected означает соответствие ограниченной форме ответа; это сообщение недоверенного сервиса, не криптографическое доказательство бренда или модели.

Модуль намеренно не реализует IPrinterDiscovery, выдающий PrinterObservation: данных этих probes недостаточно для физической идентичности, технологии, готовности к печати, материала, сопла и рабочего объёма. Ответы не записываются в EquipmentRegistry и не освежают прежние аппаратные факты.

## Протоколы и источники

Проверено по первичным документам 24 октября 2026:

- [OctoPrint GET /api/version](https://docs.octoprint.org/en/main/api/version.html): API/server version и текст с префиксом OctoPrint. Текущий parser требует строковые api/server/text и text=OctoPrint + пробел + server. Другой формат остаётся нераспознанным; это не повод ослаблять identity policy.
- [Moonraker GET /printer/info](https://moonraker.readthedocs.io/en/latest/external_api/printer/): Klippy state и software_version. HTTP parser ожидает result object и одно из ready/startup/error/shutdown. Klippy ready не превращается в PrinterObservation.Ready=true. Hostname, config/log paths, CPU и upstream messages не возвращаются.

Никакие POST, G-code, restart, heater, file upload или start-print endpoints модулю не доступны. Credentials не отправляются; credential workflow и защищённый авторизованный adapter будут отдельной работой. Точный printer model нельзя угадать по версии серверного ПО.

## Сетевые и ресурсные границы

- До 8 входных endpoints, максимум 2 одновременных probes и один ScanAsync на экземпляр prober. Число просматриваемых входов ограничено ещё до дедупликации.
- Разрешены только явные RFC1918 IPv4: 10/8, 172.16/12, 192.168/16. Public, unspecified, link-local, multicast, limited broadcast 255.255.255.255, IPv6 и IPv4-mapped IPv6 не принимаются. Loopback 127.0.0.1 допустим только через явно включённый host fixture mode, не будущую renderer-настройку. Принадлежность конкретному NIC/subnet, исключение directed broadcast по реальной маске и полномочия пользователя должен установить будущий host scope workflow; сам RFC1918 allowlist этого не доказывает.
- ConnectCallback проверяет ожидаемый endpoint и открывает Socket непосредственно к IPEndPoint. DNS lookup, ambient proxy, redirects, cookies, ambient credentials и HTTP authentication negotiation через credentials отключены. TLS сохраняет обычную проверку сертификата; exception callback не добавлен.
- Два фиксированных GET path; HTTP/1.1; 2 секунды connect, 3 секунды весь probe, 15 секунд scan. Отмена дожидается завершения всех задач и cleanup перед снятием busy. Автоповторов нет.
- Response headers ограничены 16 КиБ. Принимается application/json, charset utf-8 либо без charset, без content encoding/decompression. До 64 КиБ реальных bytes, включая chunked ответы без Content-Length; завышенный Content-Length отклоняется до body read.
- JSON depth ≤8, до 64 полей в объекте, до 256 элементов массива, имена ≤100 символов, строки ≤4096; duplicate decoded keys и malformed UTF-8/escaped Unicode отклоняются. Возвращаемая версия ограничена 100 ASCII-символами. Лишние upstream поля проверяются на квоты, но не становятся DTO.
- Raw body buffer очищается в finally; raw response, пути и exception text не логируются и не уходят в результат. Это не гарантия стирания всех библиотечных/GC/OS буферов или RAM-only всей системы.

Тесты проверяют реальные локальные запросы и ответы: fixed GET, отсутствие auth/cookie headers, redirect target не получает запрос, malformed/duplicate/deep/UTF-8 JSON, chunked overflow, чужой media type/encoding, таймаут, отмену, busy и ограничение двух запросов. Принтеры и LAN пользователей в спринте не опрашивались. TLS/certificate integration и конкретное железо отдельно не испытывались.

## Следующий стык

Host-generated scopes из разрешённых NIC/mDNS/import → probes → кандидаты сервисов → подтверждение физической идентичности и credentials → пофактные источники/свежесть → EquipmentRegistry → квалифицированный route. Нельзя передать текущие ServiceProbe в registry как VerifiedAdapter или подставить catalogue defaults вместо неизвестного сопла/материала. [EQUIPMENT.md](EQUIPMENT.md), [SPRINT-10.md](SPRINT-10.md).
