# Историческая реализация alpha.13–.15

В alpha.16 по уточнению пользователя этот встроенный адаптер удалён из runtime.
Код и offline fixtures находятся только в tests/MediaHub.Runtime.Tests.
Текущее решение: [универсальные сайты и браузер](UNIVERSAL-SITES.md).
Записи ниже описывают историю проверки и не задают продуктовую привязку.

# Этап4: источники и загрузки —01.12.2026

Этап начат по указанию пользователя. Требования не собирались повторно. Первый
инкремент alpha2026.4.9.13 реализовал сетевой адаптер. Alpha2026.4.9.14 подключает
его к UI и удаляет демонстрационные данные из всех runtime-разделов.

| Подэтап | Состав | Состояние |
| --- | --- | --- |
| 4.1a | AniLiberty public API: search/pagination/details/episodes/torrent options | Реализован и проверен |
| 4.1b | Scoped service bridge и настоящие результаты в media.video | Реализован и проверен |
| 4.1c | Удаление seeded данных и симуляционных команд из runtime | Реализован и проверен |
| 4.2 | Встроенный browser и явная передача выбранной ссылки | Реализован и проверен в alpha.15 |
| 4.3 | Torrent/direct HTTP engines, metainfo, качество/файлы/папка | Реализован и проверен в alpha.15 |
| 4.4 | Durable queue, FIFO/limits/space/pause/cancel | Реализован и проверен в alpha.15 |
| 4.5 | Restart/resume, сеть/папка/ошибки | Реализован и проверен в alpha.15 |

## Контракт и реализация 4.1a

[AniLibertySource](../../src/MediaHub.Infrastructure/Sources/AniLibertySource.cs)
реализует существующий ISourceProvider и новый optional ISourceDetails service
API1.2. Старые providers1.0/1.1 не получают новых обязательных методов. UI API1.3
добавляет optional ISourceExtensionContext. Только media.video получает grant
SourceHttp/aniliberty; остальные scope по умолчанию без прав. GetSource выдаёт
lease на UI dispatcher; операции учитываются через Scope.RunAsync, связаны с
отменой вызывающей стороны и Stopping. После остановки результат отбрасывается,
затем scope освобождает provider после drain. Это broker policy для доверенного
кода, не системная изоляция CLR. При открытии оболочки сеть не запускается.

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

Источник IDisposable; host владеет им через ScopedSource/IAsyncDisposable.
Scope отменяет/drain операции перед освобождением сервиса. Trusted .NET не OS sandbox;
это не готовый Jint source runtime или установка стороннего source package.

## Проверки и следующий шаг

16 offline source checks в [SourceChecks](../../tests/MediaHub.Runtime.Tests/SourceChecks.cs)
входят в общий runtime suite: теперь36runtime/31foundation/33UI checks,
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

UI: Видео → Сайты → явный поиск или каталог → карточка. Результаты поступают
только от provider. SourceSession отменяет предыдущий запрос, отсеивает поздние
ответы по serial и использует generation-guarded Post для изменений UI.
Карточка отображает год, описание, серии (по25) и варианты/размеры источника.
Повторная загрузка карточки запрашивает актуальную версию; первоначальное открытие
поискового результата проверяет его summary version. Исходная metadata не сохраняется
как локальная видеотека. Ошибки/ограничения/пустой ответ не заменяются примерами.

100offline checks/304layouts PASS; native Windows live поиск/каталог/карточка
проверены01.12.2026. UI test provider существует только в test assembly и вводится
через internal test constructor; обычный запуск всегда использует AniLibertySource.
Проверены отмена/latest-response, пустые/ошибочные ответы, запрет чужому модулю,
игнорирование callbacks остановленного поколения и освобождение provider.

Seeded фильмы, документы, позиции, загрузки, устройства, постеры и имитации
успешных действий удалены из приложения. Образцы типографики содержат нейтральные
названия ролей и алфавит. Исторический HTML D и тестовые fixtures остаются отдельно.
Browser, медиакаталог, плеер, queue/download engines, чтение PDF и peer sync ещё
не подключены; UI показывает это явно, создание задания отключено. Этап4 открыт.
Доказательства закрытия этапа3 относятся к alpha.12: архив
validation/history/stage3-complete-2026.4.9.12 и его remote/native/clean-OS reports.
Новые сборки .13/.14 не подменяют те hashes.

Первичный источник: [официальная OpenAPI AniLiberty](https://aniliberty.top/api/docs/v1),
перепроверена01.12.2026. Сторонний SDK не добавлялся.


Продолжение alpha.15: [браузер, HTTP/torrent/magnet и очередь](STAGE4-TRANSFERS.md).
Предыдущие абзацы о неподключённых download/browser службах относятся к alpha.14;
их текущая реализация и границы вынесены в новый документ. Локальная библиотека,
плеер, PDF и peer sync остаются последующими этапами.
