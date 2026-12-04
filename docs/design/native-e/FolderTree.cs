using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    readonly Dictionary<string,bool> expandedFolders=new();
    Control SideBar()
    {
        nav.Clear();
        Button N(string id,string label,string icon,Action action,bool active=false)
        {var b=Kit.Button(label,action,icon,flat:true);b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Background=Kit.Brush(active?"selected":"sidebar");nav[id]=b;return b;}
        var sections=Kit.Column(4,Kit.Text("Видео","section"),
            N("library","Медиатека","list",()=>{folder="";filter="all";Navigate("library");},page=="library"&&folder==""&&filter=="all"),
            N("continue","Не досмотрено","history",()=>{folder="";filter="continue";Navigate("library");},filter=="continue"&&page=="library"),
            N("downloads","Загрузки","download",()=>Navigate("downloads"),page=="downloads"),
            N("sites","Свои ссылки","link",()=>Navigate("sites"),page=="sites"));
        var tree=new TreeView{Background=Kit.Brush("sidebar"),Foreground=Kit.Brush("ink"),BorderThickness=new Thickness(0),FontFamily=Kit.Font(),FontSize=13};
        AutomationProperties.SetName(tree,"Папки медиатеки");
        ScrollViewer.SetHorizontalScrollBarVisibility(tree,Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        var paths=new SortedSet<string>(StringComparer.Ordinal);
        foreach(var f in Samples.Films)
        {
            var parts=f.Folder.Split('/');for(var i=1;i<=parts.Length;i++)paths.Add(string.Join('/',parts.Take(i)));
        }
        TreeViewItem? selectedFolder=null;
        var nodes=new List<TreeViewItem>();
        void SelectionColors()
        {
            foreach(var node in nodes)
            {
                var header=(Grid)node.Header!;var icon=Kit.Icon("folder",ReferenceEquals(tree.SelectedItem,node)?"accentInk":"ink");icon.Margin=new Thickness(0,0,8,0);header.Children[0]=icon;
                ((TextBlock)header.Children[1]).Foreground=Kit.Brush(ReferenceEquals(tree.SelectedItem,node)?"accentInk":"ink");
            }
        }
        TreeViewItem Node(string path)
        {
            var name=path.Split('/').Last();var icon=Kit.Icon("folder");icon.Margin=new Thickness(0,0,8,0);
            var label=Kit.Text(name,"supporting");label.ClearValue(TextBlock.ForegroundProperty);label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
            var header=Kit.Grid("Auto,*",icon,label);header.Width=Math.Max(48,132-path.Count(c=>c=='/')*16);ToolTip.SetTip(header,path);
            var item=new TreeViewItem{Header=header,Tag=path,IsExpanded=expandedFolders.GetValueOrDefault(path,true)};
            nodes.Add(item);
            AutomationProperties.SetName(item,path);
            foreach(var child in paths.Where(p=>p.StartsWith(path+"/",StringComparison.Ordinal)&&!p[(path.Length+1)..].Contains('/')))item.Items.Add(Node(child));
            item.PropertyChanged+=(_,e)=>{if(e.Property==TreeViewItem.IsExpandedProperty)expandedFolders[path]=item.IsExpanded;};
            if(folder==path)selectedFolder=item;
            return item;
        }
        foreach(var path in paths.Where(p=>!p.Contains('/')))tree.Items.Add(Node(path));
        tree.SelectedItem=selectedFolder;
        SelectionColors();
        tree.SelectionChanged+=(_,_)=>{
            if(tree.SelectedItem is not TreeViewItem{Tag:string path})return;
            SelectionColors();
            folder=path;filter="all";editingMetadata=false;
            if(page!="library"){Navigate("library");return;}
            RenderLibrary();foreach(var b in nav.Values)b.Background=Kit.Brush("sidebar");
        };
        var folders=Kit.Column(8,Kit.Text("Папки Media","supporting","muted"),tree,Kit.Button("Новая папка",ShowFolder,"plus",flat:true));folders.Margin=new Thickness(0,20,0,0);
        return Kit.Panel(Kit.Scroll(Kit.Column(4,sections,folders)),"sidebar",new Thickness(8,16),new Thickness(0,0,1,0));
    }
}
