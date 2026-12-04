# Сравнение движков документов — подготовка архитектуры

Актуализация03.12.2026: выбор реализован и локальная документная приёмка этапа8
завершена. [Итог этапа8](architecture/STAGE8-COMPLETION.md) и
[нативные доказательства](../validation/stage8-close-20261203/REPORT.md)
заменяют прежние будущие условия ниже; таблица29.11 сохранена как история выбора.
Продуктовый Desktop использует KillerPdf1.9.7, Android — системный PdfRenderer
(protected API35+), EPUB/FB2 — собственный инертный native parser/reader.
Полные MPL/KillerPdf/ONNX/OpenJPEG/JBIG2/ICC/font notices включены в пакеты37.
VersOne/WebView-пробы не включены в рабочую читалку.

29.11.2026. PDF, EPUB и FB2 сохранены в объёме проекта. Архитектура разделов
и окончательный public API здесь не утверждаются. Доказательства — собственные
фикстуры, а не произвольные пользовательские документы.

| Кандидат | Что фактически проверено | Ограничение / вывод |
| --- | --- | --- |
| KillerPdf.Engine1.9.7, MPL-2.0 в nuspec | C# Windows/Linux: note/highlight Unicode, incremental append, save/reopen/edit, BGRA, text. Android: note/save/reopen и independent pypdf | Основной кандидат редактирования. Managed net10 вместе с ONNX и11.x BCL packages; minAndroid24 от ONNX. Native OpenJPEG только Linux x64/macOS/Windows; не считать это Android decoder |
| Android system PdfRenderer | C# binding на API36 x86_64 и физическом API37 ARM64: вывод обычного PDF и собственного PDF с JPXDecode/JPEG2000, non-white pixels | Кандидат Android rendering adapter, без включения несовместимого glibc .so. Это не доказательство всех editing API/minimum OS, форм, подписи или OCR |
| MuPDF / PyMuPDF1.28.2, AGPL | Историческая Python проба PDF annotations/reopen, EPUB/FB2 reflow; независимый pypdf | Работоспособный comparison engine. Не включён в продукт и не выбран C# wrapper; AGPL обязательства нельзя молчаливо добавлять к GPL-3.0 проекту |
| Отдельный PDFium native adapter | Первичные API/license изучены, наша standalone desktop binary probe не выполнена | Альтернатива rendering, потребует native packaging/ABI и отдельного annotation adapter. OS PdfRenderer не подтверждает произвольную NuGet обвязку PDFium |
| VersOne.Epub3.3.6 + WebView | EPUB spine, HTML/CSS/image, Unicode и locator после resize на Windows/Linux | Parser отдельно от renderer. Для продукта нужны navigation, resource policy, стабильная позиция и corpus tests |
| FB2 XML → HTML provider + тот же renderer | Собственная книга: p/emphasis, inline image из binary, footnote link/text, безопасный XML и CSP | Кандидат без второго renderer. Не полный FB2 reader: tables/poetry/сложная типографика/большие книги ещё не реализованы |

Для Android KillerPdf задан `ExcludeAssets=native`: linux-x64 libopenjp2.so
имел GLIBC dependencies и попал в x64 APK через runtime fallback. Повторный ELF/APK inventory подтвердил отсутствие glibc .so в обоих APK. На ARM64 native OpenJPEG из этого пакета
вообще отсутствовал. Это реальная платформенная граница, а не проблема пути DLL.
Аннотации остаются в обычном PDF; файлы передаются версиями, конфликт сохраняет
обе копии. Отдельный формат, скрывающий PDF в SQLite, не вводился.

Доказательства:

- [C# PDF](../validation/csharp-documents.json), [Linux PDF](../validation/linux-vm/csharp-documents.json).
- [Android runtime](../validation/android-emulator-check.json), [извлечённый Android PDF](../validation/android-annotated.pdf).
- [Physical ARM64 PDF/runtime](../validation/android-device-check.json), [independent physical PDF readback](../validation/android-physical-pdf-readback.json).
- [Native inventory](../validation/android-native-audit.json).
- [MuPDF comparison](../validation/document-engine-check.json).
- [EPUB/FB2/reflow](../validation/avalonia-gui.json).

Независимое чтение Android PDF автоматизировано в runner через pypdf. [Новый независимый readback](../validation/csharp-documents-independent.json) подтвердил note/highlight в annotated.pdf и edited.pdf с SHA256. Поле independent_reader_verified=false старого C# JSON относится к самому C# процессу и не переписывалось.

До продуктовой поставки: corpus PDF/fonts/scans/JPX, embedded/external fonts,
encrypted/malformed files, atomic save/backup, rendering после editing и memory
limits. Для reader — EPUB spine/resources/CSS, FB2 images/footnotes, locators
после изменения масштаба и версии книги. Эти проверки входят в реализацию этапа8;
текущие пробы дают входные данные для выбора adapters, а не готовый reader.

Первичные материалы: [KillerPDF engine](https://github.com/SteveTheKiller/KillerPDF/blob/main/engine/README.md),
[Android PdfRenderer](https://developer.android.com/reference/android/graphics/pdf/PdfRenderer),
[PDFium license](https://pdfium.googlesource.com/pdfium/+/refs/heads/main/LICENSE),
[VersOne.Epub](https://github.com/vers-one/epubreader).
