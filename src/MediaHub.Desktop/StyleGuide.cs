using Avalonia.Controls;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Control StyleGuide() {
        var body=Ui.Column(24,Ui.Text("Образцы оформления","h1"),Ui.Text("Две гарнитуры. Одна иерархия для всех разделов.","muted"),
            Ui.Row(Ui.Button("Тёмная тема",()=>{AppTheme.Apply(true);BuildShell();}),Ui.Button("Светлая тема",()=>{AppTheme.Apply(false);BuildShell();})),
            Ui.Box(Ui.Column(12,Ui.Text("Названия и содержание","h2"),Ui.Text("Заголовок материала","display"),Ui.Text("Название материала","title"),Ui.Text("Подпись и метаданные","label"))),
            Ui.Box(Ui.Column(12,Ui.Text("Управление и пояснения","h2"),Ui.Text("Основной текст объясняет действие и помогает принять решение."),Ui.Text("Дополнительная информация поддерживает содержание, сохраняя читаемый контраст.","muted"),Ui.Text("Подпись к файлу или источнику","small"),Ui.Text("Качество видео","label"),Ui.Text("0123456789 · 11:11 · 88:88","metric"),Ui.Row(Ui.Button("Продолжить",()=>Notify("Образец основного действия"),"primary"),Ui.Button("Подробнее",()=>Notify("Образец дополнительного действия"))))),
            Ui.Text("Чтение","h2"),Ui.Text("Аа Бб Вв Гг Дд Ее Ёё Жж Зз Ии Йй Кк Лл Мм Нн Оо Пп Рр Сс Тт Уу Фф Хх Цц Чч Шш Щщ Ъъ Ыы Ьь Ээ Юю Яя.","reading"),
            Ui.Text("Образец сообщения о состоянии","status"),Ui.Text("Пример ошибки: выберите доступную папку.","error"),
            Ui.Button("К настройкам",()=>HostPage("@settings"),"flat"));
        return body;
    }
}
