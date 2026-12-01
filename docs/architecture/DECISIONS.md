# Решения и поставка — ADR этапа 2

Решения зафиксированы30.11.2026 для реализации. Стек, GPL-3.0-only и объём
приняты пользователем; визуальная основа D принята30.11.2026. Детальные native
макеты следуют ей и модульному уточнению. Runtime/release gates остаются явными.

| ADR | Решение | Альтернатива и последствие |
| --- | --- | --- |
| 001 | Modular monolith, Domain/Application/Adapters/Presentation | Microservices добавляют deployment и распределённую согласованность без нужды локального приложения |
| 002 | Локальная SQLite + обычные файлы; media ID отдельно от locator | Общая SQLite на SMB/SAF не используется. Sync только через versioned operations/files |
| 003 | MVVM и небольшой typed navigation/back stack | ReactiveUI не добавляется только из рекомендации скила; BCL INotifyPropertyChanged/ICommand достаточно до доказанной потребности |
| 004 | Плеер libVLC с platform surface; контролы в отдельной строке | Overlay VideoView.Content не прошёл пробу. CPU frame-copy pipeline не основной путь |
| 005 | PDF editing/rendering разделены портами | KillerPdf managed editing, desktop render; Android PdfRenderer. MuPDF AGPL не добавляется молча к GPL-only поставке |
| 006 | Jint source packages; .NET feature packages только trusted desktop | ALC не sandbox. Android static builtins и переносимые Jint/declarative features; arbitrary DLL не обещана |
| 007 | Durable jobs/outbox + idempotent commands | UI-bound tasks теряются при закрытии окна; event bus не заменяет БД |
| 008 | Causal progress/settings и immutable PDF revision heads | max(position)/timestamp теряют намеренный backward seek и конкурентные правки |
| 009 | Per-device identity/grants, LAN peer без обязательного сервера | Discovery/один код без authenticated transcript не достаточный trust. Протокол/секреты определены в SECURITY, integration audit перед выпуском |
| 010 | Сначала desktop UX; mobile navigation отдельно, общая semantic theme | Уменьшенная desktop sidebar на телефоне не даёт приемлемую навигацию |

## Уточнение поставки Видео —30.11.2026

ADR011: по последнему указанию пользователя все media.video.* объединены в
media.video. Внутренние features сохраняют раздельные классы/состояние, но
поставляются одной DLL/manifest, регистрируются атомарно и включаются вместе.
Это заменяет прежнюю независимую поставку video feature packages. Документы/
Reader/Devices не объединяются. Generic registration/dependency API не меняется.

## Зафиксированный baseline реализации

Это точные версии воспроизведённых проб, не заявление «latest». На этапе3
restore locked mode и package source mapping; изменения проходят отдельный ADR.

| Слой | Baseline | Ограничение |
| --- | --- | --- |
| SDK/runtime | .NET SDK10.0.401 / runtime10.0.12, net10.0 | global.json; проверять SDK roll-forward явно |
| UI | Avalonia12.1.6 / WebView12.1.2 | Desktop WebView2/WPE и Android WebView разные adapters |
| Media | LibVLCSharp3.10.2, desktop libVLC3.0.24 | Android VideoLAN3.7.0-beta — временный pinned candidate. Release blocker до принятой reproducible/stable поставки;3.6.5 несовместим с16KB |
| Data | Microsoft.Data.Sqlite10.0.12 | SQLite native assets из lockfile; локальная БД |
| Torrents | MonoTorrent3.0.2 | Queue/concurrency/recovery принадлежат приложению |
| Documents/books | KillerPdf.Engine1.9.7, VersOne.Epub3.3.6 | Android ExcludeAssets=native; minAPI24 от ONNX в пробе. Full corpus не проверен |
| Source runtime | Jint4.18.1, Acornima1.9.1 | Только JSON API; host quotas обязательны |
| HTTP/JSON | BCL HttpClient/System.Text.Json | Не добавлять внешний SDK без задачи |

Точные транзитивные graphs: [desktop](../../probes/dependencies/packages.lock.json),
[Android](../../probes/android/packages.lock.json). Лицензия нашего кода GPL-3.0
без самостоятельного добавления or-later. Native binaries, notices, source offers
и лицензионная совместимость проверяются по фактической поставке этапа11.

## Поставка и обновления

Точный выбранный baseline/minOS/форматы — [DELIVERY](DELIVERY.md).
Windows11 24H2 x64: ZIP alpha, MSIX installed release; Debian13 X11 x64: tar.gz
с system dependencies; Android min24/target36/ARM64: APK/F-Droid source recipe.
Это архитектурный выбор, его clean-system qualification выполняется перед выпуском.
Trust/upgrade/rollback и platform secret stores — [SECURITY](SECURITY.md).

## Дополнительные принятые решения

| ADR | Решение | Отклонённая альтернатива / последствие |
| --- | --- | --- |
| 011 | Одноразовое256-bit QR invitation с SPKI pin, TLS1.3 mutual auth и двумя подтверждениями | Шестизначный код без PAKE не даёт нужного доверия; не разрабатывать свой криптопротокол |
| 012 | Fresh writer epoch при каждом запуске, durable contiguous frontier | Device counter из backup способен повториться; max received теряет holes |
| 013 | Tombstones/operation skeleton/PDF history бессрочно v1, payload compaction90дней после всех ACK | Автоматический TTL offline devices способен воскресить удалённое; расход диска виден пользователю |
| 014 | Portable JSON views + scoped broker + bounded Jint reducer | Arbitrary XAML/native DLL на Android несовместимы с переносимостью и ограничениями trust |
| 015 | Сервисные порты в отдельном чистом .NET проекте, async lease lifecycle | UI delegates не data API; интерфейс контракта не означает реализацию backend |
| 016 | Native adaptive shell с внутренними scrollable menus и modal, text200% | На320dip длинные ряды навигации занимают весь экран; compact menu оставляет место содержимому |

Версии программы по workspace: release год.квартал, beta +неделя, alpha +номер.
API1.0, package ecosystem version и SQLite schema_version независимы.
Открытых **архитектурных выборов этапа2** в этом комплекте нет. Реализационные
проверки с владельцами перечислены в [STAGE2-COMPLETION](STAGE2-COMPLETION.md).
Изменение решения требует нового ADR и актуализации контрактов/проверок.


## ADR012 —основа3,30.11.2026
По указанию пользователя чтение объединено с документами вmedia.documents.
Общий runtime использует опциональный IFeatureLifecycle/IManagedCapabilityScope,
UI API1.2/serviceAPI1.1. State изолирован owner namespace вSQLite; backend ports
не получают fake implementations. Профиль внеустановки, offline self-contained
Windows smoke отделён отзапуска насистеме разработки. Remote CI прошёл01.12.2026 после создания приватного репозитория с разрешения пользователя.
[Реализованная семантика](STAGE3-FOUNDATION.md).
