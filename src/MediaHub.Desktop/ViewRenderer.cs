using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

sealed partial class ViewRenderer(IViewHost shell) {
    public Control Render(ViewNode node,IExtensionContext context)=>Render(node,context,shell.BodyWidth);
    internal Control Render(ViewNode node,IExtensionContext context,double width) {
        Control result=node.Kind switch {
            ViewKind.Workspace=>Workspace(node,context,width),
            ViewKind.Catalog=>Catalog(node,context,width),
            ViewKind.MediaCard=>MediaCard(node,context),
            ViewKind.Tree=>Tree(node),
            ViewKind.Column=>Ui.Column(node.Style=="navigation"?4:20,node.Children.Select(n=>Render(n,context,width)).ToArray()),
            ViewKind.Row=>Ui.Row(node.Children.Select(n=>Render(n,context,width)).ToArray()),
            ViewKind.Grid=>Grid(node,context,width),
            ViewKind.Frame=>Ui.Box(Ui.Column(12,node.Children.Select(n=>Render(n,context,Math.Max(160,width-32))).ToArray())),
            ViewKind.Text=>Text(node),
            ViewKind.Browser or ViewKind.WebBrowser=>Ui.Text("Встроенный браузер удалён. Ссылки открываются браузером системы.","muted"),
            ViewKind.Image=>node.Value.StartsWith("extension:",StringComparison.Ordinal)?PackageImage(node,context):Ui.Image(node.Value,node.Text,node.Number),
            ViewKind.MediaCover=>Cover(node,context),
            ViewKind.LocalPlayer=>shell.Player(node,context),
            ViewKind.DocumentReader=>shell.Reader(node,context),
            ViewKind.Button=>node.Icon.Length>0?Ui.IconButton(node.Text,node.Icon,()=>shell.Guard(()=>node.Click?.Invoke())):Ui.Button(node.Text,()=>shell.Guard(()=>node.Click?.Invoke()),node.Style,node.Role=="title"?"title":"control"),
            ViewKind.Input=>Input(node),
            ViewKind.Select=>Select(node),
            ViewKind.Check=>Check(node),
            ViewKind.Progress=>Progress(node),
            ViewKind.Slider=>Slider(node),
            ViewKind.Rule=>new Border{Height=1,Background=AppTheme.Brush("divider")},
            ViewKind.ActionSlot=>Actions(node),
            _=>throw new NotSupportedException("Unknown view primitive")
        };
        if(result is Button button&&node.Arguments.TryGetValue("icon",out var icon))button.Content=Ui.IconLabel(icon,node.Text);
        result.IsEnabled=node.Enabled;if(result is Button)result.MaxWidth=width;return result;
    }
    Control Cover(ViewNode node,IExtensionContext context){
        var image=new Image{Height=200*Ui.Scale,Stretch=Avalonia.Media.Stretch.Uniform};AutomationProperties.SetName(image,node.Text);bool detached=false;Avalonia.Media.Imaging.Bitmap? bitmap=null;
        image.DetachedFromVisualTree+=(_,_)=>{detached=true;bitmap?.Dispose();bitmap=null;};
        if(context is ILibraryContext bridge&&bridge.Library is {} library){var scope=bridge.Scope;_=scope.RunAsync(async ct=>{
            var bytes=await library.CoverAsync(node.Value,ct);if(!bytes.Success)return;
            try{using var stream=new MemoryStream(bytes.Value!);var decoded=Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream,600);Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(detached||!scope.IsCurrent){decoded.Dispose();return;}bitmap=decoded;image.Source=decoded;});}
            catch(Exception e)when(e is not OutOfMemoryException){}
        });}
        return image;
    }
    Control PackageImage(ViewNode node,IExtensionContext context){
        var image=new Image{Height=Math.Clamp(node.Number,40,360),Stretch=Avalonia.Media.Stretch.Uniform};AutomationProperties.SetName(image,node.Text);
        if(context is not IExtensionAssetContext assets)return Ui.Text(node.Text,"caption");
        bool detached=false;Avalonia.Media.Imaging.Bitmap? bitmap=null;image.DetachedFromVisualTree+=(_,_)=>{detached=true;bitmap?.Dispose();bitmap=null;};
        _=assets.Scope.RunAsync(async ct=>{
            var result=await assets.ReadAssetAsync(node.Value[10..],ct);if(!result.Success)return;
            try{var bytes=result.Value!;if(!MediaHub.Hosting.PackageAssets.Dimensions(bytes,out int width,out _))return;using var stream=new MemoryStream(bytes);var decoded=Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream,Math.Min(600,width));
                Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(detached||!assets.Scope.IsCurrent){decoded.Dispose();return;}bitmap=decoded;image.Source=decoded;});}
            catch(Exception e)when(e is not OutOfMemoryException){}
        });return image;
    }
    static Control Text(ViewNode n){
        return Typography.Text(n.Text,n.Role,n.Role=="reading"&&n.Number>0?n.Number:1);
    }
    Control Grid(ViewNode n,IExtensionContext c,double width) {
        var columns=Math.Clamp(n.Columns,1,Math.Max(1,Math.Min(8,(int)(width/(240*Ui.Scale)))));var grid=new Grid{ColumnDefinitions=new ColumnDefinitions(string.Join(',',Enumerable.Repeat("*",columns)))};
        for(int i=0;i<(n.Children.Count+columns-1)/columns;i++)grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for(int i=0;i<n.Children.Count;i++){var child=Render(n.Children[i],c,Math.Max(160,width/columns-12));child.Margin=new Thickness(i%columns==0?0:12,0,0,16);Avalonia.Controls.Grid.SetColumn(child,i%columns);Avalonia.Controls.Grid.SetRow(child,i/columns);grid.Children.Add(child);}return grid;
    }
    Control Input(ViewNode n){var previous=n.Value;var input=new TextBox{Text=n.Value,FontSize=Typography.Size("input")};AutomationProperties.SetName(input,n.Text);input.TextChanged+=(_,_)=>{var value=input.Text??"";if(value==previous)return;previous=value;shell.Guard(()=>n.Change?.Invoke(value));};return Ui.Column(8,Ui.Text(n.Text,"label"),input);}
    Control Select(ViewNode n){var select=new ComboBox{ItemsSource=n.Options,SelectedItem=n.Value,FontSize=Typography.Size("input"),HorizontalAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(select,n.Text);select.SelectionChanged+=(_,_)=>{if(select.SelectedItem is string value)shell.Guard(()=>n.Change?.Invoke(value));};return Ui.Column(8,Ui.Text(n.Text,"label"),select);}
    Control Check(ViewNode n){var check=Ui.Check(n.Text,bool.Parse(n.Value));check.IsCheckedChanged+=(_,_)=>shell.Guard(()=>n.Change?.Invoke((check.IsChecked==true).ToString()));return check;}
    static Control Progress(ViewNode n){var progress=new ProgressBar{Minimum=0,Maximum=100,Value=Math.Clamp(n.Number,0,100),Height=4};AutomationProperties.SetName(progress,n.Text);return Ui.Column(8,Ui.Text(n.Text,"metric"),progress);}
    Control Slider(ViewNode n){var slider=new Slider{Minimum=0,Maximum=100,Value=n.Number,MinHeight=44};AutomationProperties.SetName(slider,n.Text);slider.ValueChanged+=(_,_)=>shell.Guard(()=>n.Change?.Invoke(slider.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));return Ui.Column(8,Ui.Text(n.Text,"label"),slider);}
    Control Actions(ViewNode node) {
        var actions=shell.Registry.Actions(node.Value,node.Arguments);
        if(actions.Count==0)return Ui.Text(node.Text,"small");
        return Ui.Row(actions.Select(a=>(Control)Ui.Button(a.Contribution.Title,()=>shell.Guard(()=>a.Contribution.Execute(shell.Context(a.OwnerId),node.Arguments)),a.Contribution.Style)).ToArray());
    }
}
