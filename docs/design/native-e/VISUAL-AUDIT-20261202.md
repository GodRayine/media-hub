# Визуальный аудит прототипа E — 02.12.2026

**Актуализация:** D01–D05 исправлены, связанный D06 также закрыт.
[Повторная проверка и новая сборка](FIXES-20261202.md). Ниже сохранён исходный
результат прежней сборки с найденными дефектами.

**Приёмка дизайна не пройдена: открыты5 дефектов.** Проверка выполнена по
[новому регламенту](../../TESTING.md) на открытом нативном окне текущей сборки.
Исправления во время аудита не вносились, история неудачных результатов сохранена.

## Объём и среда

11 самостоятельных сценариев,17 исполнений из100: **12 пройдены,5 не пройдены**,
непроверенных исполнений нет. Два сценария содержат минимальную техническую часть
(V03 — состояние сведений; V10 — позиция плеера); обе технические части пройдены.
В пяти неудачных исполнениях найдены5 дефектов; часть повторяется в вариантах.
Клики, снимки и отдельные замеры не считаются тестами; assertion-runner не запускался.

Начальный план:10 сценариев/14 исполнений, бюджет20 с резервом6. При сверке
покрытия до соответствующего запуска добавлены Новая папка, компактные Настройки
и отдельное исполнение границ перемотки. Итог17; осталось3 места резерва.
Повторов после исправлений нет: сборка заморожена. Полный план, ожидания,
предусловия, фактические результаты и UIA/снимки:
[report.json](../../../validation/design-audit-20261202/report.json).

Windows, Avalonia12.1.6/.NET10, standalone Native E. Светлая и тёмная темы;
обычное окно1362×882, компактное902×629, fullscreen3440×1440. Матрица выбрана
по рискам, каждое состояние не повторялось во всех сочетаниях. Осмотрены медиатека
в двух видах, дерево/поиск/пустой результат, обе сворачиваемые панели, inline
редактор, импорт/предпросмотр, очередь/ошибка/сведения, ссылки, документы,
модули, настройки, плеер и вложенные меню. Длинные кириллические названия/пути,
переносы, scrollbar, hover-громкость, фокус/Tab/Escape и палитра при диалогах
проверялись на настоящем окне. Старые401/523 headless-отчёты не являются этим прогоном.

## Найденные дефекты

| ID | Приоритет | Наблюдение и ожидаемое исправление |
| --- | --- | --- |
| D01 | Средний | В обложках карточки одной строки центрированы по высоте. Многострочное название поднимает изображение примерно на12dip, длинное — примерно на48dip. Выровнять карточки по верхнему краю и согласовать высоту текстового блока. |
| D02 | Средний | Выбранное видео показано в свойствах и транспорте, но в сетке обложек постоянного выделения нет. Добавить читаемое selected-состояние, отличимое от hover. |
| D03 | Средний | При0 результатах поиска справа остаются свойства и команды прежнего видео. Согласовать панель с результатом либо явно объяснить сохранённый выбор вне выдачи. |
| D04 | Низкий | Пустой поиск предлагает выбрать «все папки», хотя такой команды больше нет. Указать существующее действие «Медиатека». |
| D05 | Низкий | Ошибка torrent/magnet расположена после выбора папки и пояснения, обычным цветом. Поместить непосредственно под ошибочным полем и обозначить состояние ошибки. |

D01/D02: [снимок обложек](screenshots/audit-covers-20261202.jpg).
D03/D04: [пустой поиск](screenshots/audit-empty-search-20261202.jpg).
D05: [форма с ошибкой](screenshots/audit-download-error-20261202.jpg).

Критических перекрытий недоступного управления в выполненных сценариях не обнаружено.
Текст кнопок/полей и оси бегунков выровнены; scrollbar не перекрывает просмотренный
контент; последние команды доступны прокруткой. При открытии диалогов фон получает
единое затемнение, основной цвет кнопок сохраняется; после закрытия фокус возвращается.

Рекомендации вне списка отказов: ограничить ширину списка действия закрытия на
широком окне; уменьшить многострочный заголовок в компактных свойствах; уточнить
контекст навигации Видео и общего транспорта в разделе Документы.

## Исполнения

| Исполнение | Результат | Фактический результат |
| --- | --- | --- |
| V01-light-wide | Не пройден | List, header48dip, status footer and independent panel hide/restore are aligned; selected Spring is preserved. Cover grid has uneven row alignment when a title wraps and no selected-card indicator (D01,D02). |
| V02-dark-wide | Не пройден | Nested tree selection and footer1 are consistent. Missing query gives0 and a readable empty state; clear and Library restore6 items. However Properties keeps previous Moon actions for empty results (D03), and recovery copy refers to removed All folders command (D04). |
| V03-light-wide | Не пройден | Cancel retained Spring. Save stored the long Cyrillic name for Spring only; Sintel and other entries unchanged, name survives navigation to Downloads and back in this session. Inspector wraps and scrolls, transport truncates within bounds. Cover-row misalignment D01 becomes larger with long title; no data loss in the technical part. |
| V03-dark-compact | Пройден | At902x629 dark, long title wraps without horizontal overlap; inspector scroll reaches metadata/edit/watched controls with separate scrollbar gutter. Inline editor labels/fields and buttons fit. Cancel discards temporary new text and retains saved long name. No additional persistence claim. Long serif title occupies much of inspector (composition recommendation). |
| V04-light-wide | Пройден | Source and destination labels align with controls; long source path wraps in preview without clipping, command row reachable. Background keeps semantic button colors under one scrim. Tab moved Cancel→Done; Escape closed nested preview and returned focus to Import. No copy/network operation claimed. |
| V04-dark-compact | Пройден | Тёмный компактный импорт: длинный исходный путь перенесён на три строки; назначение и пояснение в пределах диалога, кнопки закреплены снизу. Палитра основной кнопки и затемнение фона последовательны. Escape закрывает предпросмотр и возвращает фокус на Импортировать. Файлы не копировались. |
| V05-dark-wide | Не пройден | Queue rows, state text, progress and right-aligned controls are legible in dark theme. Empty link produces correction text and focuses field; corrected .invalid URL adds only preview job. Pause→Paused and resume→Downloading observed. Detail dialog reads Charge data and closes back to queue; no network/download completion claimed. Error wording could sit directly under input as a minor improvement. Критерий расположения ошибки рядом с вводом не выполнен: D05. |
| V05-light-compact | Не пройден | Светлая компактная очередь: статус pause/resume меняется последовательно, карточки и прогресс без пересечений, нижний раздел Завершено доступен прокруткой. Пустое добавление показывает пояснение и фокус поля, Escape возвращает кнопку добавления. Сведения Charge показывают его имя/назначение/189МБ, закрываются обратно в очередь. Ошибку лучше визуально приблизить к полю ссылки (рекомендация). Сетевые загрузки не запускались. Критерий расположения ошибки рядом с вводом не выполнен: D05. |
| V06-light-compact | Пройден | Свои ссылки в компактной светлой теме: карточка/домен и кнопка размещены свободно; полный адрес читаем в диалоге. Escape возвращает фокус О ссылке. Форма добавления содержит адрес/пояснение/две доступные кнопки, Отмена закрывает без изменений списка. Внешние сайты не открывались, адрес не сохранялся. |
| V07-light-compact | Пройден | Пустой раздел Документы читаем: заголовок, отсутствие файлов и граница прототипа явно показаны, текст переносится в пределах области. Возврат кнопкой Видео открывает медиатеку в том же окне. Общая навигация Видео и транспорт остаются в Документах — рекомендация по контексту, не clipping-дефект. |
| V08-dark-compact | Пройден | Компактный тёмный диалог Модули: описания обоих расширений переносятся без обрезки; поля/кнопки и фон читаемы. Tab переводит фокус Отмена→Готово; Escape возвращает фокус Модули и исходную библиотеку. |
| V09-dark-wide | Пройден | Dark settings page has readable heading/group labels and centered32dip controls. Close-action popup opens within window bounds, selection changes to Hide to tray. Prototype explicitly states non-persistence; no OS tray behavior claimed. Field spans unnecessarily large width (minor composition recommendation, not clipping). |
| V10-light-wide | Пройден | Long player header fits at wide size. Buttons/time/slider axes and one gear are legible, hover icon→slider persists. +30 changed03:33→04:03, -10→03:53; next Sintel then previous restored Spring at03:53. Speed selection closed submenu and returned gear focus. Fullscreen3440x1440 preserves16:9 with side bars; Escape restores1362x882 then library. Static illustration only. |
| V10-dark-compact | Пройден | Тёмный плеер 902×629: длинная шапка на двух строках, timeline и все транспортные кнопки видимы без пересечения. Аудио English и Русские субтитры отображаются после выбора; +100 мс меняет подпись 0→100 мс. Меню открываются в пределах окна, Escape закрывает только меню с фокусом на шестерёнке; следующий Escape возвращает медиатеку. Hover значок→полоса сохраняет видимость громкости75, оси выровнены. Реальное воспроизведение/субтитры не проверялись. |
| V11-light-compact | Пройден | Новая папка: длинное кириллическое имя остаётся внутри однострочного поля, End показывает конец горизонтальной прокруткой. Кнопки/подписи/рамки выровнены. Отмена возвращает фокус Новая папка, дерево прежнее без добавленной папки; диск не изменялся. |
| V09-light-compact | Пройден | Светлые компактные Настройки: заголовки, кнопка темы, подписи и ComboBox не пересекаются; список целиком внутри окна, выбранное Закрывать приложение видно в поле. Видео возвращает медиатеку. Сохранение и настоящее закрытие/трей не заявляются: у прототипа явное ограничение, настройки не сохраняются. |
| V10-light-compact-boundaries | Пройден | Home на шкале→00:00; −10 сохраняет00:00/0%. End→07:44; +30 сохраняет07:44/100%. Ни отрицательного времени, ни выхода за длительность; подписи и бегунок в пределах. Escape вернул медиатеку. Это состояние статичного прототипа. |

## Границы и состояние сборки

Использованы только fixtures и состояние в памяти. Сохранение/отмена метаданных
проверены с уходом/возвратом и неизменностью соседнего материала. Позиция +30/−10,
возврат к предыдущему видео и ограничения00:00/07:44 подтверждены. Это не доказывает
работу реальных кодеков, субтитров, загрузок или импорт на диск. Они не запускались.
Не проводилась новая квалификация production, других ОС/DPI, tray и Narrator.

EXE SHA256: `0c7d246f58c0eb84db98df1bec99d0c6e2d304492b7ac46321330f6e46ab7eb2`.

DLL SHA256: `24fd64d552a157084a6325286edb60ae7c7b25888ce2828a5b7443c024ab033f`.

Хеши до и после совпадают. Production source, версия2026.4.9.23 и ZIP не менялись.
Этап7 не начат. Следующий шаг — исправить D01–D05 и повторить только выявившие
их сценарии и непосредственно затронутые состояния по отдельному плану.
