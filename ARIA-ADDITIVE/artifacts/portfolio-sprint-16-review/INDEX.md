# Кадры S16 — уточнение паспорта

25 октября 2026. Шесть raw PNG итогового WPF/WebView2 комплекта, без ретуши. Native forms снимаются WPF RenderTargetBitmap (client visual, без DWM-рамки); карточки — WebView2 CapturePreview. Это synthetic loopback/Moonraker fixture, без LAN и реального принтера. Отметки тестового сценария сохранены.

1. [Пустая форма](01-native-empty.png): оба действия «Не менять», сохранение отключено; затем форма закрыта без записи.
2. [Подтверждение](02-native-confirm.png): выбранные .6 мм/PLA и явная отметка сверки. Native controls заполняет smoke harness; это не замер оборудования.
3. [Карточка результата](03-confirmed-passport.png): source=operator-review, срок и два подтверждённых пользователем значения. Модель/firmware/technology неизвестны.
4. [Изменён только материал](04-partial-material.png): PETG при прежнем сопле; независимость TTL дополнительно проверена Core tests с fake clock.
5. [Свои подтверждения отозваны](05-withdrawn.png): nozzle/material снова unknown, Klipper host software остаётся reported.
6. [Компактное окно](06-compact-review.png): 900×650, видимая часть вертикально прокручиваемой карточки. Это не отдельный мобильный интерфейс.

Дополнительно harness отклоняет сохранение после network change внутри пятого native окна. Никаких новых HTTP от review, physical/start flags=false. SHA256.json фиксирует исходные PNG bytes. Прежние комплекты S11–15 сохранены.
