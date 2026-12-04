# Задачи — этап8 завершён,9 в работе

Актуально03.12.2026: [приёмка8](../../docs/architecture/STAGE8-COMPLETION.md),
кандидат2026.4.10.42. Пакет94/94, hard100; перед следующим блоком пересмотреть
остаток с резервом. История не сбрасывается, новые UX-итерации ещё не начаты.

- [x] Прочитать действующие инструкции/требования/архитектуру, повторно проверить SDK/ADB.
- [x] Обновить workspace UIUX5b829a2, записать backup/hash/реестры. Телефон A069P API37 доступен.
- [x] Document ports/каталог и immutable revisions/recovery: D01/D03PASS; исходники
  и обе конфликтующие PDF-ветви сохранены. Доработки malformed/recovery остаются corpus.
- [x] PDF render/text/search/bookmark/highlight/note/edit/reopen.
  D06/D03 и native Windows80/Linux81/Android86 PASS; независимые source-prefix/
  SHA/encrypted-PDF readback. Corpora/rotation/fit/lifecycle/import crash приняты.
- [x] EPUB/FB2 spine/resources/footnotes/reflow/locators и reader UI.
  Windows/Android приняты ранее; Linux EPUB82/long FB284 PASS, Noto fallback,
  целые слова/оконное чтение/измеренная память/точный locator после restart.
- [x] Общий journal/heads/holes/ACK/staged snapshot и portable projections:
  N07-17 PASS, actual three SQLite profiles, backwards progress/sites tombstones/
  immutable PDF branches/explicit resolution/quota/new epoch. Transport и UI открыты.
- [ ] CNG/SecretService/AndroidKeystore identity и TLS adapters.
  Windows CNG/TLS/HTTP security flow N02-18 PASS. Linux adapter не квалифицирован;
  Android Keystore/native JSSE library собирается, host/APK/runtime ещё открыты.
- [ ] mDNS/pairing/двусторонние grants/revoke и media.devices UI.
- [ ] LAN browse/copy/resume/hash/playback и remote downloads/receipts.
- [ ] Android app/SAF/playback/documents/downloads/background/native accessibility.
- [ ] ПК↔телефон: автоматический обмен, конфликты PDF/прогресса, offline/reconnect.
- [ ] Сценарная и визуальная приёмка, clean artifacts/ABI/notices/документация.

- [x] Уточнение04.12: «Видео» с минимумом настроек, A02/A03
  в4вариантах приняты; validation/video-simplification-20261204/REPORT.md.
  Это не закрывает остальные задачи9. Пакет94/94, hard100; перед новыми запусками
  перепланировать остаток и четыре будущие UX-итерации, не сбрасывая историю.
