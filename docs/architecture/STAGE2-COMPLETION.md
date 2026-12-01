# Готовность к закрытию этапа2

30.11.2026. **Этап2 завершён.** После пользовательского «Проверяй» выполнен финальный
smoke текущего настоящего Windows окна. Контракты, решения и макеты проверены.
Машинный статус — [stage2-completion.json](../../validation/stage2-completion.json).

| Пункт этапа | Результат | Доказательство |
| --- | --- | --- |
| Границы, execution, recovery | Зафиксированы | SYSTEM / PORTS |
| Модель и инварианты | Reference schema,26 checks | stage2-model.json |
| API1.0 модулей/сервисов/platform | Компилируемые ports, lifecycle/resources/errors | Application.Contracts / PORTS |
| Trust/pairing/secrets/upgrade | Приняты конкретные правила | SECURITY |
| Epoch/frontier/retention/conflicts | Приняты; policies проверены | SYNC / stage2-tests.json |
| Portable UI | Closed inert protocol, reference validator | PORTABLE-UI / Policies.cs |
| Pins/minOS/license/delivery | Зафиксированы, release blockers явны | DELIVERY / DECISIONS |
| Detailed desktop/Android design | 18 routes,9 extension DLL,288 layout cases | UX / STAGE2-REVIEW |
| D tokens/components/a11y/motion | Native tokens, semantics/keyboard/reflow tests | MASTER / stage2-tests.json |
| Текущий Windows interaction smoke | **PASS**,27 UIA observations/7 F8 exports/host hash | stage2-native-review.json |

Итоговый `python scripts/validate_stage2.py --require-complete` прошёл.
Windows: source query→release→no-space blocked plan→720p→enqueue, pause/resume,
reader обе версии, modal initial focus/Tab/ShiftTab/Escape return/одно top-level
окно, CtrlK/AltLeft, обе темы и native compact366×980/text200/меню.
Прежний capture/geometry сбой восстановлен активацией окна; новые OS screenshots
наблюдались через sky.7 F8 exports честно обозначены RenderTargetBitmap от
настоящего окна, не OS captures. Остановка прошлого хода сохранена в истории.
Своё окно штатно закрыто, отсутствие подтверждено повторным list_windows.

## Что относится к реализации, а не закрытому проектному решению

| Gate | Этап |
| --- | --- |
| Async lifecycle/scoped services, SQLite migrations/profile/settings/tray/CI | 3 |
| Настоящий WebView/source/Jint broker/torrent recovery | 4 |
| Safe move/import filesystem/crash recovery | 5 |
| Настоящий player/controls/нагрузка/clean Windows install/update | 6 |
| Linux physical GPU/WPE/system package/install/update | 7 |
| PDF/edit/reopen/book corpus/dirty exit/renderer isolation | 8 |
| Android UI/runtime/TalkBack/SAF/Doze/IME/insets, mTLS adapters и abuse tests | 9 |
| .mhsource/.mhfeature installation, permissions enforcement, portable event bridge, SDK/public compatibility | 10 |
| Narrator/TalkBack regression, security integration review, licensing/signing/SBOM/restore/performance | 11 |

Это явное разделение проектирования и проверки готовой реализации. Согласованные
функции не удалены из CHECKLIST и не считаются выполненными от наличия interfaces
или макетов. Android VideoLAN3.7.0-beta остаётся публичным release blocker.


## Последующее уточнение D.1
По просьбе пользователя после закрытия этапа2 проработаны шрифты и правила стиля:
alpha2026.4.9.8/UI1.1,19 routes/304 layouts/24 tests. Current Windows review —
typography increment (6 exports), не заявление о повторе всего flow smoke.7.
[Baseline review.7](../../validation/history/stage2-native-review-2026.4.9.7.json)
и validation/history/stage2-2026.4.9.7.zip сохраняют доказательство закрытия.
[Current typography check](../../validation/typography-check.json).


## Уточнение кнопок и шапки —30.11.2026
Alpha2026.4.9.9:26UI checks/304layouts,19routes/57PNG; common caption alignment,
sidebar icon-label, объединённый Header/window chrome. Windows18UIA/6F8exports:
[review](../../validation/window-chrome-native-review.json). Drag/resize/minimize/
restore/close и modal/text200 проверены на итоговойDLL. История.8 типографики:
[review.8](../../validation/history/typography-native-review-2026.4.9.8.json).
Этап3 follow-up не меняет согласованный дизайн/модульность или границы этапа2.


## Объединение video —30.11.2026, alpha2026.4.9.10
По последнему указанию пользователя media.video.* сведены в одно media.video.
Текущая поставка:4DLL,19routes/304layout cases/57PNG,27UI checks/30foundation checks.
Видеофункции сохраняют внутренние классы,11страниц/4меню/4actions и один owner.
Старые route IDs заменены на media.video:<feature>.<page>, старые пакеты исключены.
Независимая загрузка единственного Video пакета без legacy DLL проверена тестом.
[Состав](../extensions/README.md),
[Windows review](../../validation/video-consolidation-native-review.json).
Архив.9 до изменения — validation/history/video-before-consolidation-2026.4.9.9.zip.
Прежняя таблица/счётчики .7/.8/.9 выше описывают исторические инкременты.


## Текущее уточнение alpha.12
3DLL/19routes/304layouts,31foundation/20runtime/32UI checks PASS. Checkbox и
поиск центрированы, app zoom удалён, внутренний close prompt с запоминанием и
акцентной Отменой, Settings close behavior, компактное tray menu.
[Current native increment](../../validation/close-choice-native-review.json),
[основа3](../architecture/STAGE3-FOUNDATION.md). Native source/queue smoke.7,
typography.8 и chrome.9 выше исторические; не объявляются полностью повторёнными.
