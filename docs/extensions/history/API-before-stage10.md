# Extension UI API 1.12

Источник истины: [Contracts.cs](../../src/MediaHub.Extensibility/Contracts.cs),
[ViewNode.cs](../../src/MediaHub.Extensibility/ViewNode.cs). Это начальная API1
для доверенных .NET расширений. Она не является стабильным публичным SDK релиза.
Breaking changes требуют нового major; версия приложения считается отдельно.

## Точки регистрации

| Вызов | Назначение |
| --- | --- |
| `AddSection` | Раздел в боковой панели: id/title/icon/order |
| `AddNavigation` | Пункт внутри раздела, ведущий на pageId |
| `AddPage` | Фабрика представления внутри раздела |
| `AddAction` | Функция в именованном slot, проверка доступности и обработчик |

Все contribution IDs имеют вид `<manifest.id>:<local-name>` и уникальны внутри
пакета. Чужой namespace и повтор ID отклоняются. Ссылка на раздел/страницу другого
пакета требует его ID в dependencies. Зависимости задаются ID, без version ranges
в текущей версии. Нет точного dependency-version resolver; это следующий слой.

Регистрация идёт в staging builder. Если Register или проверка регистрации
завершились исключением, вкладки и действия этого пакета не появляются частично.
Register должен быть чистым: не запускать потоки, сеть, native sessions, не писать
пользовательские файлы. Транзакционность реестра не отменяет внешние side effects
плохого доверенного кода. Constructor также должен быть лёгким.

## Зависимости и выключение

Пакет активен, когда requestedEnabled=true и все его зависимости активны.
Отсутствующие/выключенные/cyclic зависимости оставляют пакет неактивным с причиной;
цикл не приводит к бесконечной рекурсии. Порядок строк catalog не важен.
Страницы без активного раздела и навигация без существующей страницы не публикуются.
Home раздела выбирается по первому внутреннему пункту, затем по первой странице.

Отключение меняет реестр и навигацию, закрывает внутренний диалог и пересобирает
экран. Оно сохраняет самостоятельный выбор dependent modules. Настройки лежат
в `extensions.json` текущего профиля, записываются через temp+replace.
Повреждённый файл не перезаписывается молча. Основной профиль расположен в `%LOCALAPPDATA%/MediaHub`; `--profile` задаёт отдельный.
Синхронизация настроек между устройствами пока не подключена.

## Представления и контекст

`ViewNode` содержит ограниченные виды: Column/Row/Grid/Frame/Text/Image/Button,
Input/Select/Check/Progress/Rule/ActionSlot/Slider. Native renderer создаёт Avalonia
controls с общими tokens. Module не возвращает XAML/HTML или `Control`.
Код DLL использует delegates: это **не** сериализуемый untrusted JSON view protocol.

Text roles: body, muted, small, h1, h2, reading, error, status. Button styles: primary,
secondary, flat, active. Image поддерживает ключ host asset; демо-постеры из runtime удалены.
Свободные пути через ViewNode не поддерживаются.
Per-module asset catalogs и полноценные typed media refs ещё предстоят.

IExtensionContext:

- Compact/Search/Arguments: состояние текущего представления.
- Navigate: открыть зарегистрированную страницу, args копируются оболочкой.
- Refresh: пересобрать текущую страницу из состояния расширения.
- ShowDialog/CloseDialog: слой внутри основного окна, initial focus/Tab/Escape.
- Notify: краткий результат действия.

Context после отключения владельца отказывается выполнять команды. Arguments —
снимок навигации, не разрешение на filesystem/peer access. Встроенный source UI
передаёт source ID/opaque release ID/version; произвольные пути и URL не считаются
разрешением. Реальные файлы требуют typed ports с проверками.

Колбэки UI вызываются на dispatcher. Не блокируйте их IO/декодированием/hashing.
Управляемые scopes и Start/Stop описаны ниже; сетевой bridge — в разделе1.3.
Обычная ошибка Build страницы показывает сообщение в рабочей области; UI action
обёрнут в обработку исключений. Это не изоляция от native crash или собственного
необработанного потока доверенного DLL. Для обновления полностью закрыть процесс.

Application service API версионируется отдельно: [PORTS](../architecture/PORTS.md).
Portable JSON protocol: [PORTABLE-UI](../architecture/PORTABLE-UI.md).
Resize/textscale и внутренние меню принадлежат host renderer; модуль задаёт
semantic role, не raw Avalonia controls.

## Стиль и текстовые роли API1.1

Обязательное [руководство оформления](../design/STYLE-GUIDE.md).
Новые display/title/label/metric и canonical role names требуют minApiMinor1.
body/h1/h2/muted/small/reading/error/status API1.0 продолжают работать.
Шрифт/размер/lineHeight/цвет задаются host tokens, не DLL.


## Встроенный единый video пакет —alpha2026.4.9.10
media.video содержит внутренние Library/Playback/Organization/Sites/DownloadsFeature
классы. Это не пять загружаемых расширений. Все contribution IDs начинаются с
media.video:, например media.video:downloads.plan. Одна регистрация сохраняет
атомарность builder; UI контекст имеет OwnerId media.video. Сторонний пакет
может регистрировать собственные функции по общему API, namespace/dependencies
проверяются без исключений для встроенного Video. Текущий состав — в README.


## Scoped context и lifecycle —1.2

Новый код может использовать IScopedExtensionContext.Scope: IManagedCapabilityScope
с Generation, Stopping, State, Own и RunAsync. minApiMinor2 гарантирует этот контекст.
State изолирован именем расширения и хранит JSON в SQLite. Нет общего service locator,
OS paths или произвольного доступа к host settings. Максимум128 задач и128 ресурсов
в scope,256 операций в очереди профиля и64KiB на значение settings.

IFeatureLifecycle реализуется опционально на entry type. Register остаётся чистым;
StartAsync вызывается в worker thread топологически, StopAsync — в обратном порядке.
Scope.RunAsync учитывает работу для отмены/drain, Own освобождает ресурсы в обратном
порядке после drain. Обработчики UI контекста пересылаются в dispatcher и проверяют
поколение до и после постановки. Arguments/Search — снимок запроса.
Не сохранять старый контекст после Stop. После timeout/failure Stop повторное
включение запрещено до перезапуска процесса; принудительная выгрузка не обещается.
Старые синхронные расширения без lifecycle получают управляемый scope автоматически.
Более подробная семантика и пример — в STAGE3-FOUNDATION.

## Scoped source context —1.3

`ISourceExtensionContext : IScopedExtensionContext` добавляет:

- `ISourceProvider GetSource(string sourceId)` — получить разрешённый lease на UI dispatcher.
- `void Post(Action update)` — применить результат на UI dispatcher только для текущего поколения.

Укажите `minApiMinor: 3`, если bridge обязателен. Optional `ISourceDetails` принадлежит
service API1.2. Старые context1.0/1.1/1.2 не получили обязательных методов.
В alpha.16 встроенных source providers и SourceHttp grants нет: GetSource
отклоняется. Для обычного сайта используйте URL-закладку и WebBrowser1.5.
Декларация manifest сама не выдаёт сетевое право; общего service locator нет.
Другой source ID/модуль получает UnauthorizedAccessException.

Получите provider в обработчике UI, затем вызывайте его async методы с токеном
конкретного запроса. Broker связывает отмену со Scope.Stopping и учитывает операции
в RunAsync. После disable результаты отклоняются; provider освобождается host
после drain. Не вызывайте Dispose на заимствованном lease самостоятельно.
Обновляйте состояние через Post, дополнительно проверяя serial запроса: generation
защищает от отключённого модуля, serial — от старого ответа в том же поколении.
Не выполняйте поздний Navigate из completion: переходите в loading page заранее.
Исторический site adapter сохранён только в tests/MediaHub.Runtime.Tests/Fixtures.

В production нет тестового provider/seed/fallback. Исторические ответы используются только
в tests; в обычном host нет source factory. Новый provider/право требует явного host
broker и lifecycle-проверок; trusted .NET по-прежнему работает с правами процесса.


## Download context и native source surface —1.4
`IDownloadExtensionContext : ISourceExtensionContext` предоставляет optional
`IDownloadWorkspace? Downloads`, текущий `CurrentPage` и `PickDownloadRootAsync`.
В production профиль и служба готовы после запуска хоста; null нужен для hosts
без профиля, включая headless renderer. Укажите minApiMinor4 при обязательном
использовании. Служба очереди принадлежит хосту, scope владеет только запросами.
Отключение модуля не отменяет подтверждённые задания. Grants local выдаются только
встроенному Video; чужие модули не получают доступ по одному наличию Context.

PrepareAsync получает настоящие файлы без payload. PlanAsync связывает выбранные
ID/RootRef с digest/сроком; EnqueueAsync повторно проверяет представление и сохраняет
квитанцию. RootRef выдаётся внутренним picker по действию пользователя. Поллинг
ListAsync должен обновлять UI через Post только при изменениях и только на своей
странице; не пересоздавайте чужие native surfaces при обновлении очереди.
ControlAsync использует текущую Job.Version; conflict требует свежего снимка.
Пути, HTTP-клиент, metainfo bytes, engine state и SQLite handle в API не выдаются.

## История: универсальный браузер —1.5 (удалён в alpha.18)

Следующий абзац описывает alpha.16–.17, не текущее поведение API1.7.

`V.WebBrowser(url, candidate => ...)` — host-controlled native browser с адресной
строкой и обычной HTTP/HTTPS-навигацией. Укажите minApiMinor5; host проверяет
SourceBrowser/web. Candidate из браузера не разрешает запись: используйте
обычные Prepare/Plan/Enqueue. Legacy V.Browser1.4 сохранён как символ, встроенных
source grants для него нет. Portable JSON не получает HTML/JS/WebView.

Сайты сохраняйте как данные в Scope.State через Post/generation guard; не
требуйте код/manifest на каждую ссылку. [Пример](../../src/Extensions/Video/SitesFeature.cs),
[границы](../architecture/UNIVERSAL-SITES.md). Добавленный URL — закладка,
не универсальный парсер каталога. DownloadRequest теперь получает Address;
старые Release/OptionId возвращают unsupported, обязательные методы не изменены.


## История: рабочие области —1.6 (браузер удалён в alpha.18)

`PageContribution.Layout = PageLayout.Workspace` — optional init property;
прежний конструктор не изменён. minApiMinor6 обязателен при использовании.
Document остаётся default: внешний ScrollViewer, поля и обычная шапка.
Workspace получает ограниченную область Grid с растяжением, без outer scroll,
полей, общего поиска и subnavigation. Chrome компактный; оконные controls
остаются у хоста. Browser page возвращает напрямую V.WebBrowser.
Не задавайте высоту browser primitive и не вкладывайте его в текстовую колонку.
Host владеет12native tabs; модуль получает только download candidates.


## Внешние ссылки вместо встроенного браузера —1.7

`IExternalLinkContext.OpenExternal(string address)` запускает только HTTP/HTTPS
через Avalonia TopLevel.Launcher по явному действию пользователя. minApiMinor7.
Grant OpenExternalLink/web (service API1.4) выдаётся встроенному Video. URI
проверяется хостом повторно; file/data/javascript/userinfo отклоняются.
Сама запись закладки не обращается к сети.

Browser/WebBrowser/SourceBrowser и PageLayout поля остаются legacy символами
для бинарной совместимости, но браузерные primitive возвращают unsupported
представление, grants SourceBrowser не выдаются, native backend отсутствует.
Не используйте прежние browser примеры для новых расширений. Scoped downloads
и bookmarks state сохранены без изменения schema2.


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


## UI API1.12 — рабочие области и контекстная навигация

Alpha2026.4.9.24 добавляет необязательный `SectionContribution.Sidebar`. Фабрика
получает активный scoped context и возвращает ViewNode только для своего раздела.
Общий rail принадлежит хосту; sidebar200dip скрывается вне активного раздела.
Фабрика должна быть быстрой, без I/O; загрузку выполнять через scope/Post.
Не создавать собственное окно или боковую панель поверх другого модуля.

`PageContribution.Layout`: Document — обычная страница с прокруткой; Workspace —
занимает доступное тело; Dialog — маршрут во внутреннем modal поверх текущей
страницы. `Navigate` на Dialog сохраняет основную страницу; Refresh обновляет
содержимое диалога, `CurrentPage` указывает его маршрут, Arguments — снимок его
аргументов. Вложенный picker хоста возвращает форму-родителя. Отмена закрывает
modal; фон недоступен для ввода, окно программы остаётся одно.

Новые ViewKind для доверенного native API:

| Kind/свойство | Контракт |
| --- | --- |
| Workspace | Children: заголовок, каталог/empty state, свойства; заголовок: title затем действия. Arguments.summary — общий footer. Правая панель312/32dip принадлежит хосту. |
| Catalog | Children — MediaCard; перенос фиксированных карточек без растягивания. |
| MediaCard | Text — полное название; Value — разрешённый cover key; Click — выбор, Activate — двойной ЛКМ/Enter. Style=active — выбранная. Arguments.id — устойчивый ключ, caption/badge — подпись и явная отметка. |
| Tree | Children с Text=путь через /, Value=ключ, Click=выбор; Value родителя — выбранный ключ. Хост строит промежуточные ветви и сохраняет их раскрытие в сессии. |
| Icon | Имя поставляемой иконки для Button; Text остаётся доступным именем/tooltip при режиме icon. |
| Activate | Отдельное действие открытия MediaCard; одиночный выбор не запускает видео. |

Эти узлы не добавлены автоматически в portable JSON API: делегаты остаются
доверенным .NET-контрактом. Предыдущие числовые значения enum сохранены;
существующие Document-страницы и фабрики без Sidebar совместимы. Новым
возможностям нужен manifest minApiMinor12; media.video использует12.

Необязательный `IPlaybackLibraryContext.SetWatchStateAsync(UUID,version,watched,reset,ct)`
требует активного scope и прав Playback+LibraryWrite для media. UUID и версия
проверяются по текущему каталогу; чужой/устаревший материал получает conflict.
Без ранее определённой длительности возвращается unknown-duration. Хост берёт
текущий hash и bookmark сам: watched устанавливает конец/Completed; reset обнуляет
позицию и снимает отметку (передавайте watched=false). Обычное снятие watched без
reset сохраняет позицию. Путь/SQL/native handle расширению не передаётся.
Service API1.8 и schema3 не менялись.

Уточнение alpha2026.4.9.30: передавайте `Arguments.id`, уникальный в каталоге и
устойчивый при обновлении/выборе (media.video использует UUID LibraryVideo.Id).
Хост восстанавливает фокус и распознаёт двойной клик между пересозданными
карточками по этому ключу с системными временем/дистанцией двойного клика.
AutomationId имеет вид `media-card:<id>`. Для совместимости без id остаётся
ключ из Text/caption/Value; при изменении этих значений устойчивость не гарантируется.
Это необязательные arguments существующего API1.12, новый minor не требуется.

Linux-пути различают регистр; Windows-пути — нет. Расширение работает с UUID и
scoped сервисами, а не самостоятельно нормализует DisplayPath в lowercase.
Сравнение физических путей, проверка symlink/границ каталога и выбор libVLC
принадлежат хосту. Default Linux profile: `${XDG_DATA_HOME:-~/.local/share}/MediaHub`.
