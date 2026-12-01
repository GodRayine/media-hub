using System.Globalization;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed partial class LibraryFeature {
    VideoMetadata? editBaseline;
    bool Dirty()=>editBaseline!=null&&(editTitle!=editBaseline.Title||editSeason!=(editBaseline.Season?.ToString()??"")||editEpisode!=(editBaseline.Episode?.ToString()??"")||editYear!=(editBaseline.Year?.ToString()??"")||editDescription!=editBaseline.Description);
    Guid boundVideo;string editVersion="",editTitle="",editSeason="",editEpisode="",editYear="",editDescription="",relativeName="";OrganizationPlan? organization;
    void Fields(LibraryVideo video){boundVideo=video.Id;editBaseline=video.Metadata;editVersion=video.Version;editTitle=video.Metadata.Title;editSeason=video.Metadata.Season?.ToString()??"";editEpisode=video.Metadata.Episode?.ToString()??"";editYear=video.Metadata.Year?.ToString()??"";editDescription=video.Metadata.Description;relativeName=video.SuggestedRelativeName;organization=null;}
    void Updated(LibraryVideo video){snapshot=snapshot with{Videos=snapshot.Videos.Select(v=>v.Id==video.Id?video:v).ToArray()};Fields(video);}
    static bool Number(string value,out int? number){number=null;if(string.IsNullOrWhiteSpace(value))return true;if(!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out var parsed))return false;number=parsed;return true;}
    ViewNode Details(IExtensionContext c){
        Bind(c);
        if(c.Arguments.TryGetValue("series",out var series))return Column(new[]{Text(series,"display"),Text("Сезоны и серии","h2"),Button("В медиатеку",()=>c.Navigate(Home))}.Concat(snapshot.Videos.Where(v=>v.Metadata.Title.Equals(series,StringComparison.OrdinalIgnoreCase)&&(v.Metadata.Year?.ToString()??"")==c.Arguments.GetValueOrDefault("year","")).OrderBy(v=>v.Metadata.Season).ThenBy(v=>v.Metadata.Episode).Select(v=>VideoCard(c,v))).ToArray());
        if(!c.Arguments.TryGetValue("id",out var value)||!Guid.TryParse(value,out var id))return Column(Text("Сведения о видео","h1"),Text("Локальное видео не выбрано."),Button("В медиатеку",()=>c.Navigate(Home)));
        var video=snapshot.Videos.SingleOrDefault(v=>v.Id==id);if(video==null)return Column(Text("Сведения о видео","h1"),Text(loaded?"Запись не найдена в каталоге.":"Читаем сведения…","status"),Button("В медиатеку",()=>c.Navigate(Home)));
        if(boundVideo!=id||!Dirty()&&editVersion!=video.Version)Fields(video);
        var rows=new List<ViewNode>{Text(video.Metadata.Title,"display"),Button("В медиатеку",()=>c.Navigate(Home),"flat"),Feedback(),video.Metadata.CoverKey.Length>0?MediaCover(video.Metadata.CoverKey,"Обложка: "+video.Metadata.Title):Column(),Text(Episode(video),"label"),Text(Progress(video),"status"),Text(video.FileName,"small"),Text(video.DisplayPath,"small"),Text(video.Availability=="available"?"Файл доступен":"Файл отсутствует или недоступен — запись и правки сохранены.","status"),Text("Доступных копий в каталоге: "+video.Copies,"label"),
            Actions("video.playback",new Dictionary<string,string>{{"id",video.Id.ToString()},{"local",(video.Availability=="available").ToString().ToLowerInvariant()}},"Воспроизведение недоступно: найдите исходный файл."),
            Row(Button("Выбрать обложку",()=>Run(c,(b,ct)=>b.PickCoverAsync(video.Id,video.Version,ct),Updated),enabled:!busy&&!Dirty()),Button("Найти файл",()=>Run(c,(b,ct)=>b.PickRelinkAsync(video.Id,video.Version,ct),Updated),enabled:!busy&&!Dirty())),
            Dirty()?Text("Сохраните или загрузите поля перед выбором обложки и файла.","status"):Column(),Text("Метаданные","h2"),Text(video.Manual?"Сохранены ручные правки.":"Предположение по имени файла и локальной обложке. Его можно исправить.","muted"),
            Input("Название видео или сериала",editTitle,v=>editTitle=v) with{Enabled=!busy},Row(Input("Сезон (необязательно)",editSeason,v=>editSeason=v),Input("Серия (необязательно)",editEpisode,v=>editEpisode=v),Input("Год (необязательно)",editYear,v=>editYear=v)) with{Enabled=!busy},Input("Описание",editDescription,v=>editDescription=v) with{Enabled=!busy},
            Row(Button("Сохранить метаданные",()=>{
                if(!Number(editSeason,out var season)||!Number(editEpisode,out var episode)||!Number(editYear,out var year)){error=new("invalid-input","Сезон, серия и год должны быть целыми числами или пустыми.",false);c.Refresh();return;}
                Run(c,(b,ct)=>b.Library!.UpdateAsync(id,editVersion,new(editTitle,season,episode,year,editDescription,video.Metadata.CoverKey),false,ct),Updated);
            },"primary",!busy),Button("Загрузить сохранённые поля",()=>{Fields(video);error=null;c.Refresh();},enabled:!busy),Button("Распознать заново",()=>Run(c,(b,ct)=>b.Library!.UpdateAsync(id,video.Version,video.Metadata,true,ct),Updated),enabled:!busy),Button("Убрать обложку",()=>Run(c,(b,ct)=>b.Library!.UpdateAsync(id,video.Version,video.Metadata with{CoverKey=""},false,ct),Updated),enabled:!busy)),
            Text("Перенос и переименование","h2"),Input("Новое расположение в Media (с расширением)",relativeName,v=>{relativeName=v;organization=null;}) with{Enabled=!busy},Text("Сначала проверьте все пути. После переноса исходные данные останутся в восстановимых резервных файлах.","muted"),Button("Проверить размещение",()=>Run(c,(b,ct)=>b.Library!.PreviewOrganizationAsync(id,video.Version,relativeName,ct),result=>organization=result),enabled:!busy&&video.Availability=="available")};
        if(organization!=null){var current=organization;rows.Add(Text("План размещения","h2"));foreach(var file in current.Files)rows.Add(Frame(Text(file.Source,"small"),Text("→ "+file.Destination,"small"),Text(Size(file.Bytes),"metric")));foreach(var blocker in current.Blockers)rows.Add(Text(blocker.Message,"error"));rows.Add(Row(Button("Выполнить перенос",()=>Run(c,(b,ct)=>b.Library!.CommitOrganizationAsync(current.Id,current.Digest,ct),_=>{organization=null;notice="Перенос завершён. Восстановление доступно в медиатеке.";}),"primary",!busy&&current.Blockers.Count==0),Button("Отменить план",()=>{organization=null;c.Refresh();},enabled:!busy)));}
        return Column(rows.ToArray());
    }
}
