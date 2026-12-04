# Этап10 — расширения для ПК,04.12.2026

Результат: внешний разработчик создаёт отдельный C#/JS проект, собирает пакет,
проверяет и устанавливает его без изменения исходников хоста. Windows/Linux,
alpha2026.4.10.46, UI API1.15/service API1.11/schema4. Android-пакеты и телефоны WIP.

## Что поставляется

- [Подробный учебник](../extensions/GUIDE.md): выбор формата, установка SDK,
  полный рабочий C# модуль, source request/parse, portable reducer, manifest,
  UI/async/lifecycle, права, сохранение, обновление/откат, ошибки и приёмка.
- [Отдельный путь для ИИ](../extensions/AI-GUIDE.md) и копируемый
  [AGENTS](../../tools/extension-sdk/AGENTS.md): Spec Kit, sources of truth,
  spec→plan→tasks→analyze→implement→converge, доказательства/checkpoints.
- [Инструмент SDK](../../tools/extension-sdk/mediahub_extension.py): new,
  pack, inspect, export-sdk; три полных шаблона, contract DLL и API reference.
  Генератор не изменяет solution/catalog приложения. Python3.11+/.NET10.
- Менеджер пакетов внутри окна: просмотр до исполнения, точный SHA, совместимость,
  выбор запрошенных прав, установка/обновление к перезапуску, отключение, изменение
  прав, удаление из активного каталога, откат версии и private state.
- Ограниченный источник появляется внутри «Видео». Переносимый инструмент может
  добавить свой раздел или страницу объявленного родителя. Документы сохраняют
  оформление читалки без нового левого списка файлов.

## Приёмка

План: validation/desktop-completion-20261204/PLAN.md. Реестр
validation/stage10/report.json: **6 целей,34 исполнения,31PASS/3FAIL**.
Снимки/внутренние assertions не выдаются за отдельные сценарии. Общий предел
этапа100; история отказов сохранена. Сборки и проверка ссылок — подготовка.

| Цель | Фактический результат |
|---|---|
| P01 | Внешний C# проект в соседнем каталоге: scaffold→Release build→pack→inspect→install→Start→UI delegates→SQLite→disable/re-enable→reload. Полная UTF-8 заметка сохранена, отмена возвращает её, соседний owner не меняется. Повторено на Linux тем же пакетом. |
| P02 | Нет согласия C#, изменённый после preview ZIP, traversal, неверный hash, case duplicate, symlink, чужие API/platform отвергнуты; не попали в boot activation. |
| P03 | Обновление сохраняет state; rollback возвращает прежнюю версию и её checkpoint. Remove сохраняет данные. Незавершённый первый boot отключает модуль; незавершённый upgrade возвращает последнюю рабочую версию/state. |
| S01 | Реальный Internet Archive HTTPS search→release→links на Windows/Linux. Нет SourceHttp — отказ. Частный DNS/IP, чужой домен, userinfo и порт отвергнуты; после отказа разрешённый запрос работает, disable запрещает следующий. Никакой обязательной привязки хоста к сайту. |
| F01 | Portable note: ввод/save/cancel/SQLite/reload и stale delegates после disable. Бесконечный цикл и тяжёлая regex ограничены, parent выжил и обработал следующий нормальный вызов. CLR/Node/fetch globals отсутствуют. |
| UI10 | Настоящие окна Windows1200×820dark и1000×700light; Linux/X11 1000×700light. Note/save, уход/возврат, выход/reopen, меню модулей, встроенный picker, Escape/focus return; источник→реальные карточки→96,53МБ download plan→отмена без enqueue. Визуально оценены переносы, baseline, кнопки/checkbox, scroll, модальность и темы. |

Результаты и оригинальные PNG: validation/desktop-completion-20261204/
extension-*.json, extension-ui22.json, extension-ui32.json, extension-ui33.json.
Linux screenshot — настоящий scrot окна Avalonia, не headless rendering.

## Найденные отказы и исправления

1. №19: новый Windows профиль зависал при записи public identity reference:
   синхронное ожидание async на потоке UI. OpenWindowsAsync теперь ожидается
   асинхронно. №32 — настоящий новый профиль/защищённый CNG key/6active modules.
2. №2/20: нестабильный cold init portable с PackageException. Ранняя диагностика
   не сохранила точный код, поэтому первопричина этих двух отказов не объявляется
   доказанной. Устранён расход200мс script budget на подготовку/JIT интерпретатора;
   сохранены лимиты user code и полного child process. Добавлено безопасное
   отображение PackageException code/message. №23/25/32/33 прошли после изменения.
3. №33: первый capture после reopen был запрошен до появления окна; ошибочная
   локальная копия старого PNG явно исключена из доказательств. Исполнитель ждёт
   visible owned window; фактический новый scrot/SQLite/reopen проверен отдельно
   в том же сценарии. Приложение ради исправления снимка не перезапускалось.

## Границы

Разрешения и доверие при установке через UI оценивались **только чтением**:
инструмент Windows запрещает автоматизировать запросы безопасности. Реальная
установка/обновление/consent исполнялись production store и offline CLI на своём
профиле с явно указанным digest. UI-клик «доверяю/установить» не заявляется PASS.

ALC не изолирует DLL: C# получает полные права процесса. JS работает в дочернем
процессе с Jint/JSON/лимитами, без CLR и объектов хоста; это не OS sandbox и не
независимый аудит движка. SHA не подтверждает личность автора. Автоматического
магазина/установки от peer нет. SDK/сборки распространяются отдельно на этапе11;
локальный экспорт и шаблоны уже доступны. Публичность private GitHub не менялась.
