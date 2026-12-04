# Этап 7 — Linux-версия, завершён 02.12.2026

Alpha **2026.4.9.30**, UI API **1.12**, service API **1.8**, SQLite **schema3**.
Основной сценарий Windows воспроизведён на Debian13 amd64/X11. Этап8 не начат.
Принятый дизайн E.1, расширения media.video/media.documents/media.devices и GPL-3.0-only сохранены.

## Поставка

| Артефакт | Файл |
|---|---|
| Linux x64, self-contained .NET10.0.12 | [tar.gz](../../artifacts/MediaHub-2026.4.9.30-linux-x64.tar.gz) |
| Windows x64, общие исправления | [ZIP](../../artifacts/MediaHub-2026.4.9.30-win-x64.zip) |
| Windows per-user установщик | [setup.exe](../../artifacts/MediaHub-2026.4.9.30-win-x64-setup.exe) |

Контрольные суммы, состав и хеши проверенных DLL: [delivery-proof.json](../../validation/stage7/delivery-proof.json).
Linux:319 файлов + manifest; Windows:741 файл + manifest. SDK, профили,
тестовые медиа и инструменты в архивы не входят. Linux не содержит Windows EXE/libVLC.
Manifest подтверждает целостность; alpha-пакеты не подписаны.

## Установка и данные Linux

Распаковать архив в отдельный каталог. `./media-hub` запускает переносимую копию;
`python3 install.py` устанавливает программу для текущего пользователя без sudo.
Зависимости Debian13:

```sh
sudo apt install libx11-6 libice6 libsm6 libfontconfig1 libicu76 libssl3t64 libpulse0 \
  libvlc5 libvlc-dev libvlccore9 vlc-plugin-base vlc-plugin-video-output \
  python3 util-linux xdg-utils
```

Нужны X11-сеанс, аудиосервер, системный браузер и, для трея, совместимая панель.
Проверены libVLC3.0.24 и Xfce4.20. `libvlc-dev` предоставляет `libvlc.so`, нужную
загрузчику LibVLCSharp. Launcher до старта проверяет библиотеки и называет недостающий пакет.
Без трея доступен `--no-tray` и полный выход через диалог закрытия.

| Данные | Путь по умолчанию |
|---|---|
| Установленная программа | `${XDG_DATA_HOME:-~/.local/share}/media-hub/releases/VERSION` |
| Актуальная версия | ссылка `media-hub/current` |
| Установленная медиатека | `media-hub/Media`, вне каталогов версий |
| Профиль, обложки, субтитры, журнал | `${XDG_DATA_HOME:-~/.local/share}/MediaHub` |
| Переносимая медиатека | `Media` рядом с исполняемым файлом |
| Команда / меню приложений | `~/.local/bin/media-hub` / Media Hub |

`--media-root /absolute/path` и `--profile /absolute/path` задают отдельные каталоги.
Для обновления полностью закрыть программу и выполнить `python3 install.py` из нового пакета.
Установщик проверяет SHA-256, копирует версию и атомарно переключает `current`.
Работающая установленная копия блокирует обновление/удаление. Предыдущая версия:
`python3 install.py --rollback 2026.4.9.27` — только уже установленный пакет с совместимой schema3.
`python3 install.py --uninstall` удаляет проверенные программные файлы и ярлыки,
сохраняя Media, отдельный профиль и неизвестные пользовательские файлы.
Повторная установка восстанавливает программу рядом с ними; конфликтующий файл не перезаписывается.

Сборка на Linux с SDK10.0.401: `MEDIAHUB_DOTNET=/path/to/dotnet python3 scripts/publish_linux.py`.
Скрипт делает locked restore/build/publish и manifest, функциональные тесты не запускает.
Windows: `python scripts/build_foundation.py`, затем `python scripts/publish_windows.py`;
последний включает один технический сценарий fresh→reopen, который нужно учитывать в плане.

## Проверенное поведение

План и вся история: [report.json](../../validation/stage7/report.json).
**8 сценариев,22 исполнения:14 успешных,7 исторических отказов,1 прерванное.**
Причины отказов исправлены либо повторены после сетевого тайм-аута; обязательные
результаты достигнуты. С предыдущими связанными проверками E и переноса — **92/100**.
Клики, снимки, сборки и статическая сверка manifest не посчитаны сценариями.
Старые170/523 исполнители, полный CI и Sandbox в этом блоке не запускались.

| ID | Достигнутый результат |
|---|---|
| L01 | Self-contained fresh→reopen без внешнего .NET:3 активных расширения/schema3; настоящее отсутствие `libvlc.so` даёт exit3 с названием пакета; библиотека восстановлена. |
| L02 | `Case.mp4`/`case.mp4` импортируются раздельно: UUID/данные не смешиваются; SHA исходников/копий равны, сведения изолированы, перенос выполнен; symlink/parent escape и stale version отклонены. |
| L03 | Настоящие импорт/дерево/каталог/плеер на открытом X11-окне, светлая широкая и тёмная компактная темы. Кадры/ALSA PCM, seek−10/+30, громкость, скорость, дорожка, внешний SRT, fullscreen/соседний файл/возврат/позиции. |
| L04 | Публичный Sintel magnet→11 файлов→выбран один SRT→пауза→перезапуск→продолжение→Completed1514 байт; независимый SHA совпал, исключённые файлы отсутствуют. Отдельная реальная HTTPS-загрузка30,874,052 байт: пауза851968 байт→новый процесс→Range resume→полное совпадение SHA. |
| L05 | Обычная ссылка сохранена, пережила перезапуск, открылась системным Firefox с точным `https://example.org/`. |
| L06 | Реальный Xfce tray: hide/restore/menu/settings/remember/reset/exit. После исправления рамки1000×680 сохраняется при hide/show и F11/Escape; выход с активным видео —0. |
| L07 | Установка25→26→27, запрет обновления работающей копии, rollback25→27, uninstall/reinstall:2 медиа/SHA,2 bookmarks, каталог и пользовательский файл сохранены. Тот же установщик применён к финальной30. |
| L08 | Финальная Windows30: fresh/reopen, select→Enter/double, реальные кадры/SRT/fullscreen sibling switch, закрытие активного видео —0. Изменение регистра корня `windows-media`→`WINDOWS-MEDIA` сохраняет2 UUID/hash/доступность и позиции; integrity_check=ok. |

Исходные доказательства: [Linux](../../validation/stage7/linux-evidence/),
[HTTP](../../validation/stage7/http-result.json), [торрент](../../validation/stage7/torrent-proof.json),
[Windows paths](../../validation/stage7/windows-case-proof.json), снимки перечислены в report.json.
Нулевой объём перед паузой торрент-задания не выдан за проверку частичного torrent resume;
реальное восстановление частичного HTTP подтверждено отдельным исполнением.

## Исправления и визуальная оценка

Linux использует системную libVLC через `Core.Initialize()`; Windows сохраняет private libVLC.
Сравнение физических путей теперь учитывает регистр на Linux и игнорирует на Windows.
SIGTERM/SIGINT проходят штатное сохранение/остановку; VideoSurface освобождается в UI-потоке.
Карточка сохраняет UUID/фокус между обновлениями, X11 fullscreen не сбрасывается при смене файла.
При отсутствии MyVideos/Pictures выбор файла начинается с HOME.

В живых окнах оценены обе темы, кириллица/длинные пути, переносы, кнопки/поля,
дерево/rail/свойства, scrollbar, вложенные диалоги и меню плеера.
Панель управления резервирует свою измеренную высоту: кадр и субтитры не перекрываются.
Linux использует собственную рамку без повторных WM extents; размер больше не уменьшается при возврате из трея.
Найденные отказы и снимки до исправлений сохранены в отчёте.

## Среда и границы

Debian13 amd64/kernel6.12.118, Xorg21.1.16/Openbox3.6.1/Xfce4.20.4,
PulseAudio17,8ГБ/4CPU в проектной QEMU/WHPX VM. Реальный X11-сеанс с вводом и
ALSA HDA sink; не Xvfb-only. Звук подтверждён ненулевым PCM monitor, без акустической оценки колонок.
Точный [dpkg inventory](../../validation/stage7/linux-packages.tsv) и [реестр](../installed-tools.json).
Base VM, пользовательские Windows Media/профили сохранены; QA использовала отдельный overlay/профили.
Собственные приложения и VM штатно закрыты после проверки.

Wayland/ARM64/HDR/4K, физический GPU и акустика не квалифицированы этим выпуском.
Результат VM8ГБ не является benchmark физического минимального ПК.
Проверены реальные H264/AAC файлы; успех одной публичной раздачи не означает доступность всех пиров.
Первый magnet-запуск завершился тайм-аутом, повтор достиг полного результата;
webseed-ограничение осталось прежним. Выбор аудио/SRT/скорости/задержек после нового открытия файла
не сохраняется; bookmarks сохраняются. Windows30 setup собран из точного manifest,
повторная установка/Sandbox/remote CI для него не запускались.

Платформенные источники: [Avalonia Window](https://docs.avaloniaui.net/controls/primitives/window),
[LibVLCSharp Linux setup](https://docs.videolan.me/libvlcsharp/docs/linux-setup.html).
Разрешённые QA-медиа: [Big Buck Bunny, Blender Foundation](https://download.blender.org/peach/trailer/)
и [Sintel magnet, WebTorrent](https://webtorrent.github.io/workshop/1-wizard/03.html), CC BY3.0.
