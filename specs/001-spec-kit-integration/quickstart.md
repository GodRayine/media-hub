# Проверка установленной интеграции

Из корня Media Hub:

```powershell
python scripts/specify.py version --json
python scripts/specify.py preset list
python scripts/check_spec_kit.py
```

Навыки для последующей запрошенной функции: `$speckit-specify`,
`$speckit-plan`, `$speckit-tasks`, `$speckit-analyze`, `$speckit-implement`,
`$speckit-converge`. Уже согласованные требования брать из существующих документов.
Конституция заполнена, повторная генерация для начала работы не требуется.

Полное руководство: [docs/SPEC-KIT.md](../../docs/SPEC-KIT.md).
