# Этап3 завершён —01.12.2026

Проверенная основа Windows: alpha2026.4.9.12. Стек и принятый дизайн сохранены.
Машинный gate `python scripts/validate_stage3.py --require-complete` прошёл:
stage3_complete=true, remaining=[]. Он запускается в основном рабочем каталоге,
где сохранены native/clean-OS доказательства; эти локальные отчёты и профили
не входят в source-only Git снимок.

| Условие | Подтверждение |
| --- | --- |
| Оболочка и расширения | Три DLL: Video, Documents с ReaderFeature, Devices; API1.2/service1.1 |
| Локальное состояние | SQLite schema1, namespace state, migrations/backup/recovery/settings/diagnostics |
| Управляемая работа модулей | Start/Stop, cancellation/drain/disposal, generation guard, restart-required |
| Трей и завершение | Внутренний close prompt, remember/reset, отдельный tray Exit, no-tray fallback |
| Проверки | 31foundation,20runtime,32UI,304layout cases,26reference SQL,6design checks |
| Чистая Windows | Self-contained ZIP, offline Sandbox без.NET: CLI/GUI/render/exit/reopen |
| Удалённая интеграция | Реальный GitHub-hosted Windows job, locked restore/build/tests/publish/upload |

[Успешный CI](https://github.com/GodRayine/media-hub/actions/runs/46596906591),
коммит `ac10a04bf0b056826fe233ae253e88d92784baa0`. Приватный репозиторий создан
с разрешения пользователя. Скачанные JSON отчёты и Windows ZIP сверены по SHA256;
скомпилированные входные файлы в рабочем каталоге совпадают с проверенным Git
снимком. Хеши локального native host, локального self-contained пакета и CI
пакета различаются и хранятся отдельно. Byte-identical reproducibility не заявлена.

Реализация и точные ограничения описаны в [STAGE3-FOUNDATION](STAGE3-FOUNDATION.md).
Настоящие AniLiberty/browser/download engines — этап4, видеотека —5, плеер —6,
Linux —7, документы —8, Android/обмен —9, публичные расширения —10, выпуск —11.
Макеты этих функций не считаются готовыми backend реализациями.
