# Portable feature UI 1.0 / 1.1

Выбран JSON view protocol, отдельно от trusted C# ViewNode с delegates.
Проверяющий reference validator уже компилируется:
[PortableView](../../src/MediaHub.Application.Contracts/Policies.cs).
Host renderer/event bridge и Jint feature loader реализуются в этапе10.

```json
{"apiMajor":1,"apiMinor":0,"root":{"kind":"column","id":"page","children":[
  {"kind":"text","id":"title","text":"Мои заметки","role":"h1"},
  {"kind":"button","id":"open","text":"Открыть","event":"org.example:open","style":"primary"}
]}}
```

Верхний объект содержит только apiMajor/apiMinor/root. Узлы: column,row,grid,
text,image,button,input,select,check,progress,frame,rule. Поля закрыты:
kind,id,text,role,value,style,enabled,columns,number,options,children,event.
У каждого узла уникальный ID, ≤128 ASCII букв/цифр/`._:-`; namespace event
принадлежит модулю, event lookup выполняет host. Children только у containers.
Нет binding expressions, HTML, XAML, CSS, shell commands, URLs или code strings.

Role: body,h1,h2,small,muted,reading,error,status. Style:
primary,secondary,flat,active либо пустой. Цвет/шрифт/позиции не задаются модулем:
host применяет согласованные tokens, масштаб текста, темы, safe areas и focus.
Image.value — ключ asset manifest, не путь/URI; непустой alt обязателен.
Grid.columns1–8 — верхняя граница, host уменьшает число по ширине.
Progress.number0–100, options≤64 строк по256 символов. Text/value≤8192 UTF-8 bytes,
всё дерево≤256КиБ/1024 узла/16 уровней. Ошибка отвергает дерево целиком,
сохраняет предыдущую страницу и предлагает отключить модуль.

Input/change/click даёт `{viewVersion,nodeId,eventId,value,requestId}`.
Host сверяет active module generation, текущий viewVersion, тип/размер value и
enabled узла. Reducer `reduce(state,event)` ограничен по SECURITY и возвращает
`{state,view,requests}`; requests — typed broker calls с правами, не исполняемые
выражения. Result приходит новым событием; повтор requestId не повторяет commit.
Нельзя изменять дерево/права во время обработки старого callback незаметно.
Initial render не выполняет writes. Фоновые действия требуют отдельного grant.

Модуль не контролирует Back/Close/Exit/управление расширениями. Диалог запрашивается
у хоста; focus trap/return/доступное имя создаёт host. Нельзя открыть самостоятельное
OS окно или перекрыть обязательные навигационные команды.

Android: встроенные C# функции статически включены в APK и регистрируются тем же
IExtensionRegistrar; обновляемые переносимые пакеты используют этот протокол
и Jint. Произвольные .NET/native DLL в APK не загружаются. Desktop trusted DLL
остаётся отдельным форматом с явным полным доверием. Ни один формат не обещает
исполнения кода .NET внутри JSON.


## Типографика1.1
apiMinor1 добавляет page/section/display/title/supporting/caption/label/control/
input/metric/brand. apiMinor0 сохраняет прежний ограниченный набор ролей;
новую роль с minor0 validator отвергает. Семантика и таблица токенов —
[STYLE-GUIDE](../design/STYLE-GUIDE.md). Версия application service API1.0
не меняется из-за этого расширения UI протокола.
