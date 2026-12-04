# Implementation Plan: интеграция Spec Kit

**Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)
**CHECKLIST**: этап1 / сопровождение инструментов после этапа6.

## Technical Context

Существующий C#/.NET10 + Avalonia, SQLite, GPL-3.0-only сохраняется.
Developer tool: specify-cli1.4.6, Python3.12/Windows x64, отдельный venv.
44 wheels загружены официальным pip из PyPI в dev-tools/downloads и закреплены
версиями/SHA-256. Пакеты приложения, CI и установщик не зависят от Python venv.

## Constitution Check

- Пользовательские/родительские/проектные инструкции сохраняются.
- Конституция выводится из существующих документов, без повторного интервью.
- Календарные версии приложения и редакции конституции важнее upstream SemVer.
- CHECKLIST сохраняет главную роль; существующие checkpoints дополняются.
- Продуктовый этап7 не начинается; UI/API/профили/Media не меняются.
- Проверка относится к инструментам, не является повторной квалификацией alpha23.

## Changes

1. Сохранить хеши всех отслеживаемых исходных файлов и копии изменяемых документов.
2. Установить pinned CLI локально, предварительно просмотреть init в scratch.
3. Добавить .specify и девять Codex skills через штатный init; events отключены.
4. Добавить prepend preset, правила конституции и scripts/specify.py.
5. Документировать связь с проектом и точную установку/удаление в реестрах.
6. Выполнить целевые проверки и дополнить checkpoints с сохранением истории.

## Validation

version JSON, pip check, проверка SHA установленного wheel, списка интеграций,
preset и inventory. Сверить четыре шаблона через CLI и runtime resolver;
проверить девять навыков, отсутствие неразрешённых служебных placeholders.
Временная feature: setup_plan/setup_tasks/check_prerequisites; убедиться, что
задачи сохраняются при повторном setup. Негативные проверки: нет feature и
неизвестный helper. Сравнить SHA исходников с baseline и diff документации.

## Existing Documentation

AGENTS/README получают ссылки; CHECKLIST получает отдельную запись сопровождения.
TOOLCHAIN и installed-tools дополняются установкой. SESSION/PROGRESS/HANDOFF/
NEW_CHAT_PROMPT дополняются записью интеграции, не заменяя checkpoint этапа6.
