# Этап4: источники и загрузки —01.12.2026

Этап начат по указанию пользователя. Требования не собирались повторно. Первый
инкремент alpha2026.4.9.13 реализует сетевой адаптер; остальные части этапа открыты.

| Подэтап | Состав | Состояние |
| --- | --- | --- |
| 4.1a | AniLiberty public API: search/pagination/details/episodes/torrent options | Реализован и проверен |
| 4.1b | Scoped service bridge и настоящие результаты в media.video | Предстоит |
| 4.2 | Встроенный browser и явная передача выбранной ссылки | Предстоит |
| 4.3 | Torrent/direct HTTP engines, metainfo, качество/файлы/папка | Предстоит |
| 4.4 | Durable queue, FIFO/limits/space/pause/cancel | Предстоит |
| 4.5 | Restart/resume, сеть/папка/ошибки | Предстоит |

## Контракт и реализация 4.1a

[AniLibertySource](../../src/MediaHub.Infrastructure/Sources/AniLibertySource.cs)
реализует существующий ISourceProvider и новый optional ISourceDetails service
API1.2. Старые providers1.0/1.1 не получают новых обязательных методов. UI API
остаётся1.2. Существующий Scope не получил сетевые права автоматически; адаптер
пока не передан в extension context и не запускается при открытии оболочки.
Следующий инкремент должен выдавать scoped broker и обновить SitesFeature.

Search возвращает source identity/string int64 ID, заголовок, описание и summary
version. Карточка возвращает детерминированную SHA256 version, год, упорядоченные
серии (включая дробный ordinal), torrent options и availability fault. Details
сохраняют источник/ID; внешние ID не заменяют локальную identity видеотеки.

Options требует version из открытой карточки и заново проверяет manifest.
Изменение размера/hash/вариантов/серий даёт stale-plan, volatile seed/leech
counters и HLS query strings не меняют version. Перенос старого поискового
summary в download plan запрещён. Между preview и enqueue будет отдельная
перепроверка и сохранённый receipt на подэтапах4.3–4.5.

Torrent option содержит opaque ID, подпись и размер. FileIds пока пусты: реальный
список файлов появляется после получения/проверки torrent metainfo. Нельзя
подменять его списком эпизодов или начинать загрузку по этой metadata DTO.
HLS не представлен прямым MP4-файлом. Magnet/tracker URLs, HLS query tokens и
credentials не передаются в структурированных DTO и не записываются в журнал.
Ответы источника об ограничении доступа сохраняются, варианты загрузки недоступны.

## Сеть и границы

Только фиксированный HTTPS aniliberty.top/api/v1, GET публичных metadata routes.
Нет cookies/login, автоматических redirects, обхода TLS-проверок или произвольного
URL из query/cursor/response links. Query кодируется; cursor — канонический номер
страницы. До2одновременных запросов, deadline15с включая очередь/чтение, connect10с,
ответ≤8MiB после декомпрессии, JSON depth≤48, episodes≤4096, torrents≤128,
search limit1–50/query≤256символов. Duplicate properties/IDs и некорректные типы
отклоняются. Автоматического retry пока нет;429/5xx/network timeout имеют typed fault.
Raw response/exception message не показывается пользователю.

Источник IDisposable; caller владеет им. В будущем scope должен отменить/drain
операции перед освобождением сервиса. Trusted .NET по-прежнему не OS sandbox;
это не готовый Jint source runtime или установка стороннего source package.

## Проверки и следующий шаг

16 offline source checks в [SourceChecks](../../tests/MediaHub.Runtime.Tests/SourceChecks.cs)
входят в общий runtime suite: теперь36runtime/31foundation/32UI checks,
304layout cases. CI не обращается к внешнему API. Живой smoke отдельно:

```powershell
python scripts/build_foundation.py
python scripts/test_runtime.py
python scripts/test_sources_live.py
```

Живой C# smoke01.12.2026: catalog→карточка→поиск вернул тот жеID→options;
8серий/2варианта. Только публичная metadata, без авторизации/скачивания видео или
torrent bodies. Сетевой результат может измениться; не делать его условием CI.
Raw OpenAPI/metadata сохранены локально в dev-tools/downloads/stage4-aniliberty;
локальный отчёт validation/stage4-aniliberty-live.json. Source fixtures в C# синтетические.

UI пока остаётся прежним демонстрационным: live adapter не выдавать за подключённый
экран сайтов, browser, очередь или готовый download engine. Этап4 не завершён.
Доказательства закрытия этапа3 относятся к alpha.12: архив
validation/history/stage3-complete-2026.4.9.12 и его remote/native/clean-OS reports.
Новые сборки .13 не подменяют те hashes.

Первичный источник: [официальная OpenAPI AniLiberty](https://aniliberty.top/api/docs/v1),
перепроверена01.12.2026. Сторонний SDK не добавлялся.
