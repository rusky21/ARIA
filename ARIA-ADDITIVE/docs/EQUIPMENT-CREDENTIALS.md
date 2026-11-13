# Ключ Moonraker для одного чтения

Срез S18, 25 октября 2026. Equipment → паспорт Moonraker → «Считать параметры Klipper» → системное окно с необязательным API-ключом → прежний ограниченный GET. Ключ действует для одной операции, повтор требует нового ввода. Это пилот авторизованного чтения параметров, без входа пользователя, хранилища учётных данных и физической печати.

## Поток и граница доверия

React по-прежнему отправляет только ScopeId, TargetId, ExpectedGeneration, InspectionId. В bridge/MCP нет команды записи ключа и нет полей key/password/headers/allowInsecure. Никакой URL или HTTP-заголовок из renderer не принимается. Контракт паспорта остаётся v2, inspection report не меняется.

Системное WPF-окно показывает точный адрес/порт/транспорт из host-owned reservation. PasswordBox маскирует ввод; приложение читает SecurePassword, а не Password. Пустое поле означает запрос без ключа. Пробелы, control/CRLF, non-ASCII и значения свыше 256 символов отвергаются. Ошибка показывает правило, а не введённое значение. Это ограничение клиента, не утверждение о формате всех существующих ключей Moonraker.

После явного разрешения DesktopDiscovery копирует ключ в ту же одноразовую capsule под lock DiscoveryWorkspace. Проверяются владелец reservation, target/scope, generation, UTC/monotonic срок, отмена, отсутствие выполнения и предыдущего ключа. Исходная копия consent освобождается сразу после PrepareInspection; PasswordBox очищается при закрытии окна. Busy остаётся занятым до завершения HTTP cleanup.

Ключ прикрепляется как X-Api-Key только к существующему закрытому endpoint KlipperStatus. Service scans, OctoPrint, mDNS adoption и последующие inspection не получают его. Нет попытки login, запроса/генерации/ротации ключа, автоматического retry или записи в конфигурацию устройства. Ошибки 401/403 возвращают authentication-required. Отказ/отмена не освежают evidence; остальные правила S17 сохраняются.

## Транспорт

Для реального/private LAN адреса ключ разрешён **только через HTTPS**. Native поле заблокировано при HTTP; Core независимо отвергает прикрепление, PrinterJsonReader повторно проверяет protocol/query/TLS перед отправкой. Нет переключателя «игнорировать сертификат» и нет callback, который принимает недоверенный сертификат. Проверка сертификата стандартная .NET/Windows, включая соответствие literal IP в сертификате. Истечение/отзыв сетевой области проверяются перед I/O и после него.

Для явно созданного trusted-host test harness есть узкое исключение: fixtures=true И адрес ровно IPv4 loopback 127.0.0.1. fixtures=true сам по себе не разрешает ключ по HTTP на 192.168/10/172. Это не поле IPC, не runtime-настройка пользователя и не ослабление TLS для найденного устройства. Оконные проверки показывают fixture label. mDNS adoption пока создаёт HTTP-кандидата; для ключа необходимо настроить HTTPS-адрес через существующее системное окно явных адресов.

Остальные budgets S17 без изменений: source bind, literal IP, no proxy/DNS/redirect/cookies/ambient credentials/decompression; GET HTTP/1.1, connect 2 s, request 3 s, headers 16 KiB, body 64 KiB, строгий JSON/UTF-8. Redirect не переносит ключ на другой адрес. Даже при корректном ключе bad certificate не допускает HTTP-запроса.

## Жизненный цикл и пределы защиты памяти

PrinterApiKey — host-only disposable object, без публичного свойства значения, сериализуется как пустой объект, ToString редактирован. SecureString копируется и становится read-only; временные unmanaged allocations освобождаются через ZeroFreeGlobalAllocUnicode, char/stack buffers очищаются. Host-копия освобождается в finally после I/O, при abandon и при отмене/отзыве ещё не выполняемой reservation. Во время I/O отменяется запрос; освобождение следует после cleanup, чтобы не возникло гонки с формированием заголовка. Session restart ничего не восстанавливает.

HttpClient.Headers требует managed string. Она и внутренние копии HTTP/TLS могут остаться до GC; Dispose не доказывает обнуления всех копий. SecureString здесь используется как интерфейс кратковременного WPF-ввода, а не как универсальное хранилище или гарантия безопасности процесса. Microsoft не рекомендует полагаться на него для новой общей архитектуры секретов. Нет защиты от привилегированного чтения процесса, внешних diagnostics/dumps, OS pagefile/hibernation или скомпрометированной ОС. Приложение не записывает ключ в свои файлы/логи/DTO; абсолютное отсутствие ключа на диске этим не доказано.

Дополнительно reader отклоняет ответ, если полное значение ключа встретилось внутри decoded JSON string, включая Unicode escapes. Это закрывает прямое отражение ключа в firmware version/сыром JSON, не является общей DLP-защитой от произвольного преобразования секрета сервером. Сырые ошибки API и headers не возвращаются renderer.

## Проверка и следующие ограничения

Core loopback fixtures проверяют реальный header/fixed GET, отсутствие ключа в URI/cookie/Authorization и report, копирование/Dispose, одноразовость без наследования scan/retry, неверный ключ, redirect, прямое/escaped отражение, deny HTTP вне loopback, разрешение HTTPS capability, отказ на self-signed/name-mismatched TLS до HTTP, decline/cancel/abandon, foreign/replaced/disposed key, expiry и network revoke. Для TLS fail тест создаёт временный self-signed сертификат в памяти; trust store ОС не меняется и validation callback не подменяется.

Оконный smoke: две отдельные формы проверяют disabled HTTP и enabled HTTPS без сетевого запроса. Три прежних consent формы теперь вводят synthetic masked key: decline без GET → held authenticated GET/cancel → invalid-input остаётся в окне, затем исправленный key/retry/success. Два HTTP GET действительно содержат fixture header. В DOM ключ отсутствует; прежний native review и весь geometry/MCP/CLI сценарий сохранены. Это синтетический loopback, не испытания TLS на реальном принтере.

Не реализованы authenticated service discovery/OctoPrint, JWT/пароль/refresh, vault, long-lived credentials, управление сертификатами, физическая identity и qualified route. Успешный ключ доказывает доступ к API выбранного endpoint, не модель, материал, установленную конфигурацию или готовность к печати. Нужны реальные испытания HTTPS Moonraker и сетевых конфигураций; далее identity/catalog/registry binding, реальные профили/стенд, другие adapters, AI, production queue, установка и поддержка.

Первичные источники, проверены 25 октября 2026: [Moonraker Authorization API](https://moonraker.readthedocs.io/en/latest/external_api/authorization/) — X-Api-Key и отличия JWT; [Microsoft SecureString .NET 10](https://learn.microsoft.com/en-us/dotnet/api/system.security.securestring?view=net-10.0) — platform/marshalling/disposal limitations и рекомендация Microsoft. Сетевой endpoint и JSON-поля описаны в [S17 inspection policy](EQUIPMENT-INSPECTION.md).
