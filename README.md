# Media Hub

C#/.NET10 + Avalonia, SQLite, GPL-3.0-only. Windows → Linux → Android.
Alpha **2026.4.9.17**, UI API1.6/service1.3. **Этапы1–4 завершены.**
Проверки Windows:113checks/288layouts локально; [GitHub Actions](https://github.com/GodRayine/media-hub/actions).

Три расширения: media.video, media.documents (включая чтение), media.devices.
В Видео — независимые медиатека, встроенные браузер и torrent/HTTP/magnet клиент.
Сайты добавляются обычной HTTP/HTTPS-ссылкой: без кода и установки расширений.
Список изначально пустой; можно изменить/удалить закладку и открыть сайт внутри
приложения. Браузер имеет адресную строку, назад/вперёд, обновление и остановку;
переходы между доменами свободны. Встроенного site adapter/API-каталога нет.
Демонстрационные данные/имитации удалены. Очередь загрузок постоянная, с выбором
файлов/папки, лимитами и восстановлением. Видеотека, плеер, PDF/peer службы ещё
не подключены; их разработка продолжается по чеклисту. SQLite хранит профиль,
настройки, sites и очередь; есть миграции/backup, scopes и tray.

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
Текущий self-contained ZIP alpha.15: artifacts/MediaHub-2026.4.9.17-win-x64.zip.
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


Этап4: [универсальные сайты и браузер](docs/architecture/UNIVERSAL-SITES.md).
Видео → Сайты → введите ссылку и необязательное название → «Добавить сайт».
Закладка открывает обычную страницу, поиск выполняется на самом сайте. Ссылка
не создаёт автоматически каталог/парсер. Загрузки работают с HTTPS/.torrent/magnet
независимо от сайтов; metainfo endpoint без расширения распознаётся по MIME или
Content-Disposition. Затем файлы → внутренняя папка → план → очередь.
Browser cookie-auth, webseeds/HLS и произвольные blob downloads пока не поддержаны.
WebView2 нужен для браузера Windows. Видеотека/просмотр — этапы5–6; первый
технический ZIP доступен с этапа3.

Браузер alpha.17: компактные вкладки и адресная панель; сайт занимает всю
рабочую область. До12вкладок, собственная история каждой, Ctrl+L/T/W/Tab,
F5 и Alt+стрелки; меню содержит сайты и загрузки. Вкладки сохраняются в памяти
при смене раздела/размера окна, не являются отдельными окнами приложения.
