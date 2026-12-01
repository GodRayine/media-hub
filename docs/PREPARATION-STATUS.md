> Исторический C++/Qt материал. Текущие C# основания и реальные блокировки: [ARCHITECTURE-INPUTS](ARCHITECTURE-INPUTS.md) и [результат продолжения](PREPARATION-RESULT-20261129.md).

> Текущая сводка C#/.NET: [ARCHITECTURE-INPUTS.md](ARCHITECTURE-INPUTS.md).

# История подготовки C++/Qt: решения, зависимости и блокировки

> Решение 2026-11-29: выбрана основа C#/.NET + Avalonia; SQLite.
> Сведения о прежнем C++/Qt ниже относятся к истории исследования. Актуальное сравнение: [STACK-REVIEW.md](STACK-REVIEW.md).
> Локальные инструменты прежнего стека удалены; исторические проверки сохранены.


Дата: 2026-11-29. Этап 1 **не закрыт**. Новые проверки в этой сессии:
JNI на Windows и document-engine probe. Ниже отделены кандидаты для продукта
от уже установленных инструментов. Это основания для этапа 2, не готовая архитектура.

## Решения пользователя

| Вопрос | Выбор |
| --- | --- |
| Языки и UI | C++/Qt/QML desktop; Kotlin/Compose Android |
| Порядок выпуска | Windows, Linux, Android |
| Первый сценарий | AniLiberty → полная загрузка → видеотека → просмотр |
| Форматы чтения | PDF, EPUB, FB2 |
| Каналы Android | APK и F-Droid сначала; Google Play необязателен |
| Документы при конфликте | Сохранять обе версии; пользователь выбирает |
| Лицензия нашего кода | GPL-3.0; уточнение only/or-later пока не требуется для исследования |
| Оборудование для оценки | ПК 8 ГБ RAM; Android 4 ГБ RAM |
| Обмен устройств | В домашней сети, без отдельного постоянно работающего сервера |

## Состав и сравнение технических кандидатов

### Сборка и интерфейс

Предпочтительный комплект Windows для следующей проверки: **MSVC 2022 x64 +
Qt 6.12.1**, CMake. Это инженерная рекомендация, а не успешная сборка.
Qt Base/Declarative MSVC уже распакованы; компилятора MSVC нет.
MinGW 15.1.0 работает для отдельных C ABI проб, но это не замена MSVC Qt.
Общая поддержка обоих компиляторов Qt не означает поддержку каждого модуля.

Для Linux нужен отдельный kit/сборка Qt с WebEngine, X11/Wayland и системными
зависимостями. Не собирать Chromium из исходников без необходимости:
вначале проверить подходящие поддерживаемые готовые пакеты и развёртывание.
Плановые версии остальных SDK фиксировать после совместной сборки;
не считать разные случайные локальные версии воспроизводимым комплектом.

### Браузер

| Вариант | Сильные стороны | Ограничения / проверка |
| --- | --- | --- |
| Qt WebEngine на ПК | QML-встраивание; API навигации, профиля и загрузок; общий desktop backend | Большой комплект поставки и память; проверить выбранный релиз, кодеки и чистую установку |
| Qt WebView/WebView2 на Windows | Использует установленный runtime; Win32 JS-мост уже проверен | У публичного QML WebView нет документированного downloadRequested; нельзя считать достаточным для перехвата всех загрузок; native bridge — отдельная работа |
| Android WebView | Нативный браузер Android, Kotlin UI | Отдельный адаптер навигации/загрузок/cookies; не Qt WebEngine |

Предпочтительный кандидат desktop — Qt WebEngine, запасной — WebView2 с
явным платформенным адаптером. Выбор окончательно закрывает реальная проверка
magnet, .torrent, прямой ссылки, cookies, popup и ошибок на нужном сайте.
Встроенный браузер и структурированный API источника нужны одновременно.

### Загрузка

**Торренты:** libtorrent-rasterbar. Для новой проверки найден официальный
релиз v2.1.3; локально его нет. Документация reference показывает 2.1.0:
после скачивания сверить API и build requirements с тегом v2.1.3.
В список зависимостей входят Boost и выбранный crypto/TLS backend (кандидат
OpenSSL); точные совместимые версии и параметры собираются вместе.
Не отключать HTTPS-трекеры для обхода проблем установки.

Покрытие API по документации: file priorities, per-torrent/global rate limits,
queue positions, pause/resume, resume data, перемещение хранилища.
Наличие API не заменяет запуск. Проверка должна использовать собственный
локальный тестовый torrent, включая отключённые файлы и сохранение очереди.
Resume data доверенная локальная служебная информация: не принимать её
как произвольный файл/синхронизируемые настройки от расширения.

**Прямые ссылки:** сравниваются libcurl multi (переносимый C API) и Qt Network
(готовая интеграция Qt, дополнительная Qt-зависимость для Android при общем
backend). libcurl — предпочтительный кандидат для независимого C++ ядра;
API библиотеки стабилен, но это не подтверждает совместимость конкретной сборки.
Cookies браузера передавать загрузчику только по нужному домену и действию.
Контроль HTTP Range/If-Range, ETag, redirects и частичного файла — обязанности
менеджера загрузок, а не обещание любой HTTP-библиотеки.

### Плеер

libVLC 3.0.24 доступен и декодирует тестовый Y4M через C ABI. Однако API
memory callbacks имеет документированные ограничения GPU и копирования.
Поэтому схема «скопировать каждый кадр в QML Image» не выбирается как
оптимизированная архитектура. Следующая проверка — native window/surface
с аппаратным декодированием, Qt-композицией и субтитрами. Native child window
может ограничить QML-оверлеи; это должно быть проверено до фиксации UI.

libmpv — запасной кандидат с API встраивания; Qt Multimedia — вариант с
готовой Qt-интеграцией, но полный набор задержек/дорожек/внешних субтитров
нужно отдельно сопоставить требованиям. Производительность измерять на
реальных H.264/H.265 MKV, а не выводить из выбора C++.

### Документы: GPL-3.0, PDF + EPUB + FB2

| Движок | Покрытие | Решение на этапе исследования |
| --- | --- | --- |
| PDFium | PDF, текст, аннотации через C API; часть API Experimental | Основной кандидат PDF. BSD-style + аудит third_party; нужны pinned build и round-trip в C++ |
| CoolReader/CREngine upstream | C++ движок книг; в проекте есть Android и desktop реализации | Основной кандидат EPUB/FB2. README upstream указывает GPL-2.0-or-later; проверить заголовки и third_party выбранного commit, не переносить лицензию на произвольный fork |
| Readium Kotlin | EPUB 2/3 и PDF, BSD-3-Clause | Android-альтернатива, не единый C++ движок FB2. Не предполагает автоматическую поддержку FB2 |
| MuPDF | PDF/EPUB/FB2, аннотации; C/Android API | Технически проверен через Python; не включать по умолчанию в GPL-only поставку из-за AGPL/коммерческих условий |
| KillerPDF.Engine | C#/.NET 10, MPL-2.0; широкая функциональность PDF | Вариант с дополнительным managed runtime/мостом; не готовая C++ зависимость и не обязательная основа |

Проверка `run_document_probe.py` использует уже установленный MuPDF 1.28.2
через PyMuPDF. Создаёт собственные небольшие PDF/EPUB/FB2 во временной папке,
проверяет текст, рендер, EPUB reflow, highlight и комментарий с Unicode.
PDF повторно читается и через независимый pypdf; учитываются служебные Popup
объекты аннотаций. Временные документы удаляются. Эта проба **не подтверждает**
PDFium/CREngine, C++ linking, промышленную EPUB-вёрстку или Android.

### Расширения

| Подход | Для чего подходит | Что нужно доказать |
| --- | --- | --- |
| Встроенный Lua runtime | Переносимые source adapters; C API, MIT | API HTTP/JSON, лимиты памяти/времени, отсутствие произвольного IO/native loading, отмена операций |
| WASM runtime | Переносимые вычисления с контролируемым импортом host API | Размер/производительность runtime, ABI, доступность SDK на всех платформах, достаточность функций источника |
| Нативный модуль C ABI / отдельный процесс | Сложные инструменты и интеграции desktop | Платформенные сборки, память/ошибки ABI, изоляция процесса и permissions |
| Android APK-компаньон / платформенный модуль | Независимый функциональный инструмент Android | Установка/подпись, IPC, разрешения, lifecycle и совместимость версий |

Кандидат для источников — интерпретируемый код с ограниченным host API;
кандидат для сложных инструментов — платформенные модули. Нативная DLL не
становится изолированной от подписи или проверки ABI. Понятный публичный
SDK нужен обоим видам. Документировать переносимую модель UI либо явные
платформенные реализации; не обещать один QML UI на Kotlin/Compose автоматически.

### Android, обмен и хранение

Windows JVM-проба JNI подтвердила UTF-16, включая surrogate pair, null/empty,
64-битную позицию и native exception → Java exception при `-Xcheck:jni`.
JDK 27 используется только для этой пробы. Android Gradle Plugin требует
согласованный JDK/Gradle/NDK: не выбирать Oracle JDK 27 для Android автоматически.
Проверка ART/ABI/lifecycle ещё отсутствует.

Нужны Android SDK command-line tools, platform/build tools, NDK и Gradle
wrapper; версии и minSdk выбирать в этапе 2 по библиотекам и устройствам.
APK/F-Droid не снимают требования Android к storage/background/native code.
Для F-Droid проверить исходники всех зависимостей и build recipe; публикация
в основном каталоге не гарантируется наличием GPL у нашего кода.

Основы обмена: NSD/DNS-SD для обнаружения; прямой адрес/QR как вариант при
блокировке multicast; привязка устройств и авторизованный зашифрованный канал.
Конкретные transport/TLS/discovery библиотеки остаются решением этапа 2.
Каждая БД локальна; обмен логическими изменениями, не копирование работающей
SQLite через сеть. Конфликтный PDF получает отдельную сохранённую версию.
Видео передаётся отдельно от прогресса; нужно возобновление с проверкой хэшей.
Пути и разрешения файлов устройства не должны заменяться чужими при синхронизации.
Android WorkManager допускает отложенный запуск: проверка фонового поведения
проводится отдельно и не подменяется обещанием мгновенного запуска.

## Реестр незакрытых проверок

| ID | Риск и причина | Следующее действие / критерий закрытия |
| --- | --- | --- |
| R1 | MSVC отсутствует; GCC и MSVC Qt несовместимы как C++ kit | Установить Build Tools с desktop C++/SDK, собрать C++/QML одной toolchain, запустить окно |
| R2 | WebEngine не установлен; WebView2 проверен только в HWND | Установить согласованный модуль, проверить Qt/browser/downloads/cookies на AniLiberty |
| R3 | libtorrent/Boost/crypto не установлены | Собрать выбранный тег, выполнить локальную torrent-пробу с resume и выбранными файлами |
| R4 | Полный GPU-видеовывод Qt отсутствует | Пройти native surface, реальный MKV, дорожки/ASS/seek/fullscreen; измерить CPU/GPU/RAM |
| R5 | API доступен как документация, OpenAPI/живые ответы не получены | Сохранить официальную спецификацию, обезличенные fixtures и проверить поиск/релиз/торрент |
| R6 | PDFium/CREngine не собраны; MuPDF-проба не заменяет их | Аудит выбранных commits/лицензий, сборка, аннотация в PDF с readback, чтение EPUB/FB2 |
| R7 | JNI проверен на JVM Windows, не Android | Установить SDK/NDK, собрать ABI arm64-v8a, запустить тест на Android/ART |
| R8 | Нет runtime/permission проверки расширений | Выбрать кандидатов, проверить отмену, лимиты и запрет неразрешённого host API на всех платформах |
| R9 | Обмен двух устройств и фоновые ограничения не проверены | Минимальная передача/обрыв/повтор/привязка на ПК+Android; повторная доставка без потерь и дублей |
| R10 | Нет общей подтверждённой binary/license ведомости | После сборки зафиксировать commits/версии, SHA256 исходников, все notices, flags и build recipe |
| R11 | В среде исполнения DNS getaddrinfo возвращает 11001 | В разрешённой среде восстановить сетевой доступ; затем прямые CLI-загрузки в dev-tools/downloads с SHA256; через браузер не скачивать |

R11 подтверждён повторно в этой сессии для download.qt.io, aniliberty.top,
api.anilibria.app и github.com: ../validation/network-readiness.json.
Дополнительный доступ с повышением прав ранее отклонён политикой среды.
Не искать обходов изоляции, не менять системный DNS/фаервол и не перекладывать
установку на пользователя как будто она завершена. Устанавливаемое хранить
в проекте и заносить в реестр. Перечень рисков не закрывает невыполненные
подзадачи чеклиста автоматически.

## Источники для следующего этапа

Первичные документы, проверены 2026-11-29. Плавающие main/latest не заменяют
фиксированные источники финальной сборки.

- Qt Windows 6.12: https://doc.qt.io/qt-6.12/windows.html
- Qt WebView QML: https://doc.qt.io/qt-6/qml-qtwebview-webview.html
- Qt WebEngine 6.8 platform notes (документируемая версия): https://doc.qt.io/qt-6.8/qtwebengine-platform-notes.html
- libtorrent v2.1.3: https://github.com/arvidn/libtorrent/releases/tag/v2.1.3
- libtorrent build: https://libtorrent.org/building.html
- Torrent handle API: https://libtorrent.org/reference-Torrent_Handle.html
- Resume data: https://libtorrent.org/reference-Resume_Data.html
- libcurl: https://curl.se/libcurl/c/
- libVLC 3 media player, memory callbacks: https://videolan.videolan.me/vlc-3.0/group__libvlc__media__player.html
- libmpv: https://mpv.io/manual/stable/#embedding-into-other-programs-libmpv
- PDFium API: https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_annot.h
- CoolReader upstream README (GPL v2 or later): https://github.com/buggins/coolreader/blob/master/README.md
- Readium Kotlin: https://github.com/readium/kotlin-toolkit
- MuPDF formats: https://mupdf.readthedocs.io/en/latest/guide/what-is-mupdf.html
- MuPDF license: https://mupdf.readthedocs.io/en/latest/license.html
- JNI: https://developer.android.com/ndk/guides/jni-tips
- NDK CMake: https://developer.android.com/ndk/guides/cmake
- Android NSD: https://developer.android.com/develop/connectivity/wifi/use-nsd
- Background transfers: https://developer.android.com/develop/background-work/background-tasks/data-transfer-options
- Lua C API: https://www.lua.org/manual/5.4/manual.html#4
- F-Droid policy: https://f-droid.org/en/docs/Inclusion_Policy/
- GPL FAQ: https://www.gnu.org/licenses/gpl-faq.html
