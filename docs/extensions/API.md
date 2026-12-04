# UI API1.15 / service API1.11

Источники истины: [Contracts](../../src/MediaHub.Extensibility/Contracts.cs),
[ViewNode](../../src/MediaHub.Extensibility/ViewNode.cs),
[typed ports](../../src/MediaHub.Application.Contracts/Ports.cs) и остальные
файлы Application.Contracts. В SDK они идут в api-source. Учебник: [GUIDE](GUIDE.md).
Документ относится к ПК; мобильная загрузка пакетов WIP.

## Регистрация

`IExtension.Register(IExtensionRegistrar)` получает staging builder. Вкладки,
страницы, navigation и actions публикуются одной регистрацией. Constructor и
Register короткие и чистые: без сети, записи и фоновых задач.

| Contribution | Поля |
|---|---|
| SectionContribution | Id,Title,Icon,Order; optional Sidebar factory |
| PageContribution | Id,SectionId,Title,Build(context); Layout Document/Workspace/Dialog |
| NavigationContribution | Id,SectionId,PageId,Title,Order |
| ActionContribution | Id,Slot,Title,Execute(context,args),IsAvailable,Style,Order |
| SourceContribution | Id=manifest.id, Create(managedScope)→ISourceProvider |

Все contribution IDs принадлежат `<manifest.id>:`. Target чужого раздела/страницы
требует dependency владельца. Source factory регистрируется один раз через
optional `ISourceExtensionRegistrar.AddSource` (UI1.15) с точным ID пакета.
Фабрика не выполняется во время Register. Для .mhsource хост создаёт адаптер.

Missing/disabled/cyclic dependency не активирует потребителя. Старт идёт в
dependency order, остановка — в обратном, самостоятельный requested intent
сохраняется. Фазы: Registered/Starting/Active/Stopping/Stopped/Faulted/RestartRequired.

Чужие navigation contributions появляются в custom sidebar Видео. Без sidebar
они доступны меню «Дополнения», без левого списка файлов в читалке. Action
появляется только в `V.Actions(slot,args)`. Slots: video.playback,
video.organization, video.download.plan, documents.read.

## Context

Базовый IExtensionContext: Compact/Search/Arguments; Navigate/Refresh/ShowDialog/
CloseDialog/Notify. Arguments — snapshot маршрута. Navigate не выдаёт доступа к
файлам. Refresh не сохраняет данные. Dialog остаётся внутри текущего окна.

| UI minor | Optional interface |
|---|---|
|1|Semantic content text roles|
|2|IScopedExtensionContext.Scope|
|3|ISourceExtensionContext.GetSource и Post|
|4|IDownloadExtensionContext.Downloads/CurrentPage/PickDownloadRootAsync|
|7|IExternalLinkContext.OpenExternal|
|8|IMediaDirectoryContext.MediaDirectory|
|9|IMediaImportContext.Imports/PickImportSourceAsync|
|10–11|Library/media workspace primitives; точная сигнатура в SDK|
|12|IPlaybackLibraryContext.SetWatchStateAsync|
|13|IDocumentContext.Documents/PickDocumentAsync и native reader|
|14|IPeerContext.Peers/PlayRemote|
|15|SourceContribution/ISourceExtensionRegistrar, IExtensionAssetContext.ReadAssetAsync|

Проверяйте interface и nullable port, а не номер приложения. Post выполняет UI
callback только для активного поколения. После stop старый context/scope/callback
отклоняется. GetSource требует SourceHttp:sourceId, активный source и dependency
его владельца, если consumer другой. Lease кэшируется на owner/generation/source.
Сеть дополнительно ограничена согласиями самого source.

## UI и assets

V.Column/Row/Grid/Frame/Text/Image/Button/Input/Select/Check/Progress/Rule и
ActionSlot создают штатные controls. Workspace/Catalog/MediaCard/Tree — модель
медиатеки; LocalPlayer/DocumentReader передают opaque UUID в native host.
Browser/WebBrowser сохранены бинарно и показывают сообщение об удалённом
браузере, не WebView. Ссылки открываются явно браузером системы.

Роли и tokens: [STYLE](../design/STYLE-GUIDE.md),
[typography](../../design-system/media-hub/typography.json). Нет своего
FontFamily/FontSize/hex/XAML/HTML. Styles: primary/secondary/flat/active. Поля имеют
подписи, icon controls — доступные имена, длинный текст — корректный перенос либо
доступное полное значение. Размеры берутся из актуального JSON, не старого макета.

Package asset: `V.Image("extension:key",alt,height)` либо
`IExtensionAssetContext.ReadAssetAsync(key,ct)`, только declared ресурс своего
владельца. Full inventory проверяется на boot, SHA файла — при чтении.
PNG/JPEG≤2МиБ/16Мп/16384; декодирование не увеличивает исходную ширину.

## Lifecycle и данные

IFeatureLifecycle.StartAsync(ICapabilityScope,ct)/StopAsync(ct).
IManagedCapabilityScope: Generation/IsCurrent/Stopping/State/RunAsync/Own.
State — JSON≤64КиБ на ключ одного owner, не SQLite connection. RunAsync
отслеживает/отменяет задачи, Own — IAsyncDisposable. Stop запрещает новые calls,
отменяет работу и ждёт drain≤10 секунд. Не отдавший ресурс trusted модуль требует
перезапуска; новая DLL не стартует вместо него в том же процессе.

Private checkpoint update/rollback≤4МиБ/256 ключей, только settings владельца,
transactional restore до Start. Общие библиотечные данные не откатываются.
Ошибка не стирает draft; cancellation после commit не означает rollback.

## Typed ports

Result<T>.Success проверяется всегда. Fault: Code/Message/Retryable/Field.
CancellationToken передаётся до транспорта/файлов. Right+scope — точный grant,
не wildcard. Manifest запрашивает, consent выдаёт. C# вне брокеров fully trusted.

| Порт | Семантика |
|---|---|
| ISourceProvider | SearchAsync/OptionsAsync: bounded Page/cursor/release ref |
| ISourceDetails | GetReleaseAsync: canonical details/options |
| ISourceLinks (service1.11) | LinksAsync: inert HTTP/HTTPS/magnet candidates, не запуск загрузки |
| IDownloadWorkspace | Prepare/Plan/Enqueue/Control/List/Limits; jobs принадлежат host |
| IMediaDirectory | Реальный Media root/папки/назначение, отдельно от системных Downloads |
| ILocalMediaImport | Select→preview→copy/SHA/commit; исходник сохраняется |
| IVideoLibrary | Catalog/metadata/availability/cover/relink/organization/recovery |
| IDocumentWorkspace | Import/read/search/bookmarks/position, immutable PDF revisions/heads |
| IPeerWorkspace | Directed trust, granted roots/files/jobs/sync/conflicts; phone acceptance WIP |

Точные DTO — DownloadWorkspace.cs, VideoLibrary.cs, DocumentWorkspace.cs,
PeerWorkspace.cs и другие файлы SDK. Не все архитектурные draft ports имеют
контекстный адаптер. Не заменяйте отсутствующий API прямым доступом к профилю.
Mutating commands: UUID, expectedVersion, plan/digest. Изменённый intent с тем же
UUID — conflict. После потери ответа нужен receipt. Права проверяются при commit.
Incomplete torrent не является ready видео.

## Script APIs

Source1.0: request(input)→{url}, host HTTPS GET, parse({request,response})→DTO JSON.
Portable1.1: reduce({state,event,fields,context})→{state,view,requests}. Нет CLR
objects/delegates, собственных socket/HTTP/filesystem APIs. Worker budgets,
typed output и guards обязательны. Форматы и пределы подробно в GUIDE.

Minor additions сохраняют старые interfaces; breaking change требует major.
Calendar assembly/product version не заменяет API compatibility.
История: [API до stage10](history/API-before-stage10.md).
