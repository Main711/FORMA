using System.Text.Json;
using Forma.Web.Models;

namespace Forma.Web.Infrastructure;

public sealed class JsonStore
{
    private readonly string _path;
    private readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _sync = new();
    private StoreState? _state;

    public JsonStore(IHostEnvironment environment)
    {
        _path = Path.Combine(environment.ContentRootPath, "data", "store.json");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public StoreState Load()
    {
        lock (_sync)
        {
            if (_state is not null) return _state;
            _state = File.Exists(_path)
                ? JsonSerializer.Deserialize<StoreState>(File.ReadAllText(_path), _options) ?? new StoreState()
                : Seed();
            Normalize(_state);
            SaveUnsafe(_state);
            return _state;
        }
    }

    public void Save(StoreState state)
    {
        lock (_sync) SaveUnsafe(state);
    }

    public T Atomic<T>(StoreState state, Func<T> action)
    {
        lock (_sync)
        {
            var backup = JsonSerializer.Serialize(state, _options);
            try
            {
                var result = action();
                SaveUnsafe(state);
                return result;
            }
            catch
            {
                var restored = JsonSerializer.Deserialize<StoreState>(backup, _options)!;
                state.Users = restored.Users; state.Products = restored.Products; state.Orders = restored.Orders;
                state.Carts = restored.Carts; state.Messages = restored.Messages;
                state.Notifications = restored.Notifications; state.Waitlist = restored.Waitlist; state.PasswordResets = restored.PasswordResets;
                throw;
            }
        }
    }

    private void SaveUnsafe(StoreState state)
    {
        var temp = $"{_path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, _options));
        File.Move(temp, _path, true);
    }

    private static void Normalize(StoreState state)
    {
        state.Users ??= []; state.Products ??= []; state.Orders ??= []; state.Carts ??= [];
        state.Messages ??= []; state.Notifications ??= []; state.Waitlist ??= []; state.PasswordResets ??= [];
        foreach (var user in state.Users)
        {
            user.SavedProductIds ??= [];
        }
        foreach (var p in state.Products)
        {
            p.LikedBy ??= []; p.Reviews ??= []; p.Specs ??= [];
            // Old stores used the product ID as a placeholder type.
            if (p.Id == "p10" && (string.IsNullOrWhiteSpace(p.ProductType) || p.ProductType == p.Id)) p.ProductType = "Клавиатура";
            if (string.IsNullOrWhiteSpace(p.ProductType)) p.ProductType = p.Id switch { "p1" => "Наушники", "p5" => "Колонка", _ => p.Id };
        }
        Application.InitialAliases.Apply(state);
    }

    private static StoreState Seed() => new()
    {
        Products =
        [
            new() { Id = "p1", Name = "Наушники Studio One", Brand = "Sennheiser", Category = "Аудио", Price = 18990, Stock = 20, Image = "photo-1505740420928-5e560c06d30e", Color = "Графит", Rating = 4.9m, ReviewCount = 124, Description = "Точный, объёмный звук и мягкие амбушюры для долгих поездок и больших плейлистов. До 50 часов работы, активное шумоподавление и складывающаяся конструкция.", Specs = new() { ["Подключение"] = "Bluetooth 5.3 / USB-C", ["Автономность"] = "до 50 часов", ["Вес"] = "250 г" } },
            new() { Id = "p2", Name = "Камера Pocket 40", Brand = "Sony", Category = "Фото", ProductType = "Камера", Price = 32900, Stock = 20, Image = "photo-1516035069371-29a1b244cc32", Color = "Серебро", Rating = 4.8m, ReviewCount = 86, Description = "Карманная камера с большим сенсором и приятной цветопередачей. Быстро включается, легко помещается в сумку и готова поймать случайный кадр.", Specs = new() { ["Матрица"] = "24,2 Мп APS-C", ["Видео"] = "4K / 30 кадров", ["Вес"] = "390 г" } },
            new() { Id = "p3", Name = "Кроссовки Pace 02", Brand = "Nike", Category = "Спорт", ProductType = "Кроссовки", Price = 14990, Stock = 20, Image = "photo-1542291026-7eec264c27ff", Color = "Красный", Rating = 4.7m, ReviewCount = 59, Description = "Лёгкая городская пара с амортизирующей подошвой. Дышащий верх и цепкий протектор подходят для прогулок и активного ритма.", Specs = new() { ["Верх"] = "Сетка и замша", ["Подошва"] = "Пена EVA", ["Размеры"] = "36–46" } },
            new() { Id = "p4", Name = "Часы Field Automatic", Brand = "Seiko", Category = "Аксессуары", ProductType = "Наручные часы", Price = 27400, Stock = 20, Image = "photo-1523275335684-37898b6baf30", Color = "Стальной", Rating = 4.9m, ReviewCount = 42, Description = "Механические часы с лаконичным циферблатом и корпусом из нержавеющей стали. Сдержанный дизайн, который легко сочетать каждый день.", Specs = new() { ["Механизм"] = "Автоматический", ["Корпус"] = "Нержавеющая сталь", ["Водозащита"] = "10 ATM" } },
            new() { Id = "p5", Name = "Колонка Roam Mini", Brand = "JBL", Category = "Аудио", Price = 8900, Stock = 20, Image = "photo-1608043152269-423dbba4e7e1", Color = "Кремовый", Rating = 4.8m, ReviewCount = 73, Description = "Компактная колонка с фирменным тёплым звучанием. Защита от брызг позволяет взять музыку на кухню, балкон или в поездку.", Specs = new() { ["Мощность"] = "10 Вт", ["Автономность"] = "до 12 часов", ["Защита"] = "IP67" } },
            new() { Id = "p6", Name = "Кофемолка Manual 01", Brand = "Timemore", Category = "Для дома", ProductType = "Кофемолка", Price = 7200, Stock = 20, Image = "photo-1495474472287-4d71bcdd2085", Color = "Чёрный", Rating = 4.6m, ReviewCount = 38, Description = "Ручная кофемолка с ровным помолом и плавной регулировкой. Удобный формат для домашнего ритуала и путешествий.", Specs = new() { ["Жернова"] = "Сталь, 38 мм", ["Настройка"] = "24 уровня", ["Вес"] = "430 г" } },
            new() { Id = "p7", Name = "Рюкзак Daypack 18", Brand = "Topo Designs", Category = "Аксессуары", ProductType = "Рюкзак", Price = 11500, Stock = 20, Image = "photo-1553062407-98eeb64c6a62", Color = "Оливковый", Rating = 4.7m, ReviewCount = 61, Description = "Городской рюкзак с отдельным отделением для ноутбука, широкими лямками и удобным внешним карманом. Водоотталкивающая ткань держит форму.", Specs = new() { ["Объём"] = "18 л", ["Материал"] = "Переработанный нейлон", ["Ноутбук"] = "до 15 дюймов" } },
            new() { Id = "p8", Name = "Настольная лампа Arc", Brand = "Anglepoise", Category = "Для дома", ProductType = "Настольная лампа", Price = 9800, Stock = 1, Image = "photo-1507473885765-e6ed057f782c", Color = "Шалфей", Rating = 4.9m, ReviewCount = 27, Description = "Регулируемая лампа с мягким светом для чтения и работы. Устойчивая основа, поворотный плафон и лаконичный силуэт.", Specs = new() { ["Цоколь"] = "E27", ["Материал"] = "Алюминий", ["Кабель"] = "2 м" } },
            new() { Id = "p9", Name = "Планшет Note Air", Brand = "Boox", Category = "Гаджеты", ProductType = "Планшет", Price = 36900, Stock = 20, Image = "photo-1544244015-0df4b3ffc6b0", Color = "Серый", Rating = 4.8m, ReviewCount = 34, Description = "Тонкий планшет для заметок и чтения с экраном, который комфортен для глаз.", Specs = new() { ["Экран"] = "10,3 дюйма E-Ink", ["Память"] = "64 ГБ" } },
            new() { Id = "p10", Name = "Клавиатура MX Keys Mini", Brand = "Logitech", Category = "Гаджеты", ProductType = "Клавиатура", Price = 10990, Stock = 20, Image = "photo-1587829741301-dc798b83add3", Color = "Графит", Rating = 4.7m, ReviewCount = 92, Description = "Компактная беспроводная клавиатура для рабочего стола и мобильного офиса.", Specs = new() { ["Формат"] = "Компактная", ["Механизм"] = "Ножничные клавиши; ход 1,8 мм", ["Подключение"] = "Bluetooth Low Energy; совместимость с Logi Bolt", ["Подсветка"] = "Есть", ["Автономность"] = "до 10 дней с подсветкой; до 5 месяцев без подсветки", ["Дальность"] = "до 10 м", ["Зарядка"] = "USB-A — USB-C", ["Размеры"] = "295,99 × 131,95 × 20,97 мм" } },
            new() { Id = "p11", Name = "Куртка Lightweight Shell", Brand = "Patagonia", Category = "Одежда", ProductType = "Куртка", Price = 18900, Stock = 20, Image = "photo-1551488831-00ddcb6c6bd3", Color = "Тёмно-синий", Rating = 4.6m, ReviewCount = 28, Description = "Лёгкая ветровка для переменчивой погоды и городских маршрутов.", Specs = new() { ["Материал"] = "Переработанный нейлон", ["Защита"] = "Ветрозащита" } },
            new() { Id = "p12", Name = "Фляга Trail 750", Brand = "Hydro Flask", Category = "Путешествия", ProductType = "Бутылка", Price = 4900, Stock = 20, Image = "photo-1602143407151-7111542de6e8", Color = "Оливковый", Rating = 4.8m, ReviewCount = 47, Description = "Надёжная термобутылка для прогулок, поездок и долгих рабочих дней.", Specs = new() { ["Объём"] = "750 мл", ["Материал"] = "Нержавеющая сталь" } },
            new() { Id = "p13", Name = "Кресло Lounge 01", Brand = "HAY", Category = "Для дома", ProductType = "Кресло", Price = 48900, Stock = 20, Image = "photo-1586023492125-27b2c045efd7", Color = "Песочный", Rating = 4.9m, ReviewCount = 19, Description = "Комфортное кресло с выразительным силуэтом для чтения и отдыха.", Specs = new() { ["Каркас"] = "Массив дерева", ["Обивка"] = "Текстиль" } },
            new() { Id = "p14", Name = "Кастрюля Nordic 3 л", Brand = "Fissler", Category = "Для дома", ProductType = "Кастрюля", Price = 15900, Stock = 20, Image = "photo-1556911220-e15b29be8c8f", Color = "Стальной", Rating = 4.7m, ReviewCount = 31, Description = "Универсальная кастрюля с равномерным нагревом и удобной крышкой.", Specs = new() { ["Объём"] = "3 л", ["Совместимость"] = "Все плиты" } },
            new() { Id = "p15", Name = "Кожаный ремень Classic", Brand = "Anderson's", Category = "Аксессуары", ProductType = "Ремень", Price = 8900, Stock = 20, Image = "photo-1624222247344-550fb60583dc", Color = "Коричневый", Rating = 4.5m, ReviewCount = 16, Description = "Лаконичный ремень из гладкой кожи с универсальной металлической пряжкой.", Specs = new() { ["Материал"] = "Натуральная кожа", ["Ширина"] = "35 мм" } },
            new() { Id = "p16", Name = "Солнцезащитные очки Frame 02", Brand = "Persol", Category = "Аксессуары", ProductType = "Солнцезащитные очки", Price = 21900, Stock = 20, Image = "photo-1511499767150-a48a237f0083", Color = "Чёрный", Rating = 4.8m, ReviewCount = 22, Description = "Классические очки с поляризацией и лёгкой ацетатной оправой.", Specs = new() { ["Линзы"] = "Поляризационные", ["Оправа"] = "Ацетат" } },
            new() { Id = "p17", Name = "Наушники WH-1000XM5", Brand = "Sony", Category = "Аудио", ProductType = "Наушники", Price = 12990, Stock = 20, Image = "https://majorhifi.com/wp-content/uploads/Sony-WH-1000XM5-1-1024x768.jpg", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Полноразмерные беспроводные наушники Sony с активным шумоподавлением, Bluetooth 5.2 и длительным временем работы.", Specs = new() { ["Подключение"] = "Bluetooth 5.2 / USB-C", ["Шумоподавление"] = "Активное", ["Автономность"] = "до 30 часов с ANC, до 40 без ANC", ["Вес"] = "около 250 г" } },
            new() { Id = "p18", Name = "Портативная колонка Flip 6", Brand = "JBL", Category = "Аудио", ProductType = "Колонка", Price = 7990, Stock = 20, Image = "https://www.jbl.com/dw/image/v2/BFND_PRD/on/demandware.static/-/Sites-masterCatalog_Harman/default/dwf3a971a9/1_JBL_FLIP6_HERO_BLUE_29399_x1.png?sw=535&sh=535", Color = "Синий", Rating = 0m, ReviewCount = 0, Description = "Портативная Bluetooth-колонка JBL Flip 6 с защитой IP67 и автономностью до 12 часов.", Specs = new() { ["Мощность"] = "30 Вт", ["Подключение"] = "Bluetooth 5.1", ["Защита"] = "IP67", ["Автономность"] = "до 12 часов", ["Вес"] = "0,55 кг" } },
            new() { Id = "p19", Name = "Камера ZV-E10 II", Brand = "Sony", Category = "Фото", ProductType = "Камера", Price = 29990, Stock = 20, Image = "https://d1ncau8tqf99kp.cloudfront.net/converted/120983_original_local_1200x1050_v3_converted.webp", Color = "Белый", Rating = 0m, ReviewCount = 0, Description = "Беззеркальная камера Sony ZV-E10 II с APS-C сенсором, байонетом Sony E и записью видео до 4K/60p.", Specs = new() { ["Матрица"] = "APS-C Exmor R CMOS, около 26 Мп", ["Байонет"] = "Sony E-mount", ["Видео"] = "до 4K/60p" } },
            new() { Id = "p20", Name = "Монитор UltraSharp U2724D", Brand = "Dell", Category = "Гаджеты", ProductType = "Монитор", Price = 28990, Stock = 20, Image = "https://i.dell.com/is/image/DellContent/content/dam/ss2/product-images/dell-client-products/peripherals/monitors/u-series/u2724d/media-gallery/monitor-ultrasharp-u2724d-qhd-gy-gallery-1.psd?fmt=png-alpha&pscan=auto&scl=1&hei=402&wid=457&qlt=100,0&resMode=sharp2&size=457,402", Color = "Серый", Rating = 0m, ReviewCount = 0, Description = "27-дюймовый монитор Dell UltraSharp с IPS Black, разрешением QHD и частотой обновления 120 Гц.", Specs = new() { ["Диагональ"] = "27 дюймов", ["Разрешение"] = "2560 × 1440", ["Матрица"] = "IPS Black", ["Частота"] = "120 Гц", ["Контрастность"] = "2000:1" } },
            new() { Id = "p21", Name = "Клавиатура MX Keys S", Brand = "Logitech", Category = "Гаджеты", ProductType = "Клавиатура", Price = 11990, Stock = 20, Image = "https://resource.logitech.com/w_544,h_466,ar_7:6,c_pad,q_auto,f_auto,dpr_1.0/d_transparent.gif/content/dam/logitech/en/products/keyboards/mx-keys-s/migration-assets-for-delorean-2025/gallery/mx-keys-s-top-view-black-us.png", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Беспроводная полноразмерная клавиатура Logitech MX Keys S с ножничными клавишами и интеллектуальной подсветкой.", Specs = new() { ["Тип"] = "Ножничные клавиши", ["Подключение"] = "Беспроводное", ["Подсветка"] = "Адаптивная", ["Раскладка"] = "US" } },
            new() { Id = "p22", Name = "Мышь DeathAdder V3 Pro", Brand = "Razer", Category = "Гаджеты", ProductType = "Мышь", Price = 35990, Stock = 20, Image = "https://assets2.razerzone.com/images/pnx.assets/0e80e38b843acf6f0b5b237456108a2d/razer-deathadder-v3-pro-hero-mobile.webp", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Беспроводная игровая мышь Razer DeathAdder V3 Pro с сенсором Focus Pro 30K и автономностью до 90 часов.", Specs = new() { ["Сенсор"] = "Focus Pro 30K", ["Максимальное DPI"] = "до 30 000", ["Автономность"] = "до 90 часов", ["Частота опроса"] = "1000 Гц", ["Вес"] = "63 г" } },
            new() { Id = "p23", Name = "Наушники Tune 770NC", Brand = "JBL", Category = "Аудио", ProductType = "Наушники", Price = 6490, Stock = 20, Image = "https://th.jbl.com/on/demandware.static/-/Sites-masterCatalog_Harman/default/dwce77a3ce/pdp/JBL_Tune_770NC_Lifestyle_Image_02_904x560.png", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Беспроводные наушники JBL Tune 770NC с адаптивным шумоподавлением, Bluetooth 5.3 и длительной автономностью.", Specs = new() { ["Драйверы"] = "40 мм", ["Подключение"] = "Bluetooth 5.3", ["Шумоподавление"] = "Адаптивное", ["Автономность"] = "до 70 часов без ANC, до 44 с ANC", ["Вес"] = "232 г" } },
            new() { Id = "p24", Name = "Камера Alpha A6400", Brand = "Sony", Category = "Фото", ProductType = "Камера", Price = 64990, Stock = 12, Image = "https://d1ncau8tqf99kp.cloudfront.net/converted/120983_original_local_1200x1050_v3_converted.webp", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Беззеркальная камера Sony формата APS-C для фото и видео с байонетом E и поддержкой записи 4K.", Specs = new() { ["Матрица"] = "APS-C Exmor CMOS, 24,2 Мп", ["Видеозапись"] = "4K / 30p", ["Байонет"] = "Sony E-mount", ["Вес"] = "около 403 г" } },
            new() { Id = "p25", Name = "Мышь MX Master 3S", Brand = "Logitech", Category = "Гаджеты", ProductType = "Мышь", Price = 8990, Stock = 8, Image = "https://resource.logitech.com/w_692,c_lpad,ar_4:3,q_auto,f_auto,dpr_2.0/d_transparent.gif/content/dam/logitech/en/products/mice/mx-master-3s/gallery/mx-master-3s-mouse-top-side-view-black.png?v=1", Color = "Графит", Rating = 0m, ReviewCount = 0, Description = "Эргономичная беспроводная мышь Logitech для рабочего стола с сенсором высокой точности и тихими переключателями.", Specs = new() { ["Сенсор"] = "Darkfield, до 8000 DPI", ["Подключение"] = "Bluetooth / Logi Bolt", ["Устройства"] = "До 3 устройств", ["Зарядка"] = "USB-C" } },
            new() { Id = "p26", Name = "Настольная лампа Type 75", Brand = "Anglepoise", Category = "Для дома", ProductType = "Настольная лампа", Price = 14990, Stock = 2, Image = "photo-1507473885765-e6ed057f782c", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Регулируемая настольная лампа Anglepoise Type 75 с характерной пружинной конструкцией для рабочего места.", Specs = new() { ["Материал"] = "Алюминий", ["Цоколь"] = "E27", ["Конструкция"] = "Пружинный баланс", ["Регулировка"] = "Наклон и поворот" } },
            new() { Id = "p27", Name = "Рюкзак Rover Pack Classic", Brand = "Topo Designs", Category = "Аксессуары", ProductType = "Рюкзак", Price = 9990, Stock = 1, Image = "photo-1553062407-98eeb64c6a62", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Городской рюкзак Topo Designs с основным отделением, внешним карманом и отделением для ноутбука.", Specs = new() { ["Объём"] = "20 л", ["Материал"] = "Переработанный нейлон", ["Ноутбук"] = "до 15 дюймов", ["Отделения"] = "Основное и внешние карманы" } },
            new() { Id = "p28", Name = "Кроссовки Pegasus 41", Brand = "Nike", Category = "Спорт", ProductType = "Кроссовки", Price = 11990, Stock = 10, Image = "photo-1542291026-7eec264c27ff", Color = "Красный", Rating = 0m, ReviewCount = 0, Description = "Беговые кроссовки Nike с упругой амортизацией для городских тренировок и ежедневных пробежек.", Specs = new() { ["Верх"] = "Сетка", ["Подошва"] = "Резина и пеноматериал", ["Амортизация"] = "Для бега по асфальту", ["Размеры"] = "36–46" } },
            new() { Id = "p29", Name = "Куртка Houdini", Brand = "Patagonia", Category = "Одежда", ProductType = "Куртка", Price = 9990, Stock = 0, Image = "photo-1551488831-00ddcb6c6bd3", Color = "Чёрный", Rating = 0m, ReviewCount = 0, Description = "Лёгкая ветрозащитная куртка Patagonia, которую удобно сложить и взять с собой в поездку.", Specs = new() { ["Материал"] = "Переработанный нейлон", ["Защита"] = "Ветрозащита", ["Конструкция"] = "Складная", ["Вес"] = "Лёгкая" } },
            new() { Id = "p30", Name = "Бутылка Standard Mouth 24 oz", Brand = "Hydro Flask", Category = "Путешествия", ProductType = "Бутылка", Price = 3990, Stock = 15, Image = "photo-1602143407151-7111542de6e8", Color = "Синий", Rating = 0m, ReviewCount = 0, Description = "Термобутылка Hydro Flask со стандартным горлом для воды и напитков в дороге или на прогулке.", Specs = new() { ["Объём"] = "710 мл / 24 oz", ["Материал"] = "Нержавеющая сталь", ["Изоляция"] = "Двустенная вакуумная", ["Крышка"] = "Standard Mouth" } }
        ],
        Users =
        [
            InitialUser("initial-customer", "Покупатель", "hello@forma.store", "customer", "forma2026", ""),
            InitialUser("initial-moderator", "Модератор", "team@forma.store", "moderator", "team2026", ""),
            InitialUser("initial-admin", "Администратор", "admin@forma.store", "admin", "admin2026", "")
        ]
    };

    private static UserAccount InitialUser(string id, string name, string email, string role, string password, string phone) => new() { Id = id, Name = name, Email = email, Phone = phone, Role = role, PasswordHash = Passwords.Hash(password) };
}

public static class Passwords
{
    private const string Prefix = "pbkdf2";
    private const int Iterations = 100_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public static string Hash(string password)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(SaltSize);
        var key = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, System.Security.Cryptography.HashAlgorithmName.SHA256, KeySize);
        return $"{Prefix}.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public static bool Verify(string password, string hash)
    {
        if (hash.StartsWith(Prefix + ".", StringComparison.Ordinal))
        {
            try
            {
                var parts = hash.Split('.');
                if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations) || iterations < 1) return false;
                var salt = Convert.FromBase64String(parts[2]);
                var expected = Convert.FromBase64String(parts[3]);
                if (salt.Length is < 8 or > 128 || expected.Length != KeySize) return false;
                var actual = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, System.Security.Cryptography.HashAlgorithmName.SHA256, KeySize);
                return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch (FormatException) { return false; }
        }
        // Устаревшая схема (до PBKDF2): "<случайный префикс>:<sha256>"; соль в проверке не участвовала.
        // Аккаунты со таким хэшем поднимаются до PBKDF2 при первом входе (см. NeedsUpgrade).
        return hash.Contains(':') && hash[(hash.IndexOf(':') + 1)..] == Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(password)));
    }

    public static bool NeedsUpgrade(string hash) => !hash.StartsWith(Prefix + ".", StringComparison.Ordinal);
}
