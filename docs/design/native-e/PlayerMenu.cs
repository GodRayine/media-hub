using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    Grid? playerMenuLayer;
    Button? playerMenuOpener;
    string speedValue="Обычная",audioValue="Русский, стерео",subtitleValue="Выключены";
    int subtitleDelay;
    void HidePlayerMenu()
    {
        if(playerMenuLayer==null)return;
        var layer=playerMenuLayer;var restore=playerMenuOpener;
        Motion.Hide(layer,()=>{layer.Children.Clear();restore?.Focus();});
    }
    void ShowPlayerMenu(string section="",bool replace=false)
    {
        if(playerMenuLayer==null)return;
        if(section==""&&playerMenuLayer.IsVisible&&playerMenuLayer.IsHitTestVisible&&!replace){HidePlayerMenu();return;}
        var rows=Kit.Column(2);
        Button Entry(string label,string value,Action action,bool selected=false,bool child=false)
        {
            var b=Kit.Button(label,action,flat:true);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.Background=Kit.Brush(selected?"playerSelected":"playerMenu");b.Foreground=Kit.Brush("playerInk");b.MinHeight=36;b.Padding=new Thickness(12,5);
            foreach(var state in new[]{"PointerOver","Pressed"}){b.Resources["ButtonBackground"+state]=Kit.Brush("playerHover");b.Resources["ButtonForeground"+state]=Kit.Brush("playerInk");}
            var text=Kit.Text(label,"control","playerInk");text.Margin=new Thickness(0,0,12,0);
            b.Content=Kit.Grid("*,Auto,20",text,Kit.Text(value,"supporting","playerMuted"),Kit.Icon(child?"chevron-right":selected?"check":"menu-2","playerInk"));
            if(!child&&!selected)((Grid)b.Content).Children[2].IsVisible=false;
            return b;
        }
        void MainMenu()=>ShowPlayerMenu(replace:true);
        if(section=="")
        {
            rows.Children.Add(Entry("Скорость воспроизведения",speedValue,()=>ShowPlayerMenu("Скорость"),child:true));
            rows.Children.Add(Entry("Аудиодорожка",audioValue,()=>ShowPlayerMenu("Аудиодорожка"),child:true));
            rows.Children.Add(Entry("Субтитры",subtitleValue,()=>ShowPlayerMenu("Субтитры"),child:true));
            rows.Children.Add(Entry("Синхронизация",$"{subtitleDelay} мс",()=>ShowPlayerMenu("Синхронизация"),child:true));
        }
        else
        {
            var back=Entry(section,"",MainMenu);var backIcon=Kit.Icon("chevron-left","playerInk");Grid.SetColumn(backIcon,2);((Grid)back.Content!).Children[2]=backIcon;rows.Children.Add(back);
            if(section=="Синхронизация")
            {
                rows.Children.Add(Kit.Text("Задержка субтитров","supporting","playerMuted"));
                rows.Children.Add(Entry("−100 мс","",()=>{subtitleDelay-=100;ShowPlayerMenu(section);}));
                rows.Children.Add(Kit.Text($"{subtitleDelay} мс","body","playerInk"));
                rows.Children.Add(Entry("+100 мс","",()=>{subtitleDelay+=100;ShowPlayerMenu(section);}));
                rows.Children.Add(Entry("Сбросить задержку","",()=>{subtitleDelay=0;ShowPlayerMenu(section);}));
            }
            else
            {
                var options=section=="Скорость"?new[]{"0,5×","0,75×","Обычная","1,25×","1,5×","2×"}:section=="Аудиодорожка"?new[]{"Русский, стерео","English, stereo"}:new[]{"Выключены","Русские","English"};
                var current=section=="Скорость"?speedValue:section=="Аудиодорожка"?audioValue:subtitleValue;
                foreach(var option in options)rows.Children.Add(Entry(option,"",()=>{
                    if(section=="Скорость")speedValue=option;else if(section=="Аудиодорожка")audioValue=option;else subtitleValue=option;
                    HidePlayerMenu();
                },selected:option==current));
            }
        }
        var card=Kit.Panel(rows,"playerMenu",new Thickness(8),new Thickness(1));card.Name="PlayerMenu";card.Width=348;
        card.MaxWidth=Math.Max(200,center.Bounds.Width-28);card.MaxHeight=Math.Max(160,center.Bounds.Height-116);
        card.HorizontalAlignment=HorizontalAlignment.Right;card.VerticalAlignment=VerticalAlignment.Bottom;card.Margin=new Thickness(12,12,16,82);card.CornerRadius=new CornerRadius(6);
        KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);
        card.KeyDown+=(_,e)=>{
            var buttons=rows.Children.OfType<Button>().ToArray();var focused=FocusManager?.GetFocusedElement();var index=Array.FindIndex(buttons,b=>ReferenceEquals(b,focused));
            if(e.Key is Key.Up or Key.Down){buttons[(index+(e.Key==Key.Down?1:-1)+buttons.Length)%buttons.Length].Focus();e.Handled=true;}
            else if(e.Key==Key.Left&&section!=""){MainMenu();e.Handled=true;}
        };
        var wasVisible=playerMenuLayer.IsVisible;
        playerMenuLayer.Children.Clear();playerMenuLayer.Children.Add(card);Motion.Show(playerMenuLayer);if(wasVisible)Motion.Enter(card);
        rows.Children.OfType<Button>().FirstOrDefault()?.Focus();
    }
}
