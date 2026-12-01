using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class LibraryFeature {
    const string Home="media.video:library.home";
    MediaDirectorySnapshot? snapshot;string? folder;string newFolder="",notice="",openRequest="";Fault? readError,createError;
    long generation=-1,request;bool loading,busy,presentedLoading;int filePage;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:library.nav","media.video:section",Home,"Медиатека",10));
        r.AddPage(new(Home,"media.video:section","Медиатека",Page));
        r.AddPage(new("media.video:library.detail","media.video:section","Сведения о видео",c=>Column(Text("Сведения о видео","h1"),Text("Локальное видео не выбрано."),Button("В медиатеку",()=>c.Navigate(Home)))));
    }
    static void Refresh(IMediaDirectoryContext c){if(c.CurrentPage==Home)c.Refresh();}
    void Bind(IExtensionContext c){
        if(c is not IMediaDirectoryContext bridge||bridge.MediaDirectory is not {} service||generation==bridge.Scope.Generation)return;
        generation=bridge.Scope.Generation;request++;snapshot=null;folder=null;openRequest="";filePage=0;loading=false;busy=false;readError=null;createError=null;
        Read(bridge,service);
        _=bridge.Scope.RunAsync(async ct=>{while(!ct.IsCancellationRequested){await Task.Delay(2000,ct);bridge.Post(()=>{if(bridge.CurrentPage==Home&&!loading&&!busy)Read(bridge,service);});}});
    }
    void Read(IMediaDirectoryContext c,IMediaDirectory service,bool refreshOnComplete=false){
        long ticket=++request;var selected=folder;loading=true;
        _=c.Scope.RunAsync(async ct=>{
            var result=await service.ReadAsync(selected,ct);
            c.Post(()=>{
                if(ticket!=request)return;refreshOnComplete|=presentedLoading;presentedLoading=false;loading=false;
                if(result.Success){var next=result.Value!;bool changed=snapshot==null||snapshot.DisplayPath!=next.DisplayPath||snapshot.Folder!=next.Folder||snapshot.Truncated!=next.Truncated||!snapshot.Folders.SequenceEqual(next.Folders)||!snapshot.Files.SequenceEqual(next.Files)||readError!=null;snapshot=next;readError=null;if(changed||refreshOnComplete)Refresh(c);}
                else if(result.Error?.Code=="not-found"&&selected!=null){folder=null;filePage=0;notice="Выбранная папка удалена. Показаны все видео.";Read(c,service);Refresh(c);}
                else{bool changed=readError!=result.Error;readError=result.Error;if(changed||refreshOnComplete)Refresh(c);}
            });
        });
    }
    void Select(IExtensionContext c,string? selected){
        folder=selected;filePage=0;notice="";readError=null;if(c is IMediaDirectoryContext bridge&&bridge.MediaDirectory is {} service)Read(bridge,service,true);c.Refresh();
    }
    void Create(IExtensionContext c){
        if(c is not IMediaDirectoryContext bridge||bridge.MediaDirectory is not {} service)return;
        var name=newFolder.Trim();busy=true;createError=null;c.Refresh();
        _=bridge.Scope.RunAsync(async ct=>{var result=await service.CreateFolderAsync(name,ct);bridge.Post(()=>{busy=false;if(result.Success){newFolder="";folder=result.Value!.Name;filePage=0;Read(bridge,service,true);}else createError=result.Error;Refresh(bridge);});});
    }
    ViewNode Page(IExtensionContext c){
        Bind(c);
        if(c.Arguments.TryGetValue("request",out var open)&&open!=openRequest&&c is IMediaDirectoryContext target&&target.MediaDirectory is {} directory){openRequest=open;folder=c.Arguments.GetValueOrDefault("folder");filePage=0;Read(target,directory,true);}
        presentedLoading=loading;bool available=c is IMediaDirectoryContext bridge&&bridge.MediaDirectory!=null;
        var rows=new List<ViewNode>{Text("Медиатека","h1"),Text("Папки и видео из отдельного медиакаталога Media рядом с программой.","muted")};
        if(snapshot!=null)rows.Add(Text(snapshot.DisplayPath,"small"));
        rows.Add(Row(Button("Обновить папки",()=>{if(c is IMediaDirectoryContext b&&b.MediaDirectory is {} s)Read(b,s,true);c.Refresh();},enabled:available&&!loading&&!busy),Button("Открыть загрузки",()=>c.Navigate("media.video:downloads.home"),"primary")));
        var folders=new List<ViewNode>{Button("Все видео",()=>Select(c,null),folder==null?"active":"flat")};
        if(snapshot!=null)folders.AddRange(snapshot.Folders.Select(f=>Button(f.Name,()=>Select(c,f.Name),folder==f.Name?"active":"flat")));
        rows.Add(Row(folders.ToArray()));
        if(notice.Length>0)rows.Add(Text(notice,"status"));
        if(readError!=null)rows.Add(Text(readError.Message,"error"));
        if(!available)rows.Add(Text("Медиакаталог недоступен в этом профиле.","muted"));
        else if(snapshot==null||snapshot.Folder!=folder)rows.Add(Text(loading?"Читаем папки и видео…":"Обновите список папок.","status"));
        else{
            rows.Add(Text(folder??"Все видео","h2"));
            var files=snapshot.Files.Where(f=>string.IsNullOrWhiteSpace(c.Search)||f.RelativeName.Contains(c.Search,StringComparison.CurrentCultureIgnoreCase)).ToArray();
            filePage=Math.Clamp(filePage,0,Math.Max(0,(files.Length-1)/25));
            if(files.Length==0)rows.Add(Frame(Text(c.Search.Length>0?"Видео не найдены":"Здесь пока нет видео","h2"),Text(c.Search.Length>0?"Попробуйте другое название.":"Поместите видео в медиакаталог или выберите его папку при загрузке. Подпапки появятся в списке автоматически.","muted")));
            foreach(var file in files.Skip(filePage*25).Take(25))rows.Add(Frame(Text(Path.GetFileName(file.RelativeName),"title"),Text(file.RelativeName,"small"),Text((file.Bytes/1024d/1024).ToString("0.##")+" МБ","metric")));
            if(files.Length>25)rows.Add(Row(Button("Предыдущие видео",()=>{filePage--;c.Refresh();},enabled:filePage>0),Text((filePage+1)+" / "+((files.Length+24)/25),"label"),Button("Следующие видео",()=>{filePage++;c.Refresh();},enabled:(filePage+1)*25<files.Length)));
            if(snapshot.Truncated)rows.Add(Text("Показана часть большого каталога. Выберите отдельную папку, чтобы сузить список.","status"));
        }
        rows.Add(Frame(Text("Новая папка медиакаталога","h2"),Input("Название новой папки",newFolder,v=>newFolder=v),createError!=null?Text(createError.Message,"error"):Column(),Button(busy?"Создаём папку…":"Создать папку",()=>Create(c),enabled:available&&!busy)));
        return Column(rows.ToArray());
    }
}
