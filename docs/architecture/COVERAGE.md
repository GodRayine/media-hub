# Покрытие согласованного объёма

Это карта проекта, не утверждение о реализованных функциях. Оригинал требований:
[REQUIREMENTS](../REQUIREMENTS.md). Интервью не повторялось.

| Требование | Архитектура | UX/route | Реализация |
| --- | --- | --- | --- |
| AniLiberty + общий поиск + browser | Source runtime, normalized metadata, browser session | search/release/download-plan | Этап4 |
| Torrent/direct/local; серии/качество/папка | DownloadCoordinator, engine/storage ports, selected file plan | download-plan/downloads | Этап4 |
| Очередь, лимиты, disk space, recovery | Durable jobs/checkpoints/outbox, typed waiting states | downloads/settings | Этап4 |
| Распознавание/ручная правка/файлы | Provenance override, library copies, preview move plan | library/import/file-plan | Этап5 |
| Нет overwrite/duplicate/path loss | Fingerprint+containment, verified commit, missing state | preview/conflicts | Этап5 |
| Только полные файлы первой версии | Ready copy gate, завершение selected files | library/player | Этап6 |
| Tracks/subtitles/rate/delays/seek/F11 | PlaybackBackend/native surface capabilities | player/control row | Этап6 |
| Позиция/watched/next episode | Session snapshots, causal progress, explicit next rule | resume/player | Этап6 |
| Tray+работа очереди и отдельный Exit | Desktop lifetime независим от окна; no-tray fallback | settings/tray menu | Этап3/6/7 |
| Linux | Platform.Desktop adapters и dependency recipe | Desktop adaptive shell | Этап7 |
| PDF/EPUB/FB2, bookmarks/search/notes | Renderer/editor/parser ports, revisions и locators | documents/reader | Этап8 |
| Обе PDF версии при конфликте | Immutable revision heads, selection operation | conflicts | Этап8/9 |
| Android offline/downloads/documents | Platform.Android, SAF, lifecycle/foreground/deferred jobs | Mobile navigation | Этап9 |
| LAN copy/stream/remote downloads | Peer endpoints, grants, Range/hash/idempotent commands | devices/player/downloads | Этап9 |
| Автономность, нет постоянного сервера | Per-device DB/files/peer listener | Offline availability labels | Этап9 |
| Автообмен progress/documents/settings/sources | Journal/frontier, conflict policy, portable whitelist | devices/conflicts | Этап9 |
| Отдельные source/feature packages/API | Source ZIP+Jint, trusted desktop ALC, declarative portable contract | extensions/permissions | Этап10 |
| GPL-3.0, APK/F-Droid, Windows сначала | Pinned baseline, provenance/notices/release gates | install/update/error states | Этап6–11 |
| ПК8ГБ/Android4ГБ | Bounded workers/cache/page lists, будущий benchmark | Virtualized lists, lazy covers | Этап6/9/11 |

## Итог проектирования

Все строки согласованного объёма имеют subsystem, route/state и владельца
реализации. Browser/reader/editor/import/file-plan/queue/devices макеты находятся
в3 extension DLL (единые Видео и Документы после уточнения30.11.2026) и проверены Avalonia layout/input tests. Правила pairing/secret
stores/updates — [SECURITY](SECURITY.md); epochs/retention — [SYNC](SYNC.md);
portable view — [PORTABLE-UI](PORTABLE-UI.md); pins/minOS/package — [DELIVERY](DELIVERY.md).

[Закрытие этапа2](STAGE2-COMPLETION.md) отделяет проектные доказательства от
runtime release gates. Native Android/TalkBack/SAF/IME, реальные engines,
нагрузка, install/signing и security integration остаются в своих этапах3–11.
Ни один из согласованных сценариев не удалён из объёма.
