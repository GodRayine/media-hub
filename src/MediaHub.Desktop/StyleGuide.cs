using Avalonia.Controls;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Control StyleGuide() {
        var body=Ui.Column(24,Ui.Text("Образцы оформления","h1"),Ui.Text("Две гарнитуры. Одна иерархия для всех разделов.","muted"),
            Ui.Row(Ui.Button("Тёмная тема",()=>{AppTheme.Apply(true);BuildShell();}),Ui.Button("Светлая тема",()=>{AppTheme.Apply(false);BuildShell();})),
            Ui.Box(Ui.Column(12,Ui.Text("Названия и содержание","h2"),Ui.Text("Spring · История возвращения","display"),Ui.Text("Экспедиционный журнал","title"),Ui.Text("2019 / фильм / доступно на устройстве","label"))),
            Ui.Box(Ui.Column(12,Ui.Text("Управление и пояснения","h2"),Ui.Text("Основной текст объясняет действие и помогает принять решение."),Ui.Text("Дополнительная информация поддерживает содержание, сохраняя читаемый контраст.","muted"),Ui.Text("Подпись к файлу или источнику","small"),Ui.Text("Качество видео","label"),Ui.Text("3:12 / 8:00     4,2 ГБ     1280 × 720","metric"),Ui.Row(Ui.Button("Продолжить",()=>Notify("Образец основного действия"),"primary"),Ui.Button("Подробнее",()=>Notify("Образец дополнительного действия"))))),
            Ui.Text("Чтение","h2"),Ui.Text("На рассвете долина была ещё скрыта туманом. Мы вышли на тропу до того, как первые лучи солнца коснулись перевала. К полудню тропа стала круче, и у ручья мы остановились, чтобы отметить маршрут на карте.","reading"),
            Ui.Text("Изменения сохранены","status"),Ui.Text("Пример ошибки: выберите доступную папку.","error"),
            Ui.Button("К настройкам",()=>HostPage("@settings"),"flat"));
        return body;
    }
}
