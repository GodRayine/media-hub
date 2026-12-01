# Extension UI API 1.2

Источник истины: [Contracts.cs](../../src/MediaHub.Extensibility/Contracts.cs),
[ViewNode.cs](../../src/MediaHub.Extensibility/ViewNode.cs). Это начальная API1
для доверенных .NET расширений. Она не является стабильным публичным SDK релиза.
Breaking changes требуют нового major; версия приложения считается отдельно.

## Точки регистрации

| Вызов | Назначение |
| --- | --- |
| `AddSection` | Раздел в боковой панели: id/title/icon/order |
| `AddNavigation` | Пункт внутри раздела, ведущий на pageId |
| `AddPage` | Фабрика представления внутри раздела |
| `AddAction` | Функция в именованном slot, проверка доступности и обработчик |

Все contribution IDs имеют вид `<manifest.id>:<local-name>` и уникальны внутри
пакета. Чужой namespace и повтор ID отклоняются. Ссылка на раздел/страницу другого
пакета требует его ID в dependencies. Зависимости задаются ID, без version ranges
в текущей версии. Нет точного dependency-version resolver; это следующий слой.

Регистрация идёт в staging builder. Если Register или проверка регистрации
завершились исключением, вкладки и действия этого пакета не появляются частично.
Register должен быть чистым: не запускать потоки, сеть, native sessions, не писать
пользовательские файлы. Транзакционность реестра не отменяет внешние side effects
плохого доверенного кода. Constructor также должен быть лёгким.

## Зависимости и выключение

Пакет активен, когда requestedEnabled=true и все его зависимости активны.
Отсутствующие/выключенные/cyclic зависимости оставляют пакет неактивным с причиной;
цикл не приводит к бесконечной рекурсии. Порядок строк catalog не важен.
Страницы без активного раздела и навигация без существующей страницы не публикуются.
Home раздела выбирается по первому внутреннему пункту, затем по первой странице.

Отключение меняет реестр и навигацию, закрывает внутренний диалог и пересобирает
экран. Оно сохраняет самостоятельный выбор dependent modules. Настройки лежат
в `profile/extensions.json` рядом со сборкой, записываются через temp+replace.
Повреждённый файл не перезаписывается молча. Это portable профиль текущей основы,
не синхронизируемые настройки конечного приложения.

## Представления и контекст

`ViewNode` содержит ограниченные виды: Column/Row/Grid/Frame/Text/Image/Button,
Input/Select/Check/Progress/Rule/ActionSlot/Slider. Native renderer создаёт Avalonia
controls с общими tokens. Module не возвращает XAML/HTML или `Control`.
Код DLL использует delegates: это **не** сериализуемый untrusted JSON view protocol.

Text roles: body, muted, small, h1, h2, reading, error, status. Button styles: primary,
secondary, flat, active. Image в этом срезе использует ключ общей локальной
демонстрационной картинки; свободные пути через ViewNode не поддерживаются.
Per-module asset catalogs и полноценные typed media refs ещё предстоят.

IExtensionContext:

- Compact/Search/Arguments: состояние текущего представления.
- Navigate: открыть зарегистрированную страницу, args копируются оболочкой.
- Refresh: пересобрать текущую страницу из состояния расширения.
- ShowDialog/CloseDialog: слой внутри основного окна, initial focus/Tab/Escape.
- Notify: краткий результат действия.

Context после отключения владельца отказывается выполнять команды. В текущих
примерах arguments содержат демонстрационные metadata strings. Это не разрешение
на filesystem/peer access и не окончательный domain contract. Реальные файлы
должны проходить через opaque references и typed сервисы с проверками.

Колбэки UI вызываются на dispatcher. Не блокируйте их IO/декодированием/hashing.
Async use cases, cancellation/quotas, scoped service ports и события ядра пока
не введены в этот UI API. Для подключения настоящих движков сначала добавляется
их lifecycle и typed port, а не Task.Run с бесконтрольным доступом из кнопки.

## Lifecycle и ошибки

В этой версии есть Register и необязательный IDisposable при завершении хоста.
Включение/отключение управляет contributions; не обещает немедленную выгрузку DLL
и не является Stop для произвольного фонового потока. До появления hosted
capability lifecycle расширения этой базы не должны создавать долгоживущую работу.
Для обновления пакета полностью закрыть приложение, собрать/заменить и запустить.

Ошибки чтения catalog/manifest/загрузки/регистрации записываются в менеджер;
остальные пакеты могут работать. Обычная ошибка Build страницы показывает её
в рабочей области. UI action обёрнут в обработку исключений. Это не изоляция от
native crash или кода, который запускает собственные необработанные потоки.

Фоновые движки, Subscribe/Dispose scopes, безопасная отмена и тестируемое
остановление при disable относятся к следующему инкременту основы.


Application service ports/lifecycle спецификация отдельна от этого API:
[PORTS](../architecture/PORTS.md). Она ещё не доступна через текущий Context.
Portable JSON protocol и reference validator: [PORTABLE-UI](../architecture/PORTABLE-UI.md).
Resize/textscale semantics и compact internal menus принадлежат host renderer;
доверенный модуль задаёт semantic role, не raw Avalonia controls.


## Стиль и текстовые роли API1.1

Обязательное [руководство оформления](../design/STYLE-GUIDE.md).
Новые display/title/label/metric и canonical role names требуют minApiMinor1.
body/h1/h2/muted/small/reading/error/status API1.0 продолжают работать.
Шрифт/размер/lineHeight/цвет задаются host tokens, не DLL.


## Встроенный единый video пакет —alpha2026.4.9.10
media.video содержит внутренние Library/Playback/Organization/Sites/DownloadsFeature
классы. Это не пять загружаемых расширений. Все contribution IDs начинаются с
media.video:, например media.video:downloads.plan. Одна регистрация сохраняет
атомарность builder; UI контекст имеет OwnerId media.video. Сторонний пакет
может регистрировать собственные функции по общему API, namespace/dependencies
проверяются без исключений для встроенного Video. Текущий состав — в README.


## Scoped context и lifecycle —1.2

Новый код может использовать IScopedExtensionContext.Scope: IManagedCapabilityScope
с Generation, Stopping, State, Own и RunAsync. minApiMinor2 гарантирует этот контекст.
State изолирован именем расширения и хранит JSON в SQLite. Нет общего service locator,
OS paths или произвольного доступа к host settings. Максимум128 задач и128 ресурсов
в scope,256 операций в очереди профиля и64KiB на значение settings.

IFeatureLifecycle реализуется опционально на entry type. Register остаётся чистым;
StartAsync вызывается в worker thread топологически, StopAsync — в обратном порядке.
Scope.RunAsync учитывает работу для отмены/drain, Own освобождает ресурсы в обратном
порядке после drain. Обработчики UI контекста пересылаются в dispatcher и проверяют
поколение до и после постановки. Arguments/Search — снимок запроса.
Не сохранять старый контекст после Stop. После timeout/failure Stop повторное
включение запрещено до перезапуска процесса; принудительная выгрузка не обещается.
Старые синхронные расширения без lifecycle получают управляемый scope автоматически.
Более подробная семантика и пример — в STAGE3-FOUNDATION.
