# Media Hub

C#/.NET10 + Avalonia, SQLite, GPL-3.0-only. Windows → Linux → Android.
Alpha **2026.4.9.14**, UI API1.3/service1.2. **Этапы1–3 завершены.**
Реальный Windows CI пройден: [GitHub Actions](https://github.com/GodRayine/media-hub/actions/runs/46596906591).

Три расширения: media.video, media.documents (включая чтение), media.devices.
Фильмы/сериалы и сайты внутри Видео. AniLiberty уже предоставляет настоящий
поиск, каталог, карточки, серии и варианты торрента. Демо-данных и имитаций действий
в приложении нет. Видеотека, плеер, browser/download/PDF/peer службы ещё не
подключены: их страницы показывают пустое или недоступное состояние. SQLite хранит профиль,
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
[native review](validation/close-choice-native-review.json), [пакет](validation/stage3-publish.json).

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
Сеть запускается только по явному действию. Откройте найденный релиз для серий
и вариантов источника; создание задания недоступно до подключения движка.
31foundation/36runtime/33UI checks и304layouts PASS; живой native metadata smoke
также пройден. Browser, скачивание, durable queue/resume ещё предстоят; этап4 открыт.
