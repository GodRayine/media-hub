# Media Hub — предлагаемая дизайн-система

29.11.2026. Рабочая визуальная основа для рассмотрения, пока не согласована.
Native Avalonia приложение; HTML макет — только средство обсуждения.

## Направление и проверка замысла

Личная медиатека: спокойная полка, где обложки помогают узнавать произведения,
а состояние файла отвечает «можно ли смотреть сейчас». Desktop имеет устойчивую
левую навигацию и компактный download status внизу; телефон — четыре основных
пункта и раздел «Ещё». Первый экран — видеотека с продолжением просмотра.
Сервис не изображается как подписочный streaming catalog: локальная копия,
доступный ПК и ещё не скачанная серия явно различаются.

Памятный элемент — собственные геометрические обложки с небольшим срезом угла,
как закладка. В остальной оболочке сдержанная плотность без декоративных метрик,
рекламных hero, autoplay carousel, glass blur и общего одинакового card grid
для всех сущностей: видеотека — обложки, очередь — строки, документы — список.

UI UX Pro Max обновлён до968fb3156775 перед этим проектированием.
Design-system search «offline media library» вернул Feature-Rich Showcase;
уточнение product «media player» также дало social/news platform. Проверенного
product match личной offline library не найдено. Эти marketing рекомендации
не сохранены как дизайн приложения. Навигация, virtualization и focus/modal
основаны на подходящих локальных stack/UX результатах; палитра/композиция —
наша рабочая дизайн-гипотеза, не результат database match.

## Семантические цвета

| Token | Dark | Light | Назначение |
| --- | --- | --- | --- |
| background | #131D2B | #F4F6FA | Рабочая область |
| surface | #1B293B | #FFFFFF | Панели и меню |
| raised | #25354A | #E8EEF6 | Выбор/hover/вторичный фон |
| text | #EEF3FA | #172536 | Основной текст |
| muted | #B2C0D2 | #506176 | Метаданные/подписи |
| accent | #9CCBFF | #245CAA | Основное действие/фокус |
| on-accent | #10243E | #FFFFFF | Текст основной кнопки |
| boundary | #778BA6 | #75869C | Значимая граница control |
| success | #80CBC4 | #226D62 | Доступно/завершено |
| warning | #F4CA83 | #835500 | Ожидание/конфликт |
| danger | #FFB4B4 | #A82D3E | Ошибка/удаление |

Все компоненты используют semantic tokens, не собственные цвета.
Disabled control имеет disabled semantics и label причины; opacity не единственный
сигнал. Обычный текст ≥4.5:1, meaningful boundaries/icons ≥3:1. Декоративный
divider может быть слабее и не служит единственным обозначением области клика.
Цвет состояния всегда сопровождается текстом/значком.

## Типографика, размеры и компоненты

Один спокойный UI sans: Segoe UI Variable/Segoe UI на Windows, Noto Sans на Linux,
системный sans на Android. Шрифтовые файлы не скачиваются для макета; реальные
fallback/Cyrillic/CJK/emoji в product packaging проверяются отдельно.
Заголовки28/22/18, основной текст16, метаданные14, line-height1.5.
Числа progress/sizes — tabular figures, без отдельного monospace для всего UI.
Reader выбирает свой serif/sans и масштаб, не наследует плотность оболочки.

Spacing4/8/12/16/24/32. Border radius: controls8, panels12, covers10 со срезом;
не одинаковый radius у всех объектов. Desktop sidebar216, content padding32,
максимальная длина читаемого текста~72ch. Dense list row≥56, button≥40 desktop,
Android targets≥48dp и gap≥8. В макете touch targets≥48 CSSpx при phone width.

| Компонент | Состояния/поведение |
| --- | --- |
| Navigation | Current state и label; back stack сохраняет query/filter/scroll |
| Search | Visible label, Ctrl+K, Escape возвращает фокус; partial source errors отдельно |
| Media tile | Title/year/episode, available-on label; resume не скрыт только на hover |
| Download row | Selected episodes, progress/bytes, speed и pause/resume; waiting reason |
| File selection | Checkboxes, quality, target folder, size и conflicts до запуска |
| Playback | Video surface отдельно от controls; keyboard alternatives, track/delay menus |
| Document row | Format/position/revision; conflict badge ведёт к двум версиям |
| Device row | Online/offline+last seen; grants/revoke, no pretend availability |
| Dialog | Focus inside/trap, Escape, return to opener; destructive default не primary |
| Toast | Ненавязчивый status, не единственное место ошибки; доступен screen reader |

Focus outline2px +offset3, contrast independently per theme. Selection имеет
shape/label помимо цвета. Иконки одного outline семейства24/20px stroke1.75;
decorative рядом с label скрыты для screen reader, icon-only control получает имя.

## Адаптация и движение

≥1100: sidebar+4–5 covers;740–1099: узкая rail с доступными названиями,
ниже740: bottom navigation «Видеотека / Поиск / Загрузки / Ещё».
Документы/устройства/модули/настройки остаются доступны через «Ещё».
Source selection/detail на телефоне открывается отдельной страницей, не тесным
боковым inspector. На широком экране detail может быть split view.
Dialog на small phone имеет scroll и не прячет action за экраном/keyboard.
Safe insets обязательны Android; web макет использует env(safe-area-inset-*).

Отклик120ms, drawer180ms, только transform/opacity/color, без постоянной анимации.
Reduced motion отключает movement/animated progress. Native seek feedback
показывает pending state; не блокирует UI fake spinner без текста.

## Перед реализацией

Нужно рассмотрение пользователем и отдельная native проверка text scaling,
keyboard/screen reader, platform safe areas и native host focus. HTML screenshot
не доказывает Avalonia accessibility/native layout. Открытые замечания — в UX.md.
