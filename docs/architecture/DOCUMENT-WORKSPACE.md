# Документная библиотека — реализация этапов8–9

Обновлено03.12.2026, кандидат alpha2026.4.10.37. Этап8 завершён,9 в работе.
[Итог, точные версии проверок и границы](STAGE8-COMPLETION.md).
Service API1.9/UI1.13, SQLite schema4. Прежние расширения сохраняют свои API.

`media.documents` предоставляет каталог и команды, host — нативную читалку.
`IDocumentContext` возвращает scoped `IDocumentWorkspace` и непрозрачный план
выбора документа. Расширение не получает файловые пути, PDF handles или SQLite.
`ScopedDocuments` проверяет `DocumentRead`/`DocumentWrite` в области `documents`,
поколение модуля и отмену. Выбор источника дополнительно требует `FileRead`.
Открытие внешней ссылки отдельно требует `OpenExternalLink/web`.

Импорт показывает формат/размер/название, создаёт проверенную SHA-256 копию,
не перезаписывает источник и распознаёт точные дубликаты. Документы — обычные
PDF/EPUB/FB2 в отдельном `Documents`, рядом с выбранным медиакаталогом.
SQLite хранит идентичность, метаданные, ревизии, предпочтённую версию, позицию
и закладки. Миграция3→4 предварительно копирует старую БД.

PDF обрабатывает KillerPdf.Engine1.9.7. Desktop получает native OpenJPEG;
общая infrastructure исключает native assets. Android использует подключённый
адаптер `PdfRasterizer` для системного PdfRenderer; protected PDF требует API35+.
Изменения note/highlight/edit/delete сохраняются incremental append в новую
обычную PDF-копию. История — DAG с неизменяемыми родителями. Параллельные правки
дают несколько heads. Явное принятие версии создаёт ревизию со всеми heads в
родителях и сохраняет прежние файлы. Конфликт ожидаемой версии не перезаписывает
текущую. Файловый pending journal позволяет завершить сохранение после crash.

EPUB/FB2 преобразуются в инертные нативные блоки. Используются OCF container/
manifest/spine, XHTML/FB2 XML, заголовки, emphasis/strong, внутренние ссылки и
PNG/JPEG/GIF. ZIP/XML имеют ограничения размера, глубины и числа элементов;
пути ресурсов остаются внутри архива. Внешние ресурсы не загружаются, scripts/
iframes не исполняются. CSS поддерживается частично: emphasis/weight/alignment;
палитра и шрифт читалки следуют приложению. Это не полный CSS/browser renderer.
Исторический VersOne+WebView probe не включён в новую реализацию.

Позиция книги содержит UUID ревизии, раздел, стабильный anchor и смещение
UTF-16 в тексте блока. PDF использует страницу и относительное положение по
высоте страницы. Размер текста — параметр читалки, не масштаб приложения.
Есть содержание, поиск, закладки и возврат по истории внутренних переходов.
Иллюстрации имеют зарезервированную геометрию, ограничение декодирования и
видимое сообщение при ошибке. Проверенный parsed snapshot кэшируется, чтобы
каждая иллюстрация не вызывала повторное чтение/хеширование всей книги.

Проверено: D01 import/migration/duplicates/search/bookmark/reopen, D03 две PDF
ветви/resolve/реальный crash/recovery; Windows native D02 PDF и D04/D05 книги,
обе темы/компактный размер/semantic reflow/restart. Независимый pypdf читает все
четыре PDF-версии и комментарии. [Общий отчёт](../../validation/stage89/report.json)
сохраняет неудачи и повторы; он не является Android/Linux квалификацией.

D06 дополнительно прошёл технический корпус: многостраничный PDF, embedded
Literata/кириллица, скан, JPX, crop/Rotate90/UserUnit2 и AES-256. Для unsigned
представления поля прав доступа после Overflow используется штатный ограниченный
режим совместимости KillerPdf с обязательной аутентификацией. Независимый pypdf
подтверждает сохранённое шифрование, прежние права, incremental prefix и комментарий.
Повреждённый pending journal не блокирует чтение прежней версии и остаётся для
восстановления; предупреждение показывается в каталоге/читалке. ZIP escape/bomb,
XXE/malformed XML и чрезмерные изображения отклоняются; loopback-приёмник не получил
автоматических запросов. Известная IDPF-обфускация неиспользуемого шрифта допускается:
нативная читалка использует собственную гарнитуру. Это ограниченный корпус, не полный
аудит PDF/EPUB или безопасности движка.

Локальные native corpus/password/rotation/fit, длинные главы/память/lifecycle,
Linux/Android и полные документные notices завершены в блоке79–86.
Android/LAN приёмка сетевой синхронизации DAG/конфликтов и общая квалификация
Android-поставки остаются этапом9; общий SQLite journal принят ранее в N07-17.

## Уточнение после оформления читалки

Библиотека и читалка согласованы с Video: Workspace/Catalog/MediaCard, компактные
шапки, icon controls и правые свойства/содержание/поиск/закладки/комментарии/версии.
Левого списка файлов нет. Общая module navigation сохранена. Длинные главы
показываются окнами до80 блоков по4096UTF16; границы целых слов/grapheme,
а позиции хранят исходный anchor/offset. Стабильный locator удерживается до
перестроения при resize; обновление открытой панели не запускает лишний Render.
Windows D02-22/D05-26/D04-28 подтверждают сохранение PDF и позиции после темы,
размера текста, окна и холодного запуска. Подробности и неудачи — в
[визуальном отчёте](../../validation/stage89/UI-READER-REVIEW.md).

Android теперь имеет рабочий APK-хост, статически зарегистрированный
`media.documents`, приватные profile/Documents, SAF через StorageProvider streams
и ту же нативную читалку. D04-32 на физическом A069P/API37 прошёл полный EPUB
import→illustration/footnote→search→bookmark→reflow/theme→pause/force-stop/reopen.
Независимо проверены private SQLite/source SHA и точный locator para20/offset0/1.1.
На тот момент это не закрывало8.2; полная приёмка Android-продукта остаётся этапом9.

Платформенный PdfRasterizer принимает пароль только в памяти; Android использует
системный PdfRenderer, включая LoadParams на API35+. На29–34 защищённый PDF
получает объяснение и вариант открыть на ПК. Native PDF реализация принята
сценарием86 в дополнение к аппаратным36/76. Touch по умолчанию прокручивает PDF; команда выделения/заметки
включает выбор фрагмента, Back отменяет выбор. Desktop drag-selection сохранён.
Android lifecycle задаётся MainViewFactory; сервисы живут на уровне процесса,
поворот не создаёт вторую очередь SQLite. Пауза сохраняет позицию и маршрут.

Исходные API сверены с [Avalonia12 migration](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes)
и [Android PdfRenderer](https://developer.android.com/reference/android/graphics/pdf/PdfRenderer).
Отдельно остаются полная Android accessibility/large text/insets,
Video/downloads/background/LAN и общая квалификация Android-поставки.

Форматы EPUB: [W3C EPUB3.3](https://www.w3.org/TR/epub-33/).
Сравнение движков и лицензий: [DOCUMENT-BACKENDS](../DOCUMENT-BACKENDS.md).

Уточнение03.12: Android D02-36 прошёл защищённый PDF с поиском/закладкой/
touch-note, IME, темами, encrypted incremental save и coldreopen/пароль снова;
D05-38 прошёл FB2 с иллюстрацией/сноской и точным locator после coldreopen.
Независимые readback JSON и границы приведены в
[Android review](../../validation/stage89/UI-ANDROID-REVIEW.md).
Прежнее «ожидает приёмку» выше относится к полному корпусу/rotation/Linux,
а не отменяет эти два проверенных сценария. На тот момент этап8 ещё не был закрыт.

## Завершение03.12.2026

Полный выбранный native PDF corpus принят Windows80/Linux81/Android86,
Linux EPUB82 и long FB2/Noto84 сохраняют точные locators после restart.
Сохранённые encrypted revisions независимо прочитаны pypdf, исходные SHA/prefix
неизменны, пароль отсутствует в settings. Windows-каталог35 сохраняет viewport
при выборе; touch PDF37 учитывает плотность при raster/reflow/rotation.
Полные notices включены в Windows/Linux/APK. Подробные ограничения размеров,
частичной CSS-поддержки, оконного чтения и API35+ — [итог этапа8](STAGE8-COMPLETION.md).
Полная Android accessibility/background/LAN-приёмка остаётся9, UIA не заменяет TalkBack.
