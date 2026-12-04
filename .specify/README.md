# Spec Kit: файлы процесса разработки

Установлено штатным Specify CLI1.4.6 для Codex, Python helpers, events=false.
Активная конфигурация — integration.json/init-options.json; навыки находятся в
../.agents/skills. Шаблоны и scripts upstream учтены установочными manifests.

Правила Media Hub: memory/constitution.md; локальный preset — presets/media-hub,
его исходник — ../tools/spec-kit/media-hub. Изменять исходник, затем проверять
и переустанавливать preset; поставляемые шаблоны/генерируемые skills не править
вручную. Лицензия upstream: ../tools/spec-kit/LICENSE.spec-kit.

Следить за сохранностью конституции при обновлении. feature.json — локальный
указатель текущей функции, исключён собственным .gitignore. Он не определяет
статус всего проекта. CHECKLIST.md остаётся главным планом.

Руководство: [docs/SPEC-KIT.md](../docs/SPEC-KIT.md).
