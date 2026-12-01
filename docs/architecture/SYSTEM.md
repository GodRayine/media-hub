# Компоненты, владение состоянием и выполнение

Рабочее решение от29.11.2026. Принят modular monolith на каждом устройстве.
Центрального сервера нет. LAN service запускается только на доступном устройстве;
offline операции не зависят от доступности другого устройства.

```mermaid
flowchart LR
    UI[Avalonia Views / ViewModels] --> App[Application use cases]
    App --> Domain[Domain models / policies]
    App --> Ports[Ports / contracts]
    Adapters[SQLite, HTTP, torrent, VLC, documents, modules, OS] --> Ports
    Host[Desktop / Android composition root] --> UI
    Host --> App
    Host --> Adapters
    Peer[LAN peer endpoints] --> App
```

## Предлагаемая структура решения

30.11.2026 пользователь поручил начать разработку базы. Созданы
MediaHub.Extensibility, MediaHub.Hosting, MediaHub.Desktop и независимые
src/Extensions/*. Этап2 остаётся открытым по деталям, начало этапа3 явно
авторизовано новым указанием. Таблица ниже описывает целевое разделение;
Domain/Application/Infrastructure/Android ещё не реализованы.

### Реализованная модульная граница

[API и developer guide](../extensions/README.md). Hosting не знает видео или
документов. Desktop содержит окно, темы, renderer, внутренний modal и управление
расширениями. Боковые разделы приходят из SectionContribution; внутренние меню
из NavigationContribution; функции из ActionContribution, страницы из PageContribution.
Видео/Документы — отдельные section modules. По уточнению пользователя30.11.2026
всё Видео объединено в media.video: медиатека/просмотр/организация/сайты/загрузки —
internal features одной DLL. Чтение документов также объединено с библиотекой в media.documents.
Фильмы и сериалы внутри видеотеки.

Сайты не глобальный раздел оболочки. SitesFeature внутри media.video организует выбор сайтов;
source providers будут подключаться через ограниченный source API. Медиадвижки
и PDF/книжные backend функции также принадлежат своим расширениям, platform
adapters предоставляют им typed возможности хоста. Общие storage/SQLite/queue/
transport/lifetime сервисы не должны навязывать собственный пользовательский
раздел. Их код и lifecycle входят в следующие инкременты.

Текущий ViewNode/delegate API — trusted .NET code, без Avalonia типов. Это не
готовый untrusted declarative JSON protocol, не sandbox и не обещание DLL loading
на Android. Три DLL реально загружаются через explicit catalog/ALC. Регистрация
атомарна относительно реестра, зависимости/отключение удаляют contributions.
Async scoped work/stop/cancel и SQLite migrations реализованы в основе3; конкретные media/network adapters ещё не подключены.


| Будущий проект | Владеет | Не зависит от |
| --- | --- | --- |
| MediaHub.Domain | Идентичности, состояния задания/копии/документа, правила конфликтов | Avalonia, SQLite, VLC, Android |
| MediaHub.Application | Команды/запросы, orchestration, порты, отмена и транзакционные границы | Native libraries и конкретная ОС |
| MediaHub.Contracts | DTO/версии module и peer API; чистые типы | UI, engine instances, database connection |
| MediaHub.Infrastructure | SQLite repositories, миграции, HTTP range, torrent adapter, module host | Views и window lifetime |
| MediaHub.Presentation | ViewModels, navigation/back stack, темы и доступность | Конкретные реализации VLC/SAF/tray |
| MediaHub.Platform.Desktop | Файлы, credential store, tray, browser/video native hosts, peer listener | Android API |
| MediaHub.Platform.Android | SAF, WebView/VLC surface, JobScheduler, lifecycle/network/permissions | Desktop window handles |
| MediaHub.Desktop / Android | Composition root, lifetime и поставка | Бизнес-правила в code-behind |

На старте Infrastructure можно держать одним проектом с отдельными папками и
интерфейсами. Новые проекты создавать при реальной необходимости изоляции;
не делать сервис/процесс на каждую сущность. Dependency checks — этап3.

## Подсистемы и порты

| Подсистема | Владелец истины | Основные порты |
| --- | --- | --- |
| Каталог/источники | Нормализованные метаданные SQLite; внешний источник обновляет provenance | ISourceCatalog, ISourceRuntime, IBrowserSession |
| Загрузки | DownloadCoordinator + сохранённое задание | IDownloadEngine, IStorageAccess, IFreeSpaceProbe |
| Видеотека | Каталог локальных/удалённых копий; существование файла проверяется | ILibraryRepository, IFileInspection, IImportPlanner |
| Плеер | PlaybackSession на время открытия; progress snapshots сохраняются | IPlaybackBackend, IProgressRepository |
| Документы | DocumentSession и immutable revision graph обычных PDF/книг | IPdfEditor, IDocumentRenderer, IBookParser, IBookResourceStore |
| Расширения | ModuleManager, manifest/permissions/installed version | IModuleStore, ISourceHostApi, IFeatureRegistry |
| Обмен | Pairing/SyncCoordinator, journal/outbox и peer grants | IPeerTransport, IDiscovery, IIdentityStore, ISyncPolicy |
| Оболочка | NavigationStore, UI selection/filter state; не engine objects | INavigation, IWindowLifecycle, ISettings |

Метаданные release/episode не привязываются навсегда к AniLiberty ID.
Используются глобальные локальные ID и отдельные source identities. Ошибочное
автораспознавание исправляется вручную с provenance override, импорт не изменяет
имена файлов без принятого пользователем плана.

## Первый сквозной сценарий

1. SearchSources(query, cancellation) возвращает страницы нормализованных карточек
   по источникам. Ошибка одного источника видна отдельно, остальные продолжают.
2. GetRelease возвращает эпизоды и варианты. DownloadPlan содержит выбранные
   file IDs, размер, способ получения, storage grant и текущую оценку места.
3. ConfirmDownload сохраняет задание/файлы транзакцией. Только после commit
   Coordinator ставит задание в очередь. Повтор commandId возвращает тот же jobId.
4. Engine пишет в staging и отдаёт progress; UI не является владельцем engine.
   Torrent skipped files остаются исключёнными. Pause сохраняет engine resume
   checkpoint; force-stop восстанавливается при следующем запуске приложения.
5. Finalizing проверяет выбранные файлы, размеры и SHA256. Локальный rename
   атомарен только в пределах поддерживающей его ФС; SAF/cross-volume — copy,
   verify, commit нового locator, затем уборка собственного staging.
6. Только Ready copy становится доступной для просмотра. Наличие завершённого
   torrent целиком не требуется, если полностью готовы выбранные файлы.
7. OpenPlayback получает проверенную Ready copy, сохраняет session/progress,
   при завершении предлагает/включает следующую доступную серию по настройке.
   Неполный torrent в первой версии не открывается.

## Состояния загрузки

`Queued → Resolving → Downloading → Finalizing → Completed`.
Из активных состояний: `Pausing → Paused`, `WaitingForNetwork`,
`WaitingForStorage`, `Failed`; из них явный Retry/Resume продолжает с checkpoint.
`Cancelling → Cancelled` отделено от удаления файлов. Необратимое удаление
существующих пользовательских файлов — отдельная команда с preview/подтверждением.

Переходы сериализует один Coordinator; engine callback не пишет job state
напрямую. Completion имеет generation/job attempt, поэтому поздний callback
после отмены игнорируется. CancellationToken отменяет работу, но результат
отмены фиксируется после остановки engine и сохранения checkpoint.

Очередь FIFO с настраиваемым числом активных задач и общим лимитом сети;
лимиты конкретного engine согласуются Coordinator. Download/peer transfer
имеют общий ресурсный бюджет. Значения выбираются измерением, а не из RAM
снимка пробы. Staging не обещает предварительное полное резервирование места.

## Потоки и процессы

- UI thread: binding, focus/navigation, создание/уничтожение native host.
  HTTP, PDF parsing/rendering, hashing и SQLite write не выполняются синхронно в UI.
- Один writer queue SQLite на устройство; короткие транзакции, отдельные
  read connections, WAL только на локальном поддерживаемом диске. Storage URI
  для медиа не означает размещение БД внутри SAF или на сетевой папке.
- Engine/HTTP workers выполняются асинхронно; native callbacks переводятся
  в immutable события. UI получает coalesced progress, максимум~4 раза/сек
  как исходную настройку, terminal события доставляются без потери.
- PDF render queue ограничена числом страниц/bytes и отменяет невидимые запросы;
  thumbnails lazy с LRU/disk budget. Book resources имеют отдельный origin/CSP.
- Один script engine на запуск; engine не разделяется между параллельными
  вызовами. Quotas и host cancellation не полагаются только на ограничения Jint.
- Desktop: host работает после закрытия окна, пока доступны tray/background.
  Exit сохраняет checkpoints, завершает native sessions, закрывает listener/БД.
  Если tray недоступен (Linux), окно не исчезает молча: предложить завершение
  или оставить окно. Force-kill обрабатывается recovery при следующем старте.
- Android: Activity не владеет заданием. Foreground transfer при явном действии
  пользователя требует платформенной реализации/уведомления и проверки политики;
  обычный JobScheduler — отложенная короткая работа. Doze/user force-stop не
  обещают непрерывной загрузки. ОС может остановить процесс.

## Транзакции, ошибки и восстановление

Команда меняет domain state + outbox одной SQLite транзакцией; публикация событий
после commit. Подписчики не подтверждают успех до записи своих данных. Outbox
доставляется at-least-once, consumers дедуплицируют eventId. Event bus не хранит
единственный экземпляр состояния и не заменяет журнал.

Typed errors: NetworkUnavailable, PeerOffline, StoragePermissionLost,
InsufficientSpace, PathConflict, SourceChanged, IncompatibleModule, UnsupportedMedia,
CorruptDocument, Cancelled. UI показывает причину и действие; сырые пути/tokens
в логах редактируются. Transient retry имеет capped exponential backoff+jitter;
auth/permission/conflict не повторяются бесконечно.

После crash сначала schema migration/recovery, затем проверка Finalizing jobs,
staging и journal. Завершённая запись БД без доступного файла получает Missing,
не удаляется из каталога. Неизвестный файл не удаляется как «мусор» автоматически.
File move plan хранит source/destination/fingerprint: изменение источника после
preview отменяет операцию. Миграции резервируют БД и не меняют чужие файлы.


Реализация основы3: [профиль и lifecycle](STAGE3-FOUNDATION.md).
