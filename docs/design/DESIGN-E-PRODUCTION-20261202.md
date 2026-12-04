# Перенос E в приложение —02.12.2026

**Завершён.** Пользователь одобрил прототип и поручил перенос в прод.
Alpha **2026.4.9.24**, UI API **1.12**, service **1.8**, SQLite **schema3**.
Это изменение Windows-приложения после закрытого этапа6; этап7 не начинается.
[Спецификация](../../specs/002-design-e-production/spec.md),
[задачи](../../specs/002-design-e-production/tasks.md), [чеклист](../../CHECKLIST.md).

## Что работает в src

Объединённая шапка44dip, общий footer24dip; модульный rail84→52 и контекстная
панель200 только активного Видео. Дерево построено из реальных подкаталогов Media,
включая вложенные/пустые папки. Карточки176×156 не растягиваются; один ЛКМ выбирает,
двойной/Enter открывают файл. Ellipsis/hover-marquee, watched/started+позиция берутся
из настоящего каталога и bookmarks. Свойства312/32 встроены справа; metadata, PNG/JPEG
cover, relink, план размещения/восстановление используют прежние scoped сервисы.

Формы импорта и torrent selection/plan открываются внутри основного окна, picker
возвращает родительский маршрут. Modal блокирует фон, сохраняя его цвета, и
возвращает фокус. Общие переходы и reduced motion сохранены в профиле. Текущие
палитра/типографика — direction-e.json и typography.json; правила разработчиков
обновлены в [STYLE-GUIDE E.1](STYLE-GUIDE.md).

Плеер сохранил настоящий LibVLC backend, UUID/hash, сохранение позиции/дорожки.
Новый compositor VideoSurface принимает реальные декодированные кадры, благодаря
чему меню/транспорт находятся поверх видео в одном окне. Верхний back/title/list,
previous/next точного текущего каталога,−10/+30, hover volume, одно вложенное меню,
fullscreen с доступным списком280dip. Позиция сохраняется при переключении;
перезапуск программы не запускает видео автоматически. [Устройство](../architecture/PLAYBACK.md).

UI API1.12: optional Section.Sidebar, Workspace/Catalog/MediaCard/Tree, Icon/Activate,
PageLayout.Dialog и scoped IPlaybackLibraryContext. Доступ/версии/длительность
проверяет хост; service1.8/schema3 не менялись. [Контракт](../extensions/API.md).

## Приёмка по новому регламенту

План записан до запуска, повторы/разделение E03 и дополнительный HD-вариант
сохранены в validation/design-e-production-20261202/report.json. **7 ID сценариев,
15 исполнений:11PASS и4 промежуточных отказа**,0running. С предшествующими
55 исполнениями прототипа — **70/100**, лимит не превышен. Клики/снимки/замеры
не объявлялись тестами, assertions не используются как показатель готовности.

| ID | Проверенный результат |
| --- | --- |
| E01 | Light3440×1392/dark902×629: tree/card selection, metadata+cover после restart, mark/reset только выбранного UUID, empty search/count, раскрытие title, обе панели/gutter. |
| E02 | Dark1442×982/fullscreen3440×1440 и light902×629: реальные кадры, pause/seek/resume, volume/tracks/rate, exact-directory switching, bounded menu, обе панели/двухстрочный транспорт. Официальный1080p трейлер отдельно показал чистые кадры и меню. |
| E03 | Исторический объединённый запуск: importSHA прошёл; network/webseed и layout потребовали уточнения и исправлений. Заменён для финальной приёмки E03a/E03b. |
| E03a | Nested source picker→preview→copy→catalog;1файл, source сохранён, SHA256 копии совпал. Новый каталог Проверка UI2 только в QA. |
| E03b | Совместимый публичный .torrent→selection→plan→enqueue→Downloading→Pause→Cancelled;0bytes received. Полное скачивание не входило в UI-квалификацию. |
| E04 | Обе темы compact: Docs/Settings/Modules без дерева Видео; disable/enable единого пакета; modal colors/focus/cancel; reduced motion и rememberExit пережили restart, Settings восстановили Ask. |
| E05 | Чистый self-contained пакет fresh→reopen с3модулями/schema3; native копия профиля alpha23 без autoplay;2UUID/hash/metadata и2playbackJSON сохранены, integrityok, exit0. |

Промежуточные дефекты: повторное SelectionChanged давало пустое окно; dropdown
скорости выходил за границы; фоновое обновление теряло fullscreen-player; return
свойств был посередине и empty-state без padding; вложенные формы имели повторный
заголовок/лишнюю строку cancel и gutter. Они исправлены и подтверждены повторами.
Несовместимый webseed теперь объясняется конкретным сообщением с вариантом
magnet/.torrent без webseed. Debian magnet не получил metadata за60с; причина
(peers/сеть) не установлена. Нельзя называть его успешной загрузкой.

Минимальная техническая часть: весь MediaHub.slnx собран Release --no-restore
--disable-build-servers,0warnings/errors; именованные E05 round-trip и SHA/manifest.
Прежние170/523/полные CI/headless-матрицы автоматически не запускались. Старые
исполнители D.1 перед будущим запуском требуют адаптации к E.1 и бюджету.

## Артефакты

- [ZIP Windows x64](../../artifacts/MediaHub-2026.4.9.24-win-x64.zip) —126325262bytes.
- [Per-user setup](../../artifacts/MediaHub-2026.4.9.24-win-x64-setup.exe) —82880516bytes.
- Чистый payload: `artifacts\MediaHub-2026.4.9.24-win-x64-ltubsyzp`;741файл +publish-manifest.
- Host DLL SHA256: `97def647774e6e4f6c67f340a123819898dfaad77e5513d5fc29e6c282ed1706`.
- ZIP SHA256: `77de8e245ce657227565ac3f582f24d432b7d56b7ddc89d708cfc626416f17e4`.
- Setup SHA256: `693e1d34d354e2482c5eaeadf10bff0e4a81e6cc5c8076276a399a943b7d1ca4`.
- Manifest SHA256: `4b6d67d0b0677190e9cb51aeffbd197a2fbcde1025b627410f8a6e36f9c4970c`.

Installer Inno7.1.1 собран из точного manifest, setup/ZIP хеши проверены. В ZIP
нет QA Media, профилей, SDK, тестов или прототипа. Конечный host совпадает с
проверенным native DLL. После приёмки изменена только строка revision токена
типографики D.1→E.1; значения шрифтов/ролей и executable прежние. Manifest/ZIP/setup
пересобраны и сверены. Репозиторий не коммитился и не отправлялся в этой задаче.

## Границы

Новая установка/upgrade/Sandbox/CI не запускались; результаты alpha23 сохранены
как история, не переименованы в alpha24. Собран unsigned installer; новый OS-level
tray/Narrator/acoustic/codecs/HDR/4K/low-end GPU audit не заявляется. Наблюдение
официального1080p:5с/3CPUс, working set~502→508МБ; это короткий замер, не benchmark.
Сгенерированный mp4v HD fixture имел макроблоки; официальный H264 trailer clean,
поэтому качество fixture не выдаётся за качество продукта. Декодированные размеры
сохраняются с guard8192/33Mpx; наличие guard не подтверждает воспроизводимость4K.

Старый alpha23 QA-профиль уже содержал2missing fixtures до проверки; приложение
показало доступную ошибку/back, каталог и старые watched/1:04 восстановились.
Пользовательские Media/default profile и исходный alpha23 профиль не менялись.
Полная публичная torrent-передача и nonzero-partial retention в этом UI-пакете не
проверялись; действующие backend ограничения не ослаблялись. Документы/устройства/
Linux/Android остаются следующими этапами. Незакрытых дефектов переноса нет.

## Несколько наблюдений открытого окна

![Медиатека: компактные карточки, rail и inline свойства](../screenshots/design-e-production-library-20261202.jpg)

![Настройки светлой темы: текст и checkbox](../screenshots/design-e-production-settings-20261202.jpg)

![Реальный плеер с одним меню поверх кадра](../screenshots/design-e-production-player-20261202.jpg)

Кадры тестового видео: Big Buck Bunny, ©2008 Blender Foundation,
[официальный источник](https://download.blender.org/peach/trailer/),
[CC BY3.0](https://creativecommons.org/licenses/by/3.0/). Видео использовалось
только в отдельных QA-каталогах и не входит в runtime-поставку.
Полные JPEG/UIA, планы, промежуточные отказы, copy/resource/profile/delivery proofs
и build/publish logs — validation/design-e-production-20261202 (локальные evidence).
