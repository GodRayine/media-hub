# Видеотека и организация файлов — этап5, alpha2026.4.9.21

C#/.NET/Avalonia, SQLite schema3, UI1.10/service1.7. Вся функция остаётся внутри
media.video. Категории Фильмы/Сериалы отсутствуют: навигация строится по реальным
непосредственным папкам Media; завершённые загрузки вне Media получают свою
группу, явно связанные файлы — группу связанных файлов.

## Каталог и идентичность
library_state хранит bounded JSON snapshot в отдельной SQLite таблице, не в
настройках расширения. UUID записи отделён от пути, SHA256 и ревизии. Сохраняются
имя/сезон/серия/год/описание/обложка, ручной режим, locator/root/group, size/mtime,
content hash, availability и до64 прежних путей. Это локальные private locators,
не sync identity и не обещание готовой синхронизации этапа9.

Миграция2→3 добавляет library_state и file_journal; существующие настройки/очередь
сохраняются, штатный migrator создаёт before-migration-v2-*.db до транзакции.
Возврат старой alpha20 на профиль schema3 блокируется проверкой future schema.
Резервная БД восстанавливает метаданные, а не физически удалённые пользователем файлы.

Автопроверка примерно каждые3с читает Media и только выбранные файлы завершённых
HTTP/torrent/magnet заданий (включая destinations вне Media). Неполные задания,
hidden/system/reparse entries и dot staging/backup не попадают в видеотеку.
Явно связанные пользователем файлы отслеживаются по выбранному пути. Первое
обнаружение/изменение fingerprint считает SHA256; неизменные size/mtime используют
кэш. «Проверить файлы» пересчитывает hash полностью, включая замену с прежними
size/mtime. Это не codec/playback validation; воспроизведение — этап6.

Сканирование и hashing выполняются вне UI. Metadata gate короткий, scan gate
отдельный. Версионное merge сохраняет ручные изменения; при изменении путей
перестраивается snapshot. Некорректный/слишком большой scan не удаляет старые записи.
Пределы:10000 видео,100000 visited entries,64 уровня, snapshot32MiB. UI показывает
по25 файлов/папок на страницу; поиск и duplicate filter применяются к сохранённому
каталогу. Не обещается неограниченный каталог или performance audit реальных ТБ.

Дубликаты определяются по полному content hash, сохраняются отдельными копиями;
автоматического удаления/слияния файлов нет. Исчезнувшая копия остаётся missing,
недоступный root/file — unavailable. Однозначный внешний rename определяется по
hash и сохраняет UUID; неоднозначные случаи не сливаются молча. «Найти файл»
связывает запись только с выбранным видео того же SHA256. Чужое содержимое и путь,
который уже принадлежит другой записи, не подменяют сохранённые метаданные.

## Метаданные и изображения
Локальные предположения по filename: SxxEyy,1x02,E-only, сезонные папки, числовые
эпизоды и «Название - 01», год/частые quality suffixes. Это предположение, а не
сетевой каталог: пользователь может исправить title/season/episode/year/description,
вернуть автоматический режим и выбрать/убрать обложку. Серии одного title/year
открываются списком в порядке season/episode. Ручные правки переживают scan,
перезапуск, relink и организацию. Оптимистическая ревизия отклоняет stale edit.

Обложки ищутся локально: basename изображения, cover/poster/folder PNG/JPEG в
папке видео/родителе; выбранная обложка копируется в profile/covers/<sha>.image.
PNG/JPEG header budget20MiB/16Mp +полная проверка host Bitmap; UI декодирует
уменьшенное изображение вне UI и освобождает Bitmap при detach. V.MediaCover
принимает только opaque hash, scoped LibraryRead/media, не произвольный путь/URL.
Нет online poster API, привязки к сайту, WebView или HTML/JS.

## Импорт и журнал
Импорт видео копирует matching sidecars: субтитры srt/ass/ssa/vtt/sub/idx/sup,
обложки png/jpg/jpeg и nfo по basename/локальной папке. Неоднозначные чужие sidecars
не захватываются, исходные файлы остаются. До500 видео и2500 выбранных файлов,
10000 entries/depth32,15min preview. Список и destination показаны до копирования.

file_journal фиксирует copying → publishing → completed. После аварии known owned
staging очищается; published directory сверяется по manifest hashes и признаётся
завершённым. Неизвестные файлы в staging сохраняются как needs-review. Ни cleanup,
ни recovery не удаляют источник. Источник/план выбора ограничен текущим сеансом;
после перезапуска можно сделать новый preview, identical destination пропускается.
Journal completed receipt позволяет повторить уже опубликованный plan/digest.
Журнал хранится отдельно от extension settings; bounded rows/payload, без сырых
данных файлов. Секреты/сетевые токены импортному workflow не нужны.

## Перенос/переименование и восстановление
В сведениях о видео предлагается путь Media/title/season/title-SxxEyy.ext; его
можно изменить. Preview показывает исходный/новый путь каждого видео/sidecar,
bytes, blockers. Путь confined to Media, portable reserved/traversal/dot names и
смена container extension запрещены. Существующее назначение не перезаписывается.
Для изменения только регистра имени требуется промежуточное имя.

Commit сохраняет durable journal, копирует в собственный staging на media volume,
проверяет source/target SHA256 и Flush(true), публикует targets без overwrite.
Только после проверки всех targets исходники переименовываются в уникальные
.mediahub-backup-<operation>-<index> рядом с исходником (Windows Hidden). Они не
удаляются: это восстановимая резервная копия, которая занимает место. На другом
volume сохраняется тот же copy/verify/backup protocol. Недостаток места, изменение
source, late collision, cancellation и crash оставляют данные/журнал для проверки.

«Продолжить» повторно проверяет target/source/backup и завершает прерванную операцию.
«Восстановить» предварительно проверяет все исходные места, возвращает backups
без overwrite и оставляет новую копию: обе копии видны как дубликаты. Конфликтующий
новый исходник/изменённый backup не удаляется. Ручные метаданные не сливаются молча
с другой вручную отредактированной записью destination. История до100 операций
показана в медиатеке. Автоматической очистки восстановимых originals нет.

Обычные filesystem path/link/hash проверки не являются OS sandbox против
враждебной одновременной подмены файлов внешним процессом. Полная atomicity набора
разных файлов не обещается: прерывание publication оставляет verified copies и
originals, а recovery продолжает или восстанавливает их по журналу.

## Проверки и граница этапа
Runtime включает реальную миграцию2→3, parser, persist/UUID/manual/cover,
duplicate/missing/relink/forcehash, completed external job→catalog, companions,
conflicts/nooverwrite, cancel/resume/restore и3 child processes с настоящим
Environment.Exit во время import copy/published и move published. UI проверяет
серии, metadata edit, image decode/picker, перемещение/восстановление/дубликаты,
missing/relink/reopen и loaded detail/plan в обеих темах/320/375/landscape/text200.
Конкретные hashes/counts/native/CI доказательства: validation/stage5-completion.json.
Плеер, installer и первый полный Windows-сценарий остаются этапом6; Linux7,
чтение документов8 и связь устройств9 не объявляются готовыми этапом5.
