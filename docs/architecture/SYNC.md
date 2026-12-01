# Обмен устройств — протокол 1.0

Этап2, 30.11.2026. Конкретные правила для реализации этапа9.
[SECURITY](SECURITY.md) задаёт trust/pairing, [PORTS](PORTS.md) — общую wire
семантику. Результаты старых TLS/Range проб не считаются готовым этим протоколом.

## Топология и транспорт

Каждое устройство самостоятельно хранит profile, локальные копии, очередь и
журнал. Постоянный домашний сервер не нужен. mDNS `_mediahub._tcp.local` публикует
имя, endpoint, protocol major и случайный discovery ID, без ключей/секретов.
Direct endpoint/полное QR-приглашение работают без multicast. VPN, AP isolation,
firewall и Android permission могут мешать соединению; приложение сообщает
причину и позволяет ручной endpoint, не меняет настройки ОС.

Data API только HTTPS/mTLS1.3 с pinned identity и проверкой направленных grants:
- `GET /peer/v1/info`: версии, capabilities и разрешённые этому peer datasets.
- `GET /peer/v1/changes?dataset=…&cursor=…&limit=…`: bounded page операций.
- `POST /peer/v1/changes`: durable import page, per-actor contiguous ACK.
- `GET /peer/v1/snapshot?dataset=…&cursor=…`: постраничная bootstrap/resync.
- `GET /peer/v1/assets/{sha256}`: только явно разрешённый asset/root/revision.
- `POST /peer/v1/commands/{kind}`, `GET /peer/v1/receipts/{commandId}`.
- `GET /peer/v1/jobs`: только при remote-download-read, control отдельно.

Discovery identity не доверяется. Wrong pin/API/expired trust → закрыть transport;
нет bearer fallback. Payload страницы≤1МиБ/256 operations, asset chunks1МиБ,
JSON depth32, deadline30с (stream имеет idle timeout30с). Cursor opaque, связан
с peer, dataset и snapshot generation; stale cursor →409/resync-required.
Ошибки едины с PORTS, unauthenticated401, insufficient grant403, notfound404,
conflict409, quota413/429, unsupportedAPI426. Нельзя раскрывать пути через error.

## Grants и datasets

Отдельные полные потоки: progress, documents, settings, sources. Grant sync
dataset означает доверие его writer ко всему этому потоку, а не к одному
отфильтрованному title. Иначе невозможно безопасно подтверждать непрерывный
counter. Read и write направлены отдельно; checkbox «Синхронизировать» предлагает
обе стороны, подтверждение каждая сторона делает сама. Секреты, локальные roots/
SAF URI, device-only preferences, installers и исполняемый код не синхронизируются.
Список source ID/config переносим, установка исходного кода требует отдельного
согласия и проверки пакета.

Browse/read конкретных roots, копирование выбранных media и управление очередью
не дают доступ к остальным datasets. Аутентифицированная peer-команда проходит ту же
application authorization/version/plan проверку, что local UI; самостоятельной
криптоподписи JSON-команд не требуется: identity обеспечивает текущий mTLS channel.
Receipt привязан к peer principal+commandId, payload hash и operation kind.

## Operation identity, epoch и causal context

Actor = (originDeviceId, **epoch**, dataset); epoch — новый random UUID при
каждом запуске writer. Один процесс/profile через exclusive lock. Restore
возможен только offline/exclusive, после запуска генерируется новая epoch.
Старый outbox сохраняет старые IDs; даже восстановленный старый counter не
переиспользуется для новых ops. Clone profile не клонирует private identity key;
это новое устройство с новой привязкой.

Operation: id UUID, actor, counter canonical positive int64 string, entityKind,
entityId, context frontier, payload, payloadSha256, createdUtc. Counter увеличивается
и operation+projection записываются одной DB transaction. Received op сохраняет
actor+counter, не получает новую identity при ретрансляции. Повтор того же
dot/id/hash no-op; та же identity с иным hash → protocol-conflict/quarantine,
не overwrite. Часы нужны только для показа/ретенции, не причинного порядка.

Context — множество actor→contiguous counter, фиксирует всё наблюдённое до
локального изменения. Import transaction записывает операции, holes, projection
и ACK. ACK N означает **все** counters1…N durable; полученные2,3 без1 не дают ACK3.
Holes запрашиваются отдельно, нельзя брать max(received). Causal parent ещё не
получен → pending projection, не удаление существующего значения.

Авторизация применяется к dataset writer и транспортному peer, а не к строке
originDeviceId. Разрешённый writer может ретранслировать операции этого dataset;
это доверие к данным, не право привязать новые устройства. Сохраняется relayPeer
для provenance. Нельзя импортировать новую операцию от имени собственного
локального actor: только точный известный повтор. v1 не заявляет независимую
криптографическую атрибуцию транзитного автора или защиту от злонамеренного
полностью доверенного dataset writer.

## Merge и конфликты

Progress/settings — causal multi-value register. Новая op удаляет из current
heads лишь причинно предшествующие значения; concurrent головы сохраняются.
Просмотр может намеренно перейти назад: max(position) запрещён. UI показывает
конфликт; выбор пользователем создаёт новую op с context обеих heads. До выбора
сохраняется локально предпочитаемое значение, остальные доступны; часы не
перезаписывают выбор. Watched/unwatched — такие же явные изменения, не необратимый OR.

PDF — immutable assets и revision DAG, parent только того же документа,
циклы запрещены. Save создаёт новую revision и heads. Concurrent edits дают две
проверенные копии. Merge требует новой revision с обоими parents после явного
редактирования/выбора; предпочтение для чтения не удаляет исходники. Missing asset
показывается waiting-transfer, не corrupt overwrite. Annotation IDs стабильны,
но автоматический перенос координат между произвольными PDF не обещается.

Удаление — tombstone operation, не исчезновение строки из обмена. Concurrent
delete/edit остаются конфликтом; restore — новая причинно более поздняя op.
Bookmarks/collections имеют stable item UUID и causal add/remove, не индекс массива.
Source configs с секретными значениями заменяются credentialRef локального устройства.

## Bootstrap и хранение истории — принятое решение v1

Новому peer передаётся consistent snapshot: projection+causal heads+operation
identity/hash skeleton+tombstones+document revision DAG; большие assets по запросу.
Snapshot generation фиксирует границу журнала, страницы не смешиваются с новой
generation. Клиент сначала staging, проверка counts/hash/FK, затем atomic switch
projection+cursor; обрыв не заменяет рабочие данные частичным snapshot.
После bootstrap запрашиваются операции после границы.

**Tombstones, identity/hash/causal skeleton всех operations и PDF revisions
сохраняются бессрочно в v1.** Это выбранная консервативная политика, не открытый
вопрос о GC. Сжатие superseded raw payload допускается через90дней только после
durable ACK всех неотозванных peers этого dataset и включения результата в
проверенный snapshot. Offline peer блокирует compaction. Активные heads и
неподтверждённые payload не очищаются. Retire peer — явное действие пользователя
на каждом хранителе; revocation не стирает tombstones.

Предупреждение при256МиБ журнала, default quota2ГиБ. Никакого молчаливого удаления:
показать увеличение quota/экспорт backup/retire старого peer. При hard quota
синхронизируемая mutation возвращает quota-exceeded до commit; чтение/просмотр
доступны, невозможность сохранить progress видна, документ остаётся working copy.
Asset/cache quota считается отдельно. Если journal metadata становится большой,
нужна отдельная версия snapshot/GC protocol, а не скрытая несовместимая очистка.

## Передача файлов и remote jobs

AssetId=SHA256 verified bytes, размер int64 string. GET поддерживает byte Range,
strong ETag по content hash, If-Range; ETag mismatch возвращает200 с новым manifest,
клиент не добавляет к старым bytes. Resume staging привязан к peer/root/asset/hash.
Completion только после size+SHA256, fsync и CommitVerified; до этого copy не Ready.
Сверка hash выполняется потоково, не держит видео в памяти. Revoked grant/peer
разрывает stream, частичный файл не показывается готовым.

LAN playback только полностью готового файла на peer с разрешением read; доступный
Range не делает незавершённый torrent playable. При disconnect сохранить progress,
pause и предложить retry/local copy. Copy на телефон — явный selected assets plan
с проверкой места/SAF; «всё зеркало библиотеки» не включается по умолчанию.

Remote job — intent со своим commandId/expectedVersion, выполняющий device владеет
состоянием. Cancel не равно delete completed media. Source credentials/URL не
отправляются в UI state/обычный журнал. При таймауте вызывающий читает receipt,
не создаёт новое задание с новым ID.

## Android и восстановление

Scheduler запускает bounded units работы, network requirement выставляется явно.
Doze может отложить задание; force-stop требует нового пользовательского запуска.
Foreground service с уведомлением применяется только к разрешённой активной
задаче/воспроизведению и проверяется по target API. При Wi-Fi возврате —
переподключение с exponential backoff1…60с+jitter, reset после успешной сессии.
Нет обещания точного времени в фоне. UI различает network / OS deferred /
grant lost / peer offline. Реальные adapters+resume/abuse tests — этап9.
