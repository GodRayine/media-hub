using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

sealed partial class ViewRenderer {
    sealed class TouchWorkspaceState {internal bool Visible;internal Vector Offset;}
    readonly Dictionary<string,TouchWorkspaceState> touchWorkspaces=[];
    readonly Dictionary<string,Vector> desktopCatalogOffsets=[];
    readonly HashSet<string> collapsedTrees=[];
    string? pressedCard,pendingCardFocus;long pressedAt;Point pressedPoint;
    Control Tree(ViewNode n){
        var roots=new List<TreeViewItem>();var items=new Dictionary<string,TreeViewItem>();
        foreach(var node in n.Children){
            var path=node.Text.Replace('\\','/');var parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);string parent="";TreeViewItem? ancestor=null;
            foreach(var part in parts){var key=parent.Length==0?part:parent+"/"+part;if(!items.TryGetValue(key,out var item)){var title=Ui.Text(part,"control");title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;item=new TreeViewItem{Header=Ui.Inline(8,Ui.Icon("folder"),title),IsExpanded=!collapsedTrees.Contains(key),Padding=new Thickness(0,4)};AutomationProperties.SetName(item,key);ToolTip.SetTip(item,key);items[key]=item;if(ancestor==null)roots.Add(item);else ancestor.Items.Add(item);var captured=key;item.PropertyChanged+=(_,e)=>{if(e.Property==TreeViewItem.IsExpandedProperty){if(item.IsExpanded)collapsedTrees.Remove(captured);else collapsedTrees.Add(captured);}};}ancestor=item;parent=key;}
            if(ancestor!=null){ancestor.Tag=node;ancestor.IsSelected=node.Value==n.Value;}
        }
        var tree=new TreeView{ItemsSource=roots};tree.SelectionChanged+=(_,_)=>{if(tree.SelectedItem is TreeViewItem{Tag:ViewNode node}&&node.Value!=n.Value)shell.Guard(()=>node.Click?.Invoke());};return tree;
    }
    Control Catalog(ViewNode node,IExtensionContext c,double width){var wrap=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(shell.Touch?12:16)};foreach(var n in node.Children)wrap.Children.Add(Render(n,c,width));return wrap;}
    Control MediaCard(ViewNode n,IExtensionContext c){
        // Catalog margins24 + scroll gutter12 + two card margins16 =52dip.
        double cardWidth=shell.Touch?Math.Max(120,Math.Floor((shell.BodyWidth-52)/2)):176;
        var picture=new Grid{Width=cardWidth-16,Height=(cardWidth-16)*.5625,ClipToBounds=true,Background=AppTheme.Brush("sidebar")};
        if(n.Arguments.GetValueOrDefault("content")=="document"){
            var icon=Ui.Icon("file-text");icon.Width=32;icon.Height=32;var format=Ui.Text(n.Arguments.GetValueOrDefault("format",""),"label");format.HorizontalAlignment=HorizontalAlignment.Center;picture.Children.Add(new Border{Child=Ui.Column(6,icon,format),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        }else if(n.Value.Length>0){var cover=Cover(n,c);cover.Height=90;cover.Width=160;picture.Children.Add(cover);}else picture.Children.Add(new Border{Child=Ui.Icon("movie"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        if(n.Arguments.GetValueOrDefault("badge","") is {Length:>0} badge){var label=Ui.Text(badge,"caption");label.Foreground=AppTheme.Brush("playerInk");var tag=new Border{Child=label,Background=AppTheme.Brush("playerSurface"),Padding=new Thickness(6,2),Margin=new Thickness(4),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,CornerRadius=new CornerRadius(3)};picture.Children.Add(tag);}
        var identity=n.Arguments.GetValueOrDefault("id",n.Text+"|"+n.Arguments.GetValueOrDefault("caption","")+"|"+n.Value);
        var title=new CardTitle(n.Text);var b=Ui.Button(n.Text,()=>{pendingCardFocus=identity;shell.Guard(()=>{n.Click?.Invoke();if(shell.Touch)n.Activate?.Invoke();});},n.Style);b.Content=Ui.Column(4,picture,title,Ui.Text(n.Arguments.GetValueOrDefault("caption",""),"caption"));b.Width=cardWidth;b.Padding=new Thickness(6);b.BorderThickness=new Thickness(2);b.Margin=new Thickness(0,0,shell.Touch?8:12,12);b.VerticalAlignment=VerticalAlignment.Top;b.VerticalContentAlignment=VerticalAlignment.Top;b.Background=AppTheme.Brush(n.Style=="active"?"selected":"bg");b.BorderBrush=n.Style=="active"?AppTheme.Brush("accent"):Brushes.Transparent;
        AutomationProperties.SetAutomationId(b,"media-card:"+identity);
        if(pendingCardFocus==identity){pendingCardFocus=null;Dispatcher.UIThread.Post(()=>{if(b.Parent!=null)b.Focus();},DispatcherPriority.Background);}
        b.PointerEntered+=(_,_)=>title.Start();b.PointerExited+=(_,_)=>{if(!b.IsPointerOver)title.Stop();};
        b.AddHandler(InputElement.PointerPressedEvent,(_,e)=>{
            if(shell.Touch)return;
            if(!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)return;
            var now=System.Diagnostics.Stopwatch.GetTimestamp();var at=e.GetPosition(shell.Surface);
            var settings=Avalonia.Application.Current?.PlatformSettings;var interval=settings?.GetDoubleTapTime(PointerType.Mouse)??TimeSpan.FromMilliseconds(500);var distance=settings?.GetDoubleTapSize(PointerType.Mouse)??new Size(4,4);
            bool repeated=pressedCard==identity&&System.Diagnostics.Stopwatch.GetElapsedTime(pressedAt,now)<=interval&&Math.Abs(at.X-pressedPoint.X)<=distance.Width&&Math.Abs(at.Y-pressedPoint.Y)<=distance.Height;
            pressedCard=identity;pressedAt=now;pressedPoint=at;
            if(repeated){pressedCard=null;pendingCardFocus=null;shell.Guard(()=>n.Activate?.Invoke());e.Handled=true;}
        },RoutingStrategies.Tunnel);
        b.AddHandler(InputElement.KeyDownEvent,(_,e)=>{if(e.Key==Key.Enter){shell.Guard(()=>n.Activate?.Invoke());e.Handled=true;}},RoutingStrategies.Tunnel);return b;
    }
    Control Workspace(ViewNode n,IExtensionContext c,double width){
        shell.Summary(n.Arguments.GetValueOrDefault("summary",""));
        if(shell.Touch)return TouchWorkspace(n,c,width);
        var grid=new ShellGrid{Name="Workspace"};grid.Children.Add(new Border());grid.Children.Add(new Border());var center=new Grid{RowDefinitions=new RowDefinitions("48,*"),ClipToBounds=true};
        var h=n.Children[0];var controls=Ui.Inline(4,h.Children.Skip(1).Select(a=>Render(a,c,width)).ToArray());var caption=Render(h.Children[0],c,width);if(caption is TextBlock t){t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;}
        center.Children.Add(new Border{Child=Ui.Grid("*,Auto",caption,controls),Padding=new Thickness(16,8),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)});
        var rendered=Render(n.Children[1],c,Math.Max(176,width-312));
        var content=Ui.Scroll(n.Children[1].Kind==ViewKind.Catalog?rendered:new Border{Child=rendered,Padding=new Thickness(24)});Avalonia.Controls.Grid.SetRow(content,1);center.Children.Add(content);Avalonia.Controls.Grid.SetColumn(center,2);grid.Children.Add(center);
        if(n.Children[1].Kind==ViewKind.Catalog){
            var key=(c as IDownloadExtensionContext)?.CurrentPage??h.Children[0].Text;
            var offset=desktopCatalogOffsets.GetValueOrDefault(key);
            void Remember(object? sender,ScrollChangedEventArgs args)=>desktopCatalogOffsets[key]=content.Offset;
            grid.AttachedToVisualTree+=(_,_)=>Dispatcher.UIThread.Post(()=>{
                if(content.Parent==null)return;
                // Restore after the selected card's queued focus/BringIntoView.
                content.Offset=offset;content.ScrollChanged+=Remember;
            },DispatcherPriority.Background);
            grid.DetachedFromVisualTree+=(_,_)=>content.ScrollChanged-=Remember;
        }
        var pane=new ContentControl{ClipToBounds=true};Avalonia.Controls.Grid.SetColumn(pane,3);grid.Children.Add(pane);
        void Details(){
            var toggle=Ui.IconButton(shell.LibraryDetails?"Скрыть правую панель":"Показать правую панель",shell.LibraryDetails?"chevron-right":"chevron-left",()=>{shell.LibraryDetails=!shell.LibraryDetails;Details();});
            grid.SetPanels(0,0,shell.LibraryDetails?312:32,true);
            if(!shell.LibraryDetails){toggle.VerticalAlignment=VerticalAlignment.Top;toggle.Margin=new Thickness(0,8,0,0);pane.Content=toggle;return;}
            var layout=new Grid{RowDefinitions=new RowDefinitions("48,*"),Width=312,HorizontalAlignment=HorizontalAlignment.Left};layout.Children.Add(new Border{Child=Ui.Grid("*,32",Ui.Text("Свойства","section"),toggle),Padding=new Thickness(16,8,0,8)});
            var scroll=Ui.Scroll(new Border{Child=Render(n.Children[2],c,268),Padding=new Thickness(16)});Avalonia.Controls.Grid.SetRow(scroll,1);layout.Children.Add(scroll);pane.Content=new Border{Child=layout,Background=AppTheme.Brush("surface"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(1,0,0,0)};
        }
        Details();return grid;
    }
    Control TouchWorkspace(ViewNode n,IExtensionContext c,double width){
        var key=(c as IDownloadExtensionContext)?.CurrentPage??n.Children[0].Children[0].Text;
        if(!touchWorkspaces.TryGetValue(key,out var state))touchWorkspaces[key]=state=new();
        var grid=new Grid{Name="Workspace",RowDefinitions=new("Auto,*"),ClipToBounds=true};
        var detail=new Border{IsVisible=state.Visible,Width=Math.Min(320,Math.Max(220,width-24)),HorizontalAlignment=HorizontalAlignment.Right,Background=AppTheme.Brush("surface"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(1,0,0,0)};
        var h=n.Children[0];var caption=Render(h.Children[0],c,width);if(caption is TextBlock title){title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.VerticalAlignment=VerticalAlignment.Center;}
        var rendered=Render(n.Children[1],c,width);var content=Ui.Scroll(n.Children[1].Kind==ViewKind.Catalog?rendered:new Border{Child=rendered,Padding=new Thickness(16)});Avalonia.Controls.Grid.SetRow(content,1);
        var allActions=h.Children.Skip(1).ToArray();var primary=allActions.Where(a=>a.Icon is "plus" or "download").Take(2).ToArray();
        var actions=primary.Select(a=>Render(a,c,width)).ToList();
        var more=Ui.IconButton("Действия библиотеки","dots",()=>{});
        more.Click+=(_,_)=>{
            var popup=new Flyout{Placement=PlacementMode.BottomEdgeAlignedRight};var menu=Ui.Column(4);
            foreach(var action in allActions.Except(primary)){
                if(action.Kind!=ViewKind.Button){menu.Children.Add(Render(action,c,width));continue;}
                var button=Ui.Button(action.Text,()=>{popup.Hide();shell.Guard(()=>action.Click?.Invoke());},"flat");button.IsEnabled=action.Enabled;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Content=Ui.IconLabel(action.Icon.Length>0?action.Icon:"list",action.Text);menu.Children.Add(button);
            }
            var propertiesButton=Ui.Button("Свойства",()=>{popup.Hide();state.Visible=detail.IsVisible=true;Motion.Enter(detail);},"flat");propertiesButton.Content=Ui.IconLabel("file-text","Свойства");propertiesButton.HorizontalAlignment=HorizontalAlignment.Stretch;menu.Children.Add(propertiesButton);
            popup.Content=new Border{Child=Ui.Scroll(menu),Padding=new Thickness(4),MinWidth=220,MaxWidth=Math.Max(220,width-24),MaxHeight=Math.Max(96,grid.Bounds.Height-56)};popup.ShowAt(more);
        };
        actions.Add(more);
        grid.Children.Add(new Border{Child=Ui.Grid("Auto,*,Auto",shell.NavigationControl()??new Border(),caption,Ui.Inline(0,actions.ToArray())),Padding=new Thickness(4,0),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)});grid.Children.Add(content);
        var propertiesTitle=Ui.Text("Свойства","section");propertiesTitle.VerticalAlignment=VerticalAlignment.Center;
        var pane=new Grid{RowDefinitions=new("Auto,*")};pane.Children.Add(Ui.Grid("*,Auto",propertiesTitle,Ui.IconButton("Скрыть свойства","x",()=>state.Visible=detail.IsVisible=false)));
        var properties=Ui.Scroll(new Border{Child=Render(n.Children[2],c,Math.Max(180,detail.Width-44)),Padding=new Thickness(16)});Avalonia.Controls.Grid.SetRow(properties,1);pane.Children.Add(properties);detail.Child=pane;Avalonia.Controls.Grid.SetRow(detail,1);grid.Children.Add(detail);
        grid.AttachedToVisualTree+=(_,_)=>{
            shell.WorkspaceBack(grid,()=>{if(!detail.IsVisible)return false;state.Visible=detail.IsVisible=false;return true;});
            Dispatcher.UIThread.Post(()=>{if(properties.Parent==null)return;properties.Offset=state.Offset;properties.ScrollChanged+=(_,_)=>state.Offset=properties.Offset;},DispatcherPriority.Loaded);
        };grid.DetachedFromVisualTree+=(_,_)=>shell.WorkspaceBack(grid,null);
        return grid;
    }
}
