# Архитектура Media Hub — итог этапа 2

Актуальное состояние04.12.2026: ПК9.PC/10 квалифицированы; приёмка11.PC
описана в [отчёте выпуска](STAGE11-DESKTOP-COMPLETION.md). Текущие API1.15/
service1.11/schema4 и [учебник расширений](../extensions/GUIDE.md) имеют приоритет
над историческим индексом этапа2 ниже. Телефоны остаются WIP.

30.11.2026. Спроектированы границы, данные, версионированные контракты,
доверие/обмен и детальные UX-макеты на принятой пользователем основе D.
Этап2 завершён, require-complete gate PASS. Доказательства содержит [отчёт этапа](../../validation/stage2-completion.json).
Стек C#/.NET+Avalonia, SQLite, GPL-3.0-only и согласованный объём сохранены.

- [SYSTEM](SYSTEM.md): слои, состояние, потоки и восстановление.
- [DATA-MODEL](DATA-MODEL.md), [schema.sql](schema.sql): исполняемая reference модель.
- [CONTRACTS](CONTRACTS.md), [PORTS](PORTS.md): UI API1.2/service1.1, lifecycle и compiled service ports.
- [PORTABLE-UI](PORTABLE-UI.md): инертный JSON feature protocol и validator.
- [SECURITY](SECURITY.md): trust/grants, pairing transcript, секреты, обновления.
- [SYNC](SYNC.md): endpoints, epochs/frontiers, snapshot/retention, конфликты и Range.
- [DECISIONS](DECISIONS.md), [DELIVERY](DELIVERY.md): ADR, pins, minOS и поставка.
- [COVERAGE](COVERAGE.md): требования → подсистема → макет → этап реализации.
- [UX](../design/UX.md), [MASTER](../../design-system/media-hub/MASTER.md):
  сценарии, responsive/a11y/motion и компоненты.
- [Extension SDK guide](../extensions/README.md): уже работающая native foundation
  и точная граница между существующим API и спроектированными сервисами.

## Проверки

`python scripts/build_foundation.py` —3 DLL (единые media.video и media.documents), native shell, contracts, tests.
`python scripts/test_foundation.py` — registry/real DLL/generator invariants.
`python scripts/test_stage2.py` — compiled policies, native control layout/input.
`python scripts/test_architecture_model.py` — SQL инварианты.
`python scripts/validate_stage2.py` — gate артефактов и документации; --require-complete требует успешный Windows review.

Reference schema — не production migration. Service interfaces — не готовые
backend implementations. Headless phone layouts — не запуск Android APK.
Windows smoke — не полный screen reader/security/performance audit.
Реализация остаётся по этапам3–11; [закрытие](STAGE2-COMPLETION.md) перечисляет
точные доказательства и проверки, которые относятся к готовому продукту.


Уточнение после закрытия: D.1/alpha2026.4.9.8, UI API1.1;
[STYLE-GUIDE](../design/STYLE-GUIDE.md). Application ports теперь API1.1.
Исторический gate.8 включал19routes/304layouts и typography smoke.8; полный
Windows source/queue smoke.7 и source/evidence baseline сохранены в истории.


Текущая alpha.12: [Windows foundation](STAGE3-FOUNDATION.md), SQLite schema1/backup/
lifecycle/scopes/tray реализованы.31foundation/20runtime/32UI checks/304layouts,
clean Windows Sandbox без.NET и native close/settings review PASS. Удалённый CI
пройден01.12.2026, этап3 закрыт. [Gate](../../validation/stage3-check.json). App zoom удалён,
Settings хранит close behavior; новое оформление checkbox/search/tray в STYLE-GUIDE.


Этап4 начат01.12.2026: alpha.13/service1.2, [STAGE4-SOURCES](STAGE4-SOURCES.md).
Сетевой AniLiberty adapter и16offline tests/live metadata smoke готовы;
UI service bridge и скачивание остаются открытыми. Stage3 gates выше относятся
к закрытой alpha.12, их hashes не заменять новой сборкой.


Alpha.16: [независимость от сайтов](UNIVERSAL-SITES.md). Нет встроенного
провайдера; свои сайты сохраняются ссылкой, torrent/browser/library независимы.


Последнее решение alpha.18: встроенный браузер исключён целиком. Сайты —
закладки с открытием во внешнем браузере. Очередь и torrent/magnet/HTTP сохранены.
Ближайшая работа: этап5, импорт уже скачанных видео и завершённых загрузок в
локальную видеотеку, затем организация/плеер. Без обязательного сайта.

Alpha.19: [физический медиакаталог](MEDIA-DIRECTORY.md) — начало этапа5; реальные
подпапки вместо жанровых разделов и default destination Media рядом с программой.

Alpha.20: [закрытие4](STAGE4-COMPLETION.md), [локальный импорт5.1b](LOCAL-IMPORT.md).
Физическое копирование не закрывает metadata/catalog, rename и весь этап5.

Alpha.21: [видеотека/журнал/организация](VIDEO-LIBRARY.md), schema3 и UI1.10/service1.7.
