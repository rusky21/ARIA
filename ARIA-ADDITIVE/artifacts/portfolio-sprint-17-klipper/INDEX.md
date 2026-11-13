# Кадры S17 — параметры Klipper

25 октября 2026. Шесть исходных PNG итогового WPF/WebView2 приложения, без ретуши. Native — WPF client visual без DWM frame; карточки — WebView2 CapturePreview. Во всех сетевых сценах собственный synthetic loopback/Moonraker fixture, не реальная LAN или принтер. Это UI/transport проверка, не квалификация железа.

1. [Разрешение чтения](01-native-read-consent.png): описание fixed read и тестовая отметка.
2. [Параметры](02-klipper-parameters.png): основной mcu, active extruder1 и настроенное .4; installed nozzle остаётся unknown.
3. [Расхождение](03-nozzle-difference.png): operator .6 и configured .4 показаны отдельно с сообщением о сверке. Это не несовместимость/print permission.
4. [Native review](04-native-operator-review.png): настройка — только подсказка; пользовательское значение вводится отдельно с acknowledgement. Формой управляет smoke harness.
5. [После withdrawal](05-after-withdrawal.png): actual nozzle/material снова неизвестны, configured данные остаются reported, сообщение о сравнении исчезло.
6. [Компактный scroll view](06-compact-comparison.png): окно 900×650, видимая часть вертикально прокручиваемой карточки, не мобильный интерфейс.

Harness отдельно проверил decline без HTTP, отмену/повтор чтения и отсутствие raw macro/private strings. SHA256.json фиксирует PNG bytes. Прежние galleries S11–16 сохранены.
