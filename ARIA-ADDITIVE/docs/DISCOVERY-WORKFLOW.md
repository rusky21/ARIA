# Мастер ограниченного опроса оборудования

Срез S18: добавлен [одноразовый native API-ключ Moonraker](EQUIPMENT-CREDENTIALS.md) только для чтения параметров; HTTPS обязателен вне loopback fixture. Discovery/probes остаются без ключей, physical identity/qualified route и реальная аппаратная приёмка не появились. [Приёмка](SPRINT-18.md).

S17 equipment.inspect требует scope/target/generation/operation IDs и native разрешение для одного fixed Klipper status GET. Cancel работает до/во время I/O; report и данные повторно привязаны к актуальному scope. [Протокол](EQUIPMENT-INSPECTION.md). Service probe сохраняет прежние endpoints через общий bounded reader.

S16 equipment.review(scopeId,targetId,expectedGeneration) открывает host-owned native окно для двух операторских полей. Пока оно открыто, lease удерживает busy; перед commit повторно проверяются сеть/Generation/срок. Значения и acknowledgement из renderer не принимаются. [Протокол](EQUIPMENT-REVIEW.md).

S15: после завершённого опроса host ведёт [пофактный паспорт](EQUIPMENT-FACTS.md). equipment.passport читает по scope/target IDs без дополнительного HTTP. Moonraker software_version относится к Klipper host software; hardware firmware/model/nozzle/material остаются unknown. Network revoke/configure очищают facts. Прежний scope/transport policy ниже сохранён.

Актуальное расширение S14: [MDNS.md](MDNS.md) добавляет отдельный native-scoped поиск без IP и monotonic expiry обеих сетевых областей. Ниже описан путь явных IP S13; его historical freshness backlog частично закрыт.

24 октября 2026, спринт 13. [DiscoveryWorkspace](../native/Core/DiscoveryWorkspace.cs) связывает native-выбор сети с [LocalPrinterProber](../native/Core/LocalPrinterProber.cs) и React-панелью оборудования. Это работающий опрос **явных IP**, а не автоматический поиск всех принтеров. mDNS, перебор подсети, USB и credentials остаются следующими этапами.

## Пользовательский путь

В desktop нажать значок сети «Подключение оборудования» на левой панели. «Выбрать адреса» открывает отдельное WPF-окно: локальный интерфейс, до восьми IPv4, протокол OctoPrint/Moonraker, порт и HTTPS. Модель принтера вводить не требуется. После выбора области отдельная кнопка «Проверить сервисы» запускает read-only опрос.

В основной панели отображаются разрешённая область, срок и список адресов. Пока идёт опрос, доступна отмена. Итог — кандидаты сервисов: отвечает / требует авторизации / не распознан / ответ отклонён / недоступен / истекло время. Неудачный ответ не доказывает отсутствие или несовместимость принтера.

Даже успешный ответ не подтверждает физическую модель, конфигурацию, сопло или материал. Эти сведения остаются неизвестными; `physicalIdentityConfirmed=false` и `canStartPrint=false` неизменны. В EquipmentRegistry результаты не записываются и в список готовых к печати устройств не добавляются. Локальная LLM пока отсутствует и не получает полномочий сканера.

## Граница native / renderer

| Команда bridge | Допустимые данные | Поведение |
| --- | --- | --- |
| discovery.configure | Пустой объект | Открыть native-окно, вернуть scope или null при отмене |
| discovery.state | Пустой объект | Вернуть текущую область и ID активного опроса |
| discovery.scan | scopeId, scanId | Проверить host receipt и выполнить фиксированные probes |
| discovery.cancel | scanId | Отменить только совпадающий активный опрос |

Renderer не передаёт IP, URL, NIC, порт, path, headers, credentials или fixture flag в эти команды. Их лишние поля отклоняются. Адреса/протокол выбираются внутри доверенного системного окна; host повторно валидирует выбор. Реализованные контракты: [C# Records](../contracts/DiscoveryContracts.cs), [строгие Zod schemas](../src/discoveryContracts.ts), typed fixture `contracts/fixtures/discovery.json`.

Scope содержит собственные opaque scopeId/targetIds, метку интерфейса, время создания/истечения и допустимые endpoints. Эти IDs относятся к области опроса, не к физическим принтерам. Перенастройка создаёт новый scope; scanId нельзя повторить даже в другой области. Лимиты сеанса: 64 успешных конфигурации, 128 принятых scan IDs; действует и общий лимит bridge 2048 request IDs.

## Политика сети

WindowsNetworkInventory читает локальные данные ОС без сетевых запросов. Для выбора допускаются активные Ethernet/Wi-Fi адреса RFC1918 IPv4 с непрерывной маской /8–30. Это классификация интерфейса ОС, не доказательство физической LAN: виртуальный Ethernet также может быть предложен пользователю. Неактивные/tunnel и /31–32 не предлагаются источниками, но их частные адреса сохраняются в списке исключений.

NetworkScopeAuthority требует канонический dotted-decimal IPv4 без сокращений, leading zeros, URL, DNS, CIDR или встроенного порта. До восьми входов проверяются **до** дедупликации. Все targets должны принадлежать выбранной подсети. Исключены network address и directed broadcast по реальной маске, частные адреса компьютера на прочих интерфейсах и известные IPv4-шлюзы. Принцип «RFC1918 значит разрешено» больше не достаточен для этого workflow.

Непосредственно перед опросом и перед публикацией результата проверяются существование/пригодность выбранного интерфейса, адрес, prefix и текущие исключения. Socket привязывается к выбранному source IPv4 перед connect; ошибку bind нельзя обходить выбором другого источника. Это не полноценная привязка Windows routing policy к ifIndex и не OS egress sandbox: маршрутизация, VPN и firewall остаются областью дальнейшей квалификации.

Существующий prober сохраняет два фиксированных GET пути, прямой IPEndPoint без DNS, отключённые redirects/proxy/cookies/ambient credentials, обычную проверку TLS, пределы ответа/JSON и concurrency. Порт выбирает пользователь в native-окне; новый произвольный HTTP path не открывается. До двух probes одновременно, 2 секунды connect, 3 секунды probe и 15 секунд весь опрос. Raw responses и upstream exception messages в UI не поступают.

Действие области — пять минут по host clock. Истечение и время раньше создания отзывают её; противоречивые timestamps ответа также не публикуются как успешный cohort. В S14 добавлена проверка monotonic elapsed для пятиминутной области; дата UTC не может продлить lease. Per-fact freshness физического оборудования ещё предстоит реализовать.

## Отзыв, отмена и UI

NetworkAddressChanged/NetworkAvailabilityChanged сразу отзывают host scope и отменяют активный опрос. Через локальное уведомление `discovery.changed` (version=1) React запрашивает новое состояние и убирает старые карточки. Уведомления объединяются в интервале 180 мс; непрерывного polling нет. Клиент дополнительно обновляет состояние при возвращении фокуса и истечении срока области.

Busy снимается после завершения всех HTTP-задач и cleanup. Чужой scanId не отменяет текущий запрос. Отмена публикует пустой результат со статусом cancelled; смена области/сети — scope-changed. Частичные ответы не выдаются за завершённый cohort. Прерванное ожидание renderer отдельно отправляет native cancellation; закрытие окна отменяет операции через lifetime token.

Панель фиксирует keyboard focus, закрывается Escape и восстанавливает фокус, а фон получает inert. На узких окнах прокручивается тело панели. Native-форма использует локальные WPF styles в тёмной теме; CDN, изображения и внешние шрифты не нужны.

## Проверки и границы приёмки

15 новых Core checks проверяют canonical/subnet/broadcast/gateway/self-address policy, неподходящий NIC, копии данных, TTL/rollback, изменение prefix/gateway/inventory, scope IDs/replay, busy/cancel/retry, отзыв при смене сети, истечение во время ответа, precancellation и запрет произвольных renderer payloads. Сетевые проверки используют настоящие TCP/HTTP loopback fixtures. 34 новых TS tests проверяют C# fixtures, строгие DTO, корреляцию, timestamps, native selection без параметров, cancellation и уведомления.

Оконный harness запускает собственный loopback HTTP-сервис, явно маркированный «Тестовый loopback / не принтер». Production picker loopback не разрешает. Fixture создаётся только по явному --smoke-test и не имеет LAN-targets. Отдельный кадр native-формы получен с синтетическим inventory, без выбора/одобрения targets и без запроса к изображённым частным IP.

Проверены UI-опрос, сетевой отзыв через настоящее локальное уведомление, отмена, retry, focus trap и пять размеров/масштабов панели. Физические принтеры, реальная LAN, сертификаты TLS и ввод реальных данных в native picker этим прогоном не квалифицированы. [Полная приёмка S13](SPRINT-13.md).

Первичные источники API: [Socket.Bind](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.socket.bind?view=net-10.0), [NetworkAddressChanged](https://learn.microsoft.com/en-us/dotnet/api/system.net.networkinformation.networkchange.networkaddresschanged?view=net-10.0), [IPv4Mask](https://learn.microsoft.com/en-us/dotnet/api/system.net.networkinformation.unicastipaddressinformation.ipv4mask?view=net-10.0). Ограниченный разбор ответов сервисов и первичные protocol docs: [DISCOVERY.md](DISCOVERY.md).

Первый bounded mDNS на выбранном NIC и endpoint dedup реализованы в S14. Следующий этап — защищённый credential workflow, точная physical identity и пофактные источники/свежесть. Версия OctoPrint/Klippy не заменяет ни один из этих этапов.
