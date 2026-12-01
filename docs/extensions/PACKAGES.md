# Пакеты, доверие и совместимость

## Текущий формат локальной сборки

```text
extensions/
  catalog.json
  media.video/
    manifest.json
    MediaHub.Extensions.Video.dll
    MediaHub.Extensions.Video.deps.json
```

Catalog явно перечисляет directory, SHA256 manifest и основной assembly. Папки
не сканируются с автоматическим запуском произвольных DLL. Metadata ограничены
256KiB. Абсолютные пути, выход из package root и ссылки/reparse link с LinkTarget
отклоняются. Проверяются API major/minor, платформа, metadata и hash до entry code.

Catalog генерируется из нашего исходного решения, и сам является локальной
границей доверия. SHA256 обнаруживает рассогласование/повреждение, **не доказывает
авторство**. Тот, кто может заменить catalog, может разрешить другую DLL.
Это не подписанный магазин, не installer, не trust prompt и не sandbox.
Внешние зависимости не имеют полного file inventory в текущем формате;
подписанная поставка/проверка всего дерева и version ranges ещё не сделаны.

## Доверенный .NET код

Loader создаёт collectible AssemblyLoadContext и использует
AssemblyDependencyResolver. `MediaHub.Extensibility` всегда берётся из host
context, чтобы `IExtension` сохранял одну type identity. Каждая DLL регистрируется
только через интерфейс общего API.

Доверенный .NET код работает с правами процесса. Ни ALC, ни ограниченный UI DTO
не ограничивают P/Invoke, filesystem или сеть самого кода. Пользовательские
разрешения должны выражаться в typed host ports, но не представляться как защита
от вредоносной trusted DLL. Для недоверенных источников предусмотрен отдельный
Jint/JSON путь без CLR, не реализованный этим загрузчиком.

Unload инициируется при завершении loader; фактическая выгрузка зависит от
освобождения всех ссылок/native resources. Отключение в менеджере не обновляет
файл DLL на диске. Обновлять пакеты в этом срезе нужно после закрытия процесса.

Основание: [официальный .NET plugin tutorial](https://learn.microsoft.com/en-us/dotnet/core/tutorials/creating-app-with-plugin-support),
[ограничения unloadability](https://learn.microsoft.com/en-us/dotnet/standard/assembly/unloadability).

## Платформы

Включены manifest platforms windows/linux; фактически этот native UI срез
запускался на Windows. Linux запуск и native packaging ещё предстоят.
Android не объявлен поддержанным DLL loader. Для него потребуются статическая
composition встроенных features и/или переносимый host API с отдельной проверкой
AOT/trimming и политики пакетов. Общие ID и отсутствие Avalonia types в Contracts
готовят границу, но сами не доказывают переносимость.

## Следующая поставка

До установки сторонних `.mhfeature` нужны: архивные лимиты/zip-slip, license/API/
platform compatibility, доверие и права до исполнения, staged activation,
остановка scoped work, dependency versions, rollback и миграции. `.mhsource`
остается отдельным restricted source-provider форматом. Сайты выбираются
внутри SitesFeature единого media.video, провайдеры подключаются через source runtime.

Не копируйте скачанный пакет в catalog с обещанием «безопасной изоляции».
Текущий developer workflow предназначен для кода, которому доверяет разработчица.
