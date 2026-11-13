# Кадры S18 — одноразовый API-ключ Moonraker

25 октября 2026. Финальный комплект sprint-18-accepted; реальные кадры собственного desktop smoke. Шесть PNG без ретуши/генерации. Native кадры показывают клиентское содержимое WPF без системной DWM-рамки. Источники: sprint-18-accepted-smoke-*.png, SHA256.json содержит hashes исходных PNG.

Все адреса/параметры/API-ключ в стенде синтетические. Реальная LAN и физический принтер не участвовали. 01/02 — две формы транспортной политики с вымышленным private адресом, без HTTP. 03 — masked synthetic key на собственном loopback, разрешённом только explicit fixture; для обычных адресов ключ требует HTTPS. 04/05 — результаты synthetic Klipper/операторского подтверждения. 06 — настоящий reference PrusaSlicer для учебной втулки, без физической печати.

01 HTTPS разрешает поле; 02 HTTP блокирует его; 03 ключ маскируется и действует на одно чтение; 04 три reported параметра с источниками; 05 .6 installed / .4 configured показывает расхождение; 06 результат MCP/CLI. Часть панели прокручена для демонстрации нижних полей.

- [01-native-https](01-native-https.png)
- [02-native-http-blocked](02-native-http-blocked.png)
- [03-native-masked-key](03-native-masked-key.png)
- [04-klipper-passport](04-klipper-passport.png)
- [05-nozzle-difference](05-nozzle-difference.png)
- [06-reference-result](06-reference-result.png)

[Приёмка](../../docs/SPRINT-18.md), [политика](../../docs/EQUIPMENT-CREDENTIALS.md), [фактический обзор](../../docs/PROJECT-SUMMARY-SPRINT-18.md).
