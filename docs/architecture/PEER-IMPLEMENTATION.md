# Реализация peer backend — этап9 в работе

## Обновление04.12 · alpha43 · gate9 открыт

Дополнение после native98: локальная Android43 работа на16КБ принята в A01,
но devices UI сообщает key unavailable.44 заменяет CLR `as IPrivateKey` на
JNI checked cast для provider handle и certificate и сохраняет fault code без
секретов. Это пока гипотеза исправления/compile-only, не квалификация Keystore.
Основание API: [JavaCast .NET Android](https://learn.microsoft.com/en-us/dotnet/api/android.runtime.extensions.javacast?view=net-android-35.0).

PeerNode объединяет protected identity, отдельные TLS endpoints, trust leases,
pairing recovery и PeerSyncWorker. Неизвестный key принимается pairing adapter
только в явном120с окне; вне окна остаётся status/final для уже связанного key.
Случайные AES-GCM opaque cursors связаны с peer/pin/version/dataset/generation,
ключ только в памяти; restart требует resync. Snapshot manifest отдельной
страницей, затем frozen operations; receiving staging проверяется целиком,
current write lease проверяется в той же transaction рабочего merge.

PeerFiles отдаёт только записи из явно разрешённых host Media/Documents roots,
без абсолютных путей. HTTP single-byte-range/strong ETag/If-Range, streaming
по1МиБ с idle30с, активная lease отменяет TLS. PeerCopy хранит partial вне
медиатеки, привязывает к peer/pin/root/hash, fsync+полный SHA перед публикацией;
последний rename сериализован с revocation. PDF asset прикрепляется только
к известной совпадающей immutable revision после metadata sync.

Remote prepare/plan привязаны к peer/pin/grant version. Job intent и receipt
пишутся одним download-state transaction с актуальной durable authorization;
UUID/digest/kind conflict не выполняет действие. Wire bytes — decimal strings,
очередь не раскрывает target path/URL. Проверка96 использует собственный metadata
handler, не подтверждает настоящую внешнюю загрузку/Android service.

N02/windows-node95 и96 PASS: real Windows CNG/TLS loopback, frozen snapshot,
peer/cursor/tamper/current write-lease deny, scoped roots/jobs, actual Range,
copy interrupt/resume с4МиБ/SHA и active stream revoke;96 дополнительно real
receiver durable enqueue/control receipts, altered-intent deny и stale durable
grant rollback.48МиБ own random transport fixture НЕ является декодированным видео.

mDNS `_mediahub._tcp.local` реализован (bounded parser/cache/TTL, не чаще1ответа/с,
без ключей/secret/deviceId), но ещё не проверен на LAN. IPeerWorkspace/service1.10,
IPeerContext/UI1.14, ScopedPeers и devices pages подключены к обоим hosts. Native
VLC input читает authenticated seekable Range stream; потеря сети не должна
отмечать просмотр завершённым. Это пока compile-only, native проверка впереди.
Android foreground auto-sync и25с JobScheduler units/15мин OS-deferred periodic
задание, multicast visibility lock и remote-download scheduler hook также пока
только собираются. Новых NuGet/native dependencies нет.

Открыто: native Windows/Android UI и usability новых forms, actual platform TLS
на Android/Linux, LAN/mDNS, фон/16КБ/TalkBack, N01/N03/N04/N05/N06. Четыре
post-stage UX-итерации не начаты. Исторический текст ниже описывает прежний срез.

Общий слой `PeerTrust`, `PeerPairing`, `PeerPairingClient`, `PeerHttp`,
`PeerDataApi`, `PeerTlsTransport` реализует отдельный pairing handler и scoped
data API info/changes. До finalization нет data rights. Финальный статус можно
повторить с тем же client SPKI/claim после потери ответа. Transcript пересчитывается
по итоговым направленным grants; секрет в него и SQLite не включается.

Открытие окна привязки —120с,32 random secret bytes,5 неверных попыток закрывают
окно; claim резервируется за TLS key/nonce/предложенными правами. Изменённый
повтор не получает новую привязку. Local/remote confirmations независимы.
Trust привязана к собственной identity SPKI, CAS защищает от потерянной записи.
Revocation/grant change durable, отменяет leases; запись sync дополнительно
проверяет trust version/grant в той же SQLite transaction. Сеансовая trust
находится только в TEMP SQLite table и не переживает процесс.

Windows: ECDSA P-256/CNG user key/ExportPolicy.None. Profile хранит public cert
и key ref; owner hash связывает ref с полным profile path. Копирование profile
в другое место не открывает старую identity. Linux: `/usr/bin/secret-tool`,
private PKCS8 только в Secret Service; stdin/stdout ограничены и не логируются,
plaintext файла нет. Недоступность может дать явно разрешённую host сеансовую
identity с предупреждением. Linux runtime ещё не квалифицирован.

Android: `src/MediaHub.Android` теперь рабочий Avalonia APK с документами, Video
и общей логикой импорта/очереди. Сетевой runtime к нему ещё не подключён.
`AndroidPeerIdentity` создаёт EC signing key в AndroidKeyStore; private encoding
не допускается. JSSE KeyManager передаёт native key handle в TLS, без PFX и
без предположения о поддержке Keystore в .NET SslStream. SSL sockets прерываются
close при cancellation. Проект собирается net10.0-android36.0/arm64; minimum
API29 выбран для штатного TLS1.3. Фактический телефон/16KiB runtime ещё не проверен.

Data API: TLS1.3 only, client certificate required, pinned SPKI, no session
resumption/renegotiation в desktop adapter. LAN client разрешает private/link-local
IP после DNS и соединяется с выбранным IP, pin проверяется до тела запроса.
Loopback допускается только internal QA constructor. HTTP1.1 один запрос на
соединение, headers≤16KiB/64, body≤1MiB, без chunked/pipelining/Expect;
JSON depth32/duplicate keys rejected. Deadline30с. Cursor случайный opaque,
peer/pin/dataset bound/30min; restart/stale token требует resync. Нельзя объявлять
staged snapshot wire endpoint готовым: пока подключены только info/changes.

N02-technical-tls-18 PASS: actual Windows CNG + TLS/HTTP loopback, wrong pin,
unknown certificate, pairing/data separation, replay reservation, обе confirmations,
transcript, lost reply/status, directed grant, real journal POST/GET/cursor,
revoke lease/new handshake, expiration/attempt cap, secret-free trust DB.
QA CNG keys удалены после сценария. Это не полный security audit.

Открыто: host lifecycle окна/listener и restart reconciliation, discovery/UI,
Linux/Android native qualification, wire snapshot/bootstrap, file Range/copy/
active-stream revocation, remote commands/receipts, автоматический sync worker
и фактическая PC↔phone приёмка. Windows backend не выдаётся за готовую стадию9.

Основания: [CNG parameters](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.cngkeycreationparameters),
[Secret Service](https://specifications.freedesktop.org/secret-service/latest/description.html),
[libsecret CLI](https://github.com/GNOME/libsecret/blob/main/tool/secret-tool.c),
[Android Keystore](https://developer.android.com/privacy-and-security/keystore),
[KeyGenParameterSpec](https://developer.android.com/reference/android/security/keystore/KeyGenParameterSpec).
