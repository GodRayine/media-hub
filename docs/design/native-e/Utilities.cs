using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    void RenderUtility()
    {
        var movement=Choice("Плавные переходы","Уменьшить движение");movement.SelectedIndex=Motion.Reduced?1:0;
        AutomationProperties.SetName(movement,"Анимации интерфейса");
        movement.SelectionChanged+=(_,_)=>{Motion.Reduced=movement.SelectedIndex==1;Build();};
        Control content;
        if(page=="documents")content=Kit.Column(16,Kit.Text("Документы","page"),Kit.Text("Здесь пока нет файлов","section"),Kit.Text("Раздел объединяет библиотеку и чтение документов. В этом прототипе показана только навигация.","body"));
        else if(page=="sites")content=Kit.Column(16,Kit.Grid("*,Auto",Kit.Text("Свои ссылки","page"),Kit.Button("Добавить ссылку",ShowSite,"plus")),
            Kit.Text("Сохранённые адреса открываются в системном браузере.","body"),
            Kit.Panel(Kit.Grid("*,Auto",Kit.Column(6,Kit.Text("Blender Studio","section"),Kit.Text("studio.blender.org","supporting","muted")),Kit.Button("О ссылке",()=>ShowOverlay("Blender Studio",Kit.Text("https://studio.blender.org/\nВ прототипе внешние сайты не открываются."),"Готово",HideOverlay),"external-link",flat:true)),"sidebar"));
        else content=Kit.Column(24,Kit.Text("Настройки","page"),
            Kit.Column(12,Kit.Text("Оформление","section"),Kit.Text("Одна компоновка для светлой и тёмной темы.","body"),Kit.Button(Kit.Dark?"Включить светлую тему":"Включить тёмную тему",ToggleTheme,Kit.Dark?"sun":"moon")),
            Kit.Column(12,Kit.Text("Анимации интерфейса","section"),movement),
            Kit.Column(12,Kit.Text("При закрытии окна","section"),Choice("Каждый раз спрашивать","Скрывать в трей","Закрывать приложение")),
            Kit.Column(12,Kit.Text("Медиатека","section"),Kit.Text("Папка Media рядом с программой. Подпапки становятся категориями Видео.","body"),Kit.Text("В прототипе настройки не сохраняются.","supporting","muted")));
        content.Margin=new Thickness(24,24);center.Content=Kit.Scroll(content);
    }
    void ShowModules()=>ShowOverlay("Модули",Kit.Column(20,
        Kit.Column(6,Kit.Text("Видео","section"),Kit.Text("Медиатека, торренты, просмотр, организация файлов и свои ссылки. Один модуль media.video.","body")),
        Kit.Column(6,Kit.Text("Документы","section"),Kit.Text("Библиотека и чтение. Один модуль media.documents.","body"))),"Готово",HideOverlay);
    void ShowSite()
    {
        var url=Field("https://");ShowOverlay("Добавить ссылку",Kit.Column(8,Kit.Text("Адрес сайта","control"),url,Kit.Text("Пример формы. Адрес не отправляется и не сохраняется.","supporting","muted")),"Закрыть пример",HideOverlay);
    }
}
