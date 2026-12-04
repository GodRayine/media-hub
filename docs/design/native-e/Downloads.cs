using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    bool added;
    void RenderDownloads()
    {
        var header=Kit.Grid("*,Auto",Kit.Column(4,Kit.Text("Загрузки","page"),Kit.Text("Торренты и прямые ссылки","supporting","muted")),Kit.Button("Добавить загрузку",ShowTorrent,"plus"));
        Control Task(string title,string state,int progress,string details,bool active)
        {
            var action=Kit.Button(active?(downloadPaused?"Продолжить":"Приостановить"):"Сведения",()=>{
                if(active){downloadPaused=!downloadPaused;RenderDownloads();}else ShowDownloadDetails();
            },active?(downloadPaused?"player-play":"player-pause"):"dots",flat:true);
            var p=Kit.Column(12,Kit.Grid("*,Auto",Kit.Column(6,Kit.Text(title,"title"),Kit.Text(state,"supporting","muted")),action),
                new ProgressBar{Minimum=0,Maximum=100,Value=progress,Height=4,Foreground=Kit.Brush("accent"),Background=Kit.Brush("line")},
                Kit.Grid("*,Auto",Kit.Text(details,"supporting","muted"),Kit.Text("Media\\Анимация","caption","muted")));
            return Kit.Panel(p,"bg",new Thickness(0,20),new Thickness(0,0,0,1));
        }
        var list=Kit.Column(0,Task("Sintel.2010.1080p.mkv",downloadPaused?"Приостановлено":"Загружается    68%",68,downloadPaused?"440 МБ из 647 МБ":"440 МБ из 647 МБ     4,2 МБ/с     Осталось около 50 с",true),
            Task("Charge.2022.1080p.mp4","Ожидает свободного места в очереди",0,"189 МБ     Запустится после текущего файла",false));
        if(added)list.Children.Add(Task("Новая загрузка","Добавлена в пример очереди",0,"Предпросмотр. Сетевой запрос не отправлен",false));
        list.Children.Add(Kit.Panel(Kit.Column(12,Kit.Text("Завершено","section"),Kit.Grid("*,Auto",Kit.Column(6,Kit.Text("Spring.2019.1080p.mkv","title"),Kit.Text("286 МБ     Добавлено в медиатеку","supporting","muted")),Kit.Button("В медиатеку",()=>{selected=Samples.Films[0];Navigate("library");},"folder",flat:true))),"bg",new Thickness(0,28)));
        var p=Kit.Column(24,header,list);p.Margin=new Thickness(24,20);
        center.Content=Kit.Scroll(p);
    }
    void ShowDownloadDetails()=>ShowOverlay("Параметры загрузки",Kit.Column(12,Kit.Text("Charge.2022.1080p.mp4","title"),Kit.Text("Назначение: Media\\Анимация\nСостояние: ожидание очереди\nРазмер: 189 МБ","body")),"Готово",HideOverlay);
}
