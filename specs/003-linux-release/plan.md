# План этапа7

1. Повторно проверить Linux/QEMU/SSH/desktop/native dependencies.
2. Убрать Windows-only gates плеера; проверить filesystem semantics Linux.
3. Собрать self-contained linux-x64, добавить launcher/dependency check,
   user install/update/uninstall с отдельными Media/профилем.
4. Пройти выбранные пользовательские и технические сценарии на Debian13/X11,
   исправить отказы и сохранить доказательства, не запускать legacy fullrunners.
5. Проверить Windows по затронутому риску, оформить версии/документацию/checkpoint.

Начальная кандидатная alpha2026.4.9.25; итоговая alpha2026.4.9.30.
UI1.12/service1.8/schema3 сохранены. Этап завершён02.12.2026;
итог и границы: docs/architecture/STAGE7-COMPLETION.md.
