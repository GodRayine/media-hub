# Реализация общего журнала — alpha2026.4.9.31

`SyncModel`, `SyncJournal`, `SyncProjection`, `SyncSnapshot` используют таблицы
schema4. Сетевая авторизация и платформенные identity adapters ещё в работе;
журнал не открывает listener и не доверяет переданному извне deviceId.

После открытия защищённой identity host вызывает `ConfigureSyncAsync`: новая
epoch на writer start, baseline создаётся один раз. Документные saves и portable
settings записывают operation и локальную projection в одной SQLite transaction.
В обмене отсутствуют roots/SAF/пароли. Позиция видео привязана к SHA256 файла;
сайты и закладки имеют UUID, удаление сайта/закладки — retained tombstone.
Theme имеет отдельный allowlisted portable register; shell/window/close behavior
не отправляются автоматически.

Counters/bytes в sync DTO — canonical decimal strings. Canonical JSON сортирует
object keys и отклоняет повторные ключи; проверяется payload SHA и полная identity
operation, включая context. Новый dot собственного device запрещён при import.
Разрешённый relay передаётся host из transport principal; grants задают полные
datasets. ACK означает непрерывно сохранённые counters, а не max(received).
Отсутствующий causal context оставляет projection pending. Локальная mutation
наблюдает только уже projected frontier. Worker обрабатывает bounded units;
pending parents не вытесняют старое доступное значение.

MV registers сохраняют concurrent heads и локальное preferred значение. Явный
выбор создаёт новую operation с наблюдаемыми heads; меньшая playback position
разрешена. PDF revisions immutable, UUID глобально уникальны, parents одного
документа, обе ветви и missing asset metadata сохраняются. Файлы запрашиваются
отдельно: metadata без файла показывает waiting-transfer.

Snapshot фиксируется SQLite backup в app-private owned directory. В transport
отдаются только операции выбранного dataset, manifest count/hash/frontier и hash
causal heads. Получатель импортирует страницы в отдельный staging profile;
несовпадение manifest не меняет рабочий profile. После проверки staging sealed,
merge операций и projection проходит одной transaction. Assets не включаются.
Конкурентные локальные данные получателя сохраняются. Все raw operations,
identity skeleton, tombstones и revisions пока сохраняются без compaction.
Warning256MiB/default hard quota2GiB; quota failure откатывает mutation.

Доказательство: `validation/stage89/N07-17/evidence.json`, один сценарий с
полным результатом на трёх SQLite profiles. Это не TLS/security audit и не
подмена N05/N06 на настоящем телефоне. Открыты platform keys/TLS, peer broker,
cursor binding/lease/revocation, UI conflicts, Android и сетевая приёмка.
