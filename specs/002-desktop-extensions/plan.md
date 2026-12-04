# План реализации

Конституция сохранена: C#/.NET10/Avalonia, SQLite, GPL-3.0-only, Windows/Linux;
данные/копии/оригиналы не удаляются, договорённости UI и отдельные API сохраняются.

1. Единый пакетный store в профиле. Immutable versions по digest, bounded
   staged extraction и full inventory. Атомарный индекс selected/previous,
   согласия на точный digest и права; install/update выбирает версию для следующего
   запуска, не заменяет загруженную DLL. Некорректный старт — карантин/rollback.
2. Host supplies checkpoint private state. Обновление/откат выполняется после
   остановки scoped lifecycle; зависимые модули останавливаются реестром. Общие
   пользовательские документы/медиаданные в rollback private config не входят.
3. Реальный Desktop manager: выбрать пакет→preview→явное доверие/разрешения→stage→
   понятный restart; enable/disable, revoke, rollback, remove code preserving data.
4. Ограниченный Jint source и portable reducer. Host-owned HTTP async events,
   bounded JSON boundary, inert V renderer, generation+view event ownership.
5. SDK scaffold/pack/inspect, отдельно собираемые примеры, человеческий учебник и
   отдельный AGENTS/Spec Kit flow. Не запускать blanket CI; выбранные сценарии
   P01/P02/P03/S01/F01/UI10≤100 исполнений, запас для причинных повторов.

Совместимость: старые built-ins/catalog сохраняются. Новые поля manifest optional;
старые C# interfaces не ломать. Portable/source формат версионируется отдельно.
Не называть неисполняемый draft готовым API; таблицы документации соответствуют
фактически реализованным calls. Расширение прав на update требует нового согласия.

Критические риски: TOCTOU файла пакета между preview/install; links в store;
непроверенные dependency DLL; private config rollback после частичного switch;
устаревший event/reducer после disable; зависший trusted worker. Проверки планируются
в соответствующих сценариях, каждое исполнение сохраняется в stage10.
