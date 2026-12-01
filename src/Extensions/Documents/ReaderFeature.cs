using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;

internal sealed class ReaderFeature {
    string zoom="100%",note="",status="Все изменения сохранены",mode="Страница",find="";
    bool bookmark,changed;
    const string Page="media.documents:reader.page";
    public void Register(IExtensionRegistrar r) {
        r.AddAction(new("media.documents:reader.open","documents.read","Читать",(c,a)=>c.Navigate(Page,a),Style:"primary"));
        r.AddPage(new(Page,"media.documents:section","Чтение",Reader));
    }
    ViewNode Reader(IExtensionContext c)=>Column(
        Button("К документам",()=>c.Navigate("media.documents:home"),"flat"),
        Text(c.Arguments.GetValueOrDefault("title","Документ"),"display"),
        Row(Select("Масштаб",["100%","150%","200%"],zoom,s=>{zoom=s;c.Refresh();}),Select("Вид",["Страница","Текст"],mode,s=>{mode=s;c.Refresh();}),
        Button(bookmark?"Закладка сохранена":"Добавить закладку",()=>{bookmark=!bookmark;c.Refresh();})),
        Row(Button("Предыдущая страница",()=>c.Notify("Страница 17 из 64")),Text("18 / 64","metric"),Button("Следующая страница",()=>c.Notify("Страница 19 из 64"))),
        Input("Найти в документе",find,s=>find=s),Button("Показать совпадения",()=>c.ShowDialog("Поиск в документе",Column(Text(string.IsNullOrWhiteSpace(find)?"Введите слово для поиска.":"Найдено 2 совпадения / страницы 18 и 24","status"),Button("На страницу 18",c.CloseDialog,"primary")))),
        Frame(Text(mode=="Страница"?"Экспедиционный журнал / 18":"Глава 3 / Тропа на север","h2"),
            Text("На рассвете долина была ещё скрыта туманом. Мы вышли на тропу до того, как первые лучи солнца коснулись перевала.","reading") with {Number=zoom=="200%"?2:zoom=="150%"?1.5:1},
            Text("Около полудня тропа стала круче. У ручья мы остановились, отметили маршрут на карте и продолжили путь к перевалу.","reading") with {Number=zoom=="200%"?2:zoom=="150%"?1.5:1}),
        Row(Button("Выделить фрагмент",()=>{changed=true;status="Есть несохранённые изменения";c.Refresh();}),Button("Закладки",()=>c.ShowDialog("Закладки",Column(Text(bookmark?"Страница 18 / Тропа на север":"Закладок пока нет.","status"),Button("Вернуться к чтению",c.CloseDialog,"primary"))))),
        Input("Комментарий к выделению",note,s=>{note=s;changed=true;}),
        Row(Button("Сохранить новую версию",()=>{changed=false;status="Новая версия сохранена";c.Refresh();},"primary"),Button("Показать ошибку сохранения",()=>{status="Не удалось сохранить. Рабочая копия сохранена локально, повторите попытку.";c.Refresh();},"flat"),Button("Версии",()=>Versions(c))),
        Text(changed?"Есть несохранённые изменения":status,"status"));
    void Versions(IExtensionContext c)=>c.ShowDialog("Две версии документа",Column(
        Text("Изменения с ПК и телефона сделаны независимо. Обе копии сохранены.","status"),
        Grid(2,Frame(Text("Домашний ПК","h2"),Text("Комментарий к странице 18 / 14:20"),Button("Открыть версию ПК",()=>{status="Открыта версия ПК. Версия телефона сохранена.";c.CloseDialog();c.Refresh();})),
        Frame(Text("Телефон","h2"),Text("Выделение на странице 24 / 14:23"),Button("Открыть версию телефона",()=>{status="Открыта версия телефона. Версия ПК сохранена.";c.CloseDialog();c.Refresh();}))),
        Text("Выбор версии для чтения не удаляет историю. Автоматическая перезапись не выполняется.","small")));
}
