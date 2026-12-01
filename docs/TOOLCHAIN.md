> Актуальный комплект после возобновления — в разделе «Текущий комплект 29.11.2026» ниже. Старые записи об отсутствии workload/сети относятся к прежней сессии.

# Журнал среды разработки Media Hub

Рабочее имя проекта: Media Hub. Начат 2026-11-29.
Установка необходимых инструментов разрешена пользователем.
Все новые локальные инструменты размещаются в dev-tools; системные компоненты
должны иметь отдельную запись с версией, путём и способом удаления.

## Уже существовало до работы

| Компонент | Версия | Путь | Отношение к проекту |
|---|---|---|---|
| Python | 3.12, точная версия будет записана проверкой | C:\Users\nub99\AppData\Local\Programs\Python\Python312 | Не устанавливался проектом; не удалять при очистке проекта |
| .NET SDK | 10.0.401 | C:\Program Files\dotnet\sdk\10.0.401 | Не устанавливался проектом; C++-проекту не требуется |
| VLC / libVLC | 3.0.24 Vetinari | C:\Program Files\VideoLAN\VLC | Не устанавливался проектом; используется для проверки движка |
| Visual Studio Installer | ярлык найден, установка не подтверждена | Путь пока не установлен | Запуск через UI: app approval timed out; изменения не подтверждены |
| winget | запуск не удался | C:\Users\nub99\AppData\Local\Microsoft\WindowsApps\winget.exe | Ошибка: доступ к этому файлу из системы отсутствует |

## Практические проверки

libVLC вызван напрямую через C ABI. Сгенерировано локальное тестовое видео
YUV4MPEG2 64x64, 25 кадров. Декодированы 25 кадров, достигнуто Ended (6).
Готовность C++/Qt-интерфейса, GPU-вывода и субтитров этим не подтверждается.

## Планируемые компоненты

- MSVC x64 + Windows SDK: необходимы для Windows-сборки с Qt WebEngine.
- CMake и Ninja: локальная сборка в dev-tools.
- aqtinstall: локальное получение готового Qt SDK.
- Qt 6, модули Quick, Quick Controls и WebEngine: dev-tools/qt.
- libtorrent Rasterbar и SDK libVLC: отдельные зависимости прототипа.
- Android SDK/NDK и Kotlin/Gradle: после первой Windows-проверки.

Ни один пункт этого списка сам по себе не означает успешную установку.

## Удаление

Локальные инструменты можно удалить вместе с dev-tools после остановки
процессов сборки. Системные компоненты удаляются только официальным
установщиком и только если в журнале подтверждено, что их добавил проект.
Существующие Python, VLC, .NET и общие компоненты Visual Studio не удалять.

## Ход установки

Попытка установки cmake, ninja, aqtinstall через pip завершена с кодом 1. Вывод: validation/python-tools-install.log. Статус уточняется по результату.

### CMake 4.5.1
Распакован: C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\cmake-4.5.1-windows-x86_64
Проверка --version, код: 0.
Архив: C:\Users\nub99\Desktop\cmake-4.5.1-windows-x86_64.zip
SHA256 архива: BFE6EADB245DC8213E0D3FEEA316B520CB2AAE92F5667FFD76059BA6B05C430C
Источник: https://cmake.org/download/
Системный PATH не изменён. Удаление: удалить только указанный каталог CMake; архив — отдельно.
Контрольная сумма поставщика не получена: браузер заблокировал переход на файл SHA-256.

### Microsoft Visual Studio 2022 Build Tools — запуск установки
Bootstrapper: C:\Users\nub99\Desktop\vs_BuildTools.exe
Целевой путь: C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\msvc
Компоненты: Microsoft.VisualStudio.Workload.VCTools, includeRecommended.
Подпись Microsoft проверена. Снимок прежних системных компонентов: validation/system-components-before.json.
Установщик может размещать общие компоненты в Program Files (x86) и ProgramData; фактический результат будет записан после завершения.
Удаление при успешной установке: Visual Studio Installer, удалить только экземпляр с путём media-hub\dev-tools\msvc.

### CMake 4.5.1 — установлен
Путь: C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\cmake-4.5.1-windows-x86_64
Проверено: cmake --version вывела 4.5.1. Системный PATH не изменён.
Архив загрузки: C:\Users\nub99\Desktop\cmake-4.5.1-windows-x86_64.zip
Удаление: удалить только каталог указанной версии CMake, архив удалить отдельно.
### MSVC — попытка установки
Bootstrapper C:\Users\nub99\Desktop\vs_BuildTools.exe подписан Microsoft Corporation, подпись Valid.
Планируемый путь C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\msvc. Workload Microsoft.VisualStudio.Workload.VCTools, includeRecommended. Успех пока не подтверждён.

Проверенная копия установщика MSVC: C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\installers\vs_BuildTools.exe. Только у этой копии снята метка загрузки Zone.Identifier для запуска уже разрешённого пользователем официального установщика. Глобальные настройки Windows/SmartScreen не менялись. Оригинал остаётся на рабочем столе.

## Итог текущей попытки

- CMake 4.5.1 установлен локально, версия проверена.
- Qt Base 6.12.1 распакован в dev-tools/qt/6.12.1/msvc2022_64.
  SHA256: 7e96dac9569f350c4e328be9f4a53ed18175ebfeec3e997cdd16832582ceb71e
  совпала с опубликованной суммой поставщика.
- Для распаковки использован существующий 7-Zip 26.05 из Unity
  C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Data\Tools\7z.exe.
  Этот инструмент не установлен проектом, не удалять его при очистке.
- Microsoft Build Tools: последняя контролируемая попытка PID 39108 завершилась
  кодом 1602 (операция отменена). Успешная установка MSVC/SDK не подтверждена.
  Другие запуски bootstrapper PID 34584 и 31056 также не дали подтверждённой установки.
- Qt Declarative: загрузка не подтверждена; не включён в установленный SDK.
- Ninja, aqtinstall, libtorrent, SDK libVLC, Android SDK/NDK не установлены.
- Системный PATH не изменялся. Изменений глобальных настроек защиты не вносилось.
- Документированные локальные каталоги можно удалить после остановки процессов.
  Существующие Python, VLC, Unity, .NET удалять нельзя.
- Архивы, скачанные браузером, находятся на рабочем столе; их имена и пути
  приведены в installed-tools.json. Удаление этих загрузок — отдельно от SDK.

## Продолжение — переносимая среда
Полные архивы MinGW 15.1.0 и Qt Declarative 6.12.1 найдены среди временных загрузок на рабочем столе. Проверены по SHA256 поставщика, копии дополнительно проверены и распакованы.
MinGW: dev-tools/mingw; QML MSVC: dev-tools/qt/6.12.1/msvc2022_64.
Локальные копии архивов: dev-tools/downloads. Оригинальные временные файлы браузера не изменялись.
Удаление новых локальных инструментов: удалить эти каталоги после остановки процессов. Системный PATH не менялся.


## Итог после продолжения

- MinGW GCC 15.1.0: dev-tools/mingw, версия проверена, C++-сборка выполнена.
- Qt Declarative 6.12.1: dev-tools/qt/6.12.1/msvc2022_64, offscreen-проверка прошла.
- SQLite DLL 3.53.3 и WebView2 SDK 1.0.3179.45 переиспользованы из существующего
  NuGet-кэша. Не установлены проектом, при очистке не удалять.
- Сборки и тестовый профиль WebView2: build-native. Удалять только после
  завершения тестовых процессов. Пользовательский профиль Edge не используется.
- 2/2 CTest-проверки прошли. QML отдельно выполнил Qt.exit(37).
- Браузерные загрузки прекращены по просьбе пользователя. Дальнейшие загрузки
  только командной строкой в dev-tools/downloads.
- Запрос сетевого доступа отклонён политикой среды sandbox_approval: false.
- Перенос старых загрузок с рабочего стола: Access denied. Исходники не удалены.
  Дополнительно остались временные файлы в C:/Users/nub99/Desktop:
  Неподтверждено 69408.crdownload (MinGW, 129386456 байт),
  Неподтверждено 803287.crdownload (QML MSVC, 199640564 байт).
  Проверенные копии находятся в dev-tools/downloads.
- Qt MinGW / libtorrent / Android не считались установленными.

## Дополнительные пробы подготовки — 2026-11-29

Новых установок и загрузок в этом продолжении нет. Повторно использованы:

- Oracle JDK 27.0.1.1: C:/Program Files/Java/jdk-27.0.1.1.
  JNI-проба собрана локальным MinGW 15.1.0 и проверена JVM с -Xcheck:jni.
  Системные JAVA_HOME/PATH не менялись; устаревший JAVA_HOME не использовался.
  Этот JDK не выбран как Android build JDK. При очистке проекта не удалять.
- PyMuPDF/MuPDF 1.28.2 и pypdf из существующего Python 3.12.
  Проверены PDF annotation round-trip, independent readback, EPUB/FB2.
  Пробы не вносят Python в зависимости продукта. При очистке проекта
  пакеты не удалять; временные оригинальные документы удалены самой пробой.

Выходные бинарники JNI: build-jni/jni_probe.dll и Java .class, только
техническая проверка. Удаляются вместе с build-jni после остановки пробы.
Исходники/сценарии: probes/jni.cpp, probes/MediaHubJniProbe.java,
scripts/run_jni_probe.py, scripts/run_document_probe.py.
Повторная DNS-диагностика: validation/network-readiness.json, четыре ошибки
getaddrinfo 11001. Внешние загрузки по-прежнему не выполнены.

## Выбор C# и офлайн-проба — 2026-11-29

- Повторно использован .NET SDK 10.0.401 из C:/Program Files/dotnet;
  runtime пробы 10.0.12. Существующую системную установку не удалять.
- Повторно использован Microsoft.Data.Sqlite 10.0.12 из пользовательского
  .nuget/packages; новые пакеты не скачивались.
- Служебные CLI_HOME, APPDATA и NuGet HTTP cache только дочерних dotnet
  процессов направлены в media-hub/build-dotnet. Это не изменение
  пользовательских переменных среды, реестра или системного PATH.
- NuGet.Config пробы очищает packageSources: проверка работает из уже
  существующего кэша. Исходный Roaming/NuGet конфиг не читался и не менялся.
- Удаление созданных сборок: probes/dotnet/bin, probes/dotnet/obj и
  build-dotnet. Исходники/сценарий/validation отчёты сохранять.
- Старые проверки C++/JNI не воспроизводятся без удалённых инструментов;
  их результаты сохранены как история, это не новый стек продукта.

## C# WebView2 и попытка NuGet restore — 2026-11-29

Использован существующий Microsoft.Web.WebView2 1.0.3179.45 и установленный
WebView2 runtime 158.0.4370.45. Новая установка runtime не выполнялась.
Созданы только выходные bin/obj проб и профиль build-dotnet/csharp-webview-profile.
Удаление: после остановки собственной пробы удалить эти каталоги; исходники
и validation отчёты сохранить. System Edge/SDK/NuGet cache не удалять.

Набор кандидатов C# запрошен стандартным dotnet restore в build-dotnet/packages.
Результат NU1301; полного восстановления нет. Источник: официальный NuGet feed,
резервный read-only cache существующих пакетов. Пользовательские NuGet.Config
и переменные среды не менялись. Обход сети через браузер не выполнялся.

## Фактическое продолжение — 2026-11-29

Пользователь выполнил scripts/check_csharp_dependencies.py в обычном PowerShell:
restore PASS. Полный net10.0 graph (44 пакета): probes/dependencies/packages.lock.json.
Версии, пути, native assets и notices: validation/csharp-package-inventory.json
и docs/CSHARP-PACKAGES.md. Источник официальный NuGet + существующий readonly cache.
Удаление: только project-local build-dotnet/packages; shared global cache сохранить.

Предустановленный VLC 3.0.24 повторно использован для libVLC и генерации собственного
H264/AAC fixture, не установлен заново. Системный VLC не удалять. Generated outputs:
build-dotnet, probes/integration/bin/obj, probes/module-fixture/bin/obj и
probes/dependencies/bin/obj; удалять только после остановки собственных процессов.

Android SDK C:/Android/sdk (API35, platform-tools37.0.1) только переиспользован для
adb devices; устройств нет. Workload Android не установлен (NETSDK1147),
предложенную ручную установку пользователь отклонил. Новых Android установок нет.
Три прежних Desktop download отсутствуют; эта сессия их не удаляла.

### Project-local .NET SDK — 2026-11-29

Версия: 10.0.401. Путь: `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\dotnet`.
Источник: https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.401/dotnet-sdk-10.0.401-win-x64.zip. Статус: sha512-verified-local-install.
Удаление: Remove only media-hub/dev-tools/dotnet and its SDK archive after stopping project processes; shared SDK is untouched.

### Project-local .NET Android workload — 2026-11-29

Версия: 35.0.105, 36.1.2. Путь: `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\dotnet\packs\Microsoft.Android.Sdk.Windows`.
Источник: Official NuGet via local dotnet workload install android --skip-manifest-update. Статус: installed.
Удаление: Use dev-tools/dotnet/dotnet.exe workload uninstall android or remove project-local dev-tools/dotnet; never delete shared Program Files packs.

## Текущий комплект 29.11.2026 — после возобновления

Все новые установки принадлежат проекту. Global PATH, общий Program Files/dotnet и WSL не менялись.
Локальные downloads находятся в dev-tools/downloads; зависимости NuGet — в build-dotnet/packages.

| Инструмент | Проверенная версия/назначение | Путь | Источник | Удаление |
| --- | --- | --- | --- | --- |
| C# desktop dependency set | 46 resolved desktop packages; Jint4.18.1 / Acornima1.9.1 included | `C:\Users\nub99\Documents\pet-projects\media-hub\build-dotnet\packages` | https://api.nuget.org/v3/index.json plus preexisting readonly fallback cache | Remove only project-local build-dotnet/packages when no probe/build uses it; never remove shared global cache |
| Project-local .NET SDK | 10.0.401 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\dotnet` | https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.401/dotnet-sdk-10.0.401-win-x64.zip | Remove only media-hub/dev-tools/dotnet and its SDK archive after stopping project processes; shared SDK is untouched |
| Project-local .NET Android workload | 35.0.105, 36.1.2 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\dotnet\packs\Microsoft.Android.Sdk.Windows` | Official NuGet via local dotnet workload install android --skip-manifest-update | Use dev-tools/dotnet/dotnet.exe workload uninstall android or remove project-local dev-tools/dotnet; never delete shared Program Files packs |
| Project-local Android Emulator | 37.3.10 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\android-sdk\emulator` | Official Google SDK repository via sdkmanager | Remove only the indicated project-local directory and media-hub/dev-tools/android-avd after stopping emulator |
| Project-local Android 36 x86_64 image | API36 default x86_64, revision2, extension17 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\android-sdk\system-images\android-36\default\x86_64` | Official Google SDK repository via sdkmanager | Remove only the indicated project-local directory and media-hub/dev-tools/android-avd after stopping emulator |
| Project-local QEMU | QEMU emulator version 11.1.0 (v11.1.0-12130-ge470268ff4) | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\qemu` | https://qemu.weilnetz.de/w64/qemu-w64-setup-20260811.exe | Stop owned VM, then remove only this media-hub/dev-tools directory and its project download archives |
| Project-local Debian Linux VM | Debian 13 trixie cloud image, 2026-11-23, amd64 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\linux-vm` | https://cloud.debian.org/images/cloud/trixie/latest/debian-13-generic-amd64.qcow2 | Stop owned VM, then remove only this media-hub/dev-tools directory and its project download archives |
| Project-local Android SDK | API36; build-tools36.0.0; platform-tools36.0.0; cmdline-tools19.0 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\android-sdk` | Official .NET Android InstallAndroidDependencies target; versions verified in SDK package metadata | Remove only this media-hub/dev-tools directory and related project download archives after stopping probe processes |
| Project-local Microsoft JDK | Microsoft OpenJDK17.0.14+7-LTS | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\jdk` | Official .NET Android InstallAndroidDependencies target; version verified in dev-tools/jdk/release | Remove only this media-hub/dev-tools directory and related project download archives after stopping probe processes |
| Android preparation dependency set | 95 resolved packages; VideoLAN.LibVLC.Android3.7.0-beta candidate | `C:\Users\nub99\Documents\pet-projects\media-hub\build-dotnet\packages` | Official NuGet restore; probes/android/packages.lock.json | Remove only project-local build-dotnet/packages when no build/probe uses it; preserve global cache |
| Linux SDK inside project VM | 10.0.401 / runtime10.0.12 | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\linux-vm\mediahub.qcow2` | https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.401/dotnet-sdk-10.0.401-linux-x64.tar.gz | Shut down owned VM, remove its project-local disk/SDK archive or only its guest SDK directory |
| Linux native dependencies inside project VM | Debian13: libVLC3.0.24; WPE WebKit2.48.3; Xvfb/Openbox and transitive apt packages | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\linux-vm\mediahub.qcow2` | Official Debian trixie apt repositories; full versions in validation/linux-vm/debian-packages.tsv | Shut down owned VM and remove only its project-local virtual disk; no corresponding Windows installation |
| VideoLAN3.7beta comparison archive | 3.7.0-beta | `C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\downloads\videolan.libvlc.android.3.7.0-beta.nupkg` | https://api.nuget.org/v3-flatcontainer/videolan.libvlc.android/3.7.0-beta/videolan.libvlc.android.3.7.0-beta.nupkg | Remove only this project-local comparison archive; NuGet package cache is recorded separately |

SHA512 SDK/QEMU/Debian: validation/local-android-toolchain.json, linux-vm-prepare.json, linux-vm-check.json.
Пакетные manifests/hashes/licenses/notices: CSHARP-PACKAGES.md, ANDROID-PACKAGES.md и их JSON inventories.
Внутри VM установлен полный набор apt dependencies, перечисленный в validation/linux-vm/debian-packages.tsv; это не установки Windows.
Предустановленные Python/Pillow/pypdf/pycdlib/psutil, системные VLC/.NET/7-Zip переиспользованы, не установлены и не удалялись.

### Дополнительный16KB образ и итог — 29.11.2026

API36 google_apis_ps16k x86_64 revision7, PAGE_SIZE16384, native/virtual TLS PASS.
Путь: `dev-tools/android-sdk/system-images/android-36/google_apis_ps16k/x86_64`;
AVD: `dev-tools/android-avd/mediahub-preparation-16k.avd`. Источник: официальный
Google SDK repository через sdkmanager. Удаление: после остановки owned emulator
удалить только эти проектные каталоги/их project-local cache.
Обычный full APK install обязателен для этой пробы: incremental/IncFS дал linker SIGBUS.
Все .so итоговых ARM64/x64 APK16KB aligned; shared/global tools не изменялись.

### Физический Android — 29.11.2026

Установлен собственный signed ARM64 preparation APK2026.4.9.1/versionCode1,
package ru.gordry.mediahub.preparation, Nothing A069P/API37/4KB. SHA256 в
validation/android-local-build.json. Удаление: adb uninstall указанного package;
это удаляет только probe/private data, не публичную SAF папку.

После native/SAF/background/Doze/physical LAN/reconnect PASS29.11.2026 временный
APK удалён. До uninstall сохранены отчёты, content-verified собственный SAF файл
и пустая собственная папка удалены отдельно, persisted grant удалён вместе с app.
Battery/forced idle восстановлены, own jobs отменены. Точная проверка:
[phone cleanup](../validation/android-physical-cleanup.json).
Final signed APK SHA256:
`f2db0c614280e0ff94fc5f6ee121c9f3d8ff5e0e771b2670e0cd61927d74332a`.
Host peer тоже остановлен, transient credentials удалены:
[server cleanup](../validation/physical-peer-cleanup.json).
Сборочный APK/локальные tools сохранены для воспроизведения; stage1 runtime
результаты сведены в [preparation-summary](../validation/preparation-summary.json).


### Обновление локального UI UX Pro Max — 29.11.2026

Workspace skill обновлён до commit `968fb3156775cd86f2b2be8652fa25971b9ecacd` из upstream CLI archive.
Путь: `C:/Users/nub99/Documents/pet-projects/ui-ux-pro-max-skill`.
Местных изменений против прежнего pin не было; backup полной установки:
`media-hub/dev-tools/skill-backups/ui-ux-pro-max-20261129-477bcb28c981`.
Archive SHA256/source/file equality/search smoke: [отчёт](../validation/ui-skill-update-source.json).
Удаление/rollback записаны в installed-tools.json; global skills/PATH не менялись.


### Native design prototype B — 29.11.2026

Версия2026.4.9.2, Avalonia12.1.6; собственный код probes/design. Установщик/
global registration/PATH не менялись, зависимости взяты из project-local cache.
Build: probes/design/bin/Release/net10.0; запуск scripts/run_design_prototype.ps1.
Удаление generated artifacts: закрыть своё окно, удалить только bin/obj этого probe.
Пять PNG и review/check отчёты в validation/design-b*. Демонстрационный JPEG NASA
скачан CLI в dev-tools/downloads/nasa-AS17-134-20384-medium.jpg, копия в
[assets](design/assets/CREDITS.md); source/hash validation/design-b-asset.json.
Новый Taste уже установлен пользователем, ассистентка использовала bundled
entry-taste/frontend-ui-engineering, отдельную установку plugin не выполняла.


### Дизайн D: локальные ресурсы и preview — 30.11.2026

HTML prototype2026.4.9.5, docs/design/direction-d. Никаких новых npm runtime
packages, глобальных шрифтов, PATH или инсталляторов. Golos Text variable
(OFL1.1) и 37Tabler outline SVG3.54.0 (MIT) vendored в assets. Обложки Blender
(CC BY3/4), NASA. Полные credits в direction-d/CREDITS.html; hashes/source
в validation/design-d-assets.json. Оригиналы CLI в dev-tools/downloads/design-d.

Preview использует имеющийся Python: scripts/serve_design_preview.py --design d,
127.0.0.1:8770, только папкаD, GET/HEAD,20minTTL. Закрыть Ctrl+C либо создать
validation/design-d-preview.stop; следующий запуск удаляет только этот marker.
Для удаления ресурсов D сначала завершить свой preview, затем удалить только
соответствующую папкуD и cache/design-d, сохранив validation при необходимости.
Удаление папкиD удалит исходники макета, а не только build output.

NativeB2 ранее перестроен до2026.4.9.3; build0warnings/errors. Новый D не
портировался в Avalonia и не наследует native reviewB1. Локальный UI skill
проверен API upstream30Nov, уже latest968fb3156775; повторная установка не нужна.


### Native основа расширений — 30.11.2026

Own app2026.4.9.6, project-local .NET10.0.401/Avalonia12.1.6 из прежнего cache.
Новых сторонних runtime пакетов или глобальных установок нет. Code src,
MediaHub.slnx, выход src/MediaHub.Desktop/bin/Release/net10.0. Семь собственных
DLL поставляются с manifest/catalog SHA256.29 tests и Windows UI smoke PASS.
Generator fixture: dev-tools/generated-extension-smoke, только для тестов,
в основной catalog не входит. Temporary test folders удаляются runner после
выхода CLR; первый тестовый DLL-lock сбой исправлен, его точный каталог удалён
после проверки пути и hash fixture. Это не обещание горячей выгрузки DLL.

GPL3.0 текст получен CLI с https://www.gnu.org/licenses/gpl-3.0.txt,
cache dev-tools/downloads/GPL-3.0.txt, root LICENSE и LICENSE в поставке.
Наш код GPL-3.0-only; OFL/MIT/CC-BY credits и license файлы включены в assets.
Для удаления build output сначала закрыть только свой MediaHub.Desktop,
сохранить profile при необходимости, затем удалить только конкретные bin/obj
в src/tests. Source/profile/validation не считать обычным disposable cache.


### Этап2: compiled contracts и native layout tests — 30.11.2026

Alpha2026.4.9.7,9 собственных extension DLL. Добавлен только test-only NuGet
Avalonia.Headless12.1.6 в build-dotnet/packages/avalonia.headless/12.1.6;
копия .nupkg в dev-tools/downloads, SHA256 в installed-tools.json.
Headless использует Skia12.1.6 из прежнего pinned graph; зависимости tests
не включаются в Desktop runtime. Сборка0warnings/errors,20 compiled contract/UI
checks,288 layout cases (18 routes),29 foundation tests,26 reference SQL checks.

Глобальных установок/шрифтов/PATH нет. Для удаления тестового пакета сначала
закрыть test process, удалить только точный пакет и tests/MediaHub.Design.Tests
bin/obj; исходники/validation сохранять. Own .6 source/evidence checkpoint:
validation/history/foundation-2026.4.9.6.zip. Финальный Windows interaction smoke
.7 остановлен пользователем Escape; headless не выдаётся за этот smoke.


### Обновление UI skill перед финальным smoke —30.11.2026

Upstream commit 8dcc92c1970fa40d204dcdcce42bda9862371501 установлен в workspace ui-ux-pro-max-skill.
83 upstream files совпадают с pinned CLI archive; SHA256 в validation/ui-skill-update-source.json.
Предыдущая полная установка сохранена в C:\Users\nub99\Documents\pet-projects\media-hub\dev-tools\skill-backups\ui-ux-pro-max-20261130-968fb3156775.
Search modal focus smoke PASS; новых runtime/global installations нет.
Rollback: переместить текущий skill в отдельный backup и восстановить указанный
точный прежний каталог. Другие skills/projects не затрагиваются.


### Итог этапа2 —30.11.2026
Windows .7 smoke после возобновления PASS:27 UIA/7F8exports, current host hash,
require-complete gate PASS. Своя программа штатно закрыта, прежняя Esc — история.
Новых установок кроме указанного обновления локального skill не было.


### Типографика D.1 —30.11.2026
Literata3.103 embedded в src/MediaHub.Desktop/Assets/Fonts, pin 4e5f06dbb274a27ebe71ed54ea706b3ee40eabd9.
CLI originals dev-tools/downloads/fonts/literata/<commit>, OFL/source/hash manifest
validation/typography-font-assets.json. Кириллица/Latin/digits/№/кавычки проверены
fontTools и настоящим Avalonia GlyphTypeface. Шрифт в ОС не установлен,
runtime network requests нет. Удаление — только указанные assets+resource reference
с заменой font role и rebuild; системные fonts не затронуты. Golos asset прежний.


### Общие кнопки и единая оконная шапка —30.11.2026
Alpha2026.4.9.9 использует прежние .NET10.0.401/Avalonia12.1.6 иembedded fonts.
Новых установок/скачиваний runtime/PATH/fonts нет. Перед UI работой upstream
UI UX Pro Max проверен,8dcc92c1970fa40d204dcdcce42bda9862371501 остаётся актуальным.
Avalonia12 window roles проверены по local SDK и primary docs; narrow resize
потребовал явных edge/corner roles. Правила в STYLE-GUIDE. Доказательства
validation/window-chrome-native-review.json; текущие26tests/304layouts.


### Объединённый media.video —30.11.2026
Alpha2026.4.9.10: вместо9пакетов4; video/Library/Playback/Organization/Sites/Downloads
в одной MediaHub.Extensions.Video.dll. Новых runtime dependencies/установок нет.
Удалены5retired build/source dirs после архива validation/history/video-before-
consolidation-2026.4.9.9.zip. scripts/build_foundation.py очищает только5knownlegacy
video output dirs, проверяя containment/no symlink. Профиль сохранён, legacyflags
остаются вJSON ignored; текущий media.videoflag управляет всем пакетом.
30foundation/27UI/304layouts PASS. Review validation/video-consolidation-native-review.json.


### Основа3 —30.11.2026, alpha2026.4.9.11
Microsoft.Data.Sqlite10.0.12/SQLitePCLRaw2.1.12 подключены кInfrastructure через
NuGet иlocked graph, а не глобальную установку. Оригиналы новых пакетов и
runtimepack win-x64 10.0.12 сохранены вdev-tools/downloads/stage3-nuget;
SHA256/source registry: validation/stage3-downloads.json. NuGet cache находится
вbuild-dotnet/packages. RootNuGet.Config не содержит пользовательского fallback
cache и пригоден дляCI. SDK выбирается project-local либоMEDIAHUB_DOTNET/PATH.

Self-contained artifact: artifacts/MediaHub-2026.4.9.11-win-x64-*/ иZIP рядом;
profile расположен отдельно в%LOCALAPPDATA%/MediaHub. Удаление пакета не удаляет
профиль. Удалять cache/runtimepack только после закрытия своего приложения,
точные каталоги перечислены installed-tools.json. Системный PATH не менялся.

Windows Sandbox/WSB CLI существовали в системе. Создана только своя offlineVM
7588fd26-07cb-4178-a6a9-720798a80609, read-only artifact/helper mappings иодин
writable resultdir. PowerShell script policy Restricted не менялась: использован
прямой запуск app через inside.cmd. CLI/GUI/render/clean exit/reopen PASS,
.NET вгосте не установлен. СвояVM остановлена wsb stopпоэтомуID; listпуст.
Доказательства: validation/stage3-clean-windows.json. Глобальные компоненты/VM
настройки хоста не менялись. Пользователь позже разрешил любые изменения внутри
этойтестовойSandbox; дополнительных изменений не потребовалось.

UI UX Pro Max перед работой проверен поофициальному API:8dcc92c1970f актуален.
Локальный поискsystem tray дал TrayIcon/NativeMenu рекомендацию; SDK/officialdocs
проверены. CIactions pinned поофициальным GitHub refs, новыхglobaltoolsнет.


### Уточнение основы —alpha2026.4.9.12,30.11.2026
Те же зависимости, новых установок нет. Готовый artifacts/MediaHub-2026.4.9.12-win-x64.zip
и соответствующий каталог6ars_8oc; profile по-прежнему отдельно. Tray menu13dip/28dip,
app zoom удалён, новый close behavior. Повторная offline Sandbox b73c0502-d323-459d-8cde-f5b6a20852a7
без.NET прошла CLI/GUI/Exit/reopen, остановлена; список VM пуст. Актуальные hashes
в validation/stage3-publish.json и stage3-clean-windows.json; .11 report сохранён
в validation/history. Правила удаления и dependency cache неизменны.


### Закрытие этапа3 —01.12.2026
Имеющиеся Git2.56/GitHub CLI использованы без установки/смены глобального PATH.
Приватный GodRayine/media-hub создан с разрешения пользователя. Изолированный
source-only checkout dev-tools/ci-stage3-source-0855gq0w прошёл полную цепочку
с project-local SDK10.0.401 и свежим NuGet cache уже зафиксированных зависимостей.
Основной каталог подключён к origin; профили/аппаратные пробы не отправлены.
CI artifacts скачаны CLI в dev-tools/downloads/stage3-ci/46596906591 и сверены.
[Remote CI](https://github.com/GodRayine/media-hub/actions/runs/46596906591), validation/stage3-remote-ci.json.
Временные ci-stage3-source-* каталоги можно удалить по одному после остановки
проверок; основной source/.git и evidence сохранять. Новых глобальных установок нет.


### Начало этапа4 —01.12.2026,alpha2026.4.9.13
AniLiberty adapter использует BCL HttpClient/System.Text.Json; новых NuGet
или глобальных установок нет. Service API1.2, UI API1.2. Raw публичная OpenAPI/
metadata: dev-tools/downloads/stage4-aniliberty, без видео/torrent bodies.
Живой C# smoke validation/stage4-aniliberty-live.json; synthetic offline fixtures
в tests/MediaHub.Runtime.Tests/SourceChecks.cs. Raw metadata cache можно удалить
при отсутствии чтения; сохранить source/docs и локальные отчёты.

### Реальные данные —01.12.2026, alpha2026.4.9.14
UI API1.3: scoped source lease/Post; service API1.2. AniLiberty подключён к UI,
seeded данные/постеры/симуляционные действия удалены из приложения. Новых SDK,
NuGet зависимостей или установок в ОС нет.31foundation/36runtime/33UI checks и
304layouts PASS, native live поиск и карточка проверены. Удаление прежнее: закрыть
свой MediaHub.Desktop, удалить только собственные build artifacts; профиль отдельно.

### Этап4 —alpha2026.4.9.15
MonoTorrent3.0.2, Mono.Nat3.0.0, ReusableTasks4.0.0, Avalonia WebView12.1.2 уже были
в project-local NuGet cache; теперь включены в runtime references/locks. Лицензии
MIT поставляются в Assets/Licenses и assets пакета. В ОС ничего не устанавливалось.
Windows WebView2 использует имеющийся runtime; новый app.manifest содержит штатные
supportedOS/DPI/asInvoker настройки исполняемого файла. Metadata helper запускает
эту же программу без UI/профиля, GC heap256MiB только у дочернего процесса.
Upstream source/header для API-аудита загружены CLI в dev-tools/downloads/stage4,
не используются как исполняемые зависимости. Удаление: закрыть свой MediaHub,
убрать точные project cache/build artifacts при необходимости; профиль и скачанные
пользовательские файлы сохранять отдельно. Полные границы — STAGE4-TRANSFERS.md.


### Alpha.16 — универсальные сайты
Локальный UI skill обновлён CLI из pinned upstream a45cc5703bdfaa7899fa09143892b563eb1c7ccc
перед применением. Backup: dev-tools/skill-backups/ui-ux-pro-max-20261201-8dcc92c.
Новые SDK/NuGet/глобальные установки не добавлялись; прежнее удаление/rollback
локального skill через INSTALLATION.md и реестр. Runtime site adapter удалён.


### Alpha.17 — browser workspace
Новых установок нет. UIUX skill проверен по upstream a45cc57 перед применением,
обновлений не было. Public NativeWebView reparent API проверен по pinned source
Avalonia WebView12.1.2; accelerator ABI — по ранее загруженному официальному
WebView2.h1.0.4191.47. Никаких private reflection/OS hooks/глобальных hotkeys.


### Alpha.18 — удаление встроенного браузера
Из Desktop удалён PackageReference Avalonia.Controls.WebView12.1.2 и его locked
транзитивные зависимости; новые сборки не содержат WebView DLL/лицензию. OS
WebView2, NuGet cache и исторические пакеты не удалялись. Старые пользовательские
browser data сохраняются без использования. Новых установок нет.
UIUX skill перед применением проверен: upstream a45cc57 совпадает с локальным.


### Alpha.19 — медиакаталог и обновление локального UI/UX skill
UI/UX Pro Max обновлён CLI из pinned upstream
b9f48bb1bfda323a5fc64a9f0fdcb9870183be88; прежняя копия a45cc57 сохранена:
`dev-tools/skill-backups/ui-ux-pro-max-20261201-a45cc57`. ZIP и SHA/inventory:
`dev-tools/downloads/ui-skill-20261201/b9f48bb1bfda323a5fc64a9f0fdcb9870183be88.zip`,
`validation/media-directory-skill-update.json`. Установлены83 файла из upstream
.claude/skills/ui-ux-pro-max и LICENSE; соответствие архиву проверено.
Путь `../ui-ux-pro-max-skill`, Python3, MIT, без глобальной установки. Для rollback
сохранить текущую копию отдельно и восстановить указанный backup; для удаления
удалить только эту локальную установку, если она больше не нужна рабочему пространству.
SDK/NuGet dependencies не добавлялись. Media внутри папки приложения — данные
пользователя; не удалять вместе с устаревшими бинарными файлами при обновлении.


### Alpha.20 — начало импорта, без новых установок
UI/UX Pro Max проверен CLI upstream b9f48bb1bfda323a5fc64a9f0fdcb9870183be88,
совпадает с локальной установкой; поиск Progress Indicators использован для UI.
SDK/NuGet/schema не менялись. Import partials в Media — отдельные owned data,
сохранять пользовательские файлы при замене/удалении приложения.


### Alpha.21 — завершение видеотеки
Новых SDK/NuGet/глобальных установок нет. UI/UX Pro Max проверен CLI по upstream
b9f48bb1bfda323a5fc64a9f0fdcb9870183be88 перед применением, обновлений не было;
использован локальный поиск Progress/Recovery. Windows UI проверен встроенным
computer-use/Sky из существующего Codex plugin, без OS hooks или новой установки.
SQLite schema3 добавляет каталог и журнал; profile/covers и before-migration-v2-*.db
сохранять вместе с профилем. Сохранять Media/внешние media destinations и
.mediahub-backup-* originals при обновлении/удалении бинарных файлов.


### Alpha.22 — первый блок плеера
Подключены LibVLCSharp.Avalonia/LibVLCSharp3.10.2 и VideoLAN.LibVLC.Windows3.0.24
из официального NuGet. Только win-x64, private native runtime в libvlc/win-x64.
Системный VLC не изменяется и не нужен поставляемому приложению. NuGet locks
зафиксированы; native nupkg/cache в dev-tools/downloads/stage6, SHA в installed-tools.
Для собственной тестовой MP4 использован существующий system VLC transcode:
validation/stage6/fixture, без загрузки стороннего видео. Удаление только точных
project cache/artifacts после закрытия собственных процессов, с сохранением данных.
UIUX skill перед применением проверен: upstreamb9 совпадает, локальный поиск
keyboard controls выполнен. Native проверка через существующий computer-use/Sky.

## Stage6 installer compiler (alpha23)
Inno Setup7.1.1 x64 installed only at `dev-tools/inno-setup-7.1.1` via current-user silent CLI, no PATH change. Official signed download (Pyrsys B.V., Authenticode Valid), SHA2568a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0 in dev-tools/downloads/inno-setup-7.1.1. Remove via this exact directory unins000.exe when idle; preserve build/evidence. scripts/install_inno.py pins the same bytes for CI. Per-user install/update/uninstall and clean Sandbox SYSTEM service-session smoke passed; interactive Sandbox login unavailable (0x80070520). Exact-source CI remains the final closure gate.
