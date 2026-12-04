# Основа расширений Media Hub

Версия основы: **2026.4.9.24**, UI API **1.12**, .NET10, Avalonia12.1.6.
По последнему указанию пользователя30.11.2026 все прежние media.video.* объединены
в **media.video**. Медиатека, просмотр, организация, сайты и загрузки — внутренние
части этого расширения. Категории медиатеки строятся деревом из реальных подкаталогов Media.
Документы и чтение также объединены в media.documents; устройства — отдельный пакет.

Реализация: [контракты](../../src/MediaHub.Extensibility/Contracts.cs),
[модель представления](../../src/MediaHub.Extensibility/ViewNode.cs),
[реестр](../../src/MediaHub.Hosting/ExtensionRegistry.cs),
[загрузчик](../../src/MediaHub.Hosting/TrustedExtensionLoader.cs),
[единый entry Видео](../../src/Extensions/Video/Extension.cs),
[оболочка](../../src/MediaHub.Desktop/ShellWindow.cs).

## Быстрый запуск

Из корня проекта:

```powershell
python scripts/build_foundation.py
python scripts/test_foundation.py
python scripts/test_stage2.py
pwsh -File scripts/run_foundation.ps1
```

Сборка использует project-local SDK и NuGet cache; системный PATH не меняется.
Приложение: src/MediaHub.Desktop/bin/Release/net10.0/MediaHub.Desktop.exe.
F8 сохраняет render в snapshots текущего профиля (`%LOCALAPPDATA%/MediaHub`
или `--profile`). Крестик спрашивает о скрытии/выходе; выбор можно запомнить в Settings.

## Состав поставки

| Расширение | Что регистрирует |
| --- | --- |
| media.video | Раздел Видео; медиатека/фильмы/сериалы, сведения о видео, просмотр, организация, сайты/браузер, загрузки/очередь |
| media.documents | Раздел Документы, библиотека, чтение и версии |
| media.devices | Раздел Устройства, привязка/передача |

Это **три DLL с тремя manifest**. Desktop не имеет ProjectReference на них.
Сборщик создаёт явный extensions/catalog.json и удаляет только шесть известных
устаревших video/reader build-пакетов. Произвольные сторонние пакеты не очищаются.

В Video одна public Extension : IExtension, одна атомарная регистрация, один
OwnerId media.video и один переключатель. LibraryFeature/PlaybackFeature/
OrganizationFeature/SitesFeature/DownloadsFeature — internal классы в той же DLL,
с собственным состоянием, без manifest/dependencies/независимого отключения.
10страниц,4пункта внутренней навигации и4действия принадлежат media.video.
Все их IDs имеют вид media.video:library.home, media.video:playback.player,
media.video:sites.home, media.video:downloads.plan и media.video:organization.plan.
Старые IDs media.video.<feature>:<page> заменены во всех внутренних переходах.
Host сохраняет page route и arguments в SQLite профиле.
Action slots video.playback/video.organization/video.download.plan сохранены:
slot описывает возможность, а не пакет.

## Включение и существующие настройки

media.video управляет всеми видеофункциями вместе. Отключение убирает весь
раздел/10страниц/меню/действия, включение возвращает их одним пакетом.
Документы отключаются вместе с чтением. Устройства независимы; generic dependency API сохранён.
Существующий флаг media.video сохраняет значение. Старые флаги media.video.* и media.documents.reader
в extensions.json сохраняются без удаления, но не применяются: таких пакетов больше
нет. Если media.video отсутствует, действует прежнее default enabled=true.
Отключённый прежде отдельный плеер после объединения следует общему переключателю.
Повреждённые preferences по-прежнему не перезаписываются.

## Проверки и границы

31 foundation checks включают загрузку **одного** video пакета в отдельном каталоге
без старых DLL, единый namespace/owner, enable cycle, независимость Reader и
генератор стороннего раздела без изменения хоста.33 UI checks/304layout cases/
19routes/57PNG проверяют сохранённые страницы/действия и один Video toggle с
сохранением настройки; старые disabled child flags не блокируют единый пакет.
[Тесты](../../validation/foundation-tests.json),
[UI-проверки](../../validation/stage2-tests.json),
[Windows review](../../validation/video-consolidation-native-review.json).
История.9 до объединения: validation/history/video-before-consolidation-2026.4.9.9.zip.

AniLiberty предоставляет настоящие результаты поиска и карточки. Остальные
бизнес-службы пока недоступны; seeded данные и имитации операций удалены. SQLite
хранит настройки и scoped state, но не медиакаталог.
Общие storage/queue/transport остаются сервисами платформы, подключение typed
async lifecycle/scopes уже реализованы на этапе3: [PORTS](../architecture/PORTS.md),
[контракты](../../src/MediaHub.Application.Contracts/Ports.cs).
Текущий trusted .NET delegate API не sandbox. Android/static builtins и
[portable UI](../architecture/PORTABLE-UI.md) проверяются отдельно.

## Разработчикам

- [Создать расширение](GETTING-STARTED.md): генератор и минимальный пример.
- [API и правила](API.md): registration/context/views/actions/lifecycle.
- [Пакеты](PACKAGES.md): доверие, совместимость и каталог.
- [STYLE-GUIDE](../design/STYLE-GUIDE.md), [tokens](../../design-system/media-hub/typography.json).

Сторонние функциональные расширения по-прежнему поддерживаются контрактом.
Объединение встроенного Видео не разрешает чужой namespace и не требует
ослаблять проверки реестра. UI API1.2 добавляет IScopedExtensionContext, service API1.1 — IManagedCapabilityScope/IExtensionState. Старые1.0/1.1 views совместимы.


## Основа этапа3

[Жизненный цикл и профиль](../architecture/STAGE3-FOUNDATION.md) описывает Start/Stop,
отмену и ожидание задач, ограничения scope, поколения, карантин до перезапуска,
SQLite-профиль и штатный выход. Новое расширение с доступом к Scope должно указать
minApiMinor2. Runtime service API имеет независимую версию1.2.
Встроенный reader теперь internal ReaderFeature внутри Documents. Его маршруты:
media.documents:reader.page, action media.documents:reader.open. Общий slot documents.read
сохранён. Старого reader DLL/manifest/переключателя нет.


Service API1.2 добавляет optional ISourceDetails. UI API1.3 предоставляет
ISourceExtensionContext/GetSource/Post; встроенный Video требует minApiMinor3.
Scoped bridge разрешает только media.video/aniliberty и отменяет запросы при Stop.
[Точная семантика](../architecture/STAGE4-SOURCES.md).


Alpha.15: UI1.4/service1.3. DownloadsFeature использует host-owned очередь, Native
browser surface и scoped requests. Дополнения API1.4 и границы источников/загрузок
описаны в API.md и STAGE4-TRANSFERS. Создание/подтверждение плана не имитируется.


Alpha.16: свои сайты — URL-закладки, без кода и source packages. UI API1.5
добавляет V.WebBrowser; встроенный site adapter удалён. Исторический API source
раздел выше не описывает текущий runtime. См. архитектуру UNIVERSAL-SITES.md.


Alpha.17: Workspace layout1.6 позволяет браузеру заполнять доступную область,
без внешнего ScrollViewer. Native вкладки и omnibox создаёт хост; семантика
legacy Document страниц сохраняется. См. API.md и BROWSER-WORKSPACE.md.


Alpha.18 отменяет встроенный браузер: native/вкладки/WebView2 удалены. Новые
внешние ссылки через IExternalLinkContext1.7, сервисные rights1.4. Предыдущие
browser/workspace главы описывают историю; downloads и bookmarks сохранены.


## Физический медиакаталог — UI1.8/service1.5, alpha.19
`IMediaDirectoryContext : IDownloadExtensionContext` предоставляет optional
`IMediaDirectory? MediaDirectory`. minApiMinor8 обязателен для нового UI bridge.
ReadAsync(folder|null), CreateFolderAsync(name), DownloadTargetAsync(folder|null)
возвращают Result DTO; ОС handle и прямой файловый доступ не выдаются. Доступ
к чтению, созданию и destination проверяется отдельно (LibraryRead/media,
LibraryWrite/media, DownloadCreate/local). Методы связываются со Stopping токеном
поколения; UI обновляется через Post. [Семантика/лимиты](../architecture/MEDIA-DIRECTORY.md).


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
границы: [LOCAL-IMPORT](../architecture/LOCAL-IMPORT.md).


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
границы: [VIDEO-LIBRARY](../architecture/VIDEO-LIBRARY.md).


### UI1.11 — локальный просмотр
V.LocalPlayer(videoUuid) — host-owned корневой экран просмотра; minApiMinor11.
Нужны Playback/media и LibraryRead/media. Передаётся только UUID доступной записи
каталога, не путь/URL/handle. Lifecycle, native UI и private libVLC принадлежат хосту.
Это не реализация всего будущего IPlayback portable service; текущие service1.7
контракты не менялись. Подробности: ../architecture/PLAYBACK.md.


Актуальный интерфейс — принятый E в production alpha24. Sidebar расширения
виден только в его разделе, свойства встроены справа, формы открываются внутри
основного окна. Контракты и структура узлов: [UI API1.12](API.md).
