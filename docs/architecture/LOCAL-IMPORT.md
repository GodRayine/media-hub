> История alpha.20. В alpha.21 добавлены companion файлы, durable journal и
> восстановление импорта; актуальная семантика — [VIDEO-LIBRARY](VIDEO-LIBRARY.md).

# Локальный импорт — этап5.1b, alpha2026.4.9.20

Copy-only импорт существующего видеофайла или папки в отдельный Media рядом
с программой. Источник выбирается внутренним host overlay; отдельных окон нет.
Импортируются поддерживаемые видеоформаты, скрытые/system/reparse entries и
не-видео пропускаются. Субтитры/обложки и metadata-каталог — следующий блок,
источник со всеми такими файлами сохраняется.

## Контракты и выбор
UI API1.9 `IMediaImportContext : IMediaDirectoryContext`: optional Imports и
PickImportSourceAsync. Service API1.6 `ILocalMediaImport`: PreviewAsync,
CommitAsync, ProgressAsync. Video minApiMinor9. FileRead/import и LibraryWrite/media
проверяются scoped broker; raw source path остаётся в host. Picker mint opaque
ImportSource.Id, срок15 минут, максимум16 источников. Чужой/неизвестный token
отклоняется. Source внутри Media или содержащий сам Media не принимается.
Хост переносит вызов picker на UI dispatcher; fs scan/hash/copy идут в ThreadPool.

## План
Пользователь выбирает непосредственную папку Media (или корень) и имя новой
папки импорта. Destination: Media/[optional folder]/name. Для источника-папки
сохраняются относительные пути вложенных видео; для файла — исходное имя файла.
До копирования показываются полный destination, имена/размеры файлов, итоговый
размер, identical и blockers. SHA256 каждого источника входит в digest плана;
size/mtime также проверяются. Возможна долгая проверка больших видео, доступна отмена.
Лимиты:500 видео,10000 entries,32 уровня,64 плана, срок плана15 минут.
Превышение даёт ошибку, а не молча урезанный импорт. Case collisions и portable
reserved/unsafe relative names запрещены. Свободное место проверяется до плана
и перед копированием с запасом64MiB.

Если destination существует, все ожидаемые файлы должны совпасть по длине/SHA256:
тогда весь повтор пропускается без копирования. При любых отличиях или неполном
наборе требуется новое имя назначения. Merge/overwrite существующей папки нет;
лишние файлы совпавшей папки не удаляются. Глобальные дубликаты под другими
именами/путями относятся к будущему metadata-каталогу.

## Копирование и публикация
Операции последовательно проходят общий semaphore. В Media создаётся только
собственный `.mediahub-import-<guid>.partial`; обычный scanner его не показывает.
FileMode.CreateNew, FileShare.Read источника/None копии, cancellable chunks1MiB,
SHA256 копируемого потока сравнивается с планом. Далее Flush(true) и повторный hash
записанной копии. Изменение источника, даже с прежними size/mtime, блокирует публикацию.
После проверки всех файлов весь staging directory атомарно переименовывается
на том же volume в destination без overwrite. Late collision сохраняет существующее
содержимое и прекращает операцию. Сам источник никогда не удаляется/переименовывается.

Обычная отмена/ошибка очищает только точный собственный immediate-child staging
после проверки containment/links. Неизвестные ошибки cleanup сохраняют служебную
копию. При аварийном завершении процесса возможен оставшийся private partial;
автоматическая очистка/resume через durable journal — открытый5.1c. Это не OS
sandbox против враждебной одновременной подмены filesystem внешним процессом.

Повтор Commit одного живого плана возвращает тот же receipt и не копирует снова.
Планы/receipts не являются durable jobs: после перезапуска нужен новый preview;
совпавший физический destination будет пропущен. БД/SQLite schema2 не меняется.
Успешные файлы доступны обычному scanner после публикации, в том числе после
повторного запуска. UI progress/cancel и one-time navigation открывают выбранную
папку медиатеки; callbacks защищены scope generation/request tickets.

## Приёмка
Runtime: Unicode/single/nested copy, hash/source preservation, restart duplicate,
конфликт/late collision, изменённый source при прежних size/mtime, cancellation,
повтор/concurrent Commit, quotas/overlap/unknown token/scoped grants. UI: настоящий
внутренний picker/ошибки/cancel, preview до записи, copy→library, duplicate/conflict,
обе темы и16 дополнительных loaded layouts с длинными именами/320/375/landscape/text200.
Результаты конкретной сборки: validation/media-import-qualification.json и CI.
Новые native/clean-OS/Android/codec playback доказательства этим не заявляются.
