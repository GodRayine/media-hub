# Пересмотр стека

2026-11-29. По прямой просьбе пользователя пересмотрены и языки, и UI.
Пользователь выбрал C# после рекомендации .NET + Avalonia.
Принята основа: C#/.NET + Avalonia для Windows/Linux/Android; SQLite.
Предыдущий C++/Qt + Kotlin снят с выбора.
Функциональные требования, GPL-3.0 и порядок Windows/Linux/Android сохраняются.

## Сравнение

Это инженерная оценка по текущим требованиям и первичным источникам,
а не результаты сопоставимых тестов производительности.

| Вариант | Преимущество в нашем проекте | Цена / что проверить |
| --- | --- | --- |
| C#/.NET + Avalonia для Windows/Linux/Android | Общая логика на C#; готовые MonoTorrent, LibVLCSharp; KillerPDF.Engine можно рассматривать без смены языка | Нативные компоненты плеера/браузера сохраняются; Android lifecycle, F-Droid build recipe, расход памяти и установщики нужно проверить |
| Kotlin Multiplatform + Compose для Windows/Linux/Android | Общая Kotlin-логика и часть UI; естественный Android-стек | Desktop browser обычно через сторонний KCEF/JCEF; native media/PDF и torrent backend требуют отдельных проверок; JVM и Chromium влияют на размер и память |
| C++ + Qt desktop, Kotlin Android | Прямой доступ к native библиотекам, контроль памяти; широкий Qt desktop API | Согласованные toolchain и ABI, больше собственного межъязыкового кода и две UI-системы; сборки сложнее сопровождать |

## Выбранная основа: C#/.NET + Avalonia

Предпочтение связано с готовыми интеграциями для конкретных функций,
а не с обещанием устранить внешние ограничения среды выбором языка.

- Приложение и основная логика: C#/.NET, Avalonia. Android официально
  поддерживается, но системные возможности требуют платформенного кода.
- Torrent backend: MonoTorrent как первый кандидат вместо собственной
  C++/libtorrent-обвязки; проверить выбор файлов, очередь, resume, v1/v2.
- Плеер: LibVLCSharp; проверить desktop VideoView и отдельно Android surface.
  Наличие пакета не доказывает одинаковую UI-интеграцию на всех платформах.
- Браузер: открытый Avalonia.Controls.WebView подходящей версии. В releases
  опубликован переход на MIT; проверить лицензию выбранного пакета и
  платформенную матрицу, включая Linux. Старые материалы Accelerate
  не переносить автоматически на актуальный открытый компонент.
- PDF: KillerPDF.Engine — кандидат C#/.NET 10 с отдельной MPL-2.0 лицензией;
  это не включение всего приложения KillerPDF. Проверить зависимости,
  производительность и Android native assets. PDFium остаётся альтернативой.
- EPUB/FB2: отдельный выбор движка сохраняется; общий язык приложения не
  создаёт поддержку форматов автоматически.
- SQLite остаётся локальным хранилищем. Результаты имеющейся пробы пригодны
  как проверка SQLite, а не конкретного нового C# слоя.
- Расширения: публичный API нужно спроектировать; свободная загрузка desktop
  .NET assemblies не означает тот же механизм на Android/AOT. Переносимые
  источники и функциональные модули сравнивать отдельно.

## Проверки конкретных библиотек перед архитектурой

1. Зафиксировать совместимые версии .NET/Avalonia/WebView/LibVLCSharp.
2. Собрать и запустить browser + video на Windows, затем на Linux.
3. Проверить MonoTorrent с локальным собственным torrent и восстановлением.
4. Проверить PDF annotations save/reopen и читатель EPUB/FB2.
5. Проверить Android surface/background/storage и воспроизводимую APK-сборку;
   оценить возможность подачи в F-Droid без закрытых зависимостей.

Язык и UI выбраны. Конкретные библиотеки и версии подтверждаются проверками
до крупной реализации. SDK .NET 10.0.401 уже установлен и повторно не ставится.
Прежние установленные для исследования инструменты удалены из проекта
по требованию пользователя; остатки описаны в LEGACY-CLEANUP.md.

## Первичные источники, проверены 2026-11-29

- Avalonia platforms: https://docs.avaloniaui.net/docs/supported-platforms
- Avalonia WebView: https://docs.avaloniaui.net/docs/app-development/embedding-web-content
- WebView releases/MIT: https://github.com/AvaloniaUI/Avalonia.Controls.WebView/releases
- MonoTorrent: https://github.com/alanmcgovern/monotorrent
- LibVLCSharp: https://github.com/videolan/libvlcsharp
- KillerPDF.Engine: https://github.com/SteveTheKiller/KillerPDF/blob/main/engine/README.md
- Compose platforms: https://kotlinlang.org/docs/multiplatform/compose-compatibility-and-versioning.html
- Compose browser desktop: https://github.com/KevinnZou/compose-webview-multiplatform/blob/main/README.desktop.md
- Qt platforms: https://doc.qt.io/qt-6/supported-platforms.html
