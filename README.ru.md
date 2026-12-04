# realness

[English](README.md) | **Русский**

Автономное приложение с открытым исходным кодом для **Android** (`uwu.realness.gitveu`) и **Windows** (`realness-desktop`) для прямого управления наушниками и гарнитурами **24 брендов (22+ семейств протоколов)** по Bluetooth и USB HID — без фирменных комбайнов, аккаунтов и облака.

- **Актуальный релиз:** `v2.2 (build 26)` — `realness 2.2.apk` (Android) и `realness 2.2.exe` (Windows, один файл ~270 КБ)
- **Список моделей:** [SUPPORTED_DEVICES.ru.md](SUPPORTED_DEVICES.ru.md) ([English](SUPPORTED_DEVICES.md))
- **Техническая и протокольная документация:** [AGENTS.ru.md](AGENTS.ru.md) ([English](AGENTS.md))

---

## Редакции

| Редакция | Платформа | Размер | UI и стек | Примечание |
|---|---|---|---|---|
| **realness** | Android 8.0+ (API 26+) | ~2.0 МБ | Kotlin, Jetpack Compose, нативный **Material 3 Expressive** (Material You динамические цвета, 5 виджетов, интерактивная кривая EQ + каталог AutoEQ, Logitech USB-OTG HID, Google Fast Pair BLE, AirPods/Beats BLE + реплики, переключатель Моно-аудио, автообновление с GitHub Releases) | Основная сборка для Android |
| **realness-desktop** | Windows 10 / 11 (x64) | ~270 КБ | Один автономный `.exe` на встроенном `.NET Framework 4.8` (без DLL), 1:1 оливково-тёмный UI Material 3 Expressive, тёмное меню трея, автоподключение BT/USB, **переключатель Hands-Free (HFP)**, **переключатель Моно-аудио Windows**, Logitech USB HID (G733 / G435 / Zone Vibe), автообновление с GitHub Releases | Основная сборка для Windows |
| **realness-tiny** | Android 8.0+ (API 26+) | ~70 КБ | Чистый Java 8 + Android SDK (без Gradle и AndroidX), классический компактный тёмный UI | Архивная / временно отключена в CI |

---

## Поддерживаемые бренды (22+ семейств протоколов)

Полная матрица моделей и функций: **[SUPPORTED_DEVICES.ru.md](SUPPORTED_DEVICES.ru.md)**.

- **realme Buds и DIZO** — T300, T200, T310, T500, Air 5 / 6 / 7 / 8 / Air 8 Pro, Buds Clip, Wireless (`TL + OPPOv1`)
- **OnePlus Buds** — Buds / 3 / 3V / 4, Ace, Clip, Flow, N, Pro..Pro 4, Z, Nord Buds..4 Pro (`TL + OPPOv1`)
- **OPPO Enco** — Air..Air5 Pro, Buds..Buds3 Pro+, Clip, Free..Free4, X..X4, R, W, M (`TL + OPPOv1`)
- **HUAWEI** — FreeBuds 3 / 4i / 5i / 6i / Pro..Pro 5 / SE..SE 4 / Studio / FreeClip / FreeLace (`Huawei SPP`)
- **HONOR** — Earbuds 2 / S2, HONOR CHOICE Earbuds X8 / X5 / X5 Pro / X3 / X2 / X (`Huawei SPP` и `HONOR CHOICE SPP`)
- **Nothing и CMF** — все 23 модели: Ear (1)/(2)/(a)/(3)/(3a)/(stick)/(open), Headphone, CMF Buds / Neo / Pro / 2 / Clip Pro (`Nothing SPP`)
- **Samsung Galaxy Buds** — Buds, Buds+, Live, Pro, Buds2 / 2 Pro, FE, Buds3 / 3 Pro, Core, Buds4 (`Galaxy Buds SPP`)
- **Sony** — WH-1000XM3..XM6, WF-1000XM3..XM5, LinkBuds, WH-CH, ULT WEAR (`Sony MDR V1/V2 SPP`)
- **Bose** — QuietComfort 35 / 45 / QC / QC Ultra, NC 700, SoundSport (`Bose BMAP SPP`)
- **Anker Soundcore** — Liberty, Space, Life, Sport X (`Soundcore SPP`)
- **Xiaomi / Redmi / POCO** — Xiaomi Buds 3..5 Pro, Redmi Buds 4 Active / 4..6 Pro / 8 Active, POCO Buds (`Xiaomi SPP + SAFER+`)
- **Sennheiser** — MOMENTUM, ACCENTUM, CX True Wireless (`GAIA v3 SPP`)
- **Jabra** — Elite 4..10 / 75t / 85t, Evolve2 (`Jabra SPP`)
- **Google Pixel Buds** — Pro, Pro 2 (вкл. Адаптивный ANC, Распознавание речи, Баланс каналов, Аппаратное моно), A-Series, 2a (`Maestro HDLC + Pigweed RPC`)
- **JBL** — Tour, Live, Tune, Wave, Reflect, Club (`JBL BLE GATT`)
- **Logitech G и Zone Vibe** — **G733 LIGHTSPEED** (USB HID++ 2.0), **G435 LIGHTSPEED / BT** (USB FFC0 + BT HFP/BAS) и **Zone Vibe 100 / 125 / 130 / Wireless** (Logitech Centurion по Bluetooth SPP и по USB-донглу `Report 0x51 + CentBridge 0x0003`)
- **Edifier, SoundPEATS, 1MORE, EarFun, Marshall, TOZO** — нативное управление по SPP / BLE (заряд, ANC, EQ, игровой режим, датчик ношения)
- **Apple AirPods / Beats и реплики** — пассивный BLE Proximity Pairing маяк (L/R/Кейс + крышка) + активное управление репликами на чипах **Airoha (AB1562/1565)**, **Huilian** и **JieLi**

В боковой панели **«Модель»** (`☰`) можно оставить **Автоматически** или вручную выбрать любую модель/протокол.

---

## Возможности

- **Автоподключение Zero-Touch:** Автоматически подключается к спаренным Bluetooth-наушникам и USB-донглам Logitech как на Android, так и на Windows.
- **Hands-Free (HFP/HSP) и Моно-аудио для Windows (Desktop):**
  - Переключатель **Hands-Free Telephony (HFP)** в один клик (`BluetoothSetServiceState` с автоподъёмом прав UAC) фиксирует наушники в чистом стерео A2DP без падения качества звука в играх и Discord.
  - Переключатель **Моно-аудио Windows** (`AccessibilityMonoMixState` + автоматический перезапуск `Audiosrv` для мгновенного применения) и системного **Моно-аудио Android**.
- **Виджеты Material You (Android) и тёмный трей (Windows):**
  - Android: 5 размеров виджетов (4×2, 4×1, 2×2, 1×2, 1×1) с живыми превью, кэшем последнего заряда кейса с таймером и кнопками ANC.
  - Windows: кастомное тёмное меню трея с пунктами ANC строго под возможности текущей модели.
- **Настраиваемый эквалайзер + AutoEQ / коды `RNQ1:`:**
  - Фирменные пресеты + интерактивный редактор EQ под родное число полос и диапазон дБ каждого протокола (3/5/6/8/10 полос).
  - Встроенный каталог и импорт **AutoEQ / Wavelet (`GraphicEQ:`)**, а также обмен профилями через коды **`RNQ1:`** между Android и Windows.
- **Расширенные функции протоколов:** ANC + уровни интенсивности (вкл. Адаптивный ANC на Pixel Buds Pro 2 / Galaxy Buds3 Pro), Игровой режим, Пространственное аудио и отслеживание головы, Распознавание речи, Блокировка сенсоров, Подавление шума ветра, Громкость прозрачности, Sidetone, Защита батареи (Eco Mode), Автоотключение, Multipoint, Жесты и Время использования (показывается только там, где поддерживается).
- **Универсальный поиск наушников:** Нарастающий звуковой маяк (`2950 + 3450 Гц`, `15% -> 100%` за 20 с) с выбором канала L / L+R / R на любых наушниках + аппаратный сигнал прошивки на поддерживаемых моделях.
- **Встроенная система обновлений (GitHub Releases):** Автопроверка и ручная проверка обновлений, выбор канала (Стабильные / Pre-release), пропуск версии и прямая загрузка APK / EXE с прогрессом.
- **Журнал протокола:** Подробный TX/RX hex-лог и расшифровка событий в реальном времени.

> **Намеренно не включено:** облачные функции фирменных приложений (MindFlow, проверка слуха, перевод с ИИ, проверка прилегания, поиск телефона) и рискованные операции (OTA-прошивка, заводской сброс).

---

## Структура репозитория

```text
Realness/
├── README.md / README.ru.md                  # Описание проекта
├── SUPPORTED_DEVICES.md / .ru.md             # Полная матрица поддерживаемых моделей
├── AGENTS.md / AGENTS.ru.md                  # Правила разработки и документация протоколов
├── .github/workflows/
│   ├── build-release.yml                     # CI-сборка подписанного Android APK
│   └── build-windows.yml                     # CI-сборка Windows .exe + smoke-test
├── realness/                                 # Основное Android-приложение (Kotlin, Compose, M3 Expressive)
│   └── app/src/main/java/uwu/realness/gitveu/
│       ├── protocol/                         # 22+ семейств протоколов и матрица возможностей BudsModel
│       ├── ble/                              # BudsConnectionManager, BluetoothConfig, FastPair
│       ├── usb/                              # LogitechUsbManager (G733 / G435 / Zone Vibe)
│       ├── audio/                            # FindBudsPlayer, AutoEqCatalog, EqShareCodec
│       ├── update/                           # AppUpdater (GitHub Releases)
│       ├── widget/                           # Виджеты рабочего стола Material You
│       ├── viewmodel/                        # BudsViewModel
│       └── ui/                               # ExpressiveTheme, ExpressiveSheets, MainActivity
├── realness-desktop/                         # Порт для Windows (.NET Framework 4.8 WPF, ~270 КБ)
│   ├── Protocols/                            # ProtocolEngine.cs (все RFCOMM SPP протоколы + Centurion)
│   ├── Transport/                            # WindowsBluetoothTransport.cs (SPP + HFP), LogitechHidTransport.cs
│   ├── Audio/                                # DesktopAudioUtils.cs (поиск, Моно Windows, RNQ1/AutoEQ)
│   ├── Services/                             # AppPersistenceAndUpdater.cs (state.ini + GitHub updater)
│   └── MainWindow.xaml / .cs                 # 1:1 оливково-тёмный UI Material 3 Expressive + тёмный трей
└── tiny-realness/                            # Архивная Java 8 версия для Android
```

---

## Установка и сборка

1. Скачайте `realness <версия>.apk` (Android 8.0+) или `realness <версия>.exe` (Windows 10/11 x64) из [GitHub Releases](https://github.com/Gitveu/Realness/releases/latest).
2. Подключите наушники по Bluetooth или вставьте USB-донгл Logitech — `realness` определит их и подключится автоматически.

### Сборка из исходников

```bash
git clone https://github.com/Gitveu/Realness.git
cd Realness

# Android Material 3 Expressive (Gradle + R8)
cd realness && ./gradlew assembleRelease

# Windows Desktop один файл .exe (.NET Framework 4.8, ~270 КБ)
cd ../realness-desktop && dotnet build RealnessDesktop.csproj -c Release -o dist
```
