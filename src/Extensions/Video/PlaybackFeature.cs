using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;

internal sealed class PlaybackFeature {
    bool playing;
    string audio="Оригинальная",subtitles="Выключены",speed="1×",audioDelay="0",subDelay="0";
    double position=40;
    public void Register(IExtensionRegistrar r) {
        r.AddAction(new("media.video:playback.open","video.playback","Продолжить",
            (c,a)=>c.Navigate("media.video:playback.player",a),a=>a.GetValueOrDefault("local")=="true","primary",10));
        r.AddPage(new("media.video:playback.player","media.video:section","Просмотр",c=>{
            var title=c.Arguments.GetValueOrDefault("title","Видео");
            return Column(Text(title,"display"),Image(c.Arguments.GetValueOrDefault("image","spring"),"Кадр "+title,c.Compact?190:380),
                Slider("Позиция просмотра",position,s=>position=s),Text("3:12 / 8:00","metric"),
                Row(Button(playing?"Пауза":"Продолжить",()=>{playing=!playing;c.Refresh();},"primary"),
                    Button("Назад 10 секунд",()=>{position=Math.Max(0,position-2);c.Refresh();}),Button("Вперёд 10 секунд",()=>{position=Math.Min(100,position+2);c.Refresh();}),
                    Button("Дорожки и скорость",()=>Tracks(c))),
                Row(Button("Во весь экран",()=>c.Notify("Полноэкранный режим представлен макетом")),Button("Следующая серия",()=>c.Notify("Следующей серии нет"))),
                Button("Показать ошибку просмотра",()=>c.ShowDialog("Видео недоступно",Column(Text("Соединение с устройством потеряно. Позиция сохранена. Повторите попытку или выберите локальную копию.","error"),Button("Повторить",c.CloseDialog,"primary"))),"flat"),
                Button("К фильму",()=>c.Navigate("media.video:library.detail",c.Arguments),"flat"));
        }));
    }
    void Tracks(IExtensionContext c)=>c.ShowDialog("Звук и субтитры",Column(
        Select("Звуковая дорожка",["Оригинальная","Русская"],audio,s=>audio=s),
        Select("Субтитры",["Выключены","Русские","English","Внешний файл"],subtitles,s=>subtitles=s),
        Select("Скорость",["0,75×","1×","1,25×","1,5×","2×"],speed,s=>speed=s),
        Input("Задержка звука, мс",audioDelay,s=>audioDelay=s),Input("Задержка субтитров, мс",subDelay,s=>subDelay=s),
        Button("Применить",()=>{if(!long.TryParse(audioDelay,out var a)||!long.TryParse(subDelay,out var b)||Math.Abs((double)a)>60000||Math.Abs((double)b)>60000){c.Notify("Задержка должна быть целым числом от −60000 до 60000 мс");return;}c.CloseDialog();c.Notify("Настройки просмотра применены в макете");},"primary")));
}
