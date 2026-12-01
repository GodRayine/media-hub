# Результат сессии — 29 ноября 2026

Работа остановлена по прямому требованию пользователя. Новые проверки не запускать
без следующего указания. **Этап 1 не завершён. Этап 2 не начат.**

## Проверено

- C#/.NET + Avalonia, SQLite, GPL-3.0 сохранены; требования повторно не собирались.
- Родительский и проектный AGENTS.md, HANDOFF.md, NEW_CHAT_PROMPT.md, CHECKLIST.md,
  SESSION.md прочитаны.
- CLI-сеть перепроверена: NuGet и AniLiberty не разрешаются по DNS из execution
  среды. Пользователь выполнил check_csharp_dependencies.py в обычном PowerShell:
  restore PASS. Затем интеграционная сборка выполнена здесь офлайн.
- Получен net10.0 lockfile: probes/dependencies/packages.lock.json, 44 пакета.
  Инвентаризация лицензий/nuspec/native assets/notices: docs/CSHARP-PACKAGES.md,
  validation/csharp-package-inventory.json. Около 1,87 ГБ с архивами и распаковкой.
  Это не полный аудит происхождения native binaries или юридическое заключение.
- Avalonia 12.1.6 + WebView 12.1.2 + LibVLCSharp 3.10.2 совместно собраны и запущены.
  Локальный HTML, Unicode JS, native HWND/video output, pause/seek/rate/fullscreen.
  Собственный H264/AAC MP4, audio track selection, внешний Unicode SRT,
  audio/subtitle delay прошли. validation/avalonia-gui.json.
  Память только host: около 218 МБ; процессы браузера не включены.
- EPUB: VersOne.Epub 3.3.6 прочёл собственную книгу, HTML отрисован WebView.
  FB2: экспериментальный XML→HTML provider, текст/сноска, сохранённый locator.
  Полная поддержка CSS/картинок/типографики не проверена; готового reader нет.
- KillerPdf.Engine 1.9.7: PDF note/highlight, Unicode, incremental save/reopen/edit,
  BGRA render без diagnostics. Независимый pypdf подтвердил аннотации.
  validation/csharp-documents.json. Независимое чтение выполнено отдельной
  командой; в run_integration_probe.py пока не автоматизировано.
- MonoTorrent 3.0.2: два localhost-клиента, собственный torrent, выбран 1 файл,
  второй DoNotDownload. Перед рестартом движка 32 из 64 частей выбранного файла;
  после восстановления докачан и совпал SHA256; исключённый файл остался 0%.
  Приоритет сохранился в snapshot. validation/csharp-torrent.json.
  Измерение соблюдения лимитов и проверка очереди пока НЕ выполнены.
- Пользователь запустил collect_aniliberty.py: получена официальная OpenAPI
  (71 маршрут), реальные latest/catalog/release/search; поиск вернул исходный
  релиз, карточка содержит episodes/torrents/quality. validation/aniliberty-check.json
  и validation/aniliberty/. Без авторизации и скачивания видео.
- C# module: Unicode, API version match, cooperative cancellation и collectible
  AssemblyLoadContext unload прошли. Это доверенный desktop module, не sandbox.
- HTTP loopback: принудительный обрыв после 32768 байт, Range resume с SHA256,
  смена If-Range → полная замена, 416, неверный bearer → 403.
- TLS loopback: собственный сертификат с pin, неверный pin отклонён.
  Первоначальная ошибка Windows Schannel ephemeral CNG key исправлена штатным
  импортом временного ключа через PFX/DefaultKeySet, без PersistKeySet и
  регистрации в certificate store. validation/csharp-boundaries.json.
  Это не pairing/discovery и не обмен между двумя устройствами.
- Все три точных пути старых Desktop-загрузок отсутствуют. В этой сессии
  не удалялись; кто удалил и были ли они в корзине, неизвестно.

## Не завершено / блокировки

- Windows реальный сайт внутри NativeWebView: отдельная проба выполнена,
  NavigationCompleted IsSuccess=false. validation/avalonia-site.json.
  passed=true в этом JSON относится к локальным GUI/AV/books проверкам;
  aniliberty_site_verified=false — сайт НЕ подтверждён.
- GPU, overlays/focus/z-order, длительная нагрузка и суммарная память browser
  процессов не проверены. Малый synthetic MP4 не benchmark реального контента.
- Torrent: настроены лимиты, но rate enforcement не измерен, queue не проверена.
- PDF: JPEG2000/OCR/native Android assets не проверены. Полный PDF backend
  cross-platform окончательно не утверждён. MuPDF остаётся историческим сравнением.
- Android SDK обнаружен в C:/Android/sdk: API35, platform-tools37.0.1;
  adb devices пуст. Workload android отсутствует: NETSDK1147.
  dotnet workload list / --info workload section получает Access denied к SCM.
- Подготовлены probes/android и scripts/prepare_android.py. Только check был
  выполнен и записал NETSDK1147 в validation/android-prepare.json и .log.
  Android исходники не скомпилированы; корректность сборки НЕ подтверждена.
  Установка workload/SDK/JDK НЕ выполнялась. Пользователь отказался запускать
  предложенный prepare_android.py --install. Не просить повторно ту же команду.
  Это отказ от ручной установки, не отмена Android-функций проекта.
- Linux: WSL не установлен, runtime-проба не проведена. Нужна отдельная Linux
  машина/VM/CI с GUI для native host; не выдавать Windows restore за Linux PASS.
- Нет Android ARM64 запуска, media/storage/background tests, mobile modules,
  pairing/discovery, LAN transfer с обрывами на реальных устройствах.
- Новые технические пробы — подготовка этапа 1, не реализация продукта.

## Воспроизведение уже созданных проб (только после следующего указания)

- python scripts/audit_csharp_packages.py
- python scripts/create_av_fixture.py
- python scripts/run_integration_probe.py --documents
- python scripts/run_integration_probe.py --gui
- python scripts/run_integration_probe.py --gui-site
- python scripts/run_integration_probe.py --torrent
- python scripts/run_integration_probe.py --boundaries

Runner использует offline NuGet.Config с project packages и readonly fallback
к существующему глобальному cache. MSBuild -m:1 / BuildInParallel=false:
параллельный restore графа здесь завершался без полноценной диагностики.
Сборка принудительно no-incremental; последние GUI build — 0 warnings/errors.
Логи разделены validation/integration-<mode>-<step>.log. Не запускать сборки
одновременно в одном output-каталоге. Широкий поиск ffmpeg.exe остановлен.
Не считать неподтверждённые scripts/probes production-ready.

## Следующий шаг после разрешения продолжить

Сначала прочитать этот файл и SESSION.md. Не повторять уже успешный restore,
не собирать требования заново и не просить повторно отвергнутую установку.
Продолжать точные остатки этапа 1, согласовывая только необходимые изменения
условий (portable toolchain / отдельная машина / CI). Этап не закрывать по
документации или частным PASS; функции и основные этапы CHECKLIST сохраняются.
