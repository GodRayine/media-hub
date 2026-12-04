# Чеклист разработки Media Hub

Обновлён: 2026-12-04. **Этапы1–8 завершены;9 в работе. Кандидат — alpha2026.4.10.42; последняя общая квалифицированная поставка — alpha30.**
Checkpoint: SESSION.md.
Windows/Linux поставки этапов6–7 и локальная читалка этапа8 проверены;
приёмка Android-продукта и обмена между устройствами продолжается.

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

### Сопровождение инструментов разработки — Spec Kit, 01.12.2026

Отдельный запрос пользователя после завершения этапа6; продуктовые этапы 1–11
и их результаты сохраняются. Следующий продуктовый этап автоматически не начинается.

- [x] Интегрировать Spec Kit с Codex, сохранить действующие правила и документацию,
  связать спецификации функций с этим чеклистом и проверить установку/шаблоны.
  [Руководство](docs/SPEC-KIT.md), [спецификация](specs/001-spec-kit-integration/spec.md).
  Проверено:9навыков/4шаблона, локальные helpers/ошибочные вызовы;299исходных
  файлов сверены,290не менялись,9документов только дополнены с сохранением истории.
  ZIP/setup alpha23 совпадают с прежними SHA-256; версия приложения прежняя.

## 2. Спроектировать архитектуру и UX/UI — Выполнено

### Дополнительный прототип после этапа6 — 01.12.2026

- [x] E: отдельный интерактивный прототип Avalonia вместо прежнего HTML-подхода;
  пересмотреть компоновку и проверить реальные окна/кнопки/меню.
  [Замысел](docs/design/native-e/DESIGN.md). Не меняет рабочий D до выбора пользователя.
  Финальная нативная проверка возобновлена и завершена: обе темы, компактное окно,
  внутренние диалоги/фокус, прокрутка папок и нижняя панель.
  [Отчёт](validation/native-e/desktop-smoke.json).
- [x] Правки E от02.12: компактные кнопки, сворачивание панели, зазор прокрутки, плеер по образцу YouTube и одно вложенное меню;401 headless-проверка PASS.
- [x] Повторить native smoke правок02.12 после возобновления: полное скрытие левой
  панели, целые бегунки, меню/скорость/фокус, полный экран/Escape, обе темы/compact.
  [Отчёт](validation/native-e/desktop-revision-20261202.json).
- [x] Дополнительные правки E: отдельная сворачиваемая правая панель/inline свойства,
  компактная шапка/icon actions справа, общий footer, дерево папок, hover-громкость
  и previous/seek −10/+30.523 headless-проверки; native подтверждён отдельно.
- [x] Получить одобрение прототипа E —02.12.2026 пользователь одобрил перенос.
- [x] Перенести E в production: оболочка/контекстная навигация,
  карточки/inline свойства с реальными данными, диалоги/движение, настоящий плеер
  с popup-настройками/списком каталога; проверены сценарии, собраны ZIP/setup alpha24.
  Приёмка:7 сценариев/15 исполнений,11PASS/4 промежуточных отказа с исправлениями;
  вместе с прежними проверками70/100. [Отчёт](docs/design/DESIGN-E-PRODUCTION-20261202.md).
- [x] Панель «Видео» с деревом показывается только внутри раздела Видео;
  при переходе в Документы/Настройки место освобождается, при возврате состояние сохраняется.
  1 сценарий/2 исполнения PASS, суммарно55/100. [Проверка](docs/design/native-e/VIDEO-PANEL-20261202.md).
- [x] Кнопка сверху справа в плеере открывает правый список видео точного текущего
  каталога; переключение с сохранением позиции, текущий файл выделен. Доступна
  в fullscreen, одиночный каталог отключает previous/next.3 сценария/4 исполнения
  PASS, вместе с предыдущими пакетами53/100. [Отчёт](docs/design/native-e/PLAYER-FILES-20261202.md).
- [x] Убрать нижний миниплеер/переключение; оставить единый компактный каталог,
  двойной ЛКМ для просмотра, отметки Просмотрено/Начато+позиция поверх обложки,
  одну строку title с ellipsis/hover-прокруткой.6 сценариев/10 исполнений с повторами,
  промежуточные отказы исправлены; всего49/100 вместе с прежними проверками.
  [Отчёт](docs/design/native-e/CARDS-20261202.md).
- [x] Уточнение навигации и движения: скрывать список папок, вкладки оставлять
  иконками52dip; добавить общие плавные переходы и режим уменьшения движения.
  Проверка:7 сценариев/13 исполнений с повторами; промежуточные отказы устранены,
  вместе с прежним аудитом39/100. [Отчёт](docs/design/native-e/PANELS-MOTION-20261202.md).
- [x] Провести сценарный визуальный аудит E по новому регламенту:11 сценариев,
  17 исполнений,12 пройдены/5 не пройдены; минимальные технические части V03/V10
  пройдены. [Аудит02.12](docs/design/native-e/VISUAL-AUDIT-20261202.md).
- [x] Закрыть выявленные D01–D05: выравнивание обложек, постоянное выделение,
  согласование свойств с пустым поиском, актуальный текст возврата и ошибка ссылки
  рядом с вводом. Дополнительно закрыт D06 узкого списка. Повтор:4 сценария/
  9 исполнений,8 PASS и1 промежуточный отказ, закрытый повтором; вместе с аудитом26/100.
  [Исправления и доказательства](docs/design/native-e/FIXES-20261202.md).
  История прототипа: одобрение и перенос завершены02.12.2026 в alpha24, см. отчёт выше.
- [x] Продемонстрировать headless-режим на E: виртуальные ввод/диалоги/темы,
  рендер в PNG и проверки переносов без управления мышью Windows.
  6 сочетаний темы/размера,523 assertions (включая повторные замеры captions),
  60 PNG,10-секундная GIF. [Запуск и границы](docs/design/native-e/HEADLESS.md).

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

## 7. Выпустить версию для Linux — завершён02.12.2026

Alpha2026.4.9.30 для Debian13 x64/X11. [Итог, установка и границы](docs/architecture/STAGE7-COMPLETION.md).

- [x] Собрать self-contained tar.gz, dependency preflight и пользовательский
  установщик с отдельными Media/профилем, manifest/SHA и desktop-интеграцией.
- [x] Проверить реальные плеер/субтитры/звук/fullscreen, HTTP/torrent/magnet,
  case-sensitive пути, внешние ссылки и Xfce tray; исправить найденные отказы.
- [x] Пройти импорт→каталог→просмотр→позиция→перезапуск; update/running guard/
  rollback/uninstall/reinstall сохраняют данные. Windows-регрессия пройдена.
- [x] Провести визуальную оценку обеих тем/компактного окна и оформить доказательства:
  [8сценариев/22исполнения](validation/stage7/report.json), связанных суммарно92/100.
  Исторические7отказов/1прерывание сохранены; необходимые повторы успешны.

**Готово, когда:** основной сценарий Windows воспроизводится на целевой Linux.

Условие достигнуто на Debian13/X11 VM8ГБ. Wayland/ARM64/физический GPU этим
результатом не объявляются проверенными. Этап8 не начат.

## 8. Добавить документы и книги — завершён03.12.2026

**Завершён03.12.2026; этап9 остаётся в работе.**
[Общий план](specs/004-documents-android-sync/plan.md),
[сценарная приёмка](validation/stage89/report.json): один пакет на оба этапа.

- [x] 8.1a: общий document port, schema4 и каталог обычных файлов; PDF/EPUB/FB2
  import/duplicate/search/bookmark/locator/reopen проверены сценариемD01.
  D03: две PDF-ветви, явное разрешение с сохранением родителей и восстановление
  после реального завершения процесса между файловым journal и SQLite commit.
- [x] 8.1b: desktop native PDF — импорт→выделение/заметка/редактирование→поиск/
  закладка→выход/повторное открытие, независимый pypdf readback; обе темы и
  компактное окно. Найденное обрезание после resize исправлено и проверено повторно.
  [Отчёт, включая неудачные запуски](validation/stage89/report.json).
- [x] 8.1c: Windows native EPUB/FB2 — фактические стили/иллюстрации/сноски,
  поиск→абзац20→изменение текста→закладка→обе темы→выход/повторное открытие
  с точным semantic locator. D04FAIL на повреждённой QA-PNG сохранён; исправленная
  фикстура и видимый fallback проверены. [Реализация и границы](docs/architecture/DOCUMENT-WORKSPACE.md).
- [x] 8.1d: технический corpusD06 — многостраничный PDF/встроенный шрифт/скан/
  JPX/Rotate90+crop+UserUnit2, AES-256/password/annotation с независимым readback;
  oversized/truncated PDF, повреждённый save journal сохраняют прежние версии.
  EPUB/FB2: ZIP escape/bomb/XXE/malformed XML/image quota, отсутствие ambientHTTP,
  неиспользуемый IDPF-obfuscated font. Отказы и исправленные повторы сохранены.
- [x] 8.1e: native PDF corpus/пароль/rotation/fit, длинные главы/оконное чтение,
  измерение памяти и lifecycle. D02-80 Windows35,81 Linux35,86 Android37 PASS;
  D05-84 Linux36+Noto PASS, peak resident310МиБ на замороженной FB2/VM8ГБ.
  D03-16 initial-import crash/recovery и прежние save-crash доказательства сохранены.
  Переходный белый кадр после темы стабилизировался без ввода; устойчивого исчезновения
  страницы в финальной цепочке нет. Отказ19 сохранён в истории.
- [x] 8.2: Linux/Android локальная документная приёмка и ограничения движка описаны.
  Linux PDF/EPUB/FB2 —81/82/84, Android полный выбранный PDF corpus/rotation/
  encrypted note/IME/cold reopen —86; аппаратные EPUB/FB2/PDF приняты ранее.
  [Завершающий отчёт](validation/stage8-close-20261203/REPORT.md),
  [границы и сборки](docs/architecture/STAGE8-COMPLETION.md). Имена элементов,
  keyboard/focus проверены; полные TalkBack/200%/320/375/insets остаются9.2.
- [x] 8.3: по уточнению пользователя согласовать библиотеку/читалку с «Видео»:
  компактная шапка, общие icon controls/menu/cards/right panel/типографика;
  левый список файлов не добавлять. Проверить чтение/поиск/аннотации/позицию
  после смены темы и новую композицию в обеих темах и компактном окне.
  Windows native D02-22/D05-26/D04-28: карточки, правые свойства/содержание/поиск/
  закладки/версии, PDF note с независимым readback, cold restart с точным locator.
  Исправлены границы длинных частей, фокус PageDown, скачки при теме/resize.
  [Визуальная оценка и ограничения](validation/stage89/UI-READER-REVIEW.md).
  Linux/Android документная приёмка8.2 завершена; широкая Android UX-приёмка —9.2.

- [x] Реализовать чтение PDF и согласованных форматов книг.
- [x] Добавить закладки, сохранение позиции, поиск и навигацию.
- [x] Реализовать выделения, пометки и комментарии в PDF.
- [x] Проверить сохранение, повторное открытие, версии и восстановление документов.

**Готово, когда:** документы читаются и аннотируются без потери изменений.
Дальнейшее расширение редактора оформляется отдельными подэтапами.

## 9. Создать Android-приложение и связь устройств

- [x] 9.UI: по запросу04.12 упростить «Видео» перед завершением9: основные действия
  без обязательных технических настроек; лимиты/дополнительные сведения/размещение
  раскрываются по запросу, импорт предлагает папку, скачивание использует одну
  явную команду с прежними host-проверками. План и нативная приёмка:
  [отчёт](validation/video-simplification-20261204/REPORT.md). A02/A03:4варианта,
  8исполнений87–94,4PASS/4историческихFAIL, все4варианта в итоге приняты.
  Общий94/94, hard100; перед дальнейшими запусками пересмотреть матрицу. Остальные gate9 открыты.

**В работе вместе с этапом8 с02.12.2026.** Общие документы и sync реализуются
одним backend; каждый основной этап закрывается только по своему условию готовности.

- [x] 9.1a: общий causal journal/schema4: атомарные local mutation+operation,
  continuous ACK/holes/pending projection, identity replay/forgery/grant/quota,
  MV conflicts/backward progress, portable sites/tombstones, PDF revision DAG,
  frozen snapshot→isolated staging→manifest validation→atomic merge.
  N07-17 PASS на трёх настоящих SQLite profiles; это не сетевая приёмка.
- [ ] 9.1b: защищённая identity и TLS, pairing/grants/discovery/revocation.
  Windows CNG/non-exportable + настоящие TLS1.3/mTLS/HTTP, pin/unknown cert deny,
  mutual directed grants/transcript, lost-final-reply/status, expired/replay/
  five-attempt limit, scoped journal API, revoke lease/new connection — N02-18 PASS.
  Android Keystore/native JSSE adapter компилируется; runtime ещё не проверен.
  Linux Secret Service adapter не проверен. N02/windows-node-95 PASS: Windows host
  pairing, frozen wire snapshot/cursor peer binding и current lease commit,
  scoped root/jobs, actual Range offset, copy cancel/resume с4МиБ/SHA,
  активный TLS stream оборван после удаления read-root; новый запрос запрещён.
  Это loopback backend/own binary fixture, не native UI/LAN/Android playback.
  После95 добавлены mDNS и сужение pairing handshake вне invitation window;
  они пока только скомпилированы. Discovery/UI/Android/Linux квалификация открыта.
- [ ] 9.1c: подключить журнал и разрешение конфликтов к UI/Android и выполнить
  реальные PC↔phone сценарии N05/N06/N07, включая bootstrap после обрыва.
  PeerNode/PeerSyncWorker, wire snapshot, bounded asset Range/copy и durable
  remote-command receipts реализованы в infrastructure. Host UI ещё не подключён,
  автоматический обмен/реальные remote jobs пока не квалифицированы.
- [ ] 9.2: закончить приёмку Android-host с приоритетом «максимум контента,
  минимум UI»: одна шапка библиотеки/читалки, меню вторичных действий, статический
  media.video + native VLC surface, SAF import и shared library/download backend,
  platform execution leases/JobScheduler/dataSync foreground service. Код собирается;
  native media/background/device exchange ещё не квалифицированы.
  A01/emulator16k98 PASS: actualAPI36/x64/PAGE_SIZE16384, SAF baseline42→43
  upgrade с сохранением PDF/MP4 SHA, native video/audio sink/seek/pause,
  Home/resume→cold restore32с, PDF raster.97 historicalFAIL: linkerSIGBUS после
  incremental install; тот жеAPK при --no-streaming98 запустился. Hardware audio,
  full accessibility/background/LAN этим не квалифицированы. Devices43 показывает
  unavailable protected key;44 JNI cast/diagnostic repair только компилируется.
  Импорт SAF и SHA/позиция видео подтверждены частично в A01-44; полная приёмка
  A01 остаётся открытой по полной матрице; в72 холодный frame/header прошли на ARM64.
  История исправлений и границы: [Android review](validation/stage89/UI-ANDROID-REVIEW.md).
- [x] 9.2a: по запросу03.12 снять доступные окна/меню текущего Android APK
  на эмуляторе и составить отчёт:94 выбранных PNG,64 позиции покрытия,
  10 дефектов +3 рекомендации UX. A02/53 FAIL; это не завершение приёмки9.2.
  [Галерея](validation/android-design-audit-20261203/index.html),
  [отчёт и блокировки](validation/android-design-audit-20261203/REPORT.md).

- [x] 9.2b: исправить F01–F10 и UX01–UX03 этого аудита, проверить реальные
  сценарии на эмуляторе. Alpha2026.4.10.32:7 вариантов/18исполнений с итоговым
  PASS каждого варианта;35 выбранных PNG, independent SQLite/SHA/PDF readbacks,
  Android/Desktop compile0errors0warnings. [Исправления и границы](validation/android-design-fixes-20261203/REPORT.md),
  [галерея](validation/android-design-fixes-20261203/index.html).
  Пакет8–9 теперь71/94 (потолок100);18 ID,26PASS/42историческихFAIL/3INTERRUPTED,
  RUNNING нет.67/68 — false-positive, отмечены adjudication; native chrome
  эксперимент удалён, прежний shared chrome сохранён. Исторический A01-52 на
  ARM64 не закрыт; приёмка9.2 и четыре последующие UX-итерации остаются открытыми.


- [x] 9.2c: перепроверить исправления на подключённом телефоне Nothing A069P/
  API37/ARM64/4KB:6вариантов/7исполнений72–78 PASS. Alpha32 для шести вариантов,
  alpha33 — дополнительное выравнивание заголовка свойств с edit/save/coldreopen.
  38 оригинальных PNG, независимые SQLite/sourceSHA/PDF readbacks. Android33/
  Desktop33 compile0errors0warnings; обновление без сброса, прежние IDs сохранены.
  [Отчёт и границы](validation/android-physical-fixes-20261203/REPORT.md),
  [галерея](validation/android-physical-fixes-20261203/index.html).
  Общий пакет78/94 (hard100):18ID,33PASS/42историческихFAIL/3INTERRUPTED,
  RUNNING нет. История9.2b сохранена на71. Старое исчезновение шапки не воспроизвелось
  в72; весь A01/9.2/этапы8–9 этим не закрыты. До следующей матрицы пересмотреть
  остаток16до94/22до100 с запасом. Четыре дополнительные UX-итерации не начаты.

- [ ] Реализовать Android-интерфейс и подключение общей логики на выбранном стеке.
- [ ] Добавить локальные загрузки, просмотр офлайн и работу с документами.
- [ ] Реализовать обнаружение и привязку устройств в домашней сети.
- [ ] Копировать выбранные видео на телефон и смотреть с доступного ПК по LAN.
- [ ] Дать поиск и управление загрузками других доступных устройств.
- [ ] Синхронизировать просмотр, документы, настройки и источники.
- [ ] Обработать конфликты, обрывы, повторы передачи и фоновые ограничения Android.
- [ ] Проверить Android navigation/IME/WindowInsets/TalkBack на настоящем runtime;
  headless phone design sizes этапа2 не заменяют этот gate.
- [ ] По поручению пользователя после приёмки этапов8–9 провести ещё четыре
  итерации Android UI/usability: реальные сценарии, визуальная оценка, исправления
  между итерациями, итоговая регрессия. Это отдельные будущие исполнения, прежние
  прогоны не засчитывать. План: [Android UX](docs/design/ANDROID-UX-ITERATIONS.md).

**Готово, когда:** телефон автономен вне дома и автоматически обменивается
изменениями с доступными домашними устройствами в пределах возможностей ОС.

## Уточнение объёма04.12.2026: ПК, затем телефоны

По прямому указанию пользователя завершение9 и этапы10–11 продолжаются для
Windows/Linux. Подключение телефонов, Android peer identity/background/LAN и
четыре Android UX-итерации остаются **WIP**, не закрываются по результатам ПК.
Критерий всей мобильной части9 выше сохранён для последующего возврата.
Лимит проверок —100 на каждый этап, включая повторы; старый stage89 — история.

- [x] 9.PC: квалифицировать защищённые ПК-узлы, права/отзыв, обмен/обрыв/повтор,
  передачу реального файла, позиции и конфликты; оформить оставшиеся ограничения.
  Alpha45: stage9 исполнения50–67, итоговые N02/N03/N04/N05/N06/N07/PC09 PASS.
  [Приёмка ПК](docs/architecture/STAGE9-DESKTOP-COMPLETION.md). Телефоны WIP.
- [x] 10.HUMAN: подробный учебник и SDK-примеры, создание/сборка/упаковка/установка
  без изменения host; понятные ошибки совместимости, разрешения, откат.
- [x] 10.AI: отдельные инструкции агентам, Spec Kit и минимальные сценарии приёмки.
- [x] 11.PC: проверенные Windows/Linux поставки, обновление/резервирование,
  доступность/производительность/безопасность и инструкции распространения.

## 10. Подготовить расширения для сторонних разработчиков

ПК завершено04.12.2026: alpha46,34 исполнения/6целей,31PASS/3историческихFAIL;
[результат и границы](docs/architecture/STAGE10-DESKTOP-COMPLETION.md). SDK и
документация доступны локально; публикация архивов — этап11. Android WIP.

Контракты проектируются на этапе 2, а рабочая основа развивается вместе с
источниками и разделами. Здесь проверяется и оформляется публичный результат.

- [x] Устанавливать и обновлять источники отдельно от основного приложения.
- [x] Устанавливать функциональные разделы и инструменты отдельными модулями.
- [x] Реализовать совместимость версий, разрешения, отключение и откат модулей.
- [x] Опубликовать документацию API, примеры источника и функционального модуля.
- [x] Проверить создание модуля по документации и заявленную поддержку платформ.

**Готово, когда:** сторонний разработчик может создать и установить модуль
по документированному API, не изменяя исходники основной программы.

## 11. Подготовить публичный стабильный выпуск

**Часть11.PC завершена04.12.2026:** alpha2026.4.10.48,
[приватный выпуск](https://github.com/GodRayine/media-hub/releases/tag/alpha-2026.4.10.48),
[приёмка и ограничения](docs/architecture/STAGE11-DESKTOP-COMPLETION.md).
5целей/24исполнения,20PASS/4историческихFAIL, RUNNINGнет;100 — предел этапа.
Публичная стабильная версия и зависимый Android-объём остаются WIP по текущему
приоритету пользователя. Альфа не переименована в стабильный релиз.

- [x] Проверить согласованный объём Windows/Linux и исправить выявленные
  критические ошибки; фактический объём и ограничения перечислены в отчёте.
- [x] Проверить обновления, миграции, резервное копирование и восстановление ПК,
  включая реальный crash между переключением папок и сохранность исходников.
- [x] Проверить длительную работу ПК: по600с настоящего плеера/HTTP очереди,
  замеры ресурсов и SHA; отдельные TCP torrent/magnet pause/reopen/resume варианты.
- [x] Провести настоящий Narrator и keyboard regression/native visual review ПК,
  security integration/abuse review pairing/brokers/updates в заявленных границах.
- [x] Подготовить лицензии, notices, инструкции установки/удаления и разработчика,
  подробный человеческий SDK-учебник и отдельный AI/Spec Kit путь.
- [x] Выпустить Windows/Linux alpha48, SDK/примеры, соответствующие исходники,
  отчёт/evidence/SHA; проверить9 опубликованных файлов и сохранить private.
- [ ] Вернуться к Android/TalkBack/background/peer и четырём мобильным UX-итерациям
  после снятия WIP; результаты ПК не заменяют эту приёмку.
- [ ] Подготовить публичный стабильный выпуск с релизным календарным номером,
  когда завершён оставшийся согласованный объём и решён вопрос публикации.

**Готово, когда:** опубликованы проверенные сборки, исходники и документация;
известные ограничения явно описаны. Новые функции получают следующие подэтапы.

## Правила проведения проверок —02.12.2026

- [x] Закрепить [регламент тестирования](docs/TESTING.md) в AGENTS.md: максимум100
  сценариев/исполнений с учётом вариантов и повторов, проверка результата вместо
  подсчёта кликов, обязательная визуальная оценка открытого окна при UI-изменениях.
  Это изменение правил; старые результаты/исполнители не объявляются автоматически
  переработанными. Каждый следующий запуск требует плана в установленном бюджете.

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
