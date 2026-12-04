# Пакеты, права и восстановление

Реализация: [manifest](../../src/MediaHub.Hosting/PackageManifest.cs),
[архив](../../src/MediaHub.Hosting/PackageArchive.cs),
[store](../../src/MediaHub.Hosting/ExtensionPackageStore.cs),
[loader](../../src/MediaHub.Hosting/TrustedExtensionLoader.cs).
Последовательная инструкция — [GUIDE](GUIDE.md). Мобильная установка WIP.

## Формат1

ZIP `.mhfeature` для trusted-feature/portable-feature, `.mhsource` для source.
Обязательны manifest.json, LICENSE, files.sha256.json и entry DLL либо main.js.
Inventory — JSON `"относительный/путь": "SHA256"`; он точно покрывает все файлы,
включая manifest/LICENSE, кроме самого inventory. SHA всего ZIP идентифицирует
также inventory. Publisher самодекларируемый; SHA не цифровая подпись автора.

До исполнения проверяются duplicate/unknown JSON fields, ID/name/version/license,
UI/service API, platform, dependency bounds, declared permissions, пути и все SHA.
Entry C# должен быть managed PE; правильность public IExtension/entryType
проверяется при согласованной активации. Inspect не вызывает package constructor.

Лимиты:64МиБ ZIP,256МиБ expanded,4096 entries,100:1 ratio, файл≤64МиБ;
manifest64КиБ, inventory1МиБ, main.js256КиБ. Имена относительные, Unicode NFC,
≤240 символов/100 на сегмент. Запрещены traversal, absolute/UNC/drive пути,
backslash, Windows reserved names, control chars, trailing dot/space, links,
reparse и case-insensitive duplicates. Script не включает DLL/EXE/native/shell.
Assets: объявленные PNG/JPEG≤2МиБ,≤16Мп и16384 на сторону.

Не включайте общие contract DLL, Hosting/Infrastructure/Desktop DLL/EXE хоста.
Contract identity предоставляет общий ALC. Private dependencies C# модуля входят
в full inventory и сопровождаются лицензиями.

## Исполнение и согласие

| Kind | Доступ |
|---|---|
| trusted-feature | Полные права процесса после доверия exact digest; ALC только разделяет загрузку версий |
| source | Jint/JSON child invocation, host HTTPS broker, согласованные точные домены |
| portable-feature | Validated inert view, private state, ограниченные эффекты после click |

Manifest запрашивает, consent выдаёт выбранные host grants/domains. Consent
привязан к digest; новые байты и новые права не наследуют доверие автоматически.
Каждый typed вызов проверяет generation/scope. Изменение доступа останавливает
модуль до перезапуска, source сеть отменяется. C# вне брокеров остаётся fully trusted.

Child script не открывает профиль, не получает CLR objects/delegates, network
или filesystem globals. Engine budgets и parent deadline/heap limit защищают
оболочку при зависании/сбое; это не OS sandbox и не независимый security аудит.

## Установка и запуск

1. Preview проверяет ZIP и показывает exact digest, type, author claim и права.
2. Install повторно проверяет файл и распаковывает в own GUID staging. Изменённый
   digest требует нового согласия; staging не исполняется.
3. Файлы перемещаются в immutable `profile/packages/versions/<id>/<digest>`.
4. При обновлении lifecycle останавливается, private config получает checkpoint;
   selected/previous index заменяется атомарно. Ошибка до switch оставляет старый
   индекс. Хост возвращает старое поколение, если оно корректно остановилось.
5. Полный перезапуск. До него новая DLL не загружается.
6. Boot проверяет full directory inventory, compatibility/consent и private
   restore; только затем Register/Start. Отключённый пакет не исполняется.
7. Boot journal очищается после завершения запуска. Незавершённый/ошибочный
   запуск готовит previous либо отключает пакет. Другие разделы не удаляются.

Store имеет эксклюзивный lease. CLI изменение требует закрытого профиля.
Недостающая/отключённая/циклическая dependency не активирует потребителя; version
bounds проверяются до его исполнения. Неудачный код не объявляется healthy.

Private checkpoint — JSON только settings владельца,≤4МиБ/256 ключей; каждый
value проходит прежний JSON/key validator. Restore — одна SQLite transaction,
завершается до Start, повтор после прерывания идемпотентен. Rollback возвращает
предыдущую версию/consent/state после перезапуска. Общие документы, Media,
позиции/задания и host migrations этим механизмом не откатываются.

## Удаление и хранение

«Убрать» исключает модуль из active index, останавливает его и сохраняет личные
данные/копии. Они не исполняются без нового explicit install/consent. До8 version
directories одного ID. Старые копии не являются отдельной установкой.

Для очистки закройте приложение, сохраните index.json и нужные state snapshots,
сопоставьте selected/previous digests с каталогами. Удалять можно только
unreferenced digest-directory внутри packages/versions/ID; не следуйте ссылкам
и не трогайте selected/previous, state, профиль или Media/Documents. При сомнении
сохраните архив. Не удаляйте весь профиль ради переустановки.

Flat UI API C# отдельно от wire source1.0/portable1.1 и service1.11. Адаптеры
script регистрации требуют UI1.15. Calendar version bounds — .NET Version,
не SemVer ranges. Android arbitrary DLL не поддерживаются.
Bundled build catalog сохраняется для встроенного кода, не заменяет installer.
История: [прежний срез](history/PACKAGES-before-stage10.md).
