# Основа Windows — alpha2026.4.9.12

Состояние01.12.2026: **этап3 завершён**. Реализация, локальные и удалённые
проверки выполнены. Приватный репозиторий создан с разрешения пользователя.
Медиа- и сетевые функции подключаются на этапах4–9.

## Состав

- Application.Contracts: service API1.1 и typed contracts.
- Extensibility: UI API1.2; старые views1.0/1.1 совместимы.
- Hosting: registry, trusted loader, lifecycle, поколения и scope.
- Infrastructure: локальный SqliteProfile.
- Desktop: окно, настройки, dispatcher, трей и штатный выход.
- Три пакета: media.video, media.documents, media.devices. ReaderFeature теперь
  входит в Documents. Маршрут media.documents:reader.page; slot documents.read сохранён.

## Жизненный цикл

Register синхронный и чистый. Для lifecycle-пакетов contributions видны только
после успешного StartAsync. Старые синхронные пакеты автоматически получают scope.
Start идёт топологически, Stop — в обратном порядке. Отключение родителя сохраняет
requestedEnabled дочерних пакетов.

Start/Stop выполняются в worker thread с timeout10с. Сначала пакет перестаёт быть
активным и запрещает новые вызовы. Затем отменяется Stopping, вызывается StopAsync,
ожидаются tracked tasks, освобождаются Own-ресурсы в обратном порядке. В scope
не более128задач и128ресурсов. Фоновые исключения наблюдаются и записываются
в диагностику; UI не получает raw backend exception.

При неуспешном или зависшем Start/Stop/Dispose пакет получает RestartRequired.
Contributions скрыты, повторное включение запрещено до перезапуска. В процессе
нельзя безопасно принудительно завершить произвольный trusted DLL: scope/ALC
не объявляются выгруженными. Оставшийся код прекращается вместе с процессом.

Каждый запуск получает поколение. Старый scope больше не меняет State/UI
и не запускает задачи. Context отправляет UI вызовы в dispatcher и повторно
проверяет поколение; Search/Arguments — снимок запроса. Работа учитывается через
RunAsync, ресурсы — через Own. Неучтённая работа DLL не отменяется автоматически.
Это trusted code, не OS sandbox и не замена permissions broker.

```csharp
var context = (IScopedExtensionContext)c; // manifest minApiMinor:2
_ = context.Scope.RunAsync(async stopping => {
    await context.Scope.State.WriteAsync("selection", "true", stopping);
    c.Notify("Выбор сохранён"); // dispatcher + generation guard
});
```

Доступен scoped IExtensionState. IStorage/Downloads/Playback/Documents/Peers
остаются контрактами будущих адаптеров: fake success implementations не добавлены.
Allows не выдаёт подсистемные grants по умолчанию. Секреты не хранить в State.

## Профиль SQLite

Windows профиль: `%LOCALAPPDATA%/MediaHub`. Папка установки не изменяется.
`--profile` задаёт отдельный профиль; `MEDIAHUB_PROFILE` используется для CI.
Старый extensions.json возле exe копируется в default profile только при отсутствии
назначения; исходник сохраняется. Старые child flags остаются в JSON, но не создают
Reader/Video пакетов. Extensions.json сохраняет intent; SQLite — оформление,
размер окна, последнюю страницу/аргументы, действие закрытия, scoped state и диагностику.
Медиакаталог из reference schema.sql пока не реализован.

profile.lock запрещает двух одновременных владельцев. profile.db имеет application ID,
user_version1, quick_check, WAL, FK, synchronous FULL и busy timeout2с. После открытия
SQLite I/O выполняет один worker с очередью максимум256операций. Снимки окна
объединяются debounce350ms. Отмена до commit откатывает транзакцию; после commit
значение уже durable. Settings ограничены64KiB на значение,128символами ключа
и глубиной JSON32. Duplicate keys отклоняются, namespace задаёт host.

Миграции последовательны и транзакционны. Перед обновлением существующей схемы
создаётся SQLite BackupDatabase: WAL-файл не копируется вручную. Ошибка DDL
откатывает схему/user_version, backup сохраняется. Более новая схема, чужая БД
и повреждение не удаляются и не пересоздаются. Кнопка резервной копии использует
тот же online backup API.

clean_shutdown записывается после drain и сохранения состояния. После аварии
SQLite восстанавливает committed WAL; запуск проверяет целостность и сообщает
о некорректном завершении. Это не восстановление PDF-правок или download resume.

## Диагностика и выход

SQLite журнал хранит1000событий, UI показывает20. Записываются код, correlation ID,
время и тип исключения. Message/stack/token/путь исключения не сохраняются.
Ошибка операции показывается с correlation ID. Недоступный профиль открывает
сообщение об ошибке с сохранением файлов.

TrayIcon/NativeMenu находятся на уровне Application: Открыть, Настройки, Выйти
полностью. Крестик по умолчанию спрашивает: скрыть или закрыть приложение.
Можно запомнить выбор и изменить его в Настройках. Отмена выделена акцентной
кнопкой; Escape оставляет приложение открытым. При недоступном трее скрытие
отключено. Отдельные кнопки Hide/Exit из Settings удалены. Полный выход останавливает scopes, сохраняет профиль,
освобождает иконку и завершает процесс. SQL drain ограничен ожиданием10с;
при зависании clean marker не обещается, следующий запуск выполняет recovery.
Linux tray проверяется на этапе7.

## Воспроизведение

```powershell
python scripts/ci.py
python scripts/prepare_clean_windows.py
```

CI-equivalent chain: locked restore, Release build,31foundation/32UI/20runtime
checks,304layout cases/19routes/57PNG,26reference SQL invariants, contrast,
self-contained win-x64 publish и два запуска нового/повторного профиля.
[Runtime tests](../../validation/runtime-tests.json),
[пакет](../../validation/stage3-publish.json),
[чистая Windows](../../validation/stage3-clean-windows.json).

Текущая alpha.12 Windows Sandbox повторно проверена offline: пакет/helper scripts read-only, запись только
в выделенный results directory. .NET в гостевой системе не установлен. Пройдены
CLI, GUI render, clean exit и повторное открытие профиля. Изображение — F8 export
приложения, не OS screenshot. Пакетный host и обычный host имеют разные SHA256:
их доказательства не подменяют друг друга. Собственная Sandbox остановлена по ID.

PowerShell scripts в Sandbox были запрещены. Рабочая проверка — inside.cmd,
прямой запуск собственного приложения; execution policy не изменялась.

Workflow `.github/workflows/foundation.yml` использует pinned official actions,
contents:read и upload только новых отчётов/alpha ZIP. scripts/ci.py выполняет
ту же цепочку локально. Реальный GitHub-hosted Windows job прошёл01.12.2026:
[запуск](https://github.com/GodRayine/media-hub/actions/runs/46596906591). Приватный
GodRayine/media-hub создан с разрешения пользователя; отправлен отдельный
source-only snapshot без профилей, caches, сборок и аппаратных проб. Основной
каталог теперь подключён к этому origin. Исходники/ресурсы и CI scripts сверены
по SHA256 с проверенным коммитом. Скачанные отчёты/ZIP проверены отдельно от
локального native/clean-OS доказательства: [CI report](../../validation/stage3-remote-ci.json).
Закрывающий `validate_stage3.py --require-complete` прошёл, remaining=[].

Это не квалификация Windows11 24H2 на физическом ПК8ГБ, не MSIX/update и не
длительный media benchmark. Эти проверки остаются в этапах6/11.

## Первичные источники

- [Avalonia TrayIcon](https://docs.avaloniaui.net/controls/navigation/trayicon).
- [SQLite async limitations](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async).
- [SQLite online backup](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup).
- [Self-contained publish](https://learn.microsoft.com/en-us/dotnet/core/deploying/).
- [Windows Sandbox CLI](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-cli).


Уточнение alpha.12: app zoom удалён, старое Scale игнорируется. Новый CloseBehavior
сохраняется в JSON settings без изменения SQL schema1. Старый CloseToTray игнорируется:
первое закрытие после обновления спрашивает, остальные настройки сохраняются.
Общий Ui.Check выравнивает label и Fluent indicator; TextBox центрирует placeholder
и введённый текст. Tray menu13dip/28dip не зависит от Ui.Scale. Внутренний scale
остаётся только для layout QA; системный DPI Windows поддерживается как прежде.
