using Avalonia.Controls;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Control ExtensionManager() {
        var body=Ui.Column(20,Ui.Text("Расширения","h1"),InstalledPackages(),Ui.Text("Встроенные разделы","section"));
        foreach(var status in Registry.Statuses.Where(s=>!packageBoot.ContainsKey(s.Id))) {
            var enabled=Ui.Check(status.Name,status.RequestedEnabled);enabled.IsEnabled=!extensionBusy;
            Avalonia.Automation.AutomationProperties.SetName(enabled,"Включить: "+status.Name);
            enabled.IsCheckedChanged+=(_,_)=>{var intent=enabled.IsChecked==true;_ = GuardAsync(()=>SetExtensionAsync(status.Id,intent));};
            body.Children.Add(Ui.Box(Ui.Column(8,enabled,Ui.Text(status.Id,"small"),Ui.Text(status.Active?"Включено":status.Reason??"Недоступно","small"))));
        }
        foreach(var failure in Registry.Failures)body.Children.Add(Ui.Box(Ui.Column(8,Ui.Text(failure.Key),Ui.Text(failure.Value,"error"))));
        if(preferences.Error!=null)body.Children.Add(Ui.Text("Настройки расширений повреждены и сохранены без перезаписи: "+preferences.Error,"error"));
        return body;
    }
    Control MovementSettings(){var check=Ui.Check("Уменьшить движение",Motion.Reduced);check.IsCheckedChanged+=(_,_)=>{Motion.Reduced=check.IsChecked==true;ScheduleSave();};return check;}
    Control Settings()=>Ui.Column(24,Ui.Text("Настройки","h1"),Ui.Text("Оформление","h2"),
        Ui.Row(Ui.Button("Тёмная тема",()=>{ChangeTheme(true);},AppTheme.Dark?"active":"secondary"),Ui.Button("Светлая тема",()=>{ChangeTheme(false);},AppTheme.Dark?"secondary":"active")),
        Ui.Text("Движение","h2"),MovementSettings(),
        Ui.Button("Образцы оформления",()=>HostPage("@style")),RuntimeSettings(),Ui.Text("О приложении","h2"),Ui.Text("Media Hub · альфа "+LaunchOptions.Version+"\nВидео, торрент и magnet, книги и PDF в одной библиотеке. Сохранённые сайты открываются в системном браузере. Связь с телефонами — в разработке.","muted"),
        Ui.Button("Авторы и лицензии",()=>ShowOverlay("Авторы и лицензии",Ui.Column(16,
            Ui.Text("Наш код: GPL-3.0-only. Golos Text и Literata: SIL OFL1.1. Tabler Icons3.54.0: MIT."),
            Ui.Text("Полные тексты лицензий поставляются в assets и LICENSE.","small")))));
}
