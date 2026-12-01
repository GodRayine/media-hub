# Service API 1.7: выполнение, ресурсы и ошибки

Нормативная граница этапа2: компилируемый
[MediaHub.Application.Contracts](../../src/MediaHub.Application.Contracts/Ports.cs).
Это проект контрактов, не набор работающих backend implementations.
`MediaHub.Extensibility` имеет независимый UI registration API1.7.

## Семантика общих типов

Alpha.13, этап4.1a: optional ISourceDetails/GetReleaseAsync и SourceReleaseDetails/
SourceEpisode дополняют ISourceProvider без изменения прежнего interface.
Описание metadata version и границ первого адаптера — [STAGE4-SOURCES](STAGE4-SOURCES.md).
Alpha.14: источник доступен через optional ISourceExtensionContext (UI API1.3).
Только media.video получает SourceHttp/aniliberty; по умолчанию grants пусты.
UI API1.3 и service API1.2 версионируются независимо.

Result имеет либо Value, либо Fault (для nullable результатов отсутствие
значения задаётся отдельным DTO, не двусмысленным null). Ошибки:
`permission-denied`, `grant-lost`, `not-found`, `network-unavailable`,
`no-space`, `conflict`, `stale-plan`, `unsupported`, `invalid-input`,
`cancelled`, `timeout`, `quota-exceeded`, `module-unavailable`, `internal`.
Field указывает поле формы, Retryable не разрешает бесконечный autoretry.
Необработанный backend exception превращается в internal с correlation ID;
stack/path/token в UI и peer response не попадает.

Command.Id — UUID, ExpectedVersion — opaque repository version/ETag.
Пустая ExpectedVersion допустима только для создания нового объекта. В payload
hash входят operation kind, target, expectedVersion и все аргументы; не входят
requestId/deadline/transport headers. Один commandId с иным payload отклоняется.
Receipt+изменение состояния фиксируются в **одной SQLite transaction**.
[CommandLedger](../../src/MediaHub.Application.Contracts/Policies.cs) проверяет
семантику повторов в памяти; это не production durable ledger.

Операции имеют CancellationToken; cancellation до commit не даёт effect,
после commit ответ можно потерять, но effect уже durable. Запрашивать receipt
тем же ID. `IAsyncEnumerable` использует bounded queue 128 snapshots, промежуточные
progress snapshots объединяются по entity/version, terminal/error не теряются;
медленный клиент получает `resync-required` и перечитывает snapshot. Потоки
никак не блокируют UI dispatcher. Все временные операции получают deadline.

## Владение и lifecycle

Register синхронный, чистый, без I/O/workers. Активация целевого lifecycle:
`discovered → validated → registered → starting → active → stopping → stopped`;
любая ошибка start → `faulted`, contributions не видны, leases закрываются.
StartAsync получает ограниченный ICapabilityScope, токен связан с lifetime host.
Ресурсы (stream, network call, subscription, native session) принадлежат scope.
Start вызывается топологически, Stop — в обратном порядке. Токен Stop ≤10 с;
сначала запрет новых commands, отмена, drain committed receipts, затем Dispose.
Не отвечающий trusted DLL нельзя безопасно насильно завершить внутри процесса:
пометить restart-required, сохранить checkpoint, не обещать выгрузку.

Disable родителя останавливает dependents, сохраняя их requestedEnabled.
Повторный enable запускает только самостоятельно разрешённые функции.
UI callbacks проверяют active generation; callback от старого generation не
возвращает остановленный job к жизни. Полученный FileRef не вечное право:
каждый вызов заново проверяет scope/version. Lifecycle иscoped state подключены в основе3; конкретные media/storage/network
адаптеры остаются будущими реализациями. Подробности — STAGE3-FOUNDATION.md.

## Контракты по подсистемам

| Порт | Правила, которые обязан обеспечить адаптер |
| --- | --- |
| IStorage | Opaque RootRef/FileRef; List limit1–256, стабильный cursor; stream принадлежит caller/scope; запрещён arbitrary filesystem доступ из UI |
| IFileOrganization | Preview без mutations, digest+expiry5мин, snapshots исходников и target; commit перепроверяет версии/права/свободное место, collision не overwrite |
| ISourceProvider | Поиск по source с per-source failure; ReleaseRef.Version связывает варианты с manifest; options не содержит credentials для UI |
| IDownloads | Preview не стартует engine; enqueue только актуального plan; FIFO1 active по умолчанию; pause/cancel — intent с expected version; наблюдение snapshot+event |
| IPlayback | Только ready/проверенный authorized peer; seek может уменьшать позицию; session owns native backend; UI controls вне native surface; tracks/rate/delays сообщают unsupported |
| IDocuments | Save на base revision создаёт новый immutable asset; validate/reopen перед commit; concurrent heads оба сохраняются; reflow locator привязан к revision |
| IPlatformServices | Picker только по действию пользователя, отмена без прав; schedule сообщает реальное состояние ОС, не обещает вечный background; browser HTTPS в отдельном profile |
| IPeers | Discovery не trust; Begin/Confirm по SECURITY; права направленные, grant scope проверяет принимающая сторона; revoke закрывает sessions |

Дополнительные backend ports (внутренний adapters layer): `IVideoSurface`
создаёт native view на UI thread; `IPdfRenderer` выдаёт bounded page frame
(max16Мп/64МиБ); `IPdfEditor` выдаёт проверяемую staging copy; `IBookParser`
выдаёт manifest/spine/resource IDs; `IBrowserSession` отделяет site и book
profiles. Эти платформенные handles **не сериализуются** и не часть extension SDK.

File plan выполняется журналом шагов: copy-to-staging → fsync → hash/size verify
→ atomic destination commit, если поддерживается → verify destination → удалить
исходник только при неизменном fingerprint. Cross-volume/SAF rename не считается
атомарным. При crash recovery проверяет журнал и реальное содержимое; не удаляет
единственную проверенную копию. Cancel после частичного commit возвращает список
завершённых шагов, не рисует фиктивный полный rollback.

PDF edit следует тому же copy-on-write, но старый asset никогда не удаляется
в save. Book position: EPUB spine+element+text-offset+quote, FB2 section+paragraph
+quote; fallback quote search сообщает неопределённость, не перескакивает молча.

## Wire profile и совместимость

JSON UTF-8 без duplicate keys/NaN; max nesting32. Envelope:
`apiMajor:1, apiMinor:0, requestId:UUID, deadlineUtc:UTC, payload:{...}`.
UUID canonical lower-case D; hashes lower-case hex64; int64 — canonical decimal
strings без `+`, leading zero и exponent (signed только для delays).
Bytes/positions/counters не превращаются в JavaScript Number.
Canonical payload: объекты сортируются по Unicode scalar key order, без whitespace,
строки JSON escaped, числа в командах только bounded int32; большие значения
строки. Array order сохраняется; grants перед hashing сортируются right/scope.

Major mismatch →426 с supported ranges до исполнения; unknown optional поля
minor игнорируются в data DTO. Security/manifest/portable UI fields — closed
schemas: неизвестные права/исполняемые поля отвергаются. v1.0 host не принимает
manifest minMinor>0. API version не версия программы по кварталам.

Планы и permissions нельзя «доказать» отрисованной кнопкой: та же проверка
исполняется в application service, включая вызов через peer или модуль.
Формальный reference формат portable UI — [PORTABLE-UI](PORTABLE-UI.md).


Реализованная часть: [основа3](STAGE3-FOUNDATION.md).


Service1.3: optional IDownloadWorkspace : IDownloads и DTO DownloadDraft/File/Entry/
Limits в DownloadWorkspace.cs. Получение metadata отделено от плана и enqueue.
UI1.4 предоставляет scoped доступ и picker. Подробности — STAGE4-TRANSFERS.md.


Alpha.16: встроенные site providers удалены; source interfaces остаются optional
контрактами без зарегистрированного adapter. DownloadRequest принимает Address
и не создаёт provider. WebAddress нормализует HTTP/HTTPS для закладок/браузера.


Alpha.18: Right.OpenExternalLink и host IExternalLinkContext; встроенного
браузера больше нет. Адрес проверяется и открывается системным launcher,
browser engine/объекты платформы не выдаются расширению.


## Физический медиакаталог — UI1.8/service1.5, alpha.19
`IMediaDirectoryContext : IDownloadExtensionContext` предоставляет optional
`IMediaDirectory? MediaDirectory`. minApiMinor8 обязателен для нового UI bridge.
ReadAsync(folder|null), CreateFolderAsync(name), DownloadTargetAsync(folder|null)
возвращают Result DTO; ОС handle и прямой файловый доступ не выдаются. Доступ
к чтению, созданию и destination проверяется отдельно (LibraryRead/media,
LibraryWrite/media, DownloadCreate/local). Методы связываются со Stopping токеном
поколения; UI обновляется через Post. [Семантика/лимиты](MEDIA-DIRECTORY.md).


## Локальный импорт — UI1.9/service1.6, alpha.20
`IMediaImportContext.Imports` — optional `ILocalMediaImport`,
`PickImportSourceAsync(ct)` открывает внутренний host picker и выдаёт ImportSource
с opaque Id (без source path). minApiMinor9. PreviewAsync(source,folder,name,ct)
возвращает immutable ImportPlan, digest, список видео и blockers. CommitAsync
проверяет plan/digest/source hashes и публикует только проверенную копию без
overwrite. ProgressAsync возвращает состояние/bytes/files. FileRead/import и
LibraryWrite/media обязательны для preview/commit; callbacks — Post и generation
cancellation. План/receipt живут в текущем host процессе; после restart нужен
новый preview, identical destination пропускается. Подробности/лимиты/открытые
границы: [LOCAL-IMPORT](LOCAL-IMPORT.md).


## Видеотека — UI1.10/service1.7, alpha.21
`ILibraryContext : IMediaImportContext` предоставляет optional `IVideoLibrary? Library`,
PickCoverAsync(id,version,ct), PickRelinkAsync(id,version,ct). minApiMinor10.
Library Read/Refresh/Cover требуют LibraryRead/media; Update/Relink — LibraryWrite/media;
PreviewOrganization — FilePlan/media; Commit/Resume — FileCommit/media. Host pickers
дополнительно требуют FileRead/import. Документы и устройства не получают их молча.

DTO LibraryVideo: UUID, revision, display path/filename/group, bytes/SHA/availability,
VideoMetadata и число доступных identical copies; LibrarySnapshot содержит groups,
operation history и scan status. Update отклоняет stale revision. Relink принимает
выбранный host source capability и требует identical hash. OrganizationPlan содержит
полный список relocation, digest, expiry и blockers; Commit/Resume проверяют данные.
V.MediaCover(key,alt) — host primitive для owned cover, не arbitrary file/URL.
Callbacks через Post/generation, IO offUI, cancellation scoped. Schema3 и точные
границы: [VIDEO-LIBRARY](VIDEO-LIBRARY.md).


### Этап6.1 — host-owned локальный просмотр
UI1.11 LocalPlayer принимает только UUID каталога, Playback/media+LibraryRead/media.
Native HWND/libVLC/path остаются у Windows host. Полный hash check при первом
открытии; bookmark UUID+hash в SQLite settings ownerplayback, schema3 прежняя.
Это первый host adapter, не полная реализация portable IPlayback будущего service API.
Детали и ограничения: [PLAYBACK](PLAYBACK.md).

### Service1.8 — прогресс просмотра
LibraryVideo.Progress — optional VideoProgress(PositionMs,DurationMs,Watched).
Хост читает все playback settings одним SQL запросом и присоединяет только записи
с совпадающим UUID/hash и допустимым диапазоном позиции. Изменение содержимого
не наследует старую отметку. Поля revision/metadata не меняются от каждого tick.
Изменение bookmark, выбор следующей и native track/subtitle operations остаются
host-owned адаптером media.video; новых arbitrary path/handle service ports нет.
