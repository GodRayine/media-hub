# Чеклист разработки Media Hub

Обновлён: 2026-12-01. **Этапы1–6 завершены. Alpha2026.4.9.23 — первая рабочая Windows-версия с установщиком.**
Checkpoint: SESSION.md.
Приложение пока не готово: есть отдельные технические проверки компонентов.

Обозначения: `[x]` — выполнено и проверено; `[ ]` — предстоит.
Пометки **В работе**, **Заблокировано** и **Нужно решение** уточняют состояние.
Главный этап закрывается только после выполнения его условия готовности.
Порядок выпусков: Windows → Linux → Android. Исследование ограничений всех
трёх платформ выполняется заранее. Сквозные работы могут идти параллельно.

## 1. Собрать всё необходимое для архитектуры — Выполнено

Работа возобновлена 29.11.2026. Требования повторно не собирались, выбранный
C#/.NET + Avalonia, SQLite, GPL-3.0 сохранён. Пробы не являются приложением.
Актуальная матрица: [ARCHITECTURE-INPUTS](docs/ARCHITECTURE-INPUTS.md).
Закрытие подтверждено [сводкой18 проверок](validation/preparation-summary.json),
включая физический ARM64, SAF, фон/Doze, LAN и возврат Wi-Fi.

- [x] Зафиксировать сценарии, объём, форматы PDF/EPUB/FB2, APK/F-Droid,
  конфликты PDF и ориентиры ПК 8 ГБ / Android 4 ГБ: [требования](docs/REQUIREMENTS.md).
- [x] Повторно выбрать C#/.NET + Avalonia: [решение](docs/STACK-REVIEW.md).
- [x] Перепроверить новую среду. CLI сеть и NuGet доступны, старые DNS/SCM
  ограничения не перенесены. [Отчёт](validation/environment-recheck.json).
- [x] Собрать комплект инструментов: SDK 10.0.401, project-local Android
  workload 36.1.2/35.0.105, SDK/API36, JDK17, emulator и Linux VM.
  Системный PATH не менялся. [Реестр](docs/installed-tools.json), [инструменты](docs/TOOLCHAIN.md).
- [x] Восстановить точный desktop graph (46 пакетов), получить lockfile,
  версии/лицензии/native assets/notices: [lockfile](probes/dependencies/packages.lock.json),
  [инвентаризация](docs/CSHARP-PACKAGES.md). Аудит поставки остаётся в этапе 11.
- [x] Восстановить Android graph: [lockfile](probes/android/packages.lock.json),
  [инвентаризация](docs/ANDROID-PACKAGES.md). Native baseline проверяется отдельно ниже.
- [x] Проверить C# + SQLite: сохранение/reopen, Unicode/int64, FK/CHECK,
  rollback: [результат](validation/dotnet-check.json). Android SQLite также запущен.
- [x] Проверить Windows Avalonia + WebView2 + libVLC: локальный HTML/Unicode,
  native video, audio tracks, внешний SRT, pause/seek/rate/delays/fullscreen:
  [GUI](validation/avalonia-gui.json).
- [x] Открыть реальную AniLiberty в Avalonia: [сайт](validation/avalonia-site.json).
- [x] Проверить фактический ввод WebView → Avalonia, клавишу F11 и управление
  вне native video. D3D11/D3D11VA подтверждены логами:
  [hosts](validation/native-hosts-readiness.json), [память процессов](validation/native-hosts-process-memory.json).
  Overlay через VideoView.Content не появился; сохранён [первый FAIL](validation/native-hosts-first-attempt.json).
  Работающий baseline — отдельная строка управления. Это не benchmark на ПК 8 ГБ.
- [x] Проверить Linux: Debian13 VM, X11/Xvfb, WPE WebKit2.48.3,
  libVLC3.0.24, PDF, JS и torrent controls: [сводка](validation/linux-vm/linux-summary.json).
  Wayland и физический GPU не проверены; полноценный Linux выпуск остаётся этапом 7.
- [x] Проверить MonoTorrent: выбранный файл, исключённый файл 0%, pause/stop,
  частичный resume после пересоздания движка, SHA256: [результат](validation/csharp-torrent.json).
- [x] Измерить download/upload limits и проверить FIFO из трёх заданий,
  максимум одну активную загрузку и SHA256: [controls](validation/csharp-torrent-controls.json).
  Очередью владеет приложение; интернет/multi-peer fairness — последующая проверка.
- [x] Получить официальную OpenAPI AniLiberty и живые latest/catalog/release/search:
  [результат](validation/aniliberty-check.json). Без скачивания чужого видео.
- [x] Сравнить кандидатов PDF и проверить C# save/reopen/edit Unicode note/highlight,
  incremental update и BGRA; независимый pypdf: [сравнение](docs/DOCUMENT-BACKENDS.md),
  [Windows](validation/csharp-documents.json), [Linux](validation/linux-vm/csharp-documents.json).
- [x] Расширить EPUB/FB2 пробу: изображения, CSS, сноски, блокировка активного
  содержимого и locator после reflow: [GUI](validation/avalonia-gui.json).
  Полноценный reader и корпус книг остаются этапом 8.
- [x] Проверить trusted desktop .NET module: версия, Unicode, отмена,
  collectible ALC unload; HTTP Range/If-Range/TLS pin: [границы](validation/csharp-boundaries.json).
- [x] Проверить Jint 4.18.1: лимиты statements/time/memory/recursion/cancel,
  JSON/Unicode/int64-as-string, отсутствие CLR/fetch: [desktop](validation/csharp-scripts.json).
  Те же проверки запущены в Linux и Android. Это не OS sandbox.
- [x] Собрать ARM64 APK технической пробы; запустить Avalonia/WebView/native
  Android VLC, SQLite, PDF и JS на API36 x86_64 emulator:
  [сборка](validation/android-local-build.json), [запуск](validation/android-emulator-check.json).
- [x] Проверить кандидат Android native baseline: VideoLAN3.7.0-beta запущен
  на x64; ELF всех .so обоих APK выровнены на16KB, glibc OpenJPEG исключён.
  Stable3.6.5 отвергнут; [аудит](validation/android-native-audit.json).
  Запуск на x64 PAGE_SIZE16384 также [PASS](validation/android-emulator-16k-check.json).
  Физический ARM64 проверен отдельной пробой ниже; beta не утверждена для публичного релиза.
- [x] Проверить Android → Windows virtual TLS: one-time pairing, wrong API/code/pin,
  bearer403, обрыв32768bytes, Range206/SHA256 и stale If-Range200:
  [4KB результат](validation/android-peer-check.json), [16KB результат](validation/android-peer-16k-check.json). Physical LAN/discovery проверены отдельно ниже.
- [x] Запустить native media/browser/SQLite/PDF/Jint на физическом ARM64:
  Nothing A069P, Android17/API37, PAGE_SIZE4096. [Результат](validation/android-device-check.json).
  Это не проверка минимального устройства с4ГБ RAM.
- [x] Проверить SAF URI grant, собственный файл и чтение после перезапуска процесса:
  [результат](validation/android-saf-summary.json), разные PID и одинаковый SHA256.
- [x] Проверить Android JobScheduler в фоне, ограничение Doze и продолжение после выхода:
  [физический результат](validation/android-physical-background.json). В deep IDLE
  запуск отложен40s; после выхода задание выполнено автоматически. Power overrides сняты.
- [x] Проверить multicast discovery, direct LAN TLS/Range/SHA256 и восстановление
  связи телефона с ПК: [LAN](validation/android-physical-lan.json),
  [возврат Wi-Fi](validation/android-physical-reconnect.json). Задание20s ожидало
  сеть, после подключения выполнилось автоматически. VPN/firewall не менялись.
- [x] Завершить временные пробы: [phone cleanup](validation/android-physical-cleanup.json),
  [peer cleanup](validation/physical-peer-cleanup.json). Собственные APK, SAF файл/папка,
  private credentials удалены; питание восстановлено, peer listener остановлен.
- [x] Удалить 3,64 ГБ прежнего локального C++/Qt toolchain; три точных Desktop
  пути отсутствуют: [очистка](docs/LEGACY-CLEANUP.md). Чужие инструменты не удалялись.
- [x] Сохранить исторические SQLite/C ABI/libVLC/QML/JNI/MuPDF пробы и явно
  отделить их от подтверждений выбранного стека: [история](PROGRESS.md).
- [x] Обновить итоговую матрицу сравнений/рисков, HANDOFF, NEW_CHAT_PROMPT,
  SESSION и реестры установок по завершении текущих проверок.

**Готово, когда:** по всем блокам есть требования, сравнение кандидатов,
подтверждения совместимости либо явно учтённые риски; известен состав
инструментов и зависимостей. Обязательные физические runtime-пробы выше завершены;
их результаты отделены от документации, static audit и запуска эмулятора.
Продуктовые риски и проверки этапов6–11 перечислены в матрице и не означают
готовность приложения.

## 2. Спроектировать архитектуру и UX/UI — Выполнено

Начат29.11.2026 по указанию пользователя. Дизайн включён в этот этап до
реализации оболочки на этапе3. Требования повторно не собираются.

- [x] Обновить локальный UI UX Pro Max перед проектированием: commit
  `8dcc92c1970f`, backup прежней установки и [проверка](validation/ui-skill-update-source.json).
  Перед финальным smoke обновлён повторно30.11.2026; предыдущий968 сохранён в backup.
- [x] Спроектировать начальную UX-карту: структуру разделов, навигацию, сценарии
  и состояния загрузки/пустого списка/ошибки/офлайна, клавиатуру и возврат назад:
  [UX](docs/design/UX.md). Детальная визуальная проверка остаётся ниже.
- [x] После отклонения вариантаA полностью переработать дизайн с Taste:
  [нативный макет B](docs/design/README.md), [система](design-system/media-hub/MASTER.md),
  [tokens](design-system/media-hub/tokens.json); A хранится только в архиве.
- [x] Собрать native prototype0warnings/0errors и проверить desktop light/dark,
  узкое414px окно, Ctrl+K/empty state/source→queue/pause/PDF focus+Escape:
  [review](validation/design-b-native-review.json), [проверка артефактов](validation/design-b-check.json).
- [x] После нового отклонения полностью пересобрать HTML-дизайн с обоими явно
  запрошенными Taste + frontend-design: [D](docs/design/direction-d/index.html),
  [план и аудит](docs/design/direction-d/DESIGN.md). Предыдущие B/B2/C исторические.
- [x] Проверить D в Edge: обе темы,320/375/768/1024/1440,landscape, отдельные text200,
  поиск/выбор720p/queue/pause, встроенный modal focus/Escape, PDF и pairing:
  [30 наблюдений](validation/design-d-review.json), [6 проверок файлов/контраста](validation/design-d-check.json).
- [x] Получить оценку D и зафиксировать его как выбранную визуальную основу:
  пользователь подтвердил30.11.2026, [решение](validation/design-d-acceptance.json).
- [x] Уточнить модульность по указанию пользователя: sidebar=расширения Видео/
  Документы; фильмы/сериалы внутри Видео; сайты внутри видеомодуля. [Требования](docs/REQUIREMENTS.md).
- [x] Разработать начальную extension основу и native D shell: API1, registry,
  explicit trusted DLL catalog, зависимости, enable/disable и примеры7modules.
  [Руководство](docs/extensions/README.md), [29 проверок](validation/foundation-tests.json).
- [x] Перенести detailed states принятого D в Avalonia:18 routes/9extensions;
  новый контроль layout/keyboard/semantics на native controls,288 headless cases,
  [20 tests](validation/stage2-tests.json), [обзор](docs/design/STAGE2-REVIEW.md).
- [x] Завершить финальный interaction smoke текущего Windows окна: обе темы,
  compact366px/text200, source plan720p→queue/pause/resume, reader versions,
  modal focus/Tab/ShiftTab/Escape/одно окно, CtrlK/AltLeft. [27 UIA observations,
  7 F8 exports и host hash версии.7](validation/history/stage2-native-review-2026.4.9.7.json). После
  пользовательского возобновления прежняя остановка Escape снята; своё окно закрыто.
- [x] Подготовить макеты источников/поиска/browser, выбора загрузки, очереди,
  видеотеки/плеера, reader/editor/версий, import/fileplan и устройств/grants.
  Desktop/Android design sizes — [UX](docs/design/UX.md); actual Android runtime — этап9.
- [x] Зафиксировать дизайн-систему: темы, цвета, типографику, размеры, компоненты,
  состояния, доступность и reduced motion; контраст D tokens и малые экраны:
  [MASTER](design-system/media-hub/MASTER.md), [layout/input tests](validation/stage2-tests.json).
- [x] Показать проверяемый прототип, учесть замечания к прошлым вариантам
  и зафиксировать принятую визуальную основу D перед реализацией оболочки.

- [x] Определить рабочие границы ядра, интерфейсов, загрузчиков, плеера, документов,
  источников, расширений и обмена: [SYSTEM](docs/architecture/SYSTEM.md).
- [x] Спроектировать начальную модель: контент, релизы, серии, варианты качества,
  задания, копии, документы и прогресс: [модель](docs/architecture/DATA-MODEL.md),
  [эскиз SQLite](docs/architecture/schema.sql), [инварианты](validation/architecture-draft-check.json).
- [x] Определить владение состоянием, потоки/процессы, события и ошибки:
  [SYSTEM](docs/architecture/SYSTEM.md). Реализация/нагрузочные проверки позже.
- [x] Зафиксировать контракты модулей, платформенных интеграций и сетевого
  обмена с версиями API: [PORTS](docs/architecture/PORTS.md), compiled
  src/MediaHub.Application.Contracts. JNI не обязательная общая граница C# стека.
- [x] Определить права модулей, привязку устройств, хранение секретов и обновления:
  [SECURITY](docs/architecture/SECURITY.md). QR+SPKI+mTLS, OS stores, staged rollback.
- [x] Выбрать точные версии библиотек, GPL-3.0-only, minimum OS и поставку:
  [DELIVERY](docs/architecture/DELIVERY.md); release blockers явно отделены от выбора.
- [x] Описать начальные решения, альтернативы и последствия:
  [ADR](docs/architecture/DECISIONS.md), [покрытие требований](docs/architecture/COVERAGE.md).
- [x] Завершить детали контрактов после рассмотрения draft: pairing transcript,
  actor epoch/retention, portable feature UI, browser/reader/file-plan макеты:
  [SYNC](docs/architecture/SYNC.md), [PORTABLE-UI](docs/architecture/PORTABLE-UI.md),
  [26 SQL checks](validation/stage2-model.json), [gate](validation/stage2-completion.json).

Комплект этапа: [architecture index](docs/architecture/README.md).
Визуальная основа D принята30.11.2026. Архитектурные решения и детальные native
макеты подготовлены; финальный Windows-smoke завершён после возобновления
пользователем. **Этап2 закрыт** по [require-complete gate](validation/stage2-completion.json).
[Матрица готовности](docs/architecture/STAGE2-COMPLETION.md). Android lifecycle/
SAF/IME/insets/TalkBack и полный Narrator/native media regression — этапы6/9/11;
это проверки реализации, не отменённые функции. Их не объявляли пройденными.

**Готово, когда:** архитектура покрывает весь согласованный проект, позволяет
реализовать первый сценарий и расширяться без переделки базовой модели;
сценарии и макеты desktop/Android согласованы, дизайн-система пригодна для Avalonia.

## 3. Создать основу приложения Windows — Выполнено01.12.2026

- [x] Объединить Документы и Чтение в media.documents: одна DLL/manifest/toggle,
  reader/версии/внутренние переходы сохранены; три пакета в поставке.
  Доказательства перечислены в выполненном пункте объединения ниже.
- [x] Проверить основу3 на отдельном чистом профиле и подготовить portable
  self-contained Windows пакет: [publish](validation/stage3-publish.json).
  Чистая Windows VM отдельно: [Sandbox](validation/stage3-clean-windows.json).

- [x] По указанию пользователя объединить все media.video.* в единый media.video:
  одна DLL/manifest/переключатель, внутренние функции и переходы сохранены;
  удалить прежние пакеты из каталога, проверить независимость от старых DLL.
  Alpha2026.4.9.10:4пакета,30foundation/27UI/304layouts,
  [Windows review](validation/video-consolidation-native-review.json), [состав](docs/extensions/README.md).

- [x] Исправить вертикальное положение подписей всех кнопок централизованно;
  объединить оконные элементы управления с верхней панелью. Проверить native
  перетаскивание, resize, разворачивание/сворачивание и внутренние диалоги.
  Alpha2026.4.9.9:26UI tests/304layouts + [Windows review](validation/window-chrome-native-review.json).

- [x] По указанию пользователя доработать типографику D.1 и опубликовать
  [правила стиля](docs/design/STYLE-GUIDE.md):2 fonts/semantic tokens/shared renderer,
  UI API1.1, образцы в Settings.24 tests/304 layouts/6 native exports,
  [проверка](validation/typography-check.json). Этап2 закрыт, уточнение версии2026.4.9.8.

- [x] Подготовить src/решение и локальную сборку: MediaHub.slnx, scripts/build_foundation.py, locked dependencies.
- [x] Создать native Avalonia shell с регистрацией разделов/функций через расширения и внутренними диалогами.
- [x] Подключить спроектированный async lifecycle/scoped service ports: Start/Stop,
  cancel/drain/dispose, generation guards и restart-required при отказе Stop.
- [x] Реализовать локальные данные, миграции, настройки и диагностику ошибок:
  SQLite профиль,20runtime tests, backup/reopen и clean marker проверены.
- [x] Реализовать работу в трее и отдельную команду полного выхода:
  скрытие проверено, восстановление подтверждено пользователем и наблюдением;
  Full Exit и повторный запуск проверены.
- [x] Проверить контракты extension host:31foundation/20runtime/32UI checks,
  generated module, native smoke;304layout cases.
- [x] Подключить сборку и проверки в CI: приватный GodRayine/media-hub создан
  с разрешения пользователя01.12.2026. Реальный GitHub-hosted Windows job прошёл
  build/83tests/304layouts/publish/upload: [запуск](https://github.com/GodRayine/media-hub/actions/runs/46596906591).
  [Сверенные отчёты и hashes](validation/stage3-remote-ci.json).
- [x] Объединить Documents+Reader в одно media.documents, один toggle/DLL/manifest;
  31foundation/29UI checks и native открытие reader проверены.
- [x] Подготовить selfcontained Windows alpha и проверить чистую Windows без.NET:
  [publish](validation/stage3-publish.json), [Sandbox](validation/stage3-clean-windows.json).
- [x] Завершить итоговый native-review, документацию и stage3 implementation gate:
  [проверка](validation/stage3-check.json). stage3_complete=true, remaining=[]; require-complete PASS01.12.2026.
  Старые source/queue flows сохранены как история; текущий review честно ограничен
  проверенными изменениями close/settings/typography.
- [x] Уточнение alpha.12: выровнять checkbox/поиск; убрать app zoom; заменить
  Settings Hide/Exit на вопрос при крестике с запоминанием и изменением в Settings;
  уменьшить tray menu. Реализация и32UI/31foundation/20runtime checks PASS;
  native remember/relaunch/resetAsk PASS; компактное меню подтверждено пользователем.
  Отмена выделена акцентной заливкой; [review](validation/close-choice-native-review.json).

**Готово, когда:** приложение запускается на чистой целевой Windows,
сохраняет состояние и предоставляет основу для следующих блоков.

## 4. Подключить источники и загрузки — закрыт01.12.2026 после замечаний

История alpha.13–.15: API AniLiberty был первой реализацией. По уточнению
пользователя alpha.16 заменяет его универсальными браузером и списком ссылок;
в alpha.18 встроенный браузер удалён, ссылки открываются системным браузером.
Демонстрационные данные и команды удалены из приложения. В alpha2026.4.9.15
подключены встроенный браузер, HTTP/torrent/magnet и постоянная очередь.
Закрытие этапа3 сохранено для alpha.12; его native/CI доказательства не заменять
отчётом новой backend сборки.

- [x] 4.1a: актуальная OpenAPI/live metadata, bounded HTTPS, search/pagination,
  карточка/серии/torrent options с version guard;16offline source tests и живой
  C# smoke без скачивания медиа PASS. [Границы](docs/architecture/STAGE4-SOURCES.md).
- [x] 4.1b: scoped source service и реальный UI поиск/карточка; native live
  metadata smoke PASS. UI API1.3, отмена/latest-query/generation guard.
- [x] 4.1c: seeded материалы/загрузки/позиции/устройства/документы,
  симуляционные команды и постеры удалены из runtime; честные пустые/недоступные
  состояния. Alpha.14: 31foundation/36runtime/33UI checks и304layouts PASS.

- [x] 4.2–4.5: alpha.15: WebView2 handoff, реальные HTTP/MonoTorrent/magnet,
  SQLite queue, общий лимит, папка/место, pause/cancel/restart. Локальный CI:
  31foundation/45runtime/33UI checks и304layouts PASS. Настоящий TCP torrent,
  metadata exchange, HTTP Range и аварийный перезапуск проверены; live AniLiberty
  metainfo/HTTPS SHA и native browser→выбор файлов→внутренняя папка→план PASS.
  [Реализация и границы](docs/architecture/STAGE4-TRANSFERS.md),
  [локальные доказательства](validation/stage4-qualification.json).

- [x] Исторический адаптер AniLiberty проверен; в alpha.16 перенесён только в тесты.
- [x] 4.6: убрать привязку к сайту; сохранять свои сайты ссылкой; универсальная
  адресная строка/навигация и определение metainfo по MIME/Content-Disposition.
  Alpha.16:31foundation/46runtime/33UI checks и288layouts PASS; native открытие
  сохранённого сайта и переходы между доменами проверены. [Описание](docs/architecture/UNIVERSAL-SITES.md).
- [x] История alpha.15–.17: встроить браузер и передачу загрузок; отменено в4.8.
- [x] Реализовать торренты, magnet и прямые ссылки, выбор серий/качества/папки.
- [x] Добавить очередь, лимиты скорости, место на диске, паузу и отмену.
- [x] Восстанавливать задания после перезапуска и обрабатывать сетевые ошибки.

**Готово, когда:** выбранные серии полностью скачиваются в выбранное место;
состояние загрузок понятно пользователю и не теряется после перезапуска.

- [x] 4.7: браузер как отдельная рабочая область: компактные вкладки/omnibox,
  full-size viewport, история/горячие клавиши и сохранение native views при
  смене раздела/размера. Alpha.17:31foundation/46runtime/36UI,288layouts PASS;
  real native вкладки/Ctrl+L/section roundtrip/maximise-restore проверены.
  [Семантика](docs/architecture/BROWSER-WORKSPACE.md).

- [x] 4.8: по решению пользователя убрать встроенный браузер, вкладки/native
  surface и WebView dependency. Сохранить очередь/торренты/magnet/HTTP и список
  сайтов; ссылки открываются системным браузером. Исторические4.2/4.7 выше
  больше не входят в продукт. Alpha.18:113checks/272layouts/build/publish PASS;
  ZIP не содержит WebView. [Границы проверки](validation/remove-browser-qualification.json).

Закрытие после замечаний: принят универсальный torrent/magnet/HTTP workflow,
браузер исключён, закладки открываются системно. Последняя проверенная alpha.19:
124checks/288layouts и [CI46658991565](https://github.com/GodRayine/media-hub/actions/runs/46658991565) PASS.
[Итог закрытия](docs/architecture/STAGE4-COMPLETION.md).
Дальше развивается физическая видеотека; stage4 native/clean-OS история не
переприсваивается каждой новой сборке.

## 5. Создать видеотеку и организовать файлы — закрыт01.12.2026

- [x] 5.1a: отдельный `Media` рядом с программой, реальные подпапки вместо
  «Фильмов»/«Сериалов», создание папок и чтение видео, default destination
  загрузок в медиакаталоге (уточнение пользователя01.12.2026). Alpha.19:
  31foundation/52runtime/41UI=124checks,288layouts, build/publish PASS.
  [Семантика/границы](docs/architecture/MEDIA-DIRECTORY.md),
  [проверки](validation/media-directory-qualification.json).
  Это физический просмотр, не завершение metadata-каталога/импорта/плеера.
- [x] 5.1b: импорт локального видео/папки через внутренний выбор источника,
  preview назначения/размера/конфликтов, копирование с SHA-256, отмена и повтор
  без перезаписи исходников/существующих файлов. Alpha.20:139checks/304layouts,
  build/publish PASS. [Описание](docs/architecture/LOCAL-IMPORT.md),
  [проверки](validation/media-import-qualification.json). Физический импорт готов;
  постоянный metadata-каталог и остальные пункты этапа5 ещё открыты.
- [x] 5.1c: durable journal для восстановления/очистки import staging после crash;
  расширить импорт companion субтитрами и artwork.
- [x] 5.2: постоянный каталог/schema3, метаданные/обложки, автоматическое
  обнаружение Media и завершённых внешних загрузок, дубликаты/missing/relink.
- [x] 5.3: preview переноса/переименования, проверенная копия, durable journal,
  восстановимые исходники и продолжение/восстановление после прерывания.
- [x] 5.4: runtime/UI/crash/migration проверки, сборка/CI и закрытие этапа.
- [x] Приоритет1: импортировать существующие видеофайлы/папки в локальную видеотеку.
- [x] Приоритет1: добавлять завершённые torrent/magnet/HTTP загрузки в видеотеку.
- [x] Определять названия, сезоны, серии и обложки; дать ручное исправление.
- [x] Реализовать перенос/переименование с предварительным просмотром.
- [x] Обрабатывать дубликаты, пропавшие файлы и конфликты имён без потери данных.

**Готово, когда:** скачанный или импортированный сериал отображается со списком
серий, а действия с существующими файлами предварительно показываются пользователю.

Alpha2026.4.9.21:31foundation/76runtime/53UI=160 проверок,336 layouts,
включая миграцию2→3 и3 настоящих crash-процесса; native Windows каталог/обложка/
сохранение/позиция прокрутки проверены на итоговом host. Документация и closure gate:
[итог этапа5](docs/architecture/STAGE5-COMPLETION.md),
[реализация](docs/architecture/VIDEO-LIBRARY.md). Проверенная копия и durable journal
сохраняют исходники; резервные файлы занимают место. Плеер остаётся этапом6.

## 6. Создать плеер и получить первую рабочую Windows-версию — закрыт01.12.2026

- [x] 6.1: встроенное локальное воспроизведение из каталога, packaged libVLC,
  воспроизведение/пауза/перемотка/громкость, сохранение позиции, ошибки и lifecycle.
- [x] 6.2: просмотренные серии, переход к следующей, дорожки/внешние субтитры,
  скорость/задержки и управление с клавиатуры/fullscreen.
- [x] 6.3: реальные media/нагрузка, полный import/torrent → каталог → просмотр,
  устанавливаемая сборка и проверенное обновление с сохранением данных.
- [x] Воспроизводить полностью скачанные файлы внутри приложения.
- [x] Сохранять позицию, просмотренные серии и включать следующую серию.
- [x] Добавить выбор аудио/субтитров, внешние субтитры, скорость и задержки.
- [x] Добавить горячие клавиши, перемотку, fullscreen и обработку ошибок.
- [x] Проверить качество воспроизведения и нагрузку на реальных файлах.
- [x] Пройти полный сценарий: локальный импорт или торрент/magnet → видеотека → просмотр.
- [x] Подготовить устанавливаемую сборку и проверить обновление с сохранением данных.

Alpha2026.4.9.22: первый блок6.1,166checks/352layouts/build/publish PASS.
Финальный [CI](https://github.com/GodRayine/media-hub/actions/runs/46708701586)
для исходников f6568db прошёл; скачанные отчёты и артефакт проверены по SHA-256.
Native H264/AAC fixture: кадры, pause/±10с, SQLite позиция, продолжение после
перезапуска, освобождение файла, maximize/restore и повреждённый файл проверены.
[Реализация/границы](docs/architecture/PLAYBACK.md), локальные доказательства:
validation/stage6-qualification.json. Это историческая квалификация6.1.

Alpha2026.4.9.23:6.2 и локальная6.3 готовы,170checks/352layouts/build/publish,
native импорт→каталог→просмотр, external SRT, mark/unmark/auto-next и fullscreen PASS.
MP4/MOV720/AVI480: bundled decoder15с/файл, native control readback, CPU/память,
без corrupted/lost video frames. Install22→update23→uninstall сохраняют Media,
профиль/covers/subtitles/bookmarks; работающий runtime блокирует update.
Чистая Sandbox без .NET проверена в SYSTEM service-session; интерактивный вход
клиента не заработал (0x80070520), пользовательский сценарий проверен на хосте.
[Сводка и границы](docs/architecture/STAGE6-COMPLETION.md),
validation/stage6-completion.json: stage6Complete=true.
Финальный [CI46719785760](https://github.com/GodRayine/media-hub/actions/runs/46719785760)
для исходников f0a8d52 прошёл;213 source inputs совпали с коммитом, скачанные
отчёты/ZIP/setup проверены по SHA-256 и GitHub artifact digest.

**Готово, когда:** первым согласованным сценарием можно пользоваться на Windows
без ручного переноса папок и открытия каждой серии во внешнем плеере.

## 7. Выпустить версию для Linux

- [ ] Собрать и упаковать приложение с необходимыми зависимостями.
- [ ] Проверить плеер, загрузки, файловые пути, внешние ссылки и поведение трея.
- [ ] Пройти тот же полный пользовательский сценарий и проверку обновления.

**Готово, когда:** основной сценарий Windows воспроизводится на целевой Linux.

## 8. Добавить документы и книги

- [ ] Реализовать чтение PDF и согласованных форматов книг.
- [ ] Добавить закладки, сохранение позиции, поиск и навигацию.
- [ ] Реализовать выделения, пометки и комментарии в PDF.
- [ ] Проверить сохранение, повторное открытие, версии и восстановление документов.

**Готово, когда:** документы читаются и аннотируются без потери изменений.
Дальнейшее расширение редактора оформляется отдельными подэтапами.

## 9. Создать Android-приложение и связь устройств

- [ ] Реализовать Android-интерфейс и подключение общей логики на выбранном стеке.
- [ ] Добавить локальные загрузки, просмотр офлайн и работу с документами.
- [ ] Реализовать обнаружение и привязку устройств в домашней сети.
- [ ] Копировать выбранные видео на телефон и смотреть с доступного ПК по LAN.
- [ ] Дать поиск и управление загрузками других доступных устройств.
- [ ] Синхронизировать просмотр, документы, настройки и источники.
- [ ] Обработать конфликты, обрывы, повторы передачи и фоновые ограничения Android.
- [ ] Проверить Android navigation/IME/WindowInsets/TalkBack на настоящем runtime;
  headless phone design sizes этапа2 не заменяют этот gate.

**Готово, когда:** телефон автономен вне дома и автоматически обменивается
изменениями с доступными домашними устройствами в пределах возможностей ОС.

## 10. Подготовить расширения для сторонних разработчиков

Контракты проектируются на этапе 2, а рабочая основа развивается вместе с
источниками и разделами. Здесь проверяется и оформляется публичный результат.

- [ ] Устанавливать и обновлять источники отдельно от основного приложения.
- [ ] Устанавливать функциональные разделы и инструменты отдельными модулями.
- [ ] Реализовать совместимость версий, разрешения, отключение и откат модулей.
- [ ] Опубликовать документацию API, примеры источника и функционального модуля.
- [ ] Проверить создание модуля по документации и заявленную поддержку платформ.

**Готово, когда:** сторонний разработчик может создать и установить модуль
по документированному API, не изменяя исходники основной программы.

## 11. Подготовить публичный стабильный выпуск

- [ ] Проверить все согласованные сценарии и устранить критические ошибки.
- [ ] Проверить обновления, миграции, резервное копирование и восстановление.
- [ ] Проверить производительность и длительную работу на целевых устройствах.
- [ ] Провести Narrator/TalkBack и keyboard regression с настоящими media
  surfaces, security integration/abuse review pairing/brokers/updates.
- [ ] Подготовить лицензии, notices, инструкции установки/удаления и разработчика.
- [ ] Выпустить сборки с версией по правилам рабочего пространства.

**Готово, когда:** опубликованы проверенные сборки, исходники и документация;
известные ограничения явно описаны. Новые функции получают следующие подэтапы.

## Как вести этот чеклист

- Основные этапы 1–11 сохранять; не убирать согласованные функции молча.
- В начале работы обозначать текущий этап и конкретный подэтап.
- Новые задачи добавлять под соответствующий этап до начала их реализации.
- Завершённое отмечать только по фактическому результату; рядом давать ссылку
  на проверку или описание, если результат иначе нельзя оценить.
- Блокировки записывать с причиной и следующим действием; не отмечать их выполненными.
- При изменении зависимостей между этапами объяснять порядок прямо здесь.
- После существенного результата обновлять этот файл и краткий PROGRESS.md.
- Не считать процент готовности по количеству галочек: задачи имеют разный объём.
