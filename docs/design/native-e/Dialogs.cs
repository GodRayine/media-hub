using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    Button? opener;
    List<Avalonia.Controls.Presenters.ContentPresenter> heldColors=new();
    TextBox Field(string text="")
    {
        return new TextBox{Text=text,FontFamily=Kit.Font(),FontSize=14,MinHeight=32,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(10,4),CornerRadius=new CornerRadius(4)};
    }
    ComboBox Choice(params string[] values)
    {
        var combo=new ComboBox{ItemsSource=values,SelectedIndex=0,MinHeight=32,HorizontalAlignment=HorizontalAlignment.Stretch,FontFamily=Kit.Font(),FontSize=14};
        AutomationProperties.SetName(combo,values[0]);return combo;
    }
    void ShowOverlay(string title,Control content,string action,Action submit)
    {
        if(!overlay.IsVisible){opener=FocusManager?.GetFocusedElement() as Button;heldColors=Kit.HoldModalColors(body,root.Children[0]);}
        var cancel=Kit.Button("Отмена",HideOverlay);
        var accept=Kit.Button(action,submit,primary:true);
        var buttons=Kit.Row(8,cancel,accept);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var heading=Kit.Text(title,"section");heading.Measure(new Size(Math.Min(520,Bounds.Width-48)-48,double.PositiveInfinity));
        var scrolling=Kit.Scroll(content);scrolling.MaxHeight=Math.Max(120,Bounds.Height-48-48-heading.DesiredSize.Height-48-44);
        var card=Kit.Panel(Kit.Column(24,heading,scrolling,buttons),"surface",new Thickness(24),new Thickness(1));
        card.Width=520;card.MaxWidth=Math.Max(300,Bounds.Width-48);card.MaxHeight=Math.Max(300,Bounds.Height-48);card.CornerRadius=new CornerRadius(8);
        card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Center;
        var replace=overlay.IsVisible;
        overlay.Children.Clear();overlay.Children.Add(card);Motion.Show(overlay);if(replace)Motion.Enter(card);
        body.IsEnabled=false;root.Children[0].IsEnabled=false;
        cancel.Focus();
    }
    void HideOverlay()
    {
        Motion.Hide(overlay,()=>{
            overlay.Children.Clear();body.IsEnabled=true;root.Children[0].IsEnabled=true;
            Kit.ReleaseModalColors(heldColors);heldColors.Clear();opener?.Focus();opener=null;
        });
    }
    void ShowTorrent()
    {
        var link=Field();link.AcceptsReturn=false;link.PlaceholderText="magnet:?xt=urn:btih:… или https://…";AutomationProperties.SetName(link,"Ссылка magnet или адрес файла");
        var error=Kit.Text("","error","danger");error.IsVisible=false;
        AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Assertive);
        link.TextChanged+=(_,_)=>{
            error.Text="";error.IsVisible=false;link.ClearValue(TextBox.BorderBrushProperty);
            link.Resources.Remove("TextControlBorderBrushFocused");link.Resources.Remove("TextControlBorderBrushPointerOver");
            AutomationProperties.SetHelpText(link,"");
        };
        ShowOverlay("Новая загрузка",Kit.Column(8,Kit.Text("Magnet или прямая ссылка","control"),link,error,
            Kit.Text("Папка в медиатеке","control"),Choice("Media\\Анимация","Media\\Короткий метр"),
            Kit.Text("Это пример очереди. Скачивание не начнётся.","supporting","muted")),"Добавить в пример",()=>{
                var s=link.Text?.Trim()??"";
                if(!(s.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||s.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||s.StartsWith("http://",StringComparison.OrdinalIgnoreCase))||s.Length<12)
                {
                    error.Text="Ошибка: введите magnet-ссылку или полный HTTP(S)-адрес.";error.IsVisible=true;
                    link.BorderBrush=Kit.Brush("danger");link.Resources["TextControlBorderBrushFocused"]=Kit.Brush("danger");
                    link.Resources["TextControlBorderBrushPointerOver"]=Kit.Brush("danger");
                    AutomationProperties.SetHelpText(link,error.Text);link.Focus();return;
                }
                added=true;HideOverlay();Navigate("downloads");
            });
    }
    void ShowImport()
    {
        var source=Field(@"D:\Видео\Spring.2019.1080p.mkv");AutomationProperties.SetName(source,"Путь к файлу или папке");
        ShowOverlay("Импорт в медиатеку",Kit.Column(8,Kit.Text("Файл или папка","control"),source,
            Kit.Text("Скопировать в","control"),Choice("Media\\Анимация","Media\\Короткий метр"),
            Kit.Text("Пример формы. Исходный файл останется на месте.","supporting","muted")),"Предпросмотр",()=>{
                var text=source.Text?.Trim()??"";
                ShowOverlay("Предпросмотр импорта",Kit.Column(12,Kit.Text("1 видео   286 МБ","section"),Kit.Text("Из: "+text,"body"),
                    Kit.Text("В: Media\\Анимация\\Spring.2019.1080p.mkv","body"),Kit.Text("В прототипе файлы не читаются и не копируются. Это образец экрана перед подтверждением.","supporting","muted")),"Готово",HideOverlay);
            });
    }
    void ShowMetadata(){editingMetadata=true;RenderInspector();}
    void ShowFolder()
    {
        var name=Field();AutomationProperties.SetName(name,"Название папки");
        ShowOverlay("Новая папка Media",Kit.Column(8,Kit.Text("Название","control"),name,Kit.Text("В прототипе папки на диске не создаются.","supporting","muted")),"Закрыть пример",HideOverlay);
    }
}
