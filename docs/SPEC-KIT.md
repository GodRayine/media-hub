# Spec Kit в Media Hub

Актуальное уточнение04.12.2026: номер23 ниже относится к дате подключения
инструмента. Текущую версию приложения берите из src/Directory.Build.props;
для сторонних расширений используйте [отдельный путь ИИ](extensions/AI-GUIDE.md).

Интеграция выполнена 01.12.2026 по запросу пользователя с сохранением правил и
документации. Upstream **Spec Kit 1.4.6**, локальный preset **media-hub 2026.4**.
Это инструменты разработки; версия приложения при интеграции **2026.4.9.23**, UI/service API,
схема БД и результаты завершённых этапов этим изменением не повышаются.

## Источники истины

| Документ | Назначение |
|---|---|
| `../AGENTS.md`, `AGENTS.md`, `../VERSIONING.md` | Действующие инструкции и календарные версии |
| `docs/REQUIREMENTS.md` | Уже согласованные требования |
| `docs/architecture/`, `docs/extensions/` | Архитектура, решения, ограничения и контракты |
| `CHECKLIST.md` | Главный план этапов 1–11 и условия их готовности |
| `.specify/memory/constitution.md` | Применение правил проекта в процессе Spec Kit |
| `specs/<feature>/spec.md`, `plan.md`, `tasks.md` | Требования, план и задачи отдельной функции |
| `docs/design/STYLE-GUIDE.md`, `design-system/media-hub/typography.json` | Актуальные правила UI |
| `SESSION.md`, `PROGRESS.md`, `HANDOFF.md`, `NEW_CHAT_PROMPT.md` | Локальные checkpoints и передача контекста |

Локальные checkpoints игнорируются Git по действующим правилам. В свежем clone
они могут отсутствовать; это не блокирует чтение версионируемых требований.
Спецификации ссылаются на существующие решения, не копируют их целиком.
Поздние явные решения пользователя имеют приоритет над историческими записями.

## Установка и запуск

Окружение: `dev-tools/spec-kit/venv`, кэш загрузок:
`dev-tools/downloads/spec-kit-1.4.6`. Системные Python/PATH не изменяются.
Вызовы выполнять из корня Media Hub:

```powershell
python scripts/specify.py version --json
python scripts/specify.py integration list
python scripts/specify.py preset list
python scripts/specify.py artifact info template:spec-template --json
python scripts/specify.py --script resolve_template.py spec-template --json
```

`scripts/specify.py` использует Python из локального venv, задаёт cwd проекта и
окружение только дочернему процессу. Аргументы передаются списком без shell.
`--script` принимает только имена пяти поставляемых Python helpers, например
`setup_plan.py`, `setup_tasks.py` и `check_prerequisites.py`.
В сгенерированных навыках используется эквивалентный вызов
`python -m scripts.specify`: он сохраняет путь к launcher при обработке upstream.

Для воспроизведения окружения на **Windows x64 / CPython 3.12**:

```powershell
python -m venv dev-tools/spec-kit/venv
& dev-tools/spec-kit/venv/Scripts/python.exe -m pip download --only-binary=:all: --require-hashes --no-cache-dir --disable-pip-version-check --index-url https://pypi.org/simple --dest dev-tools/downloads/spec-kit-1.4.6 -r tools/spec-kit/requirements-win-py312.lock
& dev-tools/spec-kit/venv/Scripts/python.exe -m pip install --no-index --find-links dev-tools/downloads/spec-kit-1.4.6 --require-hashes --disable-pip-version-check -r tools/spec-kit/requirements-win-py312.lock
& dev-tools/spec-kit/venv/Scripts/python.exe -m pip check
```

Все 44 пакета зафиксированы по версиям и SHA-256. С готовым кэшем шаг download
можно пропустить: install работает offline. Lock содержит Windows wheels для
Python 3.12 и не заявлен проверенным для Linux/Android/другого Python. На другой
среде отдельно получить и проверить подходящий lock, сохраняя Spec Kit 1.4.6.
Это не зависит от платформ, для которых собирается само приложение.

Scaffolding уже установлен и хранится в Git. На новом clone после восстановления
venv повторный init и установка preset не требуются. Первичная установка была:

```powershell
python scripts/specify.py init --here --force --integration codex --integration-options="--events false" --script py --non-interactive
python scripts/specify.py preset add --dev tools/spec-kit/media-hub --priority 5
```

`init --force` может заменять управляемые файлы. Не выполнять его как повседневный
шаг: сначала посмотреть diff и сохранить локальные изменения/конституцию.
Runtime events отключены; Git extension не установлен. Установка не меняет
ветку, не делает commit/push и не запускает AI-реализацию или следующий этап.

## Работа с функцией в Codex

Открыть/запустить Codex с рабочим каталогом `media-hub`. Девять навыков находятся
в `.agents/skills/speckit-<command>/SKILL.md`. Если чат открыт в родительском
`pet-projects` и навыки проекта не видны, работать из каталога Media Hub либо
явно прочитать нужный SKILL.md и выполнить его инструкции с cwd Media Hub.
Установку не дублировать в глобальный каталог или другие проекты.

1. Прочитать актуальные AGENTS/CHECKLIST/SESSION и соответствующие требования.
2. Использовать `$speckit-specify` для одного уже запрошенного изменения.
   Указать пункт CHECKLIST, ссылки на требования и границы совместимости.
3. При реальной неопределённости применить `$speckit-clarify`; повторное интервью
   по принятым требованиям не проводить.
4. `$speckit-plan` → `$speckit-tasks` → `$speckit-analyze`. Проверить артефакты
   перед реализацией; существующие архитектуру/контракты переиспользовать.
5. `$speckit-implement`, применимые проверки и `$speckit-converge`.
   Если найдены расхождения, задачи дописываются в конец tasks.md; затем повторить
   реализацию и проверку. Вывод модели не является доказательством теста.
6. Отразить проверенный результат в CHECKLIST/PROGRESS/SESSION и действующих
   документах. Состояние основного этапа определяется его условием готовности.

Конституция уже заполнена из действующих правил; `$speckit-constitution` нужен
для её согласованных поправок, а не для начала каждой функции. Версионирование
приложения и конституции — календарное; номера upstream остаются исходными.
Артефакты самого внедрения: [specs/001-spec-kit-integration](../specs/001-spec-kit-integration/spec.md).

## Настройка и обновление

Исходник preset: `tools/spec-kit/media-hub`. Установленная копия:
`.specify/presets/media-hub`. Он добавляет контекст перед девятью командами и
четырьмя шаблонами, сохраняя upstream. Генерируемые SKILL.md напрямую не править:
правки вносить в исходник preset и проверять композицию в отдельном проекте.
В частности, стандартное OPTIONAL в примерах тестов не отменяет проверок Media Hub,
а стандартный алгоритм SemVer не применяется к версиям Media Hub/конституции.

После изменения preset его нужно переустановить: `--dev` копирует исходник.
Upstream `preset update` сначала удаляет старую настройку и не предоставляет
rollback. Перед обновлением сохранить текущую копию, проверить новую в scratch,
просмотреть diff и только затем сделать remove/add. Аналогично проверять
конституцию, инструкции и manifest при смене версии CLI. Зависимость preset
пока ограничена `==1.4.6` для явной проверки совместимости обновления.

Команды проверки:

```powershell
python scripts/check_spec_kit.py
python scripts/specify.py artifact list --json
```

Проверка инструментов не повторяет квалификацию Windows-сборки alpha23. При
изменениях приложения остаются действующие build/test/native/platform gates.

## Удаление и сохранность

Удаление только venv/кэша не меняет приложение, спецификации и документацию.
После завершения процессов Spec Kit можно удалить ровно
`dev-tools/spec-kit/venv` и, если больше не нужен, `dev-tools/downloads/spec-kit-1.4.6`.
Сначала проверить абсолютные пути; сохранять Media, профиль и другие инструменты.

Для снятия интеграции сначала просмотреть manifests и diff. Пока CLI установлен,
`python scripts/specify.py preset remove media-hub`, затем
`python scripts/specify.py integration uninstall codex` используют учёт файлов
upstream. Не применять force к изменённым файлам без просмотра. Сохранить
`specs/`, конституцию, существующие документы и локальные checkpoints. В реестрах
пометить инструмент удалённым; удаление всех `.specify`/`.agents` целиком не нужно.

Источники: [Spec Kit 1.4.6](https://github.com/github/spec-kit/releases/tag/v1.4.6),
[PyPI](https://pypi.org/project/specify-cli/1.4.6/),
[внедрение в существующий проект](https://github.com/github/spec-kit/blob/v1.4.6/docs/how-to/existing-projects.md),
[Codex integration](https://github.com/github/spec-kit/blob/v1.4.6/docs/integrations/codex.md).

Для следующих plan/tasks/converge действует [регламент тестирования](TESTING.md): максимум100 сценариев и исполнений, сценарный результат и визуальная оценка актуального открытого окна. Прежние списки команд не означают автоматический запуск всей истории тестов.
