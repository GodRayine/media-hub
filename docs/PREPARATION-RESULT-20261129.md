# Результат продолжения подготовки — 29 ноября 2026

**Этап1 завершён.** Этот отчёт фиксирует момент завершения подготовки до начала
этапа2. Текущий [проект архитектуры и UX/UI](architecture/README.md) начат позже
по указанию пользователя. Требования и стек сохранены.
Предыдущая остановка отменена новым указанием пользователя. Старая среда не
принята за текущую: NuGet/CLI сеть, workload, Android emulator и Linux VM
проверены заново. Основные результаты этой сессии — технические пробы.

## Полученные результаты

- Сама восстановила desktop зависимости:46 пакетов с lockfile и inventory.
  Android:95 пакетов в отдельном lockfile/inventory. Пакетный metadata audit не
  заменяет проверку происхождения native binaries/notices перед публичной поставкой.
- Локально установила .NET SDK10.0.401, Android workloads35/36, SDK/API36,
  build/platform-tools36, Microsoft JDK17.0.14, emulator37.3.10, QEMU11.1.0,
  Debian13 и guest .NET/native dependencies. Global PATH, shared .NET и WSL
  не меняла. Реестр: [TOOLCHAIN](TOOLCHAIN.md), [installed-tools](installed-tools.json).
- Windows Avalonia/WebView/libVLC: реальная AniLiberty, audio/subtitles/delays,
  pause/seek/rate/fullscreen и фактический Unicode input между native и managed UI.
  D3D11/D3D11VA подтверждены в логе. Working-set snapshot host+WebView2 —
  638357504 bytes, с возможным повторным учётом shared pages, без benchmark claim.
- VideoView.Content overlay визуально не появился. Прозрачное owned Window
  также не подтверждено. Работающий вариант пробы — управление в reserved row
  вне native video. F11 roundtrip не потерял видеовывод.
- MonoTorrent: частичный resume после пересоздания engine, выбранный файл и
  исключённый0%, SHA256; measured download114477B/s при128KiB/s, upload65490B/s
  при64KiB/s, FIFO3 jobs/max1 active/all hashes. Это localhost, не Internet fairness.
- AniLiberty: официальная OpenAPI71 маршрутов, реальные latest/catalog/release/
  search с собственной проверкой результата. canonical collector вернул200;
  отдельный smoke limit1 давал403 с неустановленной причиной, не DNS error.
- PDF: KillerPdf1.9.7 note/highlight Unicode/incremental/reopen/edit/render
  Windows/Linux. Независимый [pypdf readback](../validation/csharp-documents-independent.json)
  подтвердил annotated/edited файлы с hashes. Android annotation также прочитана pypdf.
- EPUB/FB2: собственные images/CSS/footnotes, active-content filtering/CSP,
  locator после reflow с отклонением меньше1px в Windows/Linux. Продуктового
  reader и полного корпуса книг эта проба не заменяет.
- Jint4.18.1: memory/time/statements/recursion/cancellation и JSON Unicode/int64
  string на Windows/Linux/Android. Trusted desktop ALC unload проверен раньше.
  Ни Jint fixture, ни ALC не объявляются OS sandbox.
- Linux Debian13/X11/Xvfb: Avalonia12.1.6, WPE WebKit2.48.3, libVLC3.0.24,
  PDF/JS/torrent controls PASS. Виртуальный software rendering; hardware GPU,
  Wayland/tray/упаковка остаются целевыми проверками Linux этапа7.
- Android API36 x86_64: Avalonia/native WebView/native VLC host, audio track
  inventory/pause/seek, SQLite, PDF annotations, Jint. System PdfRenderer вывел
  обычный и оригинальный JPEG2000 PDF. Отдельная physical ARM64 проба также PASS.
- Android→Windows virtual TLS: wrong pin/API/code rejected, one-time pairing
  replay rejected, unauthorized transfer403, interruption32768bytes,
  Range206/SHA256 match и stale If-Range200 full replacement.
  Trust bootstrap симулирует out-of-band manifest; это не реальный pairing UX/discovery.
- Физический Nothing A069P/Android17/API37/ARM64/PAGE_SIZE4096: native WebView,
  VLC pause/seek/audio inventory, SQLite, PDF/JPEG2000 renderer и Jint PASS.
  [Native результат](../validation/android-device-check.json),
  [independent physical PDF](../validation/android-physical-pdf-readback.json).
  Телефон~11ГБ RAM: минимальное устройство4ГБ этим не проверено.
- SAF: пользователь вручную выбрал отдельную тестовую папку. Persistent read/write,
  Unicode/int64 и чтение после force-stop в новом PID3867→19976 с прежним SHA256:
  [SAF summary](../validation/android-saf-summary.json).
- Реальная LAN PC+телефон: multicast discovery, pinned TLS, wrong API/code/pin,
  pairing replay и unauthorized transfer rejected, interrupted prefix32768bytes,
  Range206/SHA256 и stale If-Range200:
  [physical LAN](../validation/android-physical-lan.json),
  [server source IP/time](../validation/physical-peer-server.json).
  Телефон обращался по домашней сети напрямую, без adb reverse. Pairing trust
  передан USB test manifest; product identity/UX этой пробой не реализованы.
- JobScheduler из Home выполнил TLS health. Forced deep IDLE40s отложил следующее
  обычное задание, после выхода оно выполнилось автоматически:
  [фон/Doze](../validation/android-physical-background.json).
- После ручного отключения домашнего Wi-Fi job без deadline20s ожидал сеть;
  после подключения сам выполнил pinned TLS health:
  [возврат Wi-Fi](../validation/android-physical-reconnect.json).
  Радио оставалось enabled, но подключения/IPv4 не было. Scheduler force-run
  не использовался. Это восстановление сетевого задания, а HTTP truncation/resume
  проверен отдельным transport fixture; реальный mid-transfer Wi-Fi drop не заявлен.

## Найденные и устранённые несовместимости

1. Android activity требует AppCompat theme; прежняя Theme.Material не подходила.
2. Для прямой установки Debug APK включены assemblies; прежний fast-deploy APK
   нельзя считать автономным. Фактический запуск теперь прошёл через adb install.
3. VideoLAN3.6.5 targets смотрят plural RuntimeIdentifiers. Это свойство теперь
   задано; наличие libvlc/libc++ в APK проверено.
4. VideoLAN3.6.5 не16KB-aligned. Кандидат3.7.0-beta имеет16KB PT_LOAD, запущен на
   x64; все .so обоих итоговых APK имеют нужное ELF alignment. Beta не stable.
5. KillerPdf Linux OpenJPEG/glibc не Android library. Исключён из Android
   native assets; после повторного аудита glibc .so в обоих APK отсутствуют.
   Кандидат rendering Android — OS PdfRenderer, editing — managed engine.
6. AndroidHttpResponse dispose на UI thread вызвал NetworkOnMainThreadException.
   Peer fixture выполнена в Task.Run, StrictMode не отключался; после исправления PASS.
7. Avalonia shutdown мог вернуть exit0 после JSON FAIL. Runner теперь восстанавливает
   корректный exit code из ProbeReport.Failed; ошибочный PASS не используется.
8. Linux libvlc loader требовал libvlc.so symlink из libvlc-dev. Пакет установлен
   только в guest; повторный runtime PASS. Первый чёрный scrot был снят до окна;
   актуальный проверенный снимок — avalonia-linux_001.png, не исходный .png.
9. Android VPN поверх Wi-Fi тоже имеет WIFI transport. Выбор прямого Network
   теперь исключает VPN; прежнее process binding восстанавливается после пробы.
   VPN/firewall не менялись. Для продукта нужен adapter с NetworkCallback и
   отдельными bound sockets, без общей привязки параллельных сетевых задач.
10. Повторный warm am start на API37 не выполнил action callback; runner задаёт
    NEW_TASK|CLEAR_TASK для своей Activity. Это не force-stop приложения и не
    принудительный запуск JobScheduler. После reinstall нужно дождаться завершения
    system PackageUpdateActivity перед проверкой callback.
11. Windows multicast listener получал UDP10054 после закрытого диагностического
    receiver. ConnectionReset/ConnectionRefused теперь не завершают receive loop;
    [regression](../validation/udp-reset-regression.json) и physical LAN PASS.

## Доказательства и воспроизведение

[Матрица и команды](ARCHITECTURE-INPUTS.md), [PDF сравнение](DOCUMENT-BACKENDS.md),
[desktop packages](CSHARP-PACKAGES.md), [Android packages](ANDROID-PACKAGES.md).
Ключевые отчёты:

- [Windows/site](../validation/avalonia-site.json), [hosts](../validation/native-hosts-readiness.json).
- [Torrent controls](../validation/csharp-torrent-controls.json), [Jint](../validation/csharp-scripts.json).
- [Linux summary](../validation/linux-vm/linux-summary.json), [Linux visual](../validation/linux-vm/avalonia-linux_001.png).
- [Android emulator](../validation/android-emulator-check.json), [virtual peer](../validation/android-peer-check.json).
- [ARM64 build/hash](../validation/android-local-build.json), [native ELF/APK audit](../validation/android-native-audit.json).
- [Physical native](../validation/android-device-check.json), [SAF](../validation/android-saf-summary.json).
- [Physical LAN](../validation/android-physical-lan.json), [Doze](../validation/android-physical-background.json), [Wi-Fi return](../validation/android-physical-reconnect.json).
- [Итоговая сводка18 проверок](../validation/preparation-summary.json).

Дополнительная [Android16KB runtime проба](../validation/android-emulator-16k-check.json) и [virtual TLS на ней](../validation/android-peer-16k-check.json) прошли. Фактический PAGE_SIZE=16384. Это x86_64 emulator; физический ARM64/4KB подтверждён отдельно.

Incremental install дал SIGBUS при Mono init в Android linker; full streamed install устранил падение на данном образе. Сохранён android-16k-incremental-crash.log. Затем устранён stale test manifest: он передаётся в app-owned files и отсутствует в итоговых APK. Эти исправления проверены повторным запуском; Android security/StrictMode не отключались.

## Завершение этапа и границы результата

Все обязательные пункты этапа1 закрыты фактическими проверками без переноса gate.
`python scripts/summarize_preparation.py` проверяет18 сохранённых PASS-отчётов,
специальные условия SAF/Doze/reconnect, source IP в server log, hashes APK,
16KB ELF/no-glibc и отсутствие embedded credentials. Это сведение доказательств,
а не повторный runtime тест и не оценка готовности приложения.

Убрала временные данные: content-verified собственный SAF файл, пустую собственную
папку, probe APK с private data/URI grant; jobs7301–7303 отменены. Battery updates
активны, forced idle снят. Peer process остановлен, listener отсутствует,
ephemeral manifest удалён. [Phone cleanup](../validation/android-physical-cleanup.json),
[server cleanup](../validation/physical-peer-cleanup.json). Общий adb daemon сохранён;
owned emulators/VM выключены. Global PATH, VPN и firewall не меняла.

Остаточные продуктовые риски учтены в [матрице](ARCHITECTURE-INPUTS.md):
минимальное железо/benchmark, Linux Wayland/GPU, beta native baseline,
AOT/trimming, release packaging/notices/F-Droid, полный корпус форматов,
trust UI/identity/conflicts и ограничения фоновой работы. Проба target36 не
проверяет новый runtime ACCESS_LOCAL_NETWORK flow для target37;
это отдельно требуется при повышении target согласно
[Android17 enforcement](https://developer.android.com/privacy-and-security/local-network-permission).

Завершённые пробы не запускать вновь без конкретной причины. Полноценное
приложение, архитектурные контракты, sync model и stable release не созданы.
Последующим указанием пользователя архитектура и UX/UI этапа2 уже начаты;
текущий статус — в CHECKLIST/SESSION, а не в историческом snapshot этого отчёта.
Исторические raw native reports сохраняют прежние узкие scope и SAF/background=false;
последующие отдельные отчёты их дополняют. Исторические данные не переписывались.
