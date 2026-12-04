# Как разработать расширение Media Hub

Это последовательный учебник для разработчика. Начните с небольшого рабочего
модуля, затем добавляйте нужные функции. Исходники основного приложения менять
не требуется. Документ описывает SDK UI1.15, service1.11, .NET10 и установку на ПК.
Android и подключение телефонов сейчас WIP; поддержка Android этими пакетами
не подтверждается. Версия SDK, приложения, расширения и API — разные числа.

## 1. Что можно сделать

Расширение может добавить раздел программы, страницу внутри существующего
раздела, команду к видео/документу, собственный инструмент или источник данных.
Встроенные `media.video`, `media.documents` и `media.devices` — такие же логические
модули, но поставляются вместе с приложением. `media.*` зарезервировано: своему
расширению дайте ID вроде `org.author.notes`.

«Видео» остаётся единым расширением: медиатека, импорт, организация, плеер,
торрент/magnet, очередь и сохранённые ссылки — его функции. Фильмы и сериалы
не являются отдельными разделами; дерево строится из подкаталогов `Media`.
«Документы» включает чтение. Не создавайте отдельный плеер или читалку только
ради команды: используйте существующие API и места в меню.

Любой обычный сайт пользователь добавляет ссылкой в «Видео». Для закладки
программирование и пакет источника не нужны. Встроенного браузера нет: внешние
ссылки открываются системным браузером. Пример Internet Archive в SDK — отдельный
необязательный адаптер; приложение не зависит от этого сайта.

## 2. Выберите подходящий формат

| Задача | Формат | Код | Доступ |
|---|---|---|---|
| Новый инструмент с доступом к медиатеке, документам, очереди и typed API | `.mhfeature`, `kind: trusted-feature` | C#/.NET10 | Полные права процесса после явного доверия; API хоста дополнительно проверяет разрешения |
| Каталог: поиск, карточки, ссылки на загрузку | `.mhsource`, `kind: source` | JavaScript + JSON | Только согласованные HTTPS домены через брокер, private cache; без CLR и своего HTTP клиента |
| Небольшой инструмент с полями, сохранённым состоянием и ссылками | `.mhfeature`, `kind: portable-feature` | Чистый JavaScript reducer + JSON view | Ограниченный UI/state, сообщения и внешняя ссылка после нажатия кнопки |

Переносимый модуль первой редакции не получает все C# сервисы. В частности,
произвольные файловые операции, управление загрузками и SQL через reducer
недоступны. Если они нужны, выбирайте доверенный C# путь либо предложите
конкретное расширение typed API. Не обходите ограничение через XAML/HTML/shell.

ALC изолирует загрузку версий .NET, но не права кода. Разрешение `FileRead`
ограничивает вызовы брокера хоста; злонамеренная доверенная DLL может сама вызвать
`System.IO`. Устанавливать такую DLL можно только с доверием её точному SHA-256.
Скрипты исполняются в отдельном служебном процессе с Jint и лимитами; это не
обещание полноценной защиты ОС от эксплуатации самого интерпретатора.

## 3. Что подготовить

Для всех путей нужны Media Hub для Windows/Linux, SDK этой версии и Python3.11+.
Для C# нужен .NET10 SDK. В основном репозитории уже есть локальный SDK:
`dev-tools/dotnet/dotnet.exe`. Установка SDK в системный PATH необязательна.

Распакуйте SDK в отдельную папку, например `C:/work/MediaHub-SDK`, и проверьте:

```text
MediaHub-SDK/
  mediahub_extension.py
  sdk.json
  GUIDE.md
  AI-GUIDE.md
  AGENTS.md
  LICENSE
  lib/
    MediaHub.Extensibility.dll
    MediaHub.Application.Contracts.dll
  templates/
  api-source/
```

`sdk.json` содержит версии UI/service API и SHA-256 контрактов. SDK не содержит
профиля, загрузок, ключей устройств и пользовательских файлов. Не копируйте
свои настройки или чужую папку программы в расширение.

Разработчица хоста может собрать SDK из уже собранного приложения:

```powershell
python tools/extension-sdk/mediahub_extension.py export-sdk --app src/MediaHub.Desktop/bin/Debug/net10.0 --output artifacts/MediaHub-SDK
```

Выходная папка должна быть новой. Для работы стороннего автора достаточно
готового SDK; доступ к основному репозиторию не требуется.

## 4. Первый C# модуль: заметка с сохранением

Команды выполняются из папки SDK. Путь вывода — отдельный проект, не каталог
внутри исходников Media Hub:

```powershell
python mediahub_extension.py new --kind feature --id org.author.notes --name "Мои заметки" --output C:/work/my-notes --sdk C:/work/MediaHub-SDK --version 2026.4.10.1
```

Генератор откажется перезаписывать существующую папку. Он создаст `Extension.cs`,
проект `.csproj`, `manifest.json`, лицензию, README и инструкции агенту. Он не
изменяет `MediaHub.slnx`, каталог встроенных модулей или код хоста.

Соберите проект:

```powershell
dotnet build C:/work/my-notes/MediaHub.Extension.OrgAuthorNotes.csproj -c Release
```

В нашем рабочем пространстве вместо `dotnet` можно указать полный путь к
`dev-tools/dotnet/dotnet.exe`. На Linux команда такая же с соответствующими путями.
Если SDK перемещён, передайте `-p:MediaHubSdkDir=/new/path/MediaHub-SDK`.
`MediaHubSdkDir` — путь к SDK с подпапкой `lib`, а не к `lib` напрямую.

Готовый шаблон действительно сохраняет заметку в private state. Пользователь
вводит текст, нажимает «Сохранить», закрывает приложение и получает тот же текст
после открытия. «Отменить изменения» возвращает последнее сохранённое значение.
Сеть, свои окна, файлы и разрешения этому примеру не нужны.

Упакуйте сборку:

```powershell
python mediahub_extension.py pack --project C:/work/my-notes --output C:/work/my-notes-2026.4.10.1.mhfeature --include-source
```

Сборщик по умолчанию берёт `bin/Release/net10.0`. Для другого каталога используйте
`--build-output`. Две DLL общих контрактов не включаются в пакет: их предоставляет
хост. Зависимости вашего модуля включаются; их лицензии положите в `licenses/*.txt`.
Флаг `--include-source` добавляет исходники примера для воспроизводимости. При
распространении соблюдайте GPL и лицензии зависимостей; поле manifest не заменяет
полных текстов и соответствующих исходников.

## 5. Проверьте и установите

Проверка хостом не исполняет constructor, Register, Start и JavaScript:

```powershell
python mediahub_extension.py inspect --app C:/apps/MediaHub --package C:/work/my-notes-2026.4.10.1.mhfeature --report C:/work/inspect-notes.json
```

В отчёте должны быть `passed: true`, manifest, число файлов и точный SHA-256
архива. Проверяется текущая версия приложения; проверка старым SDK сама по себе
не доказывает совместимость с другим хостом.

В приложении:

1. Откройте **Модули → Установить из файла**.
2. Внутренним выбором файлов откройте `.mhfeature` или `.mhsource`.
3. Нажмите «Проверить пакет». Прочитайте тип, автора, версию, SHA и доступ.
4. Для C# подтвердите доверие точному пакету. Выбор разрешений API не делает DLL
   изолированной. Для скрипта выберите доступные домены и сервисы.
5. Подготовьте установку. Полностью завершите Media Hub и запустите снова.
6. Откройте новый раздел, сохраните заметку, закройте и откройте программу:
   проверьте результат, а не только наличие кнопки.

До перезапуска пакет находится на диске, но его новая версия не исполняется.
Скрытие в трей не является перезапуском. Для выхода используйте выбранное
действие крестика или меню значка в трее.

Для автоматизации разработки есть офлайн CLI. Приложение с этим профилем должно
быть полностью закрыто. Профиль указывается явно, чтобы случайно не изменить
повседневную библиотеку:

```powershell
& C:/apps/MediaHub/MediaHub.Desktop.exe --extensions install --profile C:/work/notes-qa-profile --package C:/work/my-notes-2026.4.10.1.mhfeature --accept-sha256 ТОЧНЫЙ_SHA_ИЗ_ОТЧЁТА --trust-dotnet --report C:/work/install-notes.json
& C:/apps/MediaHub/MediaHub.Desktop.exe --profile C:/work/notes-qa-profile --media-root C:/work/notes-qa-media
```

`ТОЧНЫЙ_SHA_ИЗ_ОТЧЁТА` замените на64 шестнадцатеричных символа. `--grant Right:scope`
и `--domain example.org` добавляются отдельно для каждого согласованного права.
По умолчанию CLI не выдаёт их все. Для источника не передавайте `--trust-dotnet`.
GUI приложение Windows может не печатать текст в терминал: проверяйте JSON
`--report` и код завершения. Python inspect ждёт процесс и выводит этот отчёт.

## 6. Manifest без загадок

Пример C#:

```json
{
  "formatVersion": 1,
  "id": "org.author.notes",
  "name": "Мои заметки",
  "description": "Личные заметки внутри Media Hub",
  "publisher": "Имя автора",
  "version": "2026.4.10.1",
  "kind": "trusted-feature",
  "trust": "trusted-dotnet",
  "apiMajor": 1,
  "minApiMinor": 3,
  "serviceApiMajor": 1,
  "minServiceApiMinor": 1,
  "assembly": "MediaHub.Extension.OrgAuthorNotes.dll",
  "entryType": "GeneratedExtension.Extension",
  "dependencies": [],
  "platforms": ["windows", "linux"],
  "license": "GPL-3.0-only",
  "permissions": { "host": [], "networkDomains": [], "storage": "module-private" }
}
```

| Поле | Что означает |
|---|---|
| `formatVersion` | Версия формата пакета, сейчас1 |
| `id` | Постоянный lowercase ID. Изменение создаёт другое расширение и другое хранилище |
| `name`, `description`, `publisher` | Название, описание и самодекларация автора; поле автора не цифровая подпись |
| `version` | Версия расширения, не API и не номер хоста |
| `kind`, `trust` | Формат исполнения: C# либо ограниченный script |
| `apiMajor`, `minApiMinor` | Для C#: требуемый UI API; major должен совпадать, minor хоста должен быть не меньше |
| `api: {major,minMinor}` | Для скриптов вместо flat UI API: source1.0, portable1.0/1.1 |
| `serviceApiMajor`, `minServiceApiMinor` | Независимая совместимость typed сервисов |
| `assembly`, `entryType` | Для C#: имя DLL в корне и полное имя public класса с constructor без аргументов |
| `entry` | Для script: относительный путь к JS, обычно main.js; без assembly/entryType |
| `dependencies` | Постоянные IDs модулей, которые должны быть доступны |
| `dependencyVersions` | Необязательные числовые границы версии зависимости |
| `platforms` | Реально поддерживаемые платформы. Объявление не заменяет проверки |
| `license` | Поддерживаемый SPDX ID; полный LICENSE обязателен |
| `permissions.host` | Запрашиваемые права брокеров в виде `{right,scope}` |
| `permissions.networkDomains` | Только точные ASCII/IDNA имена HTTPS доменов source; без `*`, портов и IP |
| `permissions.storage` | Только `module-private` |
| `section` | Для script: чужой раздел, если нужен; его владелец входит в dependencies |
| `assets` | Карта `ключ → относительный PNG/JPEG`; файл должен входить в inventory |
| `icon` | Иконка раздела из общей системы, например books, movie, devices |
| `capabilities` | Для source: search, release, download-options |

Границы зависимости выглядят так:

```json
"dependencies": ["media.video"],
"dependencyVersions": {
  "media.video": { "minimum": "2026.4.10.1", "maximumExclusive": "2027.1" }
}
```

Сравнение числовое через .NET Version, без wildcard и выражений SemVer.
Недостающая/несовместимая зависимость не даёт запускать её потребителя.
Не требуйте точного номера хоста, если достаточно минимальной версии API.

Календарные версии рабочего пространства: релиз `год.квартал`, бета
`год.квартал.неделя`, альфа `год.квартал.неделя.порядковый_номер`. Неделя квартала:
`1 + floor((день квартала − 1)/7)`. Например04.12.2026 — квартал4, неделя10.
Счётчик расширения ведётся отдельно. При исправлении опубликованного пакета
увеличивайте версию и создавайте новый архив; не подменяйте старый незаметно.

## 7. Раздел, страница, пункт меню и действие

Это разные сущности:

| Вызов | Для чего |
|---|---|
| `AddSection` | Новая вкладка приложения в основном боковом ряду |
| `AddPage` | Представление, которое можно открыть по ID |
| `AddNavigation` | Видимый путь к странице внутри раздела |
| `AddAction` | Команда в месте, которое другой модуль предоставил через V.Actions |
| `ISourceExtensionRegistrar.AddSource` | Фабрика typed источника; UI API1.15 |

Все contribution IDs имеют вид `org.author.notes:home` и принадлежат своему
manifest ID. Они уникальны. `SectionId` может принадлежать dependency; присваивать
чужие IDs своим страницам/действиям нельзя. `Navigate` получает ID и строки
аргументов, но доступ к файлу всё равно проверяет соответствующий typed сервис.

Для инструмента внутри «Видео»:

```powershell
python mediahub_extension.py new --kind feature --id org.author.video-notes --name "Заметки к видео" --parent media.video:section --output C:/work/video-notes --sdk C:/work/MediaHub-SDK
```

Генератор не создаёт новую основную вкладку, добавляет dependency и внутреннюю
страницу. В «Видео» чужие navigation contributions появляются в панели раздела.
У раздела без своей левой панели дополнительные страницы доступны компактным
меню «Дополнения» в содержимом. Это не добавляет список файлов слева в читалку.
Если расширить действие над текущим объектом проще, используйте action slot.

Пример команды для уже открытого документа:

```csharp
registrar.AddAction(new(
    "org.author.notes:remember",
    "documents.read",
    "Добавить заметку",
    (context, args) => context.ShowDialog("Заметка", V.Column(
        V.Text(args.GetValueOrDefault("title", "Документ"), "title"),
        V.Button("Закрыть", context.CloseDialog)))));
```

У команды свой ID, а slot принадлежит месту интеграции. Существующие slots:
`video.playback`, `video.organization`, `video.download.plan`, `documents.read`.
Страница с `PageLayout.Dialog` открывается внутри оболочки. Самостоятельный
Avalonia Window, собственная верхняя панель и второй файловый список не нужны.

## 8. Жизненный цикл и состояние C#

`Register` описывает UI. Constructor и Register должны быть короткими и чистыми:
без сети, записи данных, запуска потоков и native сессий. До согласия на установку
хост их не вызывает; после согласия это всё равно код с полными правами процесса.

Для работы реализуйте `IFeatureLifecycle`:

1. `StartAsync` получает scope текущего поколения. Загрузите private state,
   подпишитесь на нужные события и зарегистрируйте работу.
2. `scope.RunAsync` отслеживает задачу и отменяет её при остановке.
3. `scope.Own` принимает `IAsyncDisposable` ресурс, который надо освободить.
4. `scope.State` хранит JSON именно этого расширения. Один ключ до64КиБ.
5. `StopAsync` завершает свои подписки/ресурсы и учитывает cancellation.
6. После остановки старый scope, callback и UI context недействительны.

Не вызывайте UI из фоновой задачи напрямую. В `ISourceExtensionContext` есть
`Post(Action)`: callback попадёт на UI dispatcher только для активного поколения.
Получите значения полей до await, покажите ход операции, обработайте ошибку и
сохраните черновик. Отмена после commit не означает отмену уже сохранённых данных.

Состояние «моя заметка» принадлежит модулю. Общие документы, позиции просмотра,
загрузки и медиаданные принадлежат сервисам хоста. Не делайте свою копию SQL
таблиц программы и не открывайте `profile.db` через System.IO/SQLite.

Нормальная остановка ограничена10 секундами. Если доверенный модуль не отдаёт
ресурс, он получает restart-required. Хост не запускает вместо него новую DLL
в том же процессе. ALC unload не считается доказательством остановки потоков.

## 9. Доступ к сервисам

Context предоставляет optional интерфейсы. Проверяйте `context is ...`, nullable
сервис и `Result<T>.Success`. Отказ — обычное состояние, а не повод обходить API.

| Интерфейс | Возможности |
|---|---|
| `IScopedExtensionContext` | Текущий managed scope, State, RunAsync, Own |
| `ISourceExtensionContext` | GetSource(sourceId), безопасный Post |
| `IDownloadExtensionContext` | Downloads, CurrentPage, выбор корня загрузок |
| `IMediaDirectoryContext` | Управляемый медиакаталог и дерево реальных папок |
| `IMediaImportContext` | Выбор источника и copy-only импорт с preview/commit |
| `ILibraryContext` | Каталог, метаданные, обложка, relink, безопасная организация |
| `IPlaybackLibraryContext` | Версионируемая отметка просмотра |
| `IDocumentContext` | Библиотека/позиции/закладки/PDF операции и выбор документа |
| `IPeerContext` | Scoped peer API; телефонная квалификация WIP |
| `IExternalLinkContext` | HTTP/HTTPS в браузере системы после действия пользователя |
| `IExtensionAssetContext` | ReadAssetAsync(key), только объявленные ресурсы своего пакета |

Полные сигнатуры: [UI API](API.md), исходники контрактов в SDK `api-source`.
В C# доступ к property сервиса сам по себе не выдаёт право. Оно проверяется при
операции. Например, для библиотеки нужны соответствующие `LibraryRead:media`
и/или `LibraryWrite:media`; для создания загрузок — `DownloadCreate:local`.

Пример проверки результата:

```csharp
if (context is ILibraryContext ui && ui.Library is { } library) {
    _ = ui.Scope.RunAsync(async cancellation => {
        var result = await library.ReadAsync(cancellation);
        ui.Post(() => context.Notify(result.Success
            ? $"В медиатеке: {result.Value!.Videos.Count}"
            : result.Error!.Message));
    });
}
```

Объявите в manifest:

```json
"permissions": {
  "host": [{ "right": "LibraryRead", "scope": "media" }],
  "networkDomains": [],
  "storage": "module-private"
}
```

Пользователь вправе не выдать это право. В таком случае покажите понятное
объяснение и сохраните остальные функции. Не подключайте недоступный сервис
через reflection, прямые пути к профилю или новый HttpClient «для удобства».

Команды записи используют UUID и expectedVersion. Preview плана не запускает
операцию. При подтверждении передайте тот же plan/digest и command UUID.
После неопределённого сетевого ответа сначала запросите receipt; новый UUID
может создать повтор. Не передавайте OS path/URL/handle плеера вместо opaque ID.

## 10. Источник данных на JavaScript

Создайте отдельный source:

```powershell
python mediahub_extension.py new --kind source --id org.author.archive --name "Открытый архив" --output C:/work/archive-source
python mediahub_extension.py pack --project C:/work/archive-source --output C:/work/archive-source.mhsource --include-source
```

Сборка .NET ему не требуется. Шаблон использует публичный JSON API Internet
Archive; замените код/домены своим адаптером. Обычная ссылка на сайт всё равно
добавляется без адаптера. Просматривайте права перед установкой каждого пакета.

Source manifest указывает `trust: script`, `kind: source`,
`api: {major:1,minMinor:0}`, `entry: main.js`, `section: media.video:section`,
dependency `media.video`, `SourceHttp` со своим ID и точные networkDomains.
Пример генерирует этот manifest полностью.

Скрипт содержит две чистые функции:

```javascript
function request(input) {
    return { url: "https://example.org/api/search?q=" + encodeURIComponent(input.text) };
}
function parse(input) {
    const data = JSON.parse(input.response.body);
    return { items: data.items.map(x => ({ id: String(x.id), title: String(x.title) })), cursor: null };
}
```

`example.org` здесь только поясняет форму контракта; готовый сетевой пример
лежит в `templates/source.js`. Не ожидайте от example.org поискового API.

| request input | Смысл |
|---|---|
| `operation` | `search` или `release` |
| `text`, `cursor`, `limit` | Поисковый запрос, непрозрачный cursor,1–50 результатов |
| `release` | Для карточки: sourceId/externalId/version, все IDs строки |
| `cache` | Private JSON кэш предыдущего вызова, до64КиБ |

`request` возвращает только `{url}`. Код не получает объект .NET HttpClient,
файлы, cookies, credentials и callback хоста. Брокер делает GET вне интерпретатора,
проверяет согласие, точный домен, каждый redirect и фактический IP, затем передаёт
в `parse` объект `{request, response}`. В `response`: status/body/contentType/
version/url. JSON скриптов использует camelCase.

Поиск возвращает `items[]` с `id`, `title`, необязательными `description`, `version`
и `cursor` либо null. Без version хост использует хеш сетевого ответа. Не
превращайте64-битные IDs в JS Number: оставляйте строки.

Карточка возвращает `title`, необязательные `description`, `year`, `episodes`,
`options` и `links`. Эпизод: `{id, number, title}`. Option:
`{id,label,bytes:"123456",fileIds:["opaque-file"]}`. `bytes` — десятичная строка
без плюса, пробелов и ведущих нулей, либо null. Links:
`{id,label,address}` с HTTP/HTTPS или magnet. Они только кандидаты: пользователь
открывает ссылку либо выбирает файлы существующим Video download flow. Скрипт
не запускает торрент и не записывает произвольный файл.

Необязательное `cache` в результате parse заменяет private кэш, максимум64 ключа,
64КиБ. Это кэш данных, не место для паролей. Ошибки сети, отмена, отсутствующее
разрешение и изменение данных должны оставлять пригодный предыдущий экран.

Лимиты source:4 параллельных HTTP запроса на активный источник,30 секунд,
16МиБ UTF-8 body,5 redirects; только HTTPS443 и точные домены. Loopback, LAN,
link-local, metadata, reserved/transition адреса запрещены. Нет proxy/cookie
jar/общего профиля браузера, URL с user info, произвольных headers и POST.
Script invocation:2 секунды,1 млн statements,32МиБ учётной памяти, recursion64,
ограниченный regex; parent process также контролирует время/heap и завершает
неотвечающий worker. Большой валидный HTTP ответ всё равно может превысить
лимит JSON/парсинга; обработайте typed failure, не обещайте неограниченный каталог.

## 11. Переносимый инструмент

```powershell
python mediahub_extension.py new --kind portable --id org.author.quick-notes --name "Быстрые заметки" --output C:/work/quick-notes
python mediahub_extension.py pack --project C:/work/quick-notes --output C:/work/quick-notes.mhfeature --include-source
```

`main.js` экспортирует `reduce(input)`. Вход: `state`, `event`, `fields`, `context`.
Начальное событие — `{type:"init"}`. Пользовательское событие содержит type,
nodeId/eventId/value/requestId/viewVersion. `fields` — последние полные значения
изменённых полей: используйте их при быстрой печати и последующем Save. `context`
содержит compact/search. Никаких объектов ОС и .NET в JSON нет.

Результат:

```json
{
  "state": { "saved": "Моя заметка" },
  "view": {
    "apiMajor": 1,
    "apiMinor": 1,
    "root": { "kind": "text", "id": "saved", "text": "Моя заметка", "role": "body" }
  },
  "requests": []
}
```

При пользовательском событии новый state сохраняется в private storage только
после проверки результата. Начальный render не выполняет запросы и записи.
Полный шаблон показывает draft/save/cancel. Изменения ввода объединяются с
небольшой задержкой; устаревшая генерация/версия view не может выполнить callback.

Узлы: column,row,grid,frame,text,image,button,input,select,check,progress,rule.
У каждого уникальный id. Интерактивным узлам нужны подпись и event с namespace
модуля. `check.value` — строка `true`/`false`; `select.value` входит в options.
Image.value — ключ assets, не путь и не URL; текст image — доступное описание.
Styles: primary/secondary/flat/active. Полный протокол: [Portable UI](../architecture/PORTABLE-UI.md).

Запросы первой редакции: `{id,kind:"notify",text}` и
`{id,kind:"openExternal",address}`. Только после click; внешняя ссылка требует
`OpenExternalLink:web` и обычного HTTP/HTTPS. Init/change не могут открывать
вкладки или показывать произвольные сообщения. Максимум8 запросов результата.
Нет fetch, CLR, shell, собственного DOM, HTML/XAML, eval выражений в JSON view.

Лимиты: state64КиБ, view256КиБ/1024узла/16уровней, строки8192 UTF-8 байта,
options64, до8 объявленных изображений на странице. Reducer200мс/100тыс.
statements/32МиБ/recursion64; общий child process имеет дополнительный deadline.
Ошибка оставляет предыдущую страницу и объяснение, а не частично построенный UI.

## 12. Оформление без собственных шрифтов и цветов

Возвращайте `V.Text(text, role)` в C# или `role` в JSON. Хост применяет E.1,
локальные шрифты, темы, focus и размеры управления. Не задавайте FontFamily,
FontSize, CSS, XAML и свои hex в расширении. Не создавайте вторую верхнюю панель.

| Роль | Когда использовать |
|---|---|
| page / h1 | Один заголовок страницы |
| section / h2 | Название группы |
| display, title | Название содержимого/материала |
| body | Основной текст |
| supporting / muted | Короткое пояснение |
| caption / small | Вторичные метаданные |
| label, input, control | Подпись, ввод, управление; обычно выбирает готовый компонент |
| reading | Длительное чтение |
| status, error | Результат и понятная ошибка |
| metric | Числовая информация |

Числа берите из `typography.json`, а не переписывайте из старых макетов.
Кнопки должны содержать действие; у icon-only элементов нужны доступные имена.
Ввод имеет видимую подпись. Длинные названия/пути должны переноситься либо
получать ellipsis с доступным полным текстом. Не ставьте надпись кнопки вручную
выше/ниже центра; используйте штатный control.

Ресурс изображения объявляется так:

```json
"assets": { "cover": "assets/cover.png" }
```

В C#: `V.Image("extension:cover", "Описание изображения", 180)`; в portable:
`{"kind":"image","id":"cover","value":"cover","text":"Описание"}`.
PNG/JPEG до2МиБ, до16 млн пикселей и16384 по каждой стороне; SHA проверяется при
чтении. Это ресурсы пакета, а не обложки пользовательской медиатеки: для обложек
есть свой library API с opaque ключами.

## 13. Обновление, отключение, откат

Чтобы обновить модуль, сохраните ID, увеличьте version, пересоберите и упакуйте
новый файл. Пользователь выбирает его тем же действием установки. Перед
переключением показываются новые права; отказ оставляет прежний пакет.
Даже одинаковый version с другими байтами имеет другой SHA и требует нового
согласия. Не выдавайте это за подпись автора.

Код сохраняется в immutable каталоге версии. Загруженная DLL не перезаписывается.
При обновлении lifecycle модуля/потребителей останавливается; личное состояние
получает checkpoint. Новая версия применяется при следующем запуске. Ошибка до
переключения оставляет старую версию; неудачный запуск откатывается/карантинируется
через boot journal. Остальные разделы остаются доступны.

Откат возвращает предыдущий пакет, его согласия и private config после
перезапуска. Он не откатывает общие медиафайлы, документы или задания загрузки.
Не меняйте формат общих данных из модуля. Private JSON делайте совместимым:
добавляйте необязательные поля, сохраняйте неизвестные данные, заранее описывайте
миграцию. Сначала сохраняйте отдельную копию пользовательского содержимого.

Отключение убирает страницы/действия, отменяет scoped work и сохраняет данные.
У отключённого установленного пакета constructor/Register не исполняются на
следующем старте. Повторное включение может потребовать перезапуск, если его код
ещё не загружался. «Убрать» исключает пакет из активного индекса, сохраняя личное
состояние и архивы для восстановления. Ограничения/хранение: [PACKAGES](PACKAGES.md).

Офлайн команды для отдельного профиля:

```powershell
& C:/apps/MediaHub/MediaHub.Desktop.exe --extensions list --profile C:/work/notes-qa-profile --report C:/work/list.json
& C:/apps/MediaHub/MediaHub.Desktop.exe --extensions disable --id org.author.notes --profile C:/work/notes-qa-profile --report C:/work/disable.json
& C:/apps/MediaHub/MediaHub.Desktop.exe --extensions rollback --id org.author.notes --profile C:/work/notes-qa-profile --report C:/work/rollback.json
```

Также есть enable/remove. Ни одна команда не удаляет вашу Media/Documents.
Восьмая сохранённая версия — предел хранения одного модуля; инструкция очистки
неиспользуемых code versions выполняется при закрытом приложении, с сохранением
selected/previous и state. Не удаляйте весь профиль ради переустановки.

## 14. Как проверять свой модуль

Выберите сценарии до запуска. В Media Hub максимум100 самостоятельных сценариев
и100 исполнений **на каждый этап**, с вариантами и повторами; это потолок, не цель.
Старую историю не сбрасывайте. Для небольшого расширения достаточно нескольких
сценариев с результатом; сотня кликов не доказывает качество.

Минимальный пример приёмки заметки:

1. Новый отдельный профиль → inspect/install/restart → раздел появился.
2. Ввести кириллицу и длинный текст → Save → закрыть/открыть → текст совпадает.
3. Изменить и Cancel → сохранённое значение вернулось, данные в профиле верны.
4. Отключить → UI/задачи недоступны, старый callback не пишет; включить/открыть.
5. Обновить с сохранённым содержимым → проверить новую версию; откатить → вернуть
   прежнюю версию и private state, не затронув документы/видео.

Если затронут источник, добавьте отказ без домена, сетевой обрыв/отмену,
пагинацию реальных результатов и ссылку, доходящую до настоящего download plan.
Синтетический HTTP handler полезен для ошибки, но не заменяет реальную сеть.
Если затронут typed write — проверьте stale version, повтор command UUID и отказ
без grant. Используйте собственные небольшие файлы, не пользовательскую коллекцию.

В завершающем UI пакете обязательно откройте актуальную нативную сборку и
оцените окно: обычный/компактный размер, две темы для общих цветов, подписи,
переносы, центрирование кнопок/checkbox, scrollbar, состояния меню/диалога,
Tab/Escape/возврат фокуса. Screenshot без выполненной операции не PASS.
Headless дерево не заменяет визуальную оценку, а успешная компиляция не означает
проверку Linux, Android, screen reader или всех кодеков.

Для каждого результата сохраните: ID, цель, версия/SHA, среда, предусловия,
шаги до результата, ожидание/факт, статус, readback и нужные оригинальные снимки.
При прерывании пишите interrupted; при отсутствии среды — not checked.
Обнаруженную проблему исправьте и повторите затронутый сценарий с тем же ID,
сохранив FAIL и расход бюджета. Не запускайте весь старый CI после каждой правки.

## 15. Если что-то не работает

| Ситуация | Что проверить |
|---|---|
| SDK не найден | --sdk и MediaHubSdkDir указывают на папку с lib/ |
| DLL не найдена при pack | Release/net10.0, имя assembly совпадает с проектом; либо --build-output |
| package-files | Manifest, LICENSE и точный files.sha256.json; пакуйте штатным инструментом |
| file-hash / installed-hash | После pack изменены байты. Пересоберите новый пакет; не правьте установленную папку |
| package-changed | Файл заменён после preview. Выберите его заново и проверьте новый SHA |
| host-contract-copy | Уберите две общие contract DLL и DLL хоста из архива |
| ui-api / service-api | Реальный minimum API, major совпадает; обновите хост либо уберите использование нового API |
| source-integration | SourceHttp:свойID, dependency media.video и section media.video:section |
| source-domain | Точный домен/HTTPS443/согласие, каждый redirect тоже должен быть разрешён |
| source-private-network | Адрес локальный/служебный. Не обходите проверку, используйте peer API для LAN |
| script-budget / script-timeout / script-worker | Бесконечный/слишком большой код, regex, лишние поля/память; уменьшите работу и изучите JSON контракт |
| portable-event | Event не в namespace вашего manifest ID |
| Пустой раздел | Нужны AddPage и AddNavigation; зависимости должны быть доступны |
| Нет доступа к сервису | Manifest request и пользовательское согласие — два отдельных условия; scope должен быть текущим |
| Пишется «подготовлено» | Полный выход и новый запуск; свернуть в трей недостаточно |
| Пакет отключён после сбоя | Изучите Диагностику, исправьте модуль, установите новую версию; не стирайте профиль |
| CLI не меняет профиль | Закройте другую копию с этим профилем; прочитайте --report |

Диагностика хранит код/тип ошибки и correlation, не полный сетевой ответ.
Не добавляйте URL с ключами, invitations, cookies, документы и личные пути в
публичный отчёт. Для воспроизведения сделайте отдельный профиль и свои данные.

## 16. Что отправлять пользователю

Пакет с версией и SHA, README с назначением/платформами/min API, полный LICENSE,
notices и исходники по лицензии. Укажите точные проверенные сборки/сценарии,
известные ограничения и способ отключения/отката. Не заявляйте Android, подпись
автора, изоляцию DLL или стабильность API по одному успешному запуску Windows.
Не включайте bin/obj целиком, профили, SQLite, Media, Documents, SDK/venv и секреты.

Для разработки агентом начните с [AI-GUIDE](AI-GUIDE.md); скопированный AGENTS.md
уже указывает ему порядок работы. Spec Kit описывает/проверяет функцию, но не
заменяет компиляцию, реальную операцию и нативную визуальную приёмку.

Первичные материалы: [.NET plugins](https://learn.microsoft.com/en-us/dotnet/core/tutorials/creating-app-with-plugin-support),
[Jint](https://github.com/sebastienros/jint), [Internet Archive API](https://archive.org/developers/).
Используемая версия Jint зафиксирована в lock-файле; наличие более новой ветки
upstream не меняет версию SDK автоматически.
