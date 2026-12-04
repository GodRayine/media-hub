using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed partial class LibraryFeature {
    Guid selectedVideo;bool continueOnly,reverseOrder,editing;
    ViewNode Icon(string label,string icon,Action click)=>Button(label,click) with{Icon=icon};
    internal ViewNode Navigation(IExtensionContext c){
        Bind(c);var current=(c as IDownloadExtensionContext)?.CurrentPage??Home;
        ViewNode Nav(string title,string icon,Action click)=>Button(title,click,title=="Медиатека"&&current==Home&&folder==null&&!continueOnly||title=="Не досмотрено"&&current==Home&&continueOnly||title=="Загрузки"&&current=="media.video:downloads.home"||title=="Свои ссылки"&&current=="media.video:sites.home"?"active":"flat") with{Icon="",Arguments=new Dictionary<string,string>{{"icon",icon}}};
        var allGroups=snapshot.Groups.Concat(snapshot.Videos.Where(v=>v.DisplayPath.StartsWith(snapshot.MediaPath+Path.DirectorySeparatorChar,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)).Select(v=>{var path=Path.GetRelativePath(snapshot.MediaPath,Path.GetDirectoryName(v.DisplayPath)!).Replace(Path.DirectorySeparatorChar,'/');return new LibraryGroup("media:"+(path=="."?"":path),path=="."?"Media":path);})).DistinctBy(g=>g.Key).OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase);
        var groups=allGroups.Select(g=>Button(g.Name,()=>{Select(c,g.Key);c.Navigate(Home);},folder==g.Key?"active":"flat") with{Value=g.Key}).ToArray();
        return Column(Text("Видео","section"),
            Nav("Медиатека","list",()=>{continueOnly=false;Select(c,null);c.Navigate(Home);}),
            Nav("Не досмотрено","history",()=>{continueOnly=true;Select(c,null);c.Navigate(Home);}),
            Nav("Загрузки","download",()=>c.Navigate("media.video:downloads.home")),
            Nav("Свои ссылки","link",()=>c.Navigate("media.video:sites.home")),
            Text("Папки Media","caption"),new(ViewKind.Tree){Children=groups,Value=folder??""},
            Nav("Новая папка","plus",()=>ShowNewFolder(c))) with{Style="navigation",Arguments=new Dictionary<string,string>{{"summary",snapshot.Videos.Count+" видео · Папки и файлы на этом устройстве"}}};
    }
    void ShowNewFolder(IExtensionContext c,bool reset=true){
        if(reset){error=null;notice="";}
        c.ShowDialog("Новая папка",Column(Input("Название новой папки",newFolder,v=>newFolder=v),Button("Создать папку",()=>{
            if(c is not ILibraryContext bridge||bridge.MediaDirectory==null||busy)return;
            busy=true;error=null;ShowNewFolder(c,false);
            _=bridge.Scope.RunAsync(async ct=>{var result=await bridge.MediaDirectory.CreateFolderAsync(newFolder.Trim(),ct);bridge.Post(()=>{busy=false;if(result.Success){folder="media:"+result.Value!.Name;newFolder="";c.CloseDialog();c.Navigate(Home);}else{error=result.Error;ShowNewFolder(c,false);}});});
        },"primary",!busy),Feedback()));
    }
    bool InFolder(LibraryVideo v,string key){var target=Path.Combine(snapshot.MediaPath,key[6..].Replace('/',Path.DirectorySeparatorChar));return v.DisplayPath.StartsWith(target.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);}
    ViewNode Page(IExtensionContext c){
        Bind(c);
        if(c.Arguments.TryGetValue("request",out var open)&&open!=openRequest){openRequest=open;folder=c.Arguments.TryGetValue("folder",out var chosen)?"media:"+chosen:null;filePage=0;}
        var videos=snapshot.Videos.Where(v=>(folder==null||folder.StartsWith("media:")?folder==null||InFolder(v,folder):v.Group==folder)&&(!c.Arguments.TryGetValue("series",out var series)||v.Metadata.Title.Equals(series,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))&&(!duplicatesOnly||v.Copies>1)&&(!continueOnly||v.Progress is {PositionMs:>0,Watched:false})&&(string.IsNullOrWhiteSpace(c.Search)||(v.Metadata.Title+" "+v.FileName+" "+Episode(v)).Contains(c.Search,StringComparison.CurrentCultureIgnoreCase))).OrderBy(v=>v.Metadata.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(v=>v.FileName).ToArray();
        if(reverseOrder)Array.Reverse(videos);
        var selected=videos.FirstOrDefault(v=>v.Id==selectedVideo)??videos.FirstOrDefault();selectedVideo=selected?.Id??Guid.Empty;
        var heading=folder==null?(continueOnly?"Не досмотрено":"Вся медиатека"):snapshot.Groups.FirstOrDefault(g=>g.Key==folder)?.Name??"Папка";
        var header=Row(Text(heading,"section"),Icon("Импортировать","plus",()=>c.Navigate("media.video:organization.import")),Icon("Торрент / magnet","download",()=>c.Navigate("media.video:downloads.add")),Icon("Действия медиатеки","dots",()=>c.ShowDialog("Действия медиатеки",Column(Button(reverseOrder?"По названию: А → Я":"По названию: Я → А",()=>{reverseOrder=!reverseOrder;c.CloseDialog();c.Refresh();}),Button("Обновить папки",()=>{c.CloseDialog();Run(c,(b,ct)=>b.Library!.RefreshAsync(false,ct));}),Button("Проверить файлы",()=>{c.CloseDialog();Run(c,(b,ct)=>b.Library!.RefreshAsync(true,ct));}),Check("Только дубликаты",duplicatesOnly,v=>{duplicatesOnly=v;c.CloseDialog();c.Refresh();}),Recovery(c),Feedback()))));
        ViewNode content;
        if(!loaded)content=Column(Text("Читаем сохранённый каталог…","status"),Feedback());
        else if(videos.Length==0){bool filtered=folder!=null||continueOnly||duplicatesOnly||!string.IsNullOrWhiteSpace(c.Search);content=Column(Text(filtered?"Ничего не найдено":"Добавьте первое видео","section"),Text(filtered?"Измените поиск или выбранную папку.":"Выберите видео на устройстве или добавьте торрент-ссылку.","supporting"),Button(filtered?"Показать всю медиатеку":"Импортировать видео",()=>{if(filtered){folder=null;continueOnly=false;duplicatesOnly=false;c.Navigate(Home);}else c.Navigate("media.video:organization.import");},"primary"),Feedback());}
        else{
            filePage=Math.Clamp(filePage,0,Math.Max(0,(videos.Length-1)/100));
            var cards=videos.Skip(filePage*100).Take(100).Select(v=>new ViewNode(ViewKind.MediaCard){Text=v.Metadata.Title,Value=v.Metadata.CoverKey,Style=selectedVideo==v.Id?"active":"flat",Arguments=new Dictionary<string,string>{{"id",v.Id.ToString("N")},{"caption",Episode(v)+"   "+(v.Progress is {DurationMs:>0} p?TimeSpan.FromMilliseconds(p.DurationMs).ToString(@"hh\:mm\:ss"):Size(v.Bytes))},{"badge",v.Progress is {Watched:true}?"Просмотрено":v.Progress is {PositionMs:>0} progress?"Начато · "+TimeSpan.FromMilliseconds(progress.PositionMs).ToString(@"hh\:mm\:ss"):""}},Click=()=>{selectedVideo=v.Id;editing=false;c.Refresh();},Activate=()=>{if(v.Availability=="available")c.Navigate("media.video:playback.player",new Dictionary<string,string>{{"id",v.Id.ToString()},{"local","true"},{"autoplay","true"}});else{selectedVideo=v.Id;c.Refresh();}}}).ToArray();
            content=new(ViewKind.Catalog){Children=cards};
            if(videos.Length>100)content=Column(content,Row(Button("Предыдущие видео",()=>{filePage--;c.Refresh();},enabled:filePage>0),Button("Следующие видео",()=>{filePage++;c.Refresh();},enabled:(filePage+1)*100<videos.Length)));
        }
        var inspector=selected==null?Text("Нет выбранного видео","section"):editing?Inspector(c,selected):Column(selected.Metadata.CoverKey.Length>0?MediaCover(selected.Metadata.CoverKey,"Обложка: "+selected.Metadata.Title):Column(),Text(selected.Metadata.Title,"display"),Text(Episode(selected)+"   "+Size(selected.Bytes),"supporting"),Text("О видео","section"),Text(selected.Metadata.Description.Length>0?selected.Metadata.Description:"Описание пока не добавлено."),Text("Файл","section"),Text(selected.FileName,"supporting"),Text(selected.DisplayPath,"caption"),Text(Progress(selected),"status"),Text(selected.Availability=="available"?"Файл доступен":"Файл отсутствует или недоступен.","status"),Button("Сведения и название",()=>{editing=true;c.Refresh();}),
            selected.Progress is {DurationMs:>0}?Button(selected.Progress.Watched?"Отметить непросмотренным":"Отметить просмотренным",()=>Run(c,(b,ct)=>((IPlaybackLibraryContext)b).SetWatchStateAsync(selected.Id,selected.Version,!selected.Progress.Watched,selected.Progress.Watched,ct)),enabled:!busy&&c is IPlaybackLibraryContext):Column(),Feedback());
        return new(ViewKind.Workspace){Children=[header,content,inspector],Arguments=new Dictionary<string,string>{{"summary",videos.Length+" видео · Папки и файлы на этом устройстве"}}};
    }
    ViewNode Recovery(IExtensionContext c)=>Column(snapshot.Operations.Select(op=>Frame(Text(op.Name,"title"),Text(op.Message,"status"),Row(op.CanResume?Button("Продолжить: "+op.Name,()=>Run(c,(b,ct)=>b.Library!.ResumeAsync(op.Id,false,ct)),enabled:!busy):Column(),op.CanRestore?Button("Восстановить: "+op.Name,()=>Run(c,(b,ct)=>b.Library!.ResumeAsync(op.Id,true,ct)),enabled:!busy):Column()))).ToArray());
}
