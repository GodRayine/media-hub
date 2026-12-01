# Проверка native макетов этапа2

Alpha2026.4.9.7, 30.11.2026. Дизайн D сохранён, навигация приведена к расширениям.
Подробные схемы и состояния: [UX](UX.md), [MASTER](../../design-system/media-hub/MASTER.md).

## Проверено

18 routes ×8 размеров/масштабов ×2 темы =288 actual Avalonia/Skia headless
layout cases. Без горизонтального переполнения controls/обычного текста.
Текст внутри single-line TextBox намеренно прокручивается в собственном viewport,
это не горизонтальная прокрутка всего экрана. Проверены320/375/768/1024/1440,
landscape812×375 и text200 на320/1440. Экспортированы54 PNG.

20 compiled tests охватывают policies, поиск empty/loading/offline/retry,
plan no-space/zero files/confirm→queue/pause, modal Tab/Escape/focus return,
file collision+new target+confirm, PDF обе версии/save error, pairing invalid/
grants/copy offline, CtrlK/back, labels/headings/targets, compact menus и
прокрутку до commit при text200. [Отчёт](../../validation/stage2-tests.json).

Визуально просмотрены desktop library/sites/reader, phone devices и320 text200
download plan. После проверки сокращены compact navigation и search placeholder:
внутренние функции открываются единым menu, Back — доступная иконка44dip.
Текст не уменьшается для имитации прохождения reflow. Цветовые tokens те же,
что в принятом D; прежний contrast validator выполняется отдельно.

## Финальная Windows-проверка — PASS

После сообщения пользователя «Проверяй» управление возобновлено. Найдено одно
существующее собственное окно. Первое действие дало unavailable geometry;
активация вернула видимое окно, OS screenshot capture заработал. Никакие
настройки ОС не менялись. Alt+Space оказался занятым пользовательским launcher:
в него ничего не вводилось, возврат в своё окно активацией, далее использовано
настоящее системное меню окна через title icon для ручного изменения ширины.

Подтверждены27 UIA observations: queue pause/resume, search Spring→release→plan
(1080p no-space disabled→720p enabled)→enqueue; CtrlK focus и AltLeft back из
поискового поля; reader обе PDF версии; modal initial Close focus, ShiftTab→Save,
Tab→Close, Escape→opener, один top-level window. Светлая/тёмная темы визуально
проверены. Native client366×980, text200, section menu и video functions menu
работают; controls/text reflow видны в реальном окне. Exact320/375 и landscape —
отдельные headless cases, не придуманное изменение размера native окна.

Сохранены7 F8 exports из настоящего Windows окна, runtime, UIA log и hash
Desktop.dll. Экспорты не выдаются за screenshots ОС. [Review.7](../../validation/history/stage2-native-review-2026.4.9.7.json),
[UIA](../../validation/stage2/native-uia.json), [gate](../../validation/stage2-completion.json).
Тестовое окно штатно закрыто; повтор list_windows подтвердил отсутствие.

Windows smoke не заменяет будущие Narrator/TalkBack/native media surface/
Android IME/insets/release проверки. Для responsive ранее не было verified
совпадения в локальном Avalonia skill search; применены общие UX focus/reflow
рекомендации и фактические tests по
[официальному headless API](https://docs.avaloniaui.net/docs/testing/setting-up-the-headless-platform).
Перед этой проверкой skill повторно обновлён до8dcc92c1970f, backup сохранён,
modal focus search PASS. Предыдущая остановка — только история, не текущая блокировка.


## Типографика D.1 после закрытия этапа
Current.8 review: [typography](../../validation/typography-native-review.json),
6 F8 exports/две гарнитуры/чтение/образцы/обе темы/text200/modal header focus.
Полный функциональный Windows-smoke.7 выше сохранён как baseline
[в истории](../../validation/history/stage2-native-review-2026.4.9.7.json).


## Уточнение кнопок и шапки —30.11.2026
Alpha2026.4.9.9:26UI checks/304layouts,19routes/57PNG; common caption alignment,
sidebar icon-label, объединённый Header/window chrome. Windows18UIA/6F8exports:
[review](../../validation/window-chrome-native-review.json). Drag/resize/minimize/
restore/close и modal/text200 проверены на итоговойDLL. История.8 типографики:
[review.8](../../validation/history/typography-native-review-2026.4.9.8.json).
Этап3 follow-up не меняет согласованный дизайн/модульность или границы этапа2.


## Объединение video —30.11.2026, alpha2026.4.9.10
По последнему указанию пользователя media.video.* сведены в одно media.video.
Текущая поставка:4DLL,19routes/304layout cases/57PNG,27UI checks/30foundation checks.
Видеофункции сохраняют внутренние классы,11страниц/4меню/4actions и один owner.
Старые route IDs заменены на media.video:<feature>.<page>, старые пакеты исключены.
Независимая загрузка единственного Video пакета без legacy DLL проверена тестом.
[Состав](../extensions/README.md),
[Windows review](../../validation/video-consolidation-native-review.json).
Архив.9 до изменения — validation/history/video-before-consolidation-2026.4.9.9.zip.
Прежняя таблица/счётчики .7/.8/.9 выше описывают исторические инкременты.


## Текущее уточнение alpha.12
3DLL/19routes/304layouts,31foundation/20runtime/32UI checks PASS. Checkbox и
поиск центрированы, app zoom удалён, внутренний close prompt с запоминанием и
акцентной Отменой, Settings close behavior, компактное tray menu.
[Current native increment](../../validation/close-choice-native-review.json),
[основа3](../architecture/STAGE3-FOUNDATION.md). Native source/queue smoke.7,
typography.8 и chrome.9 выше исторические; не объявляются полностью повторёнными.
