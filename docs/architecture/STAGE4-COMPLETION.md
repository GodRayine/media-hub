# Этап4 закрыт после замечаний —01.12.2026

Принятая пользователем база — alpha2026.4.9.19, commit
6b908bcc29ebda6decfe3f0e1d4bed7d44cfc0c6. CI46658991565 PASS:
31foundation/52runtime/41UI=124checks,288layouts, build/publish/upload.
[CI](https://github.com/GodRayine/media-hub/actions/runs/46658991565),
[qualification](../../validation/media-directory-qualification.json),
[remote metadata](../../validation/media-directory-remote-ci.json).

В итоговый объём входят HTTP/torrent/magnet, разбор metainfo/выбор файлов,
план размера/папки/места, постоянная очередь, общие лимиты, пауза/отмена/повтор,
сохранение и восстановление заданий. Нет привязки к одному сайту: сайты — CRUD
закладки, открываемые системным браузером. Адаптер AniLiberty остался только
тестовым fixture. Встроенный браузер/WebView отменены пользователем в alpha.18.
Фиксированная классификация Фильмы/Сериалы отменена в alpha.19; физический Media
и динамические подпапки — выполненная основа5.1a.

Runtime регрессии используют настоящие локальные HTTP/TCP torrent/magnet fixtures,
проверяют resumability, final receipts, паузы/лимиты и crash/reopen очереди.
Публичная сеть/native/clean Windows/Android доказательства исторических этапов
описаны в исходных отчётах; compiled/headless/CLI CI не заменяет их повторение.
Этап4 не включает полноценную metadata-видеотеку, импорт/организацию и плеер.
Они продолжаются этапами5 и6. Полный пользовательский Windows-сценарий и installer
остаются gate этапа6; наличия технического self-contained ZIP недостаточно.
