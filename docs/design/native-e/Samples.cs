namespace MediaHub.NativeE;

// Only this standalone project contains the fixtures. No production service references.
sealed record Film(string Name, string Image, string Folder, string Year, string Duration, string Size, string File, int Position, string Synopsis)
{
    public bool Watched { get; set; }
}
static class Samples
{
    public static readonly Film[] Films = [
        new("Spring", "spring", "Анимация", "2019", "07:44", "286 МБ", "Spring.2019.1080p.mkv", 46, "Девочка-пастух и её собака встречают древних духов, чтобы вернуть весну в горную долину."),
        new("Sintel", "sintel", "Анимация", "2010", "14:48", "647 МБ", "Sintel.2010.1080p.mkv", 0, "Путешествие девушки, которая отправилась на поиски маленького дракона."),
        new("Big Buck Bunny", "bunny", "Анимация", "2008", "09:56", "412 МБ", "Big.Buck.Bunny.2008.mp4", 100, "Один большой кролик и три лесных проказника. Короткометражный фильм Blender Foundation."),
        new("Charge", "charge", "Анимация", "2022", "04:22", "189 МБ", "Charge.2022.1080p.mp4", 0, "Погоня в автоматизированном мире. Короткометражный фильм Blender Studio."),
        new("Tears of Steel", "steel", "Короткий метр", "2012", "12:14", "891 МБ", "Tears.of.Steel.2012.mkv", 19, "Команда учёных пытается восстановить ключевое воспоминание, чтобы спасти мир."),
        new("Лунная экспедиция, часть 1", "moon", "Короткий метр/Экспедиции", "2016", "02:30", "104 МБ", "Moon.Expedition.Part.1.mp4", 0, "Вымышленный файл для проверки длинного названия. Иллюстрация: NASA, Apollo 17.")
    ];
}
