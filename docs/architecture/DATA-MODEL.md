# Модель данных — эскиз v1

SQLite только локальная, одна БД на устройство. Обычные медиа/PDF/EPUB/FB2
сохраняются файлами, в БД — метаданные, состояния, locator и journal.
Исполняемый [schema.sql](schema.sql) — проверка модели, не production migration.
Изменения решений требуют ADR и актуализации контрактных проверок. Миграции получают отдельный schema_version.

## Идентичности и связи

| Сущность | Назначение и инвариант |
| --- | --- |
| devices | Устройство и публичная identity; private key только OS credential store |
| modules / sources | Установленная версия и разрешения; источник ссылается на модуль |
| titles / releases / episodes | Произведение, конкретный релиз, эпизод; title ID не внешний ID |
| source_links | Source+kind+externalId уникальны; внешний int64 передаётся строкой |
| assets | Медиа/документ/внешний субтитр, ожидаемые bytes/hash если известны |
| release_variants / variant_files | Качество/transport и список episode/file IDs; URL не identity |
| storage_roots / local_copies | Device-scoped opaque locator, доступ/состояние; путь не sync identity |
| download_jobs / download_files | Durable state, selected files, bytes, private resume locator |
| playback_progress | Последнее causal значение позиции; допустимо уменьшение position |
| documents / document_revisions | Immutable parent graph и обычный file asset/hash; PDF конфликт даёт два heads |
| bookmarks | Позиция PDF page/anchor либо book locator с content hash |
| settings | Только явно portable values отправляются другим устройствам |
| sync_operations / peer_cursors | Дедупликация/causal journal и acknowledged frontier |
| command_receipts | Idempotency key и результат команды на одном исполнителе |

IDs — UUID строки, timestamps — UTC milliseconds INTEGER. На JSON границе
int64-счётчики/размеры сериализуются decimal strings. Local filesystem locator
и SAF content URI не нормализуются как URL внешнего источника.
Relative paths из peer/module/torrent считаются недоверенными; проверяются
canonical containment, path traversal, reserved names, case collisions и symlinks.

## Версии и конфликты

Версия domain entity отделена от версии файла. Progress operation хранит
device+epoch+dataset counter и causal context; playback_progress — материализованная текущая
проекция. При concurrency сохраняются варианты до явного выбора (см.SYNC),
max(timestamp) и max(position) не являются правилом слияния.

PDF revisions не обновляются in-place. Новый save создаёт новый файл и revision,
затем атомарно заменяет ссылку current head в транзакции. Parent revisions
сохраняются бессрочно в v1; raw payload можно сжать через90дней после ACK всех
неотозванных peers. Actor epochs/frontiers и bootstrap определены в [SYNC](SYNC.md).
Независимые children одного parent не перезаписывают друг друга. Сопоставлять
документ только по filename запрещено. Hash отличает содержимое, documentId —
логическую историю. PDF annotations встроены в PDF, не заменяются отдельной БД.

Удаление синхронизируемого объекта — tombstone operation. Удаление записи
библиотеки не удаляет физический файл и не распространяет файловую очистку
на peers. Tombstones и identity skeleton не очищаются в v1; offline peer блокирует
compaction payload. Snapshot/bootstrap восстанавливает projection, не забывая удаления.

## Хранение и запросы

Полнотекстовый поиск локальной библиотеки — отдельная FTS-проекция, добавляемая
миграцией при реализации. Remote source search выполняет provider, не SQLite.
В текущем эскизе FTS и поисковый ranking не реализованы.
Списки читаются страницами/keyset cursor с устойчивым tie-break ID;
sort/filter UI не загружает весь каталог в ObservableCollection.

БД не хранит HttpClient, engine objects, cookies, private keys или bearer tokens.
Credential refs только указывают на платформенный store. Ошибки доступности
секретов/SAF не превращают существующую копию в удалённую.

Установка новой module version и переключение source config выполняются
раздельно: сначала staged validation, затем activation; failure восстанавливает
предыдущую версию. Пробы этапа1 не были миграциями продуктовой БД.


## Закрытые инварианты этапа2

Reference SQL дополнен actor epochs/datasets, immutable operation skeleton,
retained tombstones, peer trust/grants, principal-scoped receipts и guards
PDF DAG: запрет циклов/cross-document parents/heads, immutable revisions.
[26 executable checks](../../validation/stage2-model.json). Причинный merge,
проверка реальных файлов, budgets и migrations принадлежат application adapters;
SQL не заявляет проверку SHA256 содержимого на диске.


## Начальный профиль основы3
MediaHub.Infrastructure реализует отдельную production schema1 для host settings,
scoped extension state, diagnostics и clean_shutdown. Это не перенос всего
reference schema.sql: media/download/document/sync repositories последуют на
своих этапах. Миграции transactional, upgrade backup черезSQLiteAPI, future schema
иcorruption не перезаписываются. [Подробности](STAGE3-FOUNDATION.md).


## Реализация этапа5 — schema3
Production профиль добавляет library_state (bounded snapshot локального каталога)
и file_journal (durable import/move phases/manifest/backup locators). Это текущая
реализация выделенных local library/organization ports; reference schema.sql
остаётся проверяемой моделью будущего синхронизируемого домена, не runtime migration.
UUID/hash/path/revision разделены, missing записи сохраняются; [детали](VIDEO-LIBRARY.md).
