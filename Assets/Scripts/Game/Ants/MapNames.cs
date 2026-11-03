// Names of the plain villages of the map (Docs/Design/MAP_INTEL.md). The POIs carry their own names (PoiSite.name,
// set by the scene builder); villages have none in the baked data, so they get a fixed name by index here (the map
// layout is baked into the scene, so index -> name is stable across saves). Russian on purpose (UI text).
public static class MapNames
{
    static readonly string[] Villages =
    {
        "Берёзовка", "Ивановка", "Сосновка", "Липовка", "Петровка", "Михайловка", "Александровка", "Покровка",
        "Никольское", "Знаменка", "Каменка", "Ольховка", "Дубовка", "Красное", "Вишнёвка", "Малиновка",
        "Ракитное", "Заречье", "Подгорное", "Луговое", "Полевое", "Озёрное", "Ключи", "Родники",
        "Боровое", "Сычёвка", "Грачёвка", "Журавлёвка", "Лебедёвка", "Соколовка", "Орловка", "Васильевка",
        "Степановка", "Григорьевка", "Андреевка", "Марьино", "Ольгино", "Аннино", "Еленовка", "Софиевка",
        "Калиновка", "Рябиновка", "Черёмушки", "Яблоновка", "Грушевка", "Ореховка", "Смородино", "Камышовка",
        "Осиновка", "Клёновка", "Тополёвка", "Вербовка", "Ясеневка", "Хуторок", "Выселки", "Слобода",
        "Погорелово", "Глинище", "Песочное", "Крутой Яр", "Белый Колодезь", "Чистые Пруды", "Тихий Луг", "Дальнее",
        "Новосёлки", "Старосельцы", "Верхние Дворы", "Нижние Дворы", "Мельничное", "Кузнецовка", "Гончаровка", "Бондари",
        "Пасека", "Овражное", "Холмы", "Ветряки", "Красный Пахарь", "Заря", "Рассвет", "Победа",
    };

    public static string Village(int index)
    {
        if (index < 0) index = 0;
        string name = Villages[index % Villages.Length];
        int round = index / Villages.Length;
        return round == 0 ? name : name + " " + (round + 1);
    }
}
