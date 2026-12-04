# Контракты и расширения — API1.0

## Реализованный SDK04.12.2026

Текущие UI API1.15/service API1.11, C# сигнатуры, .mhsource request/parse и
portable reduce(input) описаны в [API](../extensions/API.md) и
[учебнике](../extensions/GUIDE.md). Они имеют приоритет для разработчика перед
ранними концептуальными envelope/command именами ниже. Не все перечисленные
в раннем проекте сервисы доступны JS: source — ограниченный HTTPS/DTO, portable
— inert view/private state/notify/openExternal. C# использует optional scoped
interfaces текущего SDK. Установка расширений Android пока WIP.

Версии контрактов не равны версии программы2026.4.… . JSON envelopes имеют
`apiMajor`, `apiMinor`, `requestId`, `deadlineUtc`, `payload`. Major mismatch
отклоняется до исполнения; неизвестные optional поля minor игнорируются.
Missing required fields, превышение bytes/depth и недопустимые URI — typed error.
UUID — строки; int64 (bytes/time/counters/external IDs) — decimal strings.
DateTime — UTC ISO8601; durations — явно названные milliseconds.

## Application API

| Контракт | Вход → результат | Обязательная семантика |
| --- | --- | --- |
| SearchSources | query, sourceIds, cursor, limit → results, per-source errors, nextCursor | Cancellation, bounded pages; нет единого total до завершения sources |
| GetRelease | sourceId, externalId → canonical release/episodes/variants | ExternalId opaque; provider provenance сохраняется |
| PlanDownload | variantId, selectedFileIds, storageRootId → planId, size, conflicts | Plan содержит fingerprint исходного manifest; не запускает engine |
| ConfirmDownload | commandId, planId → jobId | Проверка актуальности/прав/места, durable receipt; повторы идемпотентны |
| SetJobIntent | commandId, jobId, expectedVersion, pause/resume/cancel → job snapshot | Optimistic conflict; поздний callback не меняет отменённый job |
| PlanFileMove / ApplyFileMove | copyIds, destination → preview / operation | Подтверждение preview, source fingerprint; никогда молча overwrite |
| OpenPlayback | copyId/peerCopyRef → sessionId | Ready local либо доступный authorized peer, online incomplete torrent не принимается |
| SaveProgress | sessionId, position, watched, context → operation | Более ранняя позиция допустима; causal conflict не max(position) |
| SaveDocument | sessionId, baseRevision, temporary output → revision/heads | Copy-on-write, verify/reopen, commit, сохранять оба concurrent heads |
| Pair / RevokePeer | confirmed identity challenge / peerId → trust state | Не переносить probe trust manifest в продукт |

Все mutating commands передают commandId. Receipt привязан к хешу canonical
payload и operation kind: тот же ключ с другим payload → IdempotencyConflict.
Request cancellation после commit не означает rollback; вызывающий запрашивает
receipt. Временные сетевые URL/credentials не сериализуются в обычный UI state.

## Source module package

Формат первого переносимого source module — ZIP `.mhsource`:
`manifest.json`, `main.js`, assets. Только Jint/JSON host API, без CLR, P/Invoke,
произвольного filesystem, native UI или своего HttpClient. Код пакета недоверенный.

```json
{
  "id": "org.example.source", "version": "1.0.0", "kind": "source",
  "api": {"major": 1, "minMinor": 0},
  "entry": "main.js", "platforms": ["windows", "linux", "android"],
  "permissions": {"networkDomains": ["example.org"], "storage": "module-private"},
  "capabilities": ["search", "release", "download-options"]
}
```

Это пример manifest стороннего пакета; для версий нашего продукта действует
workspace VERSIONING. Host API: `http.request`, `cache.get/set`, `log`,
`emitResults`, `isCancellationRequested`. HTTP вызовы bounded по time/bytes,
redirects повторно проверяются по domain grant, private/link-local/loopback
адреса запрещены source script по умолчанию; peer доступен только через отдельный
host capability и пользовательский выбор. DNS rebinding/credentials/redaction
проверяются реализацией. Cookies scoped на source, не общий browser profile.

Установка: bounded archive, запрет zip-slip/symlink/zip-bomb, manifest/API/license
validation, отображение прав, staged install. Новые права требуют отдельного
согласия; при отказе старая версия остаётся. Обновление не выполняет package code
до activation. Rollback сохраняет прежнюю version+config; миграции только declarative
или строго ограниченный host transaction, без произвольной SQL от расширения.

Пробы Jint не являются OS sandbox. Host callbacks проверяют собственные quotas;
для усиленной защиты/ненадёжных parsers отдельный process host остаётся возможным
усилением desktop, а не выдуманной гарантией текущего interpreter.

## Реализованный начальный trusted API

30.11.2026: [API1 основы](../extensions/API.md), [пакеты](../extensions/PACKAGES.md),
[quick start](../extensions/GETTING-STARTED.md). Source of truth для текущего C#
контракта — src/MediaHub.Extensibility. Ниже остаётся целевой draft поставки/
переносимых модулей, а не список уже реализованных возможностей.

Sidebar section, inner navigation, page и action регистрируются раздельно.
Функциональные расширения зависят от раздела, но не создают каждый свою вкладку.
Фильмы/сериалы принадлежат LibraryFeature, сайты SitesFeature в едином пакете media.video. Контракты capability sessions/lifecycle определены в [PORTS](PORTS.md),
реализация динамического lifecycle и public stable SDK выполняется далее.

## Functional modules

Desktop trusted `.mhfeature` может включать .NET assembly и manifest API1,
явно предупреждает о полных правах процесса. Collectible ALC — unload/version
boundary, не sandbox. Unload требует убрать handlers/native resources; при
неуспехе обновление откладывается до restart. Зависимости host API не дублируются
в отдельный ALC. Нельзя загружать неизвестные assembly автоматически с peer.

Переносимый functional module использует declarative views/actions + host data
API с capability grants. Набор primitives и reference validator определены в [PORTABLE-UI](PORTABLE-UI.md);
загрузка/renderer/event bridge переносимого пакета — реализация этапа10;
произвольный XAML, JS в WebView и executable expressions в manifest запрещены.
Встроенные video/documents sections используют те же registration points.
Android не обещает arbitrary .NET DLL loading/AOT compatibility; unsupported
package отказывается с объяснением и сохранением остального приложения.

ModuleRegistry даёт `id, route, title, iconKey, supportedPlatforms, capabilities`.
Route не передаёт file paths; feature получает typed opaque references. Модуль
не может добавлять элемент выше обязательной navigation/back/Exit или скрывать
управление своими правами/удалением.

## Platform ports

IStorageAccess: SelectRoot / OpenRead / CreateStaging / CommitVerified / ProbeAccess.
StorageRef содержит device/root/opaque locator и grantRef; FilePath не общий API.
Desktop path и Android SAF stream/descriptor реализуют разные гарантии seek/rename.

IPlaybackBackend: capabilities, Open, Play/Pause/Seek, tracks, rate/delays, snapshots,
Dispose. Native surface принадлежит платформе, создаётся на UI thread. Rendering
не передаётся через JSON/module ABI. Unsupported track/rate — typed result.

IDocumentRenderer: request page+scale+revisionHash+cancellation → bounded frame;
IPdfEditor: edit commands → new temporary PDF. IBookParser возвращает manifest,
spine/resource IDs, links/footnotes; renderer не получает свободный filesystem.
IBrowserSession имеет отдельные profiles для сайтов и book content; URL interception
передаёт download candidate на проверку хосту, не запускает shell.


## Окончательные уточнения этапа2

[Typed ports/lifecycle](PORTS.md), [security/grants/updates](SECURITY.md),
[wire/epochs/retention](SYNC.md), [portable format](PORTABLE-UI.md) имеют
приоритет над начальным обзором выше при детализации реализации. Native
foundation API и спроектированные application ports не смешиваются: README SDK
называет, что уже исполняется, а что ещё нужно подключить. Contracts version1.0
не обещает бинарную стабильность runtime всей alpha программы.
