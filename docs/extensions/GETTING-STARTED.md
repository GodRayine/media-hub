# Создать расширение

Нужны имеющиеся project-local .NET10 SDK и Python. Сначала соберите основу
из [README](README.md). Пример ниже создаёт новый боковой раздел без правок
`MediaHub.Desktop`, renderer или registry.

```powershell
python scripts/new_extension.py --id example.notes --name Заметки
python scripts/build_foundation.py
pwsh -File scripts/run_foundation.ps1
```

После перезапуска появится «Заметки». Генератор создаёт каталог
`src/Extensions/example.notes`, `.csproj`, `manifest.json`, `Extension.cs` и
добавляет проект в `MediaHub.slnx`. Существующий каталог не перезаписывает.
Сборщик автоматически включает manifest из `src/Extensions/*/manifest.json`
в явный локальный доверенный каталог сборки. Это developer workflow для своего
кода, не установка неизвестной скачанной DLL.

Для функции внутри «Видео»:

```powershell
python scripts/new_extension.py --id example.video-notes --name Заметки --parent media.video:section
python scripts/build_foundation.py
```

Этот вариант добавляет внутренний пункт, не боковой раздел, и зависимость от
`media.video`. Когда «Видео» отключено, функция не публикует страницы и меню.

## Минимальный код раздела

```csharp
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;

namespace Example.Notes;

public sealed class Extension : IExtension {
    public void Register(IExtensionRegistrar r) {
        r.AddSection(new("example.notes:section", "Заметки", "books", 50));
        r.AddPage(new("example.notes:home", "example.notes:section", "Заметки",
            context => Column(
                Text("Заметки", "h1"),
                Text("Мой подключаемый раздел", "muted"),
                Button("Проверить действие",
                    () => context.Notify("Действие выполнено")))));
        r.AddNavigation(new("example.notes:navigation", "example.notes:section",
            "example.notes:home", "Все заметки", 10));
    }
}
```

В `manifest.json` entryType должен соответствовать namespace/class:

```json
{
  "id": "example.notes",
  "name": "Заметки",
  "version": "2026.4.9.6",
  "apiMajor": 1,
  "minApiMinor": 0,
  "assembly": "MediaHub.Extensions.ExampleNotes.dll",
  "entryType": "Example.Notes.Extension",
  "dependencies": [],
  "platforms": ["windows", "linux"],
  "license": "GPL-3.0-only",
  "trust": "trusted-dotnet"
}
```

Генератор использует `GeneratedExtension.Extension`; меняя namespace вручную,
обновляйте entryType. DLL name равен имени проекта. Новое расширение ссылается
только на `MediaHub.Extensibility`; Avalonia типы ему не нужны. Не копируйте
в пакет другую версию host contract assembly: загрузчик использует общую
identity `IExtension` хоста.

## Добавить функцию к существующему объекту

Для команды просмотра используется slot `video.playback`, для организации
`video.organization`, для чтения `documents.read`. Например:

```csharp
registrar.AddAction(new(
    "example.notes:annotate",
    "video.organization",
    "Добавить заметку",
    (context, arguments) => context.ShowDialog("Заметка",
        Column(Text(arguments.GetValueOrDefault("title", "Видео")),
               Button("Закрыть", context.CloseDialog)))));
```

Действие появится там, где другая функция разместила `V.Actions(...)` с этим
slot. Имя действия принадлежит вашему namespace; slot обозначает место
интеграции. Не создавайте новый боковой раздел для каждой команды.

## Проверка

Проверьте регистрацию, состояние без зависимостей, отключение функции/родителя,
возврат к рабочему экрану, клавиатуру и ошибки. Для общего набора:

```powershell
python scripts/test_foundation.py
```

Runner создаёт отдельный `sample.notes` под `dev-tools`, компилирует его и
загружает рядом с семью штатными DLL в тестовом реестре. Пример не попадает
в основной каталог приложения. Временный каталог удаляется только после
выхода CLR: Windows удерживает загруженные DLL до реальной выгрузки.

Для отдельного эксперимента без изменения решения:

```powershell
python scripts/new_extension.py --id example.experiment --name Эксперимент --output dev-tools/extension-experiment
```

Этот каталог можно собрать вручную; основной packager включает только проекты
в `src/Extensions`. Добавление пользовательского раздела в приложение требует
перезапуска; горячая установка/обновление в этой версии не реализована.
