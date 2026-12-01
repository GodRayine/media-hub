# Основания для архитектуры — C#/.NET

Актуализировано 29.11.2026 после физических проверок. **Этап 1 завершён; этап 2
начат, рабочий проект — [architecture](architecture/README.md).** Этот файл и SESSION.md заменяют старые утверждения о недоступности
NuGet, отсутствующем workload и непроверенном Linux. История сохранена в PROGRESS
и SESSION-RESULT-20261129.md. Требования повторно не собирались.

## Сохранённые решения

C#/.NET + Avalonia; локальная SQLite; GPL-3.0 без молчаливого добавления or-later.
Windows → Linux → Android. Полные сценарии: [REQUIREMENTS](REQUIREMENTS.md).
Первый путь: AniLiberty → выбор серий/качества/папки → полная загрузка → видеотека
→ встроенный просмотр. PDF/EPUB/FB2, автономные устройства, домашняя LAN,
отдельно устанавливаемые источники и функциональные разделы сохранены.
ПК 8 ГБ / Android 4 ГБ — ориентиры, а не измеренные гарантии.

## Комплект и сравнение вариантов

| Блок | Основа проверки | Альтернативы и существенная граница |
| --- | --- | --- |
| Язык/UI | SDK10.0.401, runtime10.0.12; Avalonia12.1.6 | Qt/C++ и отдельный Kotlin отменены пользователем. Версии Avalonia не объявляются последними; baseline фиксирован воспроизводимыми пробами |
| Браузер | Avalonia.Controls.WebView12.1.2 | Windows WebView2, Linux WPE WebKit, Android WebView: разные adapters. CEF означал бы дополнительную поставку Chromium; системные engines требуют платформенных проверок |
| Видео | LibVLCSharp3.10.2, desktop Avalonia host; native libVLC3.0.24 | CPU frame callbacks не выбраны как основной путь. Android использует отдельный NativeControlHost + LibVLCSharp.Platforms.Android.VideoView, не desktop VideoView |
| Android VLC | VideoLAN.LibVLC.Android3.7.0-beta — кандидат пробы | Stable3.6.5 отвергнут для16KB baseline по ELF audit/XA0141. Beta запущена на физическом ARM64/4KB и x64/4KB/16KB. Beta не утверждена релизной зависимостью |
| Torrent | MonoTorrent3.0.2 | C++libtorrent требует ещё одной native ABI/build цепочки. MonoTorrent прошёл file selection/resume/limits; очередь принадлежит приложению |
| HTTP/API | BCL HttpClient/System.Text.Json | Внешний HTTP SDK не нужен для показанных сценариев. Нужны cancellation, Range/ETag, scoped cookies/redirects; WebView и API имеют отдельные sessions |
| БД | Microsoft.Data.Sqlite10.0.12 | Файловые каталоги обычные; SQLite локальная на устройстве. Общая работающая SQLite в сетевой папке не подходит для обмена |
| PDF | KillerPdf.Engine1.9.7; Android system PdfRenderer как кандидат вывода | [Сравнение движков и native ограничений](DOCUMENT-BACKENDS.md). МуPDF comparison probe не делает AGPL библиотеку принятой зависимостью GPL проекта |
| EPUB/FB2 | VersOne.Epub3.3.6 parser + WebView HTML/CSS; FB2 XML provider | Parser не готовый reader. Сохранять spine/resources/footnotes и locators; MuPDF reflow — сравнение. Ограниченный XML→HTML fixture не полная поддержка формата |
| Источники-модули | Jint4.18.1, Acornima1.9.1 | JSON host API и отключённый CLR interop проверены. Lua/WASM остаются альтернативами; произвольная .NET DLL не переносимая безопасная source extension |
| Функциональные модули | Desktop collectible AssemblyLoadContext | Это trusted in-process code с правами приложения. Для Android отдельно рассмотреть script/declarative UI либо platform package. Не объявлять произвольную DLL/AOT загрузку поддержанной |
| Peer exchange | BCL TLS/HTTP и локальный peer-service доступного устройства | Отдельный постоянно включённый сервер не нужен. Discovery/trust/pairing/storage/background — отдельные вопросы; NAT эмулятора не домашняя multicast LAN |

Точные графы: [desktop lockfile](../probes/dependencies/packages.lock.json),
[Android lockfile](../probes/android/packages.lock.json). Инвентаризации:
[desktop46](CSHARP-PACKAGES.md), [Android](ANDROID-PACKAGES.md).
Native/third-party notices и воспроизводимость F-Droid проверяются до поставки;
метаданные nuspec не являются полным аудитом бинарников.

## Доказательства

| ID | Проверка | Факт и границы |
| --- | --- | --- |
| CS1 | Среда/пакеты | [Новая среда](../validation/environment-recheck.json), [restore](../validation/csharp-dependencies.json). CLI сеть работает, workload установлен локально, SCM/DNS блокировки прежней сессии сняты |
| CS2 | Windows browser/video | [Сайт](../validation/avalonia-site.json), [GUI](../validation/avalonia-gui.json), [реальный ввод/F11/D3D](../validation/native-hosts-readiness.json). Audio/SRT/delays/seek/rate, native output. Собственный небольшой H264/AAC fixture, не benchmark |
| CS2-L | Linux | [Сводка](../validation/linux-vm/linux-summary.json), [GUI](../validation/linux-vm/avalonia-gui.json), [визуальный снимок](../validation/linux-vm/avalonia-linux_001.png). Debian13/QEMU/WHPX/X11/Xvfb, WPE2.48.3/libVLC3.0.24. Без hardware GPU/Wayland |
| CS3 | Торренты | [Partial resume](../validation/csharp-torrent.json), [лимиты/FIFO](../validation/csharp-torrent-controls.json). 128KiB/s download дал114477B/s; 64KiB/s upload дал65490B/s; окна8s после прогрева. 3 jobs FIFO, максимум1 active, все hashes совпали |
| CS4 | AniLiberty | [OpenAPI71 маршрутов/livefixtures](../validation/aniliberty-check.json). Поиск вернул исходный release, есть episodes/torrents/quality. Без авторизации и media download. Smoke request с limit1 возвращал403, canonical collector с limit2 и штатным User-Agent —200; причина403 не установлена, это не DNS failure |
| CS5 | PDF/books | [Desktop PDF](../validation/csharp-documents.json), [Linux PDF](../validation/linux-vm/csharp-documents.json), [books](../validation/avalonia-gui.json). Unicode annotations/reopen/edit/render, independent pypdf; EPUB/FB2 images/CSS/footnotes/CSP/locator после reflow |
| CS6 | Android build/run | [ARM64 build](../validation/android-local-build.json), [emulator](../validation/android-emulator-check.json), [native audit](../validation/android-native-audit.json). API36 x86_64/4KB/16KB и физический Nothing A069P/API37/ARM64/4KB [PASS](../validation/android-device-check.json). Телефон~11ГБ RAM, не минимальные4ГБ |
| CS6-S | Android storage/background | [SAF](../validation/android-saf-summary.json): persistent read/write и одинаковый hash после force-stop в новом PID. [Фон/Doze](../validation/android-physical-background.json):40s deep IDLE отложили job, выход автоматически продолжил pinned TLS health; power overrides сняты |
| CS7 | Modules/transport | [ALC/HTTP/TLS](../validation/csharp-boundaries.json), [Jint](../validation/csharp-scripts.json); те же Jint limits в Linux/Android. [Virtual TLS](../validation/android-peer-check.json) и [physical LAN](../validation/android-physical-lan.json): pairing/replay/API/pin/Range/SHA256 PASS; multicast подтверждён телефоном и PC server log |
| CS7-R | Physical reconnect | [Возврат Wi-Fi](../validation/android-physical-reconnect.json): job без deadline20s ожидал сеть; при подключении автоматически выполнил TLS health. Это восстановление доступности, а обрыв32768bytes/Range проверен отдельной транспортной пробой |
| CS8 | Очистка | [LEGACY-CLEANUP](LEGACY-CLEANUP.md). Старый kit3.64GB удалён ранее; три точных Desktop-пути отсутствуют. Общие .NET/VLC/Python/Unity/JDK не удалялись |

## Ограничения, влияющие на проектирование

1. Native hosts имеют airspace/z-order. VideoView.Content не показал кнопку
   в Windows пробе, принадлежащее прозрачное окно также не подтверждено.
   Проверен вариант reserved control row вне native video; browser focus →
   Avalonia input и managed F11 работают. Горячие клавиши при фокусе внутри
   сайта требуют отдельной host-обработки. [Первый FAIL](../validation/native-hosts-first-attempt.json).
2. D3D11/D3D11VA выбран в реальном libVLC логе. Это не GPU utilization test.
   Сумма working set host +6 WebView2 processes638357504 bytes; shared pages
   могут учитываться повторно. [Snapshot](../validation/native-hosts-process-memory.json).
3. Android compile target36 и minimum24 относятся к пробе: ONNX dependency
   KillerPdf требует24. Минимальная ОС продукта не согласована окончательно.
   RunAOTCompilation=false/PublishTrimmed=false в пробе; AOT/trimming и mobile
   modules нельзя считать проверенными этой сборкой.
4. Stable VLC3.6.5 имеет4KB PT_LOAD alignment;3.7beta имеет16KB по ELF.
   Android package targets проверяют RuntimeIdentifiers во множественном числе:
   при одном RuntimeIdentifier native VLC из3.6.5 не попадал в APK. Свойство
   задано явно, наличие .so проверяется в APK. Сохранены исходные ошибки.
5. KillerPdf native OpenJPEG для linux-x64 зависит от glibc, не Android/Bionic.
   Исключён ExcludeAssets=native в Android; обычные managed annotations работают.
   PdfRenderer Android вывел также оригинальный JPXDecode PDF. Выбор split backend
   и полная поддержка аннотаций/шрифтов/форматов остаются решением архитектуры.
6. Jint limits не ограничивают автоматически произвольную работу host callbacks.
   Host API должен проверять домены/размеры/права и cancellation сам. Не выдавать
   interpreter или ALC за доказанную OS sandbox. Проверки не являются security audit.
7. Book HTML должен иметь отдельный origin/profile/resource policy, CSP и запрет
   активного содержимого/внешнего выхода. Locator привязан к content hash + spine
   resource + anchor; окончательная модель позиции и текста ещё проектируется.
8. PDF конфликт хранится как обе версии. Прогресс просмотра может уменьшаться
   намеренно; выбор максимального таймкода не универсальное правило синхронизации.
9. Android SAF grant пережил force-stop/cold start. Обычный JobScheduler в Doze
   откладывается; после выхода и после возврата Wi-Fi job продолжился автоматически.
   Это не гарантия непрерывной фоновой загрузки и не возобновление после user force-stop.
   Physical multicast и direct TLS подтверждены; trust bootstrap — тестовый manifest,
   product pairing UI, persistent identity и конфликты проектируются в этапах2/9.
10. Linux тест — виртуальный X11. Окончательную поставку, Wayland, tray и GPU
    проверить на целевой Linux; font fallback (включая emoji) входит в упаковку.

11. У Android VPN поверх Wi-Fi также есть WIFI transport: прямой adapter должен
    исключать VPN и уважать его policy. В пробе изменена только привязка процесса
    к доступной Wi-Fi Network, затем возвращена прежняя; VPN/firewall не менялись.
    Для продукта предпочтительны NetworkCallback и отдельные network-bound sockets,
    чтобы параллельные задачи не меняли process-wide binding.
12. Android17 требует runtime ACCESS_LOCAL_NETWORK для target37+. Проба target36:
    разрешение не тестировалось и не обходилось. При повышении target добавить
    запрос/отказ/revocation в LAN adapter и отдельную проверку. API37 warm am start
    в пробе пропускал action; runner пересоздаёт только activity task, не jobs.

## Оставшиеся продуктовые риски

| Риск | Что известно | Исполнимое закрытие |
| --- | --- | --- |
| R1 Минимальное железо | Physical ARM64 PASS на~11ГБ; теста4ГБ Android/8ГБ PC под продуктовой нагрузкой нет | Benchmark и memory budgets этапов6/9; не объявлять performance guarantee |
| R2 Продуктовый обмен | Physical multicast/TLS/Range/возвратWi-Fi PASS на паре PC+Android | В этапах2/9 спроектировать trust UI, identity/revocation, retry/backoff, конфликты и фон. Проверить target37 permission и VPN/AP isolation failures |
| R3 Android final native baseline | Beta3.7 прошла ARM64 и x64; все .so16KB-aligned, glibc assets отсутствуют;16KB x64 runtime PASS | В архитектуре выбрать поставляемую версию и рецепт сборки. Альтернатива — reproducible native rebuild; несовместимая3.6.5 не возвращается молча |
| R4 Product packaging | F-Droid source/native build recipe, notices, Wayland и минимальное железо не проверены | Отдельные проверки этапов6–11; не обещать публичную поставку по preparation fixtures |

Обязательные runtime-пункты этапа1 завершены без переноса gate. Подтверждение:
[сводка18 проверок](../validation/preparation-summary.json). Это snapshot завершения этапа1;
последующая работа этапа2 отражена в CHECKLIST и architecture/README.md.
Функции не удалены. Временные app/SAF fixtures/URI grant и peer credentials удалены:
[phone cleanup](../validation/android-physical-cleanup.json), [server cleanup](../validation/physical-peer-cleanup.json).

## Воспроизведение

- Desktop: `python scripts/check_csharp_dependencies.py`; далее
  `python scripts/run_integration_probe.py --gui-site`, `--gui`,
  `--torrent-controls`, `--scripts`, `--boundaries`, `--documents`.
- Android: `python scripts/run_android_probe.py --skip-dependencies` (ARM64);
  `python scripts/run_android_emulator_probe.py` (собственный emulator5580).
  `python scripts/run_peer_android_probe.py` — bounded Windows TLS fixture + emulator.
- Physical Android: `python scripts/run_android_device_probe.py`; затем
  `physical_probe_control.py saf` с ручным системным grant и `restore-saf`.
  LAN server: `python scripts/start_physical_peer.py <PC-private-IPv4>`;
  `physical_probe_control.py lan` и чтение отчёта. `run_physical_background.py`
  временно вводит deep IDLE и всегда снимает overrides. `run_physical_reconnect.py`
  имеет фазы disconnected/reconnected с ручным переключением Wi-Fi.
  `cleanup_physical_probe.py` удаляет только content-verified собственный fixture
  и APK; общий adb daemon не останавливается. Не повторять эти пробы без причины.
- Linux: `python scripts/prepare_linux_vm.py` только если VM выключена;
  затем `python scripts/run_linux_vm_probe.py`. Не запускать вторую копию VM на
  том же диске/SSH port2228. `--gui-only` сохраняет успешные console отчёты.
- Inventory: `python scripts/audit_csharp_packages.py [--android]`,
  `python scripts/audit_android_native.py`. Это static audit, не runtime PASS.

## Первичные источники

- [Avalonia native Android embedding/airspace](https://docs.avaloniaui.net/docs/platform-specific-guides/android/embed-native-views)
- [NativeWebView](https://docs.avaloniaui.net/controls/web/nativewebview)
- [LibVLCSharp desktop VideoView source](https://github.com/videolan/libvlcsharp/blob/3.x/src/LibVLCSharp.Avalonia/VideoView.cs)
- [dotnet workload install](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-workload-install)
- [Jint4.18.1 README](https://github.com/sebastienros/jint/blob/v4.18.1/README.md)
- [ALC plugins](https://learn.microsoft.com/en-us/dotnet/core/tutorials/creating-app-with-plugin-support)
- [Android PdfRenderer](https://developer.android.com/reference/android/graphics/pdf/PdfRenderer)
- [Android16KB](https://developer.android.com/guide/practices/page-sizes)
- [Android SAF/persistent URI](https://developer.android.com/training/data-storage/shared/documents-files)
- [Android Doze](https://developer.android.com/training/monitoring-device-state/doze-standby)
- [Android17 local-network permission](https://developer.android.com/privacy-and-security/local-network-permission)
- [Android VPN/bypass](https://developer.android.com/develop/connectivity/vpn)
- [SQLite network filesystem](https://www.sqlite.org/useovernet.html)
- [F-Droid inclusion](https://f-droid.org/en/docs/Inclusion_Policy/)

## Итог16KB runtime

[API36 PAGE_SIZE16384](../validation/android-emulator-16k-check.json) и
[TLS peer на нём](../validation/android-peer-16k-check.json) PASS.
Incremental APK install дал SIGBUS в linker при Mono init. Тот же набор перешёл
к managed code после `adb install --no-incremental`; это наблюдение, не доказательство
корня всех16KB проблем. Похожий класс file-backed mapping ошибки описан
[upstream Android kernel](https://android.googlesource.com/kernel/common/+/3608ee4e4eb8d169d115b917ed068bc5ac1b84b8).
Тестовая pairing config теперь передаётся в app-owned files, а не в APK assets.
Итоговые APK проверены на отсутствие embedded ephemeral manifest.
