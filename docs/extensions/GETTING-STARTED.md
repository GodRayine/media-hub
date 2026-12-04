# Короткий старт

Подробности: [GUIDE](GUIDE.md). Нужны SDK, Python3.11+ и .NET10 SDK для C#.
Из распакованного SDK:

```powershell
python mediahub_extension.py new --kind feature --id org.author.notes --name "Мои заметки" --output C:/work/my-notes --sdk C:/work/MediaHub-SDK --version 2026.4.10.1
dotnet build C:/work/my-notes/MediaHub.Extension.OrgAuthorNotes.csproj -c Release
python mediahub_extension.py pack --project C:/work/my-notes --output C:/work/my-notes.mhfeature --include-source
python mediahub_extension.py inspect --app C:/apps/MediaHub --package C:/work/my-notes.mhfeature --report C:/work/inspect.json
```

Установите через Модули → Установить из файла, проверьте тип/SHA/разрешения и
полностью перезапустите программу. Сохраните заметку и проверьте её после открытия.
Генератор, pack и inspect сами не устанавливают код в повседневный профиль.

Без C# компиляции:

```powershell
python mediahub_extension.py new --kind portable --id org.author.quick-notes --name "Быстрые заметки" --output C:/work/quick-notes
python mediahub_extension.py pack --project C:/work/quick-notes --output C:/work/quick-notes.mhfeature
python mediahub_extension.py new --kind source --id org.author.archive --name "Открытый архив" --output C:/work/archive
python mediahub_extension.py pack --project C:/work/archive --output C:/work/archive.mhsource
```

Source шаблон — необязательный адаптер Internet Archive; portable — заметка с
draft/save/cancel. Для feature/portable внутри Видео добавьте
`--parent media.video:section`. Папка должна быть новой; основной хост не меняется.

Разработчица Media Hub экспортирует SDK из готовой сборки:

```powershell
python tools/extension-sdk/mediahub_extension.py export-sdk --app src/MediaHub.Desktop/bin/Debug/net10.0 --output artifacts/MediaHub-SDK
```

Это подготовка SDK, не новый общий CI или доказательство всех платформ.
