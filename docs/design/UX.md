# Уточнение D.1 —30.11.2026

Alpha2026.4.9.8: semantic typography Golos Text+Literata, отдельные названия/
метрики/чтение, tokens и обязательный [STYLE-GUIDE](STYLE-GUIDE.md).
Новый host route @style доступен из Настройки → Образцы оформления.
24 tests/304 layouts/57 headless PNG и6 native exports PASS. Композиция D
и модульные границы сохранены; прежние18routes относятся к baseline.7 ниже.

---
Карта и закрытие этапа2:

# UX, экраны и состояния — итог этапа 2

30.11.2026. Основа — принятый пользователем дизайн D, без нового визуального
перепроектирования. Новая иерархия следует указанию о модульности.
Детальные интерактивные макеты перенесены в текущую Avalonia основу alpha2026.4.9.7.

## Навигация

Глобальные разделы создают расширения: Видео, Документы, Устройства и будущие.
Фильмы/сериалы — подкатегории медиатеки, Сайты/Загрузки/Организация — внутренние
функции Видео. Просмотр и чтение отдельно отключаются. Расширения/Настройки —
обязательные служебные команды хоста. Сайты нельзя вернуть в глобальный sidebar.

Desktop≥1040: sidebar208, верхняя панель поиска и контекстное «Добавить», subnav.
Compact<1040 или текст200%: кнопка «Разделы», доступная кнопка «Назад», поиск,
«В разделе» с внутренним меню. Это выбранная адаптация вместо сжатой sidebar
и длинного ряда вкладок. При расширении окна восстанавливается desktop shell.
Страницы заменяют main; краткий выбор — внутренний scrollable modal, фон disabled.
Отдельные OS окна для выбора/меню не создаются. File picker платформы допустим
только при настоящем выборе файлов, не для обычных меню приложения.

Back: modal→закрыть с возвратом focus; страница→предыдущая route+args;
корень Android→системный выход/фон по lifetime policy. Alt+Left/BrowserBack —
desktop back; Ctrl+K — поиск текущего раздела, Escape — modal close.
Поиск сайта отдельный от локального поиска; query не пересылается в другой
раздел незаметно. Device-only paths/keys не появляются в route arguments.

## Проверяемая карта

| Экран / registration ID | Макет и состояния | Основное действие |
| --- | --- | --- |
| Video.Library:home/detail | Продолжить, grid/list, Все видео/Фильмы/Сериалы, empty query, local/peer, missing function | Карточка → деталь → действие отдельного расширения просмотра |
| Video.Sites:home | Сайт, запрос, idle/loading/cancel/empty/offline/retry/results | Результат → релиз |
| Video.Sites:release/browser | Обложка, provenance, HTTPS адрес, invalid address, материал страницы | Выбрать загрузку; WebView download лишь candidate |
| media.video.downloads:plan | Качество, check files, root, space/grant-lost/zero selection, conflicts preview | Проверенный plan → очередь |
| media.video.downloads:home | Active/paused/waiting-network/queued/completed/cancel confirmation, limits modal | Pause/resume/retry, отдельная отмена без удаления готовых видео |
| Video.Organization:import | Распознанный файл, название, фильм/сериал, сезон/серия, duplicate explanation, missing file | Добавить без перемещения |
| Video.Organization:plan | Сейчас/после, collision blocked, новое имя, повторная проверка, confirmation | Подтверждённый план; изменение исходника требует нового preview |
| Video.Playback:player | Кадр, slider/seek/pause, tracks/external subtitles/rate/delays/fullscreen/next, disconnect | Позиция сохраняется; controls вне native video surface |
| Documents:home | PDF/EPUB библиотека, reading action | Читать через Documents.Reader |
| Documents.Reader:page | Page/text, zoom100/150/200, search, bookmarks, highlight/note/save/error, две версии | Новая revision; выбрать preferred без удаления другой |
| media.devices:home/pair/permissions | Online/offline/retry, invitation invalid/expiry, оба confirm, отдельные grants, revoke, copy unavailable | Привязка и selected copy по разрешениям |
| @extensions | Version/id/deps/enabled/blocked, parent cascade, private intent | Отключить функцию без удаления раздела |
| @settings | Light/dark, text100/150/200, motion policy, licenses | Настройки представления; явный Exit/tray придёт в этапе3 |

Префиксы IDs в таблице сокращены для чтения; точные lower-case namespaces находятся
в manifests/source и отчёте [stage2-tests](../../validation/stage2-tests.json).
Макеты работают на **синтетических данных**: не скачивают и не редактируют реальные
файлы. Browser preview не выдаётся за работающий WebView, QR flow не создаёт trust.

## Поведение продукта после подключения backend

Loading показывает действие отмены; empty предлагает следующий шаг; failure
объясняет причину и retry только там, где он безопасен. Offline отличается от
permission-lost/no-space/OS-deferred. Полевая ошибка рядом с полем; цвет не
единственный сигнал. Disabled commit сопровождается текстовой причиной.
Прогресс/ошибки имеют live semantics, важные сообщения не исчезают по таймеру.

Editor: при выходе с dirty state — сохранить/оставить working copy/вернуться;
ошибка записи не закрывает документ. Копии PDF обе остаются в истории. Импорт
без движения — отдельный сценарий от file plan. Rename/move требует preview
и повторной проверки fingerprint; cancel после частичного commit показывает
завершённые шаги. Никакой ложной гарантии полного rollback.

Desktop close отправляет в tray только при работающем tray и сохранённом выборе.
Полный Exit завершает services/checkpoint. Android Activity не владеет job,
системные ограничения показываются как причина ожидания. Принудительное
закрытие ОС не изображается кнопкой «Пауза», если backend ещё не подтвердил её.

## Android adaptation contract

Те же logical routes/roles, компактное внутреннее меню; system Back проходит
через navigation host. Platform adapter применяет **реальные** WindowInsets/
IME insets; контент и последняя команда доступны над keyboard/navigation bar.
24px top/bottom reserve в design previews — только пример, не hardcoded inset.
Клавиатура не уменьшает touch targets; focused field прокручивается в видимую
область. Landscape использует scrollable main и короткую шапку. Tap target≥44dip,
предпочтительно48 на Android; checkbox label весь кликабелен.

Проектные размеры320/375/768 и812×375 проверены настоящим Avalonia/Skia layout
в headless testhost. Это **макеты Android**, не Android runtime/a11y certification.
APK Activity lifecycle, SAF picker, TalkBack, IME и device insets проверяются
на этапе9; эти функции не убраны из проекта. Направление D пользователь принял,
новый набор состояний расширяет его без замены визуальной системы.

## Доступность и motion

Имена controls, heading levels1/2, labels input/select, alt обложек, status/error
live regions; нет custom pointer-only actions. Tab order follows visual order.
Modal: initial focus, Cycle Tab, Escape, return opener; background исключён.
Global shortcuts обрабатываются tunnel до TextBox. Текст масштабируется до200%,
grid вычисляет число столбцов по локальной ширине, навигация компактна.

В текущем native макете **нет пользовательских animations/transitions**:
результат одинаков при reduced motion on/off. Нет autoplay/blinking/parallax.
Будущие transitions только opacity≤120мс, полностью отключаются при OS reduce
motion, и не меняют layout. Fluent default template effects не объявляются
исчерпывающим проверенным assistive-technology поведением.

Проверки: [compiled layout/input](../../validation/stage2-tests.json),
[Windows native review](../../validation/stage2-native-review.json),
[визуальный обзор](STAGE2-REVIEW.md). Полный Narrator/TalkBack audit и regression
на настоящих native media surfaces — явные release gates этапов6/9/11.
HTML axe не является инструментом проверки native Avalonia controls.
