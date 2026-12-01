using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;

internal sealed class LibraryFeature {
    string category="Все видео";
    bool list;
    const string Section="media.video:section",Home="media.video:library.home",Detail="media.video:library.detail";
    sealed record Film(string Id,string Title,string Year,string Genre,string Position,bool Local);
    readonly Film[] films=[new("spring","Spring","2019","Фэнтези","3:12",true),new("sintel","Sintel","2010","Приключения","8:26",true),new("steel","Tears of Steel","2012","Фантастика","0:00",false),new("bunny","Big Buck Bunny","2008","Комедия","0:00",true)];
    static Dictionary<string,string> Args(Film f)=>new() { ["mediaId"]=f.Id,["title"]=f.Title,["image"]=f.Id,["local"]=f.Local.ToString().ToLowerInvariant(),["position"]=f.Position };
    public void Register(IExtensionRegistrar r) {
        r.AddNavigation(new("media.video:library.nav",Section,Home,"Медиатека",10));
        r.AddPage(new(Home,Section,"Медиатека",Library));
        r.AddPage(new(Detail,Section,"Сведения о видео",Details));
    }
    ViewNode Library(IExtensionContext c) {
        var nodes=new List<ViewNode>{Text("Медиатека","h1"),Text("Ваши фильмы, сериалы и сохранённые истории.","muted")};
        if(category=="Все видео"&&string.IsNullOrWhiteSpace(c.Search)) {
            nodes.Add(Text("Продолжить просмотр","h2"));
            nodes.Add(Grid(c.Compact?1:2,films.Take(2).Select(f=>Frame(Grid(c.Compact?1:2,
                Image(f.Id,"Постер "+f.Title,140),Column(Text(f.Title,"title"),Text("Остановились на "+f.Position,"metric"),
                Actions("video.playback",Args(f),"Просмотр недоступен для этого материала"))))).ToArray()));
        }
        nodes.Add(Row(new[]{"Все видео","Фильмы","Сериалы"}.Select(name=>Button(name,()=>{category=name;c.Refresh();},category==name?"active":"flat")).ToArray()));
        nodes.Add(Row(Button(list?"Обложки":"Список",()=>{list=!list;c.Refresh();},"flat")));
        var items=category=="Сериалы"?[]:films.Where(f=>f.Title.Contains(c.Search,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(items.Length==0)nodes.Add(Frame(Text("Нет подходящих материалов","h2"),Text("Измените поиск или подкатегорию. Новые серии появятся после добавления файлов.","muted")));
        else nodes.Add(Grid(list||c.Compact?1:4,items.Select(f=>Frame(
            Image(f.Id,"Постер "+f.Title,list?100:c.Compact?240:320),
            Button(f.Title,()=>c.Navigate(Detail,Args(f)),"flat") with {Role="title"},Text(f.Year+" / "+f.Genre,"label"),
            Text(f.Local?"На устройстве":"Домашний ПК","muted"))).ToArray()));
        nodes.Add(Text("Пример библиотеки. Файлы и позиции демонстрационные; обложки Blender с атрибуцией в комплекте.","small"));
        return Column(nodes.ToArray());
    }
    ViewNode Details(IExtensionContext c) {
        var id=c.Arguments.GetValueOrDefault("mediaId");var f=films.FirstOrDefault(f=>f.Id==id);
        if(f==null)return Text("Материал не найден");
        return Column(Button("В медиатеку",()=>c.Navigate(Home),"flat"),
            Grid(c.Compact?1:2,Image(f.Id,"Постер "+f.Title,320),Column(Text(f.Title,"display"),Text(f.Year+" / "+f.Genre,"label"),
            Actions("video.playback",Args(f)),Actions("video.organization",Args(f)),
            Text(f.Local?"Копия доступна на устройстве. В этой базе используется только пример.":"Копия находится на домашнем ПК.","muted"))),
            Text("Файлы","h2"),Frame(Text(f.Title+".mkv"),Text("1080p / "+(f.Local?"На устройстве":"Домашний ПК"),"muted")));
    }
}
