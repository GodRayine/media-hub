Актуализация04.12.2026: кандидат42, «Видео» упрощено и принято в выбранном
объёме на Windows/собственном API36 AVD. [Отчёт](../../validation/video-simplification-20261204/REPORT.md).
Этап9 остаётся открытым, аппаратная версия42 не проверялась. Пакет94/94,
до hard100 осталось6; перед дальнейшей матрицей нужен пересмотр. История ниже
сохраняет фактические номера сборок и границы прежних проверок.

# Android host: текущее состояние этапов8–9

03.12.2026, alpha2026.4.10.37 candidate. Это описание реализованного кода и границ
приёмки, а не утверждение о завершении Android-продукта.

Этап8 завершён: [локальная документная приёмка](STAGE8-COMPLETION.md).
В86 на собственном API36/x64 AVD принят полный выбранный PDF corpus/rotation,
encrypted note/save/IME Back/cold password/comments с независимым readback.
Touch PDF37 учитывает RenderScaling/zoom и обновляет слишком маленький растр.
ARM64 APK37 собрана, аппаратная проверка37 не проводилась; телефон остался33.
Этап9/TalkBack/200%/320/375/insets/16КБ/background/peer-sync и четыре будущие
UX-итерации открыты. Исторические результаты ниже сохраняют фактические версии.
Общий пакет теперь86/94,38PASS/45историческихFAIL/3INTERRUPTED, RUNNING нет;
до следующих исполнений требуется пересмотр оставшейся матрицы с резервом.

## Документы и UI

Avalonia12 activity lifetime, статически зарегистрированные доверенные media.documents
и media.video; платформенные пути/SAF URI не передаются extension capability как
дескриптор произвольного файла. Private canonical FilesDir содержит profile, Media,
Documents и служебный cache. Общие renderer/Ui/Typography/AppTheme/ReaderLayout.
Нет WebView и встроенных демонстрационных данных. App.Styles содержит FluentTheme
непосредственно; shared styles подключены следующим элементом.

Реальная приёмка документов: EPUB D04-32; protected PDF D02-36 (поиск, закладка,
touch note, encrypted incremental revision, обе темы, cold restart и независимый
pypdf/SQLite/sourceSHA); FB2 D05-38 (сноска, иллюстрация, поиск, размер текста,
закладка и точное fb2#text20/offset0/scale1.1 после cold restart). Это отдельный
телефон420dip/API37;320/375/landscape/text200/TalkBack ещё не квалифицированы.

PDF private revision проверяет backend, затем system PdfRenderer рисует на worker.
Password LoadParams доступен API35+; наAPI29–34 protected PDF возвращает явное
ограничение и следующий шаг. Пароль остаётся в памяти открытой читалки.
[Android PdfRenderer](https://developer.android.com/reference/android/graphics/pdf/PdfRenderer).
Keyboard layout учитывает InputPane в client coordinates, включая несовпадение
OccludedRect bottom с navbar safe area; фактическая форма над IME проверена D02-36.
[Avalonia InputPane](https://docs.avaloniaui.net/docs/services/input-pane),
[реализация12.1.6](https://github.com/AvaloniaUI/Avalonia/blob/12.1.6/src/Android/Avalonia.Android/Platform/AndroidInsetsManager.cs).

## Видео, импорт и загрузки — код, native приёмка впереди

MobilePlayer использует NativeControlHost и отдельный LibVLCSharp Android VideoView,
а не desktop HWND/VideoView. Native commands/dispose сериализованы, при уходе из
activity сохраняется позиция и ставится пауза. AudioFocus/отсоединение наушников,
seek/previous/next/10s назад/30s вперёд, меню дорожек/скорости, очередь текущей папки.
Native surface скрывается при internal overlay; обычные extension refresh не
пересоздают работающий decoder. Один tap по surface скрывает/возвращает chrome.

Проверка03.12: A01-39/40/41/42 выявили, что JavaSystem.loadLibrary из managed
worker не находит app ClassLoader, хотя native libraries есть в APK/установленном
nativeLibraryDir. Core.Initialize перенесён на Java-dispatched UI thread, команды
декодера остались в Task.Run. A01-43 подтвердил декодирование/time/pause, но кадр
оставался320×180 в углу: после позднего MediaPlayer bind нужен
TriggerLayoutChangeListener. Исправление находится в следующей сборке; полный
сценарий до coldrestart/offline ещё не принят.
[LibVLCSharp Android loader](https://github.com/videolan/libvlcsharp/blob/3.x/src/LibVLCSharp/Shared/Core/Core.Android.cs),
[VideoView initial layout workaround](https://github.com/videolan/libvlcsharp/blob/3.x/src/LibVLCSharp/Platforms/Android/VideoView.cs).

Зависимости повторяют pinned аппаратную пробу: LibVLCSharp3.10.2,
VideoLAN.LibVLC.Android3.7.0-beta.3.6.5 не возвращать из-за16K несовместимости.
Beta остаётся кандидатом и не считается принятой стабильной релизной зависимостью;
ограничение поставки из DECISIONS сохраняется. Native ABI/notices/16K/upgrade gate открыт.

SAF поддерживает выбор до100 видео; поток копируется в private stage, затем общий
import preview→verified copy→atomic publish→receipt. После успешного commit удаляется
только собственный input cache. При relink cache сохраняется как pinned source;
старые неприкреплённые stage очищаются при запуске после24ч. Проверка свободного
места на Unix/Android запрашивает filesystem именно каталога, не корня `/`.
[.NET DriveInfo Unix](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.FileSystem.DriveInfo/src/System/IO/DriveInfo.Unix.cs).

DownloadManager открывается suspended. JobScheduler с persisted network constraint
и dataSync foreground service выдают независимые execution leases; завершение
одного окна не останавливает другое. OS suspension сохраняет Queued/partial,
пользовательская Pause сохраняет Paused. Foreground service запускается по действию
пользователя; при background-start restriction остаётся запланированная работа.
OnTimeout останавливает service; сроки запуска в Doze не обещаются.
[Android dataSync timeout](https://developer.android.com/develop/background-work/services/fgs/timeout).

Открыто: фактический A01/A03, уведомления/permission UX, runtime журнал/диагностика,
metadata isolated worker, media accessibility, LAN/pairing/sync integration и
финальная поставка. Последние компактные toolbar/overflow и execution lease правки
должны проверяться на свежем APK, а не по предыдущим снимкам.

Итог A01-52: offline media/rotation/pause/coldresume и независимый SHA/позиция
подтверждены. Wi-Fi/data/rotation восстановлены. Штатный media overlay order
сохраняет тёплую шапку, но при холодном первом кадре шапка всё ещё пропадает:
визуальный gate открыт. Неудачные InvalidateVisual/reattach/Statistics обходы
удалены. Установленная APK build28780 соответствует source,0errors/XA0107.
Подробности: [Android review](../../validation/stage89/UI-ANDROID-REVIEW.md).

## Android audit fixes —03.12.2026
Alpha2026.4.10.32: F01–F10/UX01–UX03 исправлены по
validation/android-design-fixes-20261203/REPORT.md. Исправление подготовки torrent
отделяет syntactic metainfo validation от Safe destination FS-проверки; guards
реального пути сохранены. Диагностика хранит только этап и тип исключения,
без URL, сообщений и путей. Реальный metadata draft/выбор/план проверен на AVD;
background/Doze не заменён этой проверкой. Shared Avalonia chrome + прежний
VideoView сохранены; эксперимент TextureView/native chrome удалён после
опровержения визуальной гипотезы67/68. Этапы8–9 по-прежнему открыты.


## Аппаратная перепроверка исправлений —03.12.2026

Nothing A069P/API37/ARM64/4KB:72–77 шесть выбранных вариантов исправлений
на alpha32 PASS.78 на alpha33 — выравнивание заголовка touch-панели свойств,
edit/save/hide/reopen/две темы/route/coldreopen/readback PASS. Предыдущий отказ
header в72 не воспроизвёлся; это не весь A01. Shared chrome/VideoView сохранены.
Исходные файлы и3документа/1видео сохранены; обновление install-r без pm clear.
[Отчёт телефона](../../validation/android-physical-fixes-20261203/REPORT.md),
[38 оригинальных PNG](../../validation/android-physical-fixes-20261203/index.html).
Общий пакет78/94 (hard100),33PASS/42историческихFAIL/3INTERRUPTED, RUNNING нет.
Этапы8–9/четыре последующие UX-итерации открыты;16KB/TalkBack/200%/Doze/peer-sync
и прочие gate не подменять этим блоком. Перед следующей матрицей пересмотреть бюджет.
