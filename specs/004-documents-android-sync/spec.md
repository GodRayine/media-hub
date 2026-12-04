# Этапы 8 и 9 — документы, Android и обмен устройствами

Запрос02.12.2026: начать и выполнить этапы8–9 вместе. Требования повторно не собираются.
Источники: CHECKLIST8–9, docs/REQUIREMENTS.md, architecture/DATA-MODEL, SYNC,
SECURITY, PORTS и DOCUMENT-BACKENDS. Этапы1–7 закрыты, их отчёты сохранены.

Результат: PDF/EPUB/FB2 в media.documents; локальная библиотека, позиции,
закладки, поиск/навигация, PDF highlight/note/edit/save/reopen с immutable DAG
версий и сохранением обоих конфликтующих PDF. Рабочие файлы остаются обычными файлами.

Android — самостоятельный продуктовый APK на общей .NET/Avalonia/SQLite логике:
SAF, локальные загрузки/полный офлайн-просмотр/документы, lifecycle/background,
адаптивная E.1 оболочка, back/IME/insets/TalkBack на настоящем runtime.

media.devices: mDNS/direct invitation, TLS1.3/mTLS/SPKI, двухстороннее подтверждение
и направленные grants, отзыв доступа; browse/selected copy/Range LAN playback
готовых файлов, remote jobs и durable receipts; causal sync progress/documents/
portable settings/sites, конфликты, snapshot/bootstrap, holes/ACK и reconnect.
Постоянного отдельного сервера нет. QR/полное mhpair1 приглашение вместо bearer/SAS.
Private identity — CNG/SecretService/AndroidKeystore по платформе, без plaintext fallback.

Нет demo-данных в runtime. QA fixtures живут отдельно. Нет встроенного браузера.
Новые API необязательны для старых расширений; общие desktop-функции сохраняются.
Публичный стабильный выпуск/магазин/F-Droid review остаются release-gates этапа11;
alpha APK и воспроизводимый рецепт сборки входят в данный блок.
