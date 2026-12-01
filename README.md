# Media Hub

C#/.NET10 + Avalonia, SQLite, GPL-3.0-only. Windows → Linux → Android.
Alpha **2026.4.9.15**, UI API1.4/service1.3. **Этапы1–4 завершены.**
Проверки Windows:109checks/304layouts локально; [GitHub Actions](https://github.com/GodRayine/media-hub/actions).

Три расширения: media.video, media.documents (включая чтение), media.devices.
Фильмы/сериалы и сайты внутри Видео. AniLiberty уже предоставляет настоящий
поиск, каталог, карточки, серии и варианты торрента. Демо-данных и имитаций действий
в приложении нет. Браузер AniLiberty, HTTP/torrent/magnet загрузки и постоянная очередь подключены.
Видеотека, плеер, PDF/peer службы ещё не подключены и показывают пустое/недоступное состояние. SQLite хранит профиль,
настройки, scoped state и диагностику. Есть миграции/backup, async lifecycle,
scopes/generations, tray и штатный выход.

Крестик спрашивает: скрыть или закрыть приложение. Можно запомнить выбор и
изменить его в Настройки → «При нажатии на крестик». Отмена выделена заливкой;
Escape отменяет закрытие. Без трея скрытие отключено. Меню трея компактное.
Settings Hide/Exit и настройка app zoom удалены; системный DPI Windows штатный.
Подписи checkbox/поиска выровнены.

Квалификация этапа3 (alpha.12): Release0/0,31foundation+20runtime+32UI checks,
304layouts/19routes PASS.
Чистая offline Windows Sandbox без.NET: CLI/GUI/render/exit/reopen PASS.
[Границы доказательств](docs/architecture/STAGE3-FOUNDATION.md),
[исторический native review](validation/close-choice-native-review.json).
Текущий self-contained ZIP alpha.15: artifacts/MediaHub-2026.4.9.15-win-x64.zip.
Пакет проверен на этом ПК; это не повторная квалификация чистой Windows для alpha.15.

```powershell
python scripts/ci.py
pwsh -File scripts/run_foundation.ps1
```

Профиль: `%LOCALAPPDATA%/MediaHub`; отдельный — `--profile <directory>`.
Удаление пакета не удаляет профиль.

- [Чеклист](CHECKLIST.md), [результат](PROGRESS.md), [checkpoint](SESSION.md).
- [Архитектура](docs/architecture/README.md), [расширения](docs/extensions/README.md).
- [Правила стиля](docs/design/STYLE-GUIDE.md), [tokens](design-system/media-hub/typography.json).
- [Требования](docs/REQUIREMENTS.md), [инструменты](docs/TOOLCHAIN.md), [реестр](docs/installed-tools.json).

Headless phone sizes — дизайн, не Android runtime. Полные accessibility/security/
performance/install/update проверки остаются по своим этапам. Состояние своего
окна сверять с SESSION.md; не запускать дубликат.


Этап4: [AniLiberty и реальные данные](docs/architecture/STAGE4-SOURCES.md).
В Видео → Сайты введите название и нажмите «Найти» либо «Открыть каталог».
Сеть запускается по явному действию; подтверждённая очередь восстанавливается после
перезапуска. В карточке выберите вариант → получите файлы → выберите файлы и папку
во внутреннем диалоге → проверьте план → добавьте в очередь. Также доступны
HTTPS/.torrent/`magnet:` в Загрузках и передача ссылки из браузера AniLiberty.
Пауза/продолжение/отмена, общий лимит,1–4 активных задания, проверка места и
SHA-256 завершённых файлов. [Границы и проверка](docs/architecture/STAGE4-TRANSFERS.md).
Встроенному браузеру Windows нужен установленный WebView2. Видеотека и просмотр
появятся на этапах5–6; первый технический ZIP уже был собран на этапе3.
