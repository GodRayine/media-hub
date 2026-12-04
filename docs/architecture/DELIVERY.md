# ПК alpha2026.4.10.48 —04.12.2026

Windows/Linux квалифицированы по [11.PC](STAGE11-DESKTOP-COMPLETION.md).
UI1.15/service1.11/schema4, self-contained .NET10.0.12, Windows libVLC3.0.24,
Linux distro libVLC. SDK/человеческий учебник/AI-SpecKit путь и соответствующие
исходники подготовлены отдельно. Private alpha, подписи нет, телефоны WIP.
Точные SHA — в передаваемом выпуске; ниже сохранена история предыдущих поставок.

# Кандидат этапа8 alpha2026.4.10.37 —03.12.2026

Этап8 завершён: [объём и границы](STAGE8-COMPLETION.md),
[реестр пакетов/SHA256](../../validation/stage8-close-20261203/artifacts.json).
Windows x64 self-contained Debug ZIP, Linux x64 self-contained Release tar.gz,
Debug-signed Android ARM64 и QA x64 APK. Полные документные notices включены.
Новый installer/clean-OS/Android16КБ gate не заявлен; ARM37 на телефон не ставилась.
Сохранять Media/Documents/profile, schema4 не открывать alpha30/schema3.
Этап9 остаётся открытым. Последняя общая квалифицированная поставка30 ниже.

# Поставка alpha2026.4.9.30 —02.12.2026

Этап7 завершён: self-contained Linux x64 tar.gz с distro libVLC3.0.24,
dependency preflight и per-user versioned installer. Windows ZIP/setup30 содержат
общие исправления. [Установка, квалификация и границы](STAGE7-COMPLETION.md),
[точные SHA/manifest](../../validation/stage7/delivery-proof.json).
Профиль Linux: `${XDG_DATA_HOME:-~/.local/share}/MediaHub`; installed Media:
`${XDG_DATA_HOME:-~/.local/share}/media-hub/Media`, вне releases.
WebView/WPE отсутствует в текущем runtime. Linux X11 проверен на Debian13 VM8ГБ;
Wayland/ARM64/физический GPU не квалифицированы. Windows30 native/fresh-reopen
прошли на host; setup скомпилирован, повторная установка/Sandbox/CI не запускались.
Ниже сохранены исторические поставки и архитектурные кандидаты.

# Актуальная поставка alpha2026.4.9.24 —02.12.2026

Принятый E включён в Windows x64 ZIP/setup. [Состав и проверка](../design/DESIGN-E-PRODUCTION-20261202.md).
Новый пакет self-contained .NET10.0.12/libVLC3.0.24; UI API1.12, service1.8/schema3.
Установщик собран Inno7.1.1 из точного manifest. Fresh/reopen и копия alpha23
проверены на этом host; новый запуск установки/Sandbox/CI не выполнялся.
Ниже — исторический baseline и исследованные кандидаты: WebView удалён из
поставки, остальные будущие библиотеки не объявлять подключёнными по этой таблице.

# Зафиксированный baseline сборки и поставки

Этап2, 30.11.2026. Выбор основан на пробах этапа1, а не на обещании «latest».
Изменение pin проходит отдельный restore/native/license audit. Публичный выпуск
не разрешается одним наличием этой таблицы. Наш код — **GPL-3.0-only**,
полный текст в [LICENSE](../../LICENSE); assets имеют собственные notices.

| Компонент | Pin | Назначение / ограничение |
| --- | --- | --- |
| .NET SDK / runtime | 10.0.401 / 10.0.12, net10.0 | Общие contracts/application; nullable, warnings-as-errors, locked restore |
| Avalonia / Fluent | 12.1.6 | Shared UI, platform native hosts |
| Avalonia.Controls.WebView | 12.1.2 | Windows WebView2 / Linux WPE / Android System WebView |
| LibVLCSharp / desktop libVLC | 3.10.2 / 3.0.24 | Video backend; не поверхностный HTML player |
| Android VideoLAN native | 3.7.0-beta | Проверенный технический кандидат16KB, **public-release blocker** до принятой стабильной сборки или отдельной квалификации beta |
| Microsoft.Data.Sqlite | 10.0.12 | Profile SQLite, WAL, FK, transaction migrations |
| MonoTorrent | 3.0.2 | Backend torrent; application владеет FIFO/ограничениями |
| KillerPdf.Engine | 1.9.7 | PDF edit / desktop rendering; MPL2 notices и source obligations отдельно |
| VersOne.Epub | 3.3.6 | Book parsing + изолированный safe HTML renderer |
| Jint / Acornima | 4.18.1 / 1.9.1 | Source и portable reducers без CLR |
| Avalonia.Headless | 12.1.6 | Только тесты controls/layout, не shipped runtime |

Transitive graphs/лицензии: [desktop](../CSHARP-PACKAGES.md),
[Android](../ANDROID-PACKAGES.md); реальные lockfiles в probes и src/tests.
Не все перечисленные backends уже referenced в foundation: подключаются на
своём этапе с этими pins, без притворного включения неиспользуемых пакетов.
Android KillerPdf managed edit не поставляет glibc OpenJPEG (`ExcludeAssets=native`);
page renderer — OS PdfRenderer. ELF alignment проверяется для каждого APK/ABI.

## Целевые платформы v1

| Платформа | Архитектурная цель | Формат поставки | Проверка выпуска |
| --- | --- | --- | --- |
| Windows | Windows11 24H2+, x64, 8ГБ RAM | Self-contained win-x64, portable ZIP для alpha; подписанный MSIX для установленной версии | Clean install/update/rollback+WebView2 presence; TLS1.3 Schannel; tray/full Exit |
| Linux | Debian13 x64, X11, 8ГБ RAM | Self-contained linux-x64 tar.gz, user .desktop integration; documented system packages | WPE2.48.3/libVLC3.0.24/native ABI, physical GPU/video/audio, update |
| Android | minAPI24, targetAPI36 baseline, arm64-v8a, 4ГБ RAM | Signed standalone APK + source recipe для F-Droid; test x86_64 APK отдельно | 4KB/16KB pages, SAF/revoke, Doze/background, lifecycle, TalkBack/insets |

Это **поддерживаемая цель**, не новая декларация результатов: Windows lower bound
и минимальное RAM-устройство ещё не квалифицированы; Linux X11 VM проверена,
Wayland не заявлен; Android API37 физически проверен как техническая проба,
но ACCESS_LOCAL_NETWORK нужен при будущем target37. Старые устройства до
Win11/ARM32/Wayland-only не объявляются v1 без отдельной квалификации.

Windows MSIX: Windows SDK MakeAppx/SignTool 10.0.26100.0 — выбранный build tool
этапа6 (пока не установка). Manifest publisher должен совпадать с cert; пользователь
видит настоящего издателя. Store не требуется; sideload publisher trust оформляется
инструкцией, не обходом политики ОС. Корректность номера MSIX проверяется отдельно:
workspace year.quarter.week.ordinal укладывается в16-bit fields. Release year.quarter
нормализуется MSIX до year.quarter.0.0, display version сохраняет workspace форму.

Linux first release использует distro libraries с точными tested bounds и
диагностикой отсутствующей зависимости, не случайные copied .so. Установочный
скрипт только user directory, не меняет firewall/system services. F-Droid сборка
из исходников без proprietary runtime downloads, trackers и auto-update стороннего
APK; отдельный packaging validation этапа9/11. TLS identity хранит platform adapter.

## Повторяемая сборка и данные

SDK локален, NuGet.Config/lockfiles сохранены. CI: locked-mode restore → Release
build → unit/SQL/UI contract tests → explicit extension catalog → licenses/SBOM
→ publish на целевой ОС → clean installation test. Byte-identical reproducibility
не заявляется до проверки подписанных артефактов; checksums привязаны к сборке.
CLI загрузки только dev-tools/downloads. Test-only dependencies в runtime не входят.

Profile вне install directory: Windows LocalAppData/MediaHub, Linux XDG_DATA_HOME/
media-hub, Android app-private. Историческая foundation доalpha.11 хранила profile возле exe только
для локальной пробы; перенос и DB migrations — этап3. Portable mode требует явного
marker, отдельного profile lock и не переносит protected secrets на чужую ОС.
Одна writer instance/profile, второй запуск активирует первую. Backup/restore
только при exclusive profile lock, fresh actor epochs при запуске после restore.

Host update: stop services/checkpoint → backup → transaction schema migration →
switch binary → healthcheck. Down-migration не считается безопасной: rollback
бинарников только при совместимой schema, иначе восстановление полного backup
после подтверждения пользователя. SQLite snapshot через backup API, не копия
открытого WAL-файла. Медиа отдельно от DB; все journal refs сверяются после crash.

Лицензионный выпуск: notices+точные исходники/патчи соответствующих компонентов,
source offer где требуется, проверка codec/native artifacts и asset attribution.
Окончательная проверка состава/подписей/уязвимостей относится к этапу11;
выбор GPL не заменяет эту проверку. Основания: [матрица](../ARCHITECTURE-INPUTS.md),
[backend сравнение](../DOCUMENT-BACKENDS.md), [стек](../STACK-REVIEW.md).


## Инкремент основы3 —alpha2026.4.9.11
Текущий Windows profile внеустановки: %LOCALAPPDATA%/MediaHub, --profile дляявного
пути. Реализованы SQLite migrations/onlinebackup, lifecycle drain иfullExit.
Self-contained .NET10.0.12 ZIP собирается publish_windows.py, проверяется
CLI иGUI вчистой offlineWindows Sandbox безустановленного.NET. Этоalphaосновы,
не MSIX илиготовыйmediaрелиз. [Пакет](../../validation/stage3-publish.json),
[clean Windows](../../validation/stage3-clean-windows.json).
CI workflow и локальный прогон готовы; удалённый Windows job также прошёл
01.12.2026 в приватном GodRayine/media-hub. Отчёт: validation/stage3-remote-ci.json.


Alpha.12 повторно проверена в чистой offline Sandbox без.NET; новый пакет и
точные hashes в тех же current отчётах. Диалог закрытия с запоминанием заменяет
старые Settings Hide/Exit; команда Exit остаётся в tray menu. Profile schema1
сохраняет theme/size/page/CloseBehavior; старое Scale игнорируется.
