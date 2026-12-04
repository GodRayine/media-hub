# Доверие, привязка и обновления — решение этапа 2

## Реализация расширений для ПК —04.12.2026

Текущие пакеты и ограничения описаны в [PACKAGES](../extensions/PACKAGES.md).
.NET требует доверия точному SHA и сохраняет полные права процесса. Source и
portable JS исполняются в owned child process: Jint без CLR/host callbacks,
hard deadline/managed heap; обмен только ограниченным JSON. Это уменьшает
последствия зависания/ошибки движка, но не является отдельной учётной записью
или OS sandbox. Portable1.1 поддерживает private state и notify/openExternal,
а не все typed services из раннего проекта. Source использует только HTTPS GET,
точные выбранные домены, проверенные DNS/actual IP/redirect, без proxy/cookies.
Индекс, согласия и immutable store принадлежат локальному пользователю. SHA
идентифицирует пакет; он не доказывает личность автора и не защищает от
злоумышленника с правом переписать сам хост и весь профиль этого пользователя.
Peer-приёмка ПК: [этап9.PC](STAGE9-DESKTOP-COMPLETION.md). Телефоны WIP.

Версия протокола 1.0, 30.11.2026. Это спецификация реализации этапов 3/9/10,
не утверждение о криптографическом аудите или работающем peer в текущем макете.

## Границы доверия

| Участник | Доступ по умолчанию | Выдаваемые права | Граница |
| --- | --- | --- | --- |
| Встроенная функция | Только зарегистрированные UI contributions | Capability lease на конкретный сервис/объект | Общий процесс; ошибки изолируются, враждебный CLR-код не изолирован |
| Сторонний trusted .NET | После явной установки с предупреждением о полных правах процесса | Декларируемые права нужны для UX и брокера, но не ограничивают произвольный .NET | ALC обеспечивает identity/unload, не sandbox |
| Source script | Jint без CLR, сети и файловой системы | HTTPS к конкретным доменам, source-private cache | Ограниченный интерпретатор и проверяющий каждый вызов брокер |
| Portable feature | Инертное дерево UI и ограниченный Jint reducer | Host services из manifest, затем scope конкретной папки/документа | Никаких XAML, WebView-скриптов, reflection, P/Invoke или shell |
| Обнаруженное устройство | Только публичное имя/endpoint/версия | Ничего до привязки | mDNS не подтверждает личность |
| Привязанный peer | Только выданные этой стороной права | Browse/read выбранных roots, download control, отдельные sync datasets | mTLS identity + авторизация каждого запроса |

Запрос файлов никогда не принимает абсолютный путь. RootRef/FileRef разрешает
только storage broker; повторно проверяет grant, traversal, symlinks/reparse
points и fingerprint. SAF URI не преобразуется в desktop path. Изменение прав
отзывает leases, закрывает streams/connections и запрещает новые команды.
Уже завершённый commit не откатывается вслед за отзывом: возвращается receipt.

## Привязка v1: QR с pin и одноразовым секретом

Выбран стандартный TLS 1.3 с взаимной аутентификацией. Identity устройства —
ECDSA P-256 ключ и SHA-256 DER SubjectPublicKeyInfo. DeviceId — случайный UUID,
принимается только вместе с закреплённым SPKI; имя и адрес не являются identity.
Самоподписанный сертификат допустим только при проверке этого pin и владения
ключом во время TLS handshake. 0-RTT для команд отключён. Несовместимый TLS
завершает соединение; downgrade и HTTP fallback запрещены.

1. A по действию пользователя открывает **отдельный pairing listener** на 120 с,
   генерирует windowId, nonceA и 32 случайных байта secret через OS CSPRNG.
   QR/полное приглашение `mhpair1:` содержит UTF-8 JSON, base64url без padding:
   `{v:1, endpoint, deviceId, spkiSha256, windowId, nonceA, secret, expiresUtc}`.
   Endpoint — HTTPS IP/hostname+порт; размер приглашения ≤4 КиБ. Никаких логов
   секретов, URL history, clipboard sync или передачи через discovery.
2. B проверяет структуру, срок и LAN endpoint; пользователь подтверждает
   принадлежность приглашения своему устройству. B устанавливает TLS,
   **проверяет pin A до передачи secret**, предъявляет свой сертификат и
   доказывает владение private key через TLS. Pairing listener допускает
   неизвестный client certificate только на `/pair/v1/claim`, не на data API.
3. B отправляет windowId, nonceA, nonceB, secret, deviceIdB и желаемые grants.
   A сверяет срок/nonce/secret constant-time, связывает claim с обоими SPKI,
   сразу резервирует приглашение за этим claim. Другая identity не может
   переиспользовать его. Повтор того же claim возвращает тот же pending result.
   После 5 неуспешных попыток окно закрывается. Одновременно один pending claim.
4. Оба интерфейса показывают имя другого устройства и **направленные** grants.
   Пользователь подтверждает на обоих. `/pair/v1/confirm` доступен только тому
   client SPKI и server SPKI, которые связаны с claim. Срок pending — 120 с
   от claim и не продлевается повторами. Закрытие/отказ/истечение уничтожает secret.
5. Каждая сторона сохраняет свою trust запись атомарно после своего confirm и
   получения confirm другой стороны. Финальный status можно повторять с тем
   же claim и ключами; половинчатая запись имеет `pending-finalization`, не
   даёт data rights. Потерянный ответ восстанавливается status, не новым trust.
   Секрет одноразовый, затем удаляется. Data listener принимает только pinned
   trusted peers с завершённой записью; **никакого общего bearer token**.

Audit transcript — SHA-256 canonical JSON (порядок полей определён wire profile):
`protocol, windowId, claimId, deviceIdA, spkiA, deviceIdB, spkiB, nonceA, nonceB,
expiresUtc, grantsAtoB, grantsBtoA`. Secret не включается. Transcript — журнал
связи решений с TLS identities, не самостоятельно изобретённая криптоподпись.
QR считается доверенным внешним каналом; подмена самого QR вне доверенной
поверхности не решается TLS. Привязка без такого канала не поддерживается v1.

Ручной fallback — вставить **полное** приглашение. Шестизначный код/SAS без
аудированного PAKE исключён; прежний демонстрационный код из HTML не спецификация.
Утрата private key требует новой привязки. Обновление сертификата с тем же SPKI
допускается после проверки срока; смена SPKI только через новую привязку.
Revoke записывается durable, закрывает соединения/Range streams; удалённые
локальные копии не стираются. Чужое устройство нельзя дистанционно разжаловать
в доверии всех остальных peers: доверие локально каждой стороне.

## Хранение секретов и резервные копии

| Платформа | Identity key | Прочие секреты | Недоступность |
| --- | --- | --- | --- |
| Windows 11 | CNG non-exportable user key, certificate ref | DPAPI CurrentUser blob, ACL текущего пользователя | Pairing/credentials недоступны; plaintext fallback запрещён |
| Linux Debian 13 | Secret Service, private key как защищённый secret | Secret Service item reference | Заблокированный/отсутствующий keyring: локальная работа, соединение только в текущем сеансе после повторной привязки; persistent trust не обещается |
| Android | Android Keystore EC key, native TLS adapter | AES-GCM key в Keystore, ciphertext в app-private storage | Ошибка/смена lockscreen/invalidation → новая привязка; не сохранять private key рядом с DB |

Android требует адаптера TLS, умеющего использовать non-exportable key:
общий .NET SslStream не считается автоматически таким адаптером. Hardware-backed
Keystore используется при наличии, отсутствие StrongBox не запрещает локальную
работу. Владелец скомпрометированного процесса способен использовать его права;
защита ключа не делает процесс безопасным.

В SQLite только credentialRef, public keys/pins, grants и ревокации. Не включать
секреты в crash logs, sync, экспорт UI state или автоматические backups. Backup
содержит схему/данные/assets+hashes, без trust credentials; восстановление требует
новых leases и при отсутствии ключа новой привязки. Logs редактируют URI query,
cookies, authorization и реальные пути. Опциональный debug export требует preview.

## Source/browser/reader

HTTPS grants перечисляют точные ASCII IDNA hosts; wildcard по умолчанию нет.
Проверяются каждый redirect, DNS resolution и фактический адрес соединения.
Loopback, private/link-local, multicast и metadata endpoints недоступны source
script. Для LAN существует отдельный peer broker. Cookies/cache раздельны по
source и browser profile. Никаких общих cookies с reader. TLS ошибки нельзя
игнорировать из модуля. HTTP body ≤16 МиБ, request timeout ≤30 с, redirects ≤5,
параллелизм ≤4/source; отмена прерывает транспорт, parser имеет собственный бюджет.

Jint reducer: ≤100 тыс. statements, 200 мс CPU-budget, recursion64, memory32 МиБ,
state ≤64 КиБ. Source parse: ≤1 млн statements/2 с/32 МиБ/recursion64.
Host callback не обходится Jint timeout: I/O выполняется брокером с отдельной
отменой/квотой, результат возвращается отдельным событием, без CLR объектов.
Достижение лимита → typed failure и остановка операции, не падение оболочки.

Book HTML проходит allowlist sanitization, без active content/внешней сети.
External links требуют пользовательского действия. Скачивание в site WebView
лишь создаёт candidate; запись файла только через подтверждённый download plan.

## Установка и обновление

Пакеты не устанавливаются автоматически из сети/с peer. Manifest/API/platform/
license, полный список файлов и SHA-256 проверяются **до исполнения**. Архив
≤64 МиБ compressed/256 МиБ expanded/4096 entries, ratio≤100; без absolute paths,
`..`, symlink, reparse и duplicate case-folded paths. Native feature остаётся
полностью доверенным кодом; это явно видно до установки. Подпись обозначает
publisher, не sandbox. Неподписанный локальный пакет требует явного доверия
его точному digest; изменение digest не наследует это согласие.

Порядок: download → verify → preview новых прав → stage → stop dependents в
обратном dependency order → checkpoint → atomic active-version switch → start
в прямом order → health-check. Ошибка до switch оставляет старое; после switch
rollback версии+private config. Нельзя откатить изменённую shared DB: модуль
не имеет своего SQL доступа, host migrations отдельно перед обновлением хоста.
Не остановившийся native worker → restart-required, новая DLL в текущий процесс
не загружается. Источник обновлений HTTPS, стабильный/alpha каналы раздельны;
подписи/проверка clean install — release gates этапов 6/10/11.

## Проверяемые угрозы реализации

Replay/expired invitation/wrong pin/unknown client/data-before-finalization;
DNS rebinding/redirect SSRF; stale plan/source replaced/SAF revoke; duplicate
command after timeout; zip-slip/decompression quota; privilege escalation on
upgrade; restore epoch reuse; dropped tombstone; conflicting PDF overwrite.
Contract tests проверяют локальные policies, не заменяют end-to-end TLS audit.

Основания: [SslStream](https://learn.microsoft.com/en-us/dotnet/api/system.net.security.sslstream),
[DPAPI](https://learn.microsoft.com/en-us/dotnet/standard/security/how-to-use-data-protection),
[Android Keystore](https://developer.android.com/privacy-and-security/keystore),
[Secret Service](https://specifications.freedesktop.org/secret-service-spec/latest/),
[TLS 1.3](https://www.rfc-editor.org/rfc/rfc8446).
