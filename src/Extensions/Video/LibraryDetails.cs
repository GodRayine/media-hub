using System.Globalization;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed partial class LibraryFeature {
    VideoMetadata? editBaseline;bool metadataExtra,placementOpen;
    bool Dirty()=>editBaseline!=null&&(editTitle!=editBaseline.Title||editSeason!=(editBaseline.Season?.ToString()??"")||editEpisode!=(editBaseline.Episode?.ToString()??"")||editYear!=(editBaseline.Year?.ToString()??"")||editDescription!=editBaseline.Description);
    Guid boundVideo;string editVersion="",editTitle="",editSeason="",editEpisode="",editYear="",editDescription="",relativeName="";OrganizationPlan? organization;
    void Fields(LibraryVideo video){if(boundVideo!=video.Id){metadataExtra=false;placementOpen=false;}boundVideo=video.Id;editBaseline=video.Metadata;editVersion=video.Version;editTitle=video.Metadata.Title;editSeason=video.Metadata.Season?.ToString()??"";editEpisode=video.Metadata.Episode?.ToString()??"";editYear=video.Metadata.Year?.ToString()??"";editDescription=video.Metadata.Description;relativeName=video.SuggestedRelativeName;organization=null;}
    void Updated(LibraryVideo video){snapshot=snapshot with{Videos=snapshot.Videos.Select(v=>v.Id==video.Id?video:v).ToArray()};Fields(video);}
    static bool Number(string value,out int? number){number=null;if(string.IsNullOrWhiteSpace(value))return true;if(!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out var parsed))return false;number=parsed;return true;}
    ViewNode Details(IExtensionContext c){
        Bind(c);
        if(c.Arguments.ContainsKey("series"))return Page(c);
        if(!c.Arguments.TryGetValue("id",out var value)||!Guid.TryParse(value,out var id))return Column(Text("Сведения о видео","h1"),Text("Локальное видео не выбрано."),Button("В медиатеку",()=>c.Navigate(Home)));
        var video=snapshot.Videos.SingleOrDefault(v=>v.Id==id);if(video==null)return Column(Text("Сведения о видео","h1"),Text(loaded?"Запись не найдена в каталоге.":"Читаем сведения…","status"),Button("В медиатеку",()=>c.Navigate(Home)));
        selectedVideo=video.Id;return Page(c);
    }
    ViewNode Inspector(IExtensionContext c,LibraryVideo video){
        var id=video.Id;
        if(boundVideo!=id||!Dirty()&&editVersion!=video.Version)Fields(video);
        var rows=new List<ViewNode>{Text("Сведения о видео","section"),Feedback(),
            Input("Название",editTitle,v=>editTitle=v) with{Enabled=!busy},Input("Описание",editDescription,v=>editDescription=v) with{Enabled=!busy},
            Row(Button("Сохранить метаданные",()=>{
                if(!Number(editSeason,out var season)||!Number(editEpisode,out var episode)||!Number(editYear,out var year)){error=new("invalid-input","Сезон, серия и год должны быть целыми числами или пустыми.",false);c.Refresh();return;}
                Run(c,(b,ct)=>b.Library!.UpdateAsync(id,editVersion,new(editTitle,season,episode,year,editDescription,video.Metadata.CoverKey),false,ct),value=>{Updated(value);editing=false;notice="Сведения сохранены.";});
            },"primary",!busy),Button("Отмена",()=>{Fields(video);editing=false;error=null;c.Refresh();},enabled:!busy)),
            Button(metadataExtra?"Скрыть дополнительные сведения":"Дополнительные сведения",()=>{metadataExtra=!metadataExtra;c.Refresh();},"flat",!busy)};
        if(metadataExtra){
            rows.Add(Column(Input("Сезон (необязательно)",editSeason,v=>editSeason=v) with{Enabled=!busy},Input("Серия (необязательно)",editEpisode,v=>editEpisode=v) with{Enabled=!busy},Input("Год (необязательно)",editYear,v=>editYear=v) with{Enabled=!busy},
                Button("Выбрать обложку",()=>Run(c,(b,ct)=>b.PickCoverAsync(video.Id,video.Version,ct),Updated),enabled:!busy&&!Dirty()),
                video.Metadata.CoverKey.Length>0?Button("Убрать обложку",()=>Run(c,(b,ct)=>b.Library!.UpdateAsync(id,video.Version,video.Metadata with{CoverKey=""},false,ct),Updated),enabled:!busy&&!Dirty()):Column(),
                Button("Распознать заново",()=>Run(c,(b,ct)=>b.Library!.UpdateAsync(id,video.Version,video.Metadata,true,ct),Updated),enabled:!busy&&!Dirty()),
                Dirty()?Text("Сохраните изменения перед выбором обложки или распознаванием.","status"):Column()));
        }
        rows.Add(Button(placementOpen?"Скрыть размещение файла":"Размещение файла",()=>{placementOpen=!placementOpen;c.Refresh();},"flat",!busy));
        if(placementOpen){
            rows.Add(Column(Text(video.DisplayPath,"supporting"),Text("Копий в каталоге: "+video.Copies,"label"),
                Button("Найти файл",()=>Run(c,(b,ct)=>b.PickRelinkAsync(video.Id,video.Version,ct),Updated),enabled:!busy&&!Dirty()),
                Input("Новое расположение в Media (с расширением)",relativeName,v=>{relativeName=v;organization=null;}) with{Enabled=!busy},
                Text("Исходные данные останутся в восстановимых резервных файлах.","supporting"),
                Button("Проверить размещение",()=>Run(c,(b,ct)=>b.Library!.PreviewOrganizationAsync(id,video.Version,relativeName,ct),result=>organization=result),enabled:!busy&&!Dirty()&&video.Availability=="available")));
        }
        if(video.Progress is {PositionMs:>0,Watched:false}&&c is IPlaybackLibraryContext)rows.Add(Button("Сбросить позицию просмотра",()=>Run(c,(b,ct)=>((IPlaybackLibraryContext)b).SetWatchStateAsync(id,video.Version,false,true,ct)),"flat",!busy&&!Dirty()));
        if(placementOpen&&organization!=null){var current=organization;rows.Add(Text("План размещения","h2"));foreach(var file in current.Files)rows.Add(Frame(Text(file.Source,"small"),Text("→ "+file.Destination,"small"),Text(Size(file.Bytes),"metric")));foreach(var blocker in current.Blockers)rows.Add(Text(blocker.Message,"error"));rows.Add(Row(Button("Выполнить перенос",()=>Run(c,(b,ct)=>b.Library!.CommitOrganizationAsync(current.Id,current.Digest,ct),_=>{organization=null;notice="Перенос завершён. Восстановление доступно в медиатеке.";}),"primary",!busy&&current.Blockers.Count==0),Button("Отменить план",()=>{organization=null;c.Refresh();},enabled:!busy)));}
        return Column(rows.ToArray()).WithoutEmptyGroups();
    }
}
