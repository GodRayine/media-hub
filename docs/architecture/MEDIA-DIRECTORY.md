> Физическая основа alpha.19 сохранена. С alpha.21 UI работает с постоянным
> каталогом: [VIDEO-LIBRARY](VIDEO-LIBRARY.md), включая завершённые внешние загрузки.

# Физический медиакаталог — alpha2026.4.9.19

Уточнение пользователя01.12.2026: фиксированных категорий «Фильмы»/«Сериалы»
больше нет. Default root — `<AppContext.BaseDirectory>/Media`, отдельно от OS
Downloads. При первом чтении/выборе destination хост создаёт только эту папку.
Категории — реальные непосредственные видимые подпапки, без заранее заданных
названий. Пользователь создаёт их внутри приложения или файловым менеджером.

UI API1.8 optional `IMediaDirectoryContext.MediaDirectory`, service API1.5
`IMediaDirectory`: ReadAsync(folder), CreateFolderAsync(name), DownloadTargetAsync(folder).
LibraryRead/media, LibraryWrite/media и DownloadCreate/local проверяются scoped
broker отдельно; backend и абсолютные файловые операции принадлежат хосту.
Snapshot содержит display path, имена папок, относительные имена видео и размеры.

Read выполняется в ThreadPool с cancellation, без чтения содержимого видео.
«Все видео» сканирует root, выбор подпапки — только её subtree. Видео определяются
по расширению; это не подтверждение исправности/воспроизводимости. Не читаются
hidden/system/reparse entries, dot folders и .mediahub-*.partial. Предки root и
целевых путей проверяются DownloadPaths.CheckLinks. Это защита обычных путей,
не OS sandbox против одновременной подмены filesystem внешним процессом.

Лимиты:200 непосредственных папок,500 видео,10000 посещённых entries, глубина32.
Truncated snapshot явно обозначается в UI; файлы показываются по25 на страницу.
Сортировка OrdinalIgnoreCase; поиск по относительному имени в прочитанном snapshot.
Чтение при входе и каждые2с, пока медиатека активна; ручное «Обновить папки».
Generation guards и request tickets не позволяют старому чтению/модулю обновить UI.
При исчезновении выбранной папки UI возвращается к общему просмотру.

Создание принимает ровно одно видимое имя по portable DownloadPaths policy,
без traversal, абсолютных путей, reserved names/ADS. Повтор существующего имени
идемпотентен и не изменяет файлы. Удаления, переименования и импорта в этой службе нет.
Downloads default target получает RootRef для Media; внутренний picker открывается
в Media и позволяет выбрать подпапку или другой существующий путь. Старые задания
и папки не переносятся. DownloadWorker сохраняет атомарные staging/final directories
и receipts; завершённые видео внутри Media видны очередным scan автоматически.

Read-only listing не заменяет этап5: metadata, importer внешних папок, дубликаты,
безопасное перемещение/переименование и полноценный каталог остаются открытыми.
Плеер — этап6. При ошибке прав доступа UI объясняет причину и даёт повторить чтение;
системные Downloads не подставляются молча. При обновлении/удалении приложения
следует сохранять `Media` вместе с загрузками; профиль SQLite отдельно.

Проверки: runtime физические папки/Unicode/filter, invalid names/escape,
реальное завершение fixture transfer в media folder, cancellation, budgets,
scoped grants/stale generation. UI создание/ошибки/автообновление/filter/удалённая
папка/default picker/reopen и16 дополнительных loaded layouts. Доказательства
конкретного прогона — validation/media-directory-qualification.json; desktop
headless layout не является проверкой Android runtime/clean Windows VM.
