using Avalonia.Controls;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Control ExtensionManager() {
        var body=Ui.Column(20,Ui.Text("Расширения","h1"),Ui.Text("Разделы и функции подключаются независимо. Зависимые функции ждут включения своего раздела.","muted"));
        foreach(var status in Registry.Statuses) {
            var enabled=Ui.Check(status.Name,status.RequestedEnabled);enabled.IsEnabled=!extensionBusy;
            Avalonia.Automation.AutomationProperties.SetName(enabled,"Включить: "+status.Name);
            enabled.IsCheckedChanged+=(_,_)=>{var intent=enabled.IsChecked==true;_ = GuardAsync(()=>SetExtensionAsync(status.Id,intent));};
            body.Children.Add(Ui.Box(Ui.Column(8,enabled,Ui.Text(status.Id,"small"),Ui.Text(status.Active?"Включено":status.Reason??"Недоступно","small"))));
        }
        foreach(var failure in Registry.Failures)body.Children.Add(Ui.Box(Ui.Column(8,Ui.Text(failure.Key),Ui.Text(failure.Value,"error"))));
        if(preferences.Error!=null)body.Children.Add(Ui.Text("Настройки расширений повреждены и сохранены без перезаписи: "+preferences.Error,"error"));
        body.Children.Add(Ui.Text("Сейчас загружаются только расширения из локального каталога сборки. Установка сторонних пакетов появится отдельно.","small"));return body;
    }
    Control Settings()=>Ui.Column(24,Ui.Text("Настройки","h1"),Ui.Text("Оформление","h2"),
        Ui.Row(Ui.Button("Тёмная тема",()=>{AppTheme.Apply(true);BuildShell();},AppTheme.Dark?"active":"secondary"),Ui.Button("Светлая тема",()=>{AppTheme.Apply(false);BuildShell();},AppTheme.Dark?"secondary":"active")),
        Ui.Text("Движение","h2"),Ui.Text("В макете нет анимаций переходов и автоматического движения. Оформление не зависит от наведения мыши.","muted"),
        Ui.Button("Образцы оформления",()=>HostPage("@style")),RuntimeSettings(),Ui.Text("О приложении","h2"),Ui.Text("Media Hub · альфа 2026.4.9.12\nМатериалы демонстрационные. Настройки и профиль сохраняются локально; медиа- и сетевые службы ещё не подключены.","muted"),
        Ui.Button("Авторы и лицензии",()=>ShowOverlay("Авторы и лицензии",Ui.Column(16,
            Ui.Text("Наш код: GPL-3.0-only. Golos Text и Literata: SIL OFL1.1. Tabler Icons3.54.0: MIT."),
            Ui.Text("Spring: Blender Cloud, CC BY4.0. Sintel и Tears of Steel: Blender Foundation, CC BY3.0. Big Buck Bunny: (c) copyright Blender Foundation | www.bigbuckbunny.org, CC BY3.0."),
            Ui.Text("NASA Apollo17: AS17-134-20384. Обложки уменьшены/WebP, кадры обрезаются при показе. Подробные URL и лицензии включены в assets/CREDITS.html.","small")))));
}
