# Актуальная система E.1 —02.12.2026

Пользователь одобрил E; runtime alpha2026.4.9.24 использует direction-e.json и
типографику E.1. Обязательные текущие правила — [STYLE-GUIDE](../../docs/design/STYLE-GUIDE.md).
Исторические D/D.1 ниже не переопределяют E.1; metric теперь UI/tnum, а не serif.

# Актуальное уточнение D.1 — типографика,30.11.2026

Alpha2026.4.9.12. Документы/чтение объединены в media.documents. App zoom удалён; крестик спрашивает действие с запоминанием. Общий checkbox и поиск центрируют подписи; tray menu компактный. Все видеофункции объединены в media.video; оформление не менялось. Центрирование кнопок и единая оконная шапка уточнены в STYLE-GUIDE. Принятые цвета и композиция D сохранены. Обязательные правила
для разработчиков: [STYLE-GUIDE](../../docs/design/STYLE-GUIDE.md),
[source tokens](typography.json). Golos Text для UI, Literata для произведений/
чтения/табличных метрик; semantic renderer общий, роли UI API1.1. Образцы
доступны в Настройки → Образцы оформления. Эти правила заменяют прежнюю
односемейную шкалу ниже; исторический HTML D не переписывается.

---
Исходная система и закрытие этапа2:

# Media Hub: визуальное направление D

30.11.2026. Выбранная визуальная основа после отклонения прежней попытки. Для просмотра
используется HTML D, версия 2026.4.9.5. Пользователь принял направление D30.11.2026;
[подтверждение](../../validation/design-d-acceptance.json).
Этап2 завершён в native alpha2026.4.9.7; финальный Windows-smoke PASS. Архитектура/дизайн и итоговый gate — docs/architecture/README.md.

## Композиция

Постоянная боковая навигация, сохранённые сеансы просмотра и библиотека
обложек. Детали фильма заменяют рабочую область, не создают окно или
постоянный inspector. Загрузки показывают задания, документы свои версии,
устройства состояние связи. Внутренний modal используется только для выбора
или короткого действия. В актуальном native compact layout — внутреннее меню разделов и меню функций
текущего раздела, чтобы модульность не ограничивалась фиксированным набором tabs.

[Аудит, сравнение композиций и план до кода](../../docs/design/direction-d/DESIGN.md).
Использованы оба подключённых plugin: Taste (entry + product frontend-ui-engineering)
и frontend-design (концепция, типографика, самокритика). Landing/hero правила
не используются как шаблон экрана приложения.

## Токены и компоненты

[Токены D](direction-d.json) получены из настоящего CSS после проверки.
Исходник: docs/design/direction-d/styles.css. Графитовые поверхности,
сдержанный холодный акцент, светлая нейтральная primary button. В light theme
те же семантические роли. Minimum normal text tokens: 5,60:1 dark / 4,93:1 light;
control boundaries: 3,83:1 / 3,24:1. Tokens применены в native shell. Контраст произвольных Fluent/native backend
templates и assistive technology поведение проверяются дополнительно перед выпуском.

Golos Text variable 400–900 локально, без установки в ОС. Body14,
secondary12, heading28, section18, film36. Scale по роли, интервалы4/8/12/16/24/32.
Radius8 для controls,12 для media,16 для modal. Tabler outline20, stroke2,
одна семья. Лицензии OFL/MIT и авторы обложек включены в макет.

Button: primary для одного главного действия, secondary с ясной границей,
quiet для вспомогательного, icon-button с aria-label. Hover/press/focus/disabled
определены. Макет не имитирует системные caption buttons браузера/Windows.
Клавиатурный focus виден, modal имеет initial focus, замкнутый Tab и Escape.
Переходы страниц сохраняют шапку в поле зрения. Нулевой выбор не отправляется.

## Адаптация и доказательства

Реальный Edge:320/375/768/1024/1440, landscape812×375, обе темы;
text200: медиатека1440 и медиатека/настройки320. Семантический CSS reduced-motion
fallback без runtime emulation. Нет autoplay, циклических анимаций, внешних
шрифтов или live API. Все пользовательские состояния демонстрационные.
[Review](../../validation/design-d-review.json), [проверка](../../validation/design-d-check.json),
[просмотр/запуск](../../docs/design/README.md).

Для native макетов проверены keyboard/modal/back, labels, headings/live semantics,
touch controls и text200/reflow. Полный Narrator/TalkBack и native media surfaces
регрессия — release gates этапов6/9/11; HTML axe не заменяет native audit.
Состояния browser/reader/editor/file-plan описаны в актуальном UX и реализованы
как интерактивные fixtures. Android device insets/IME требуют runtime адаптера.

## История

[Исторический MASTER B](MASTER-native-b.md). Существующий tokens.json
соответствует исходникам native B2 и сохранён отдельно от D. Не смешивать
его с direction-d.json и не выдавать старые native проверки за QA нового D.


## Native детализация — 30.11.2026

Tokens D, Golos Text и Tabler в Avalonia shell/renderer. Alpha2026.4.9.7:
18 routes и9 extension DLL. Desktop light/dark, small320/375/768/1024/1440,
landscape812×375, text200 проверяются реальным Skia/Avalonia layout headless.
[Отчёт](../../validation/stage2-tests.json), [обзор](../../docs/design/STAGE2-REVIEW.md).
Это не Android runtime. Global sidebar modules Видео/Документы/Устройства;
Film/Series внутри Library, Sites/Downloads/Organization внутри Видео.

Grid mincell240×textScale, локальная ширина учитывается при вложенных grid.
Отступ main40 desktop /16 compact. Header44dip controls, search max380;
compact короткая строка menu/back, поиск и одна кнопка внутренних функций.
Текст100/150/200%; base14/secondary12/heading28/section18, reader22×zoom.
Размеры targets≥44dip, wrapping labels, видимый focus, никакой зависимости от hover.
Modal max560, viewport−32 width и viewport−48 height, scroll, disabled backdrop,
Cycle Tab и focus return; клики по фону не теряют введённые данные.

Button states: primary нейтральная заливка, secondary boundary=control,
active background=selected/border=accent; hover=hover, press=selected,
focus2dip accent, disabled muted+opacity. Disabled commit сопровождает текст
причины. Status/error live semantics добавлены; реальные объявления Narrator
пока не проверены. User transitions отсутствуют, reduced-motion не требует
другого layout. Asset credits сохранены, глобальная установка fonts не выполнялась.

Windows interaction smoke новой сборки завершён после пользовательского
возобновления:27 UIA observations,7 F8 exports, темы/compact366/text200/menu/
modal focus/keyboard/source plan/queue/reader проверены. Предыдущее прерывание
сохранено в истории, блокировкой больше не является.
