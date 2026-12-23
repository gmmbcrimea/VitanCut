namespace VitanCut.WinUI.Models;

public sealed class Database
{
    public bool ColoredBoardsInitialized { get; set; }
    public bool ChampagneBoardInitialized { get; set; }
    public bool KronospanColorRangeInitialized { get; set; }
    public List<string> Counterparties { get; set; } = ["Частный заказчик", "Дилер"];
    public Dictionary<string, string> CounterpartyLogos { get; set; } = [];
    public List<string> ProductGroups { get; set; } = [];
    public List<string> MaterialGroups { get; set; } = ["ЛДСП", "Фурнитура", "Кромка", "Прочее"];
    public Dictionary<string, List<Material>> Materials { get; set; } = SeedMaterials();
    public Dictionary<string, List<Product>> Catalog { get; set; } = [];
    public List<Project> Projects { get; set; } = [];
    public AppPreferences Preferences { get; set; } = new();

    private static Dictionary<string, List<Material>> SeedMaterials() => new()
    {
        ["ЛДСП"] =
        [
            new() { Name = "ЛДСП белый 16 мм", Cost = 850, Unit = "m2", SheetLength = 2750, SheetWidth = 1830 },
            new() { Name = "ЛДСП графит 18 мм", Cost = 1180, Unit = "m2", SheetLength = 2800, SheetWidth = 2070 }
        ],
        ["Фурнитура"] =
        [
            new() { Name = "Петля с доводчиком", Cost = 110, Unit = "pc" },
            new() { Name = "Направляющие 450 мм", Cost = 640, Unit = "pc" }
        ],
        ["Кромка"] =
        [
            new() { Name = "Кромка ПВХ 2 мм белая", Cost = 28, Unit = "lm" },
            new() { Name = "Кромка ПВХ 1 мм графит", Cost = 24, Unit = "lm" }
        ],
        ["Прочее"] =
        [
            new() { Name = "Упаковка", Cost = 250, Unit = "pc" }
        ]
    };
}

public static class ColoredBoards
{
    public const string Category = "Пиломатериалы";
    public const string Group = "ЛДСП 16 мм цветное";

    public static bool IsDsp(Material? material) => material is not null &&
        (material.Group == Group || material.Name.Contains("ДСП", StringComparison.OrdinalIgnoreCase));

    public static void Initialize(Database database)
    {
        if (database.ColoredBoardsInitialized && database.ChampagneBoardInitialized && database.KronospanColorRangeInitialized) return;
        const string category = Category;
        database.Materials.TryAdd(category, []);
        if (!database.MaterialGroups.Contains(category)) database.MaterialGroups.Add(category);
        if (!database.ChampagneBoardInitialized)
        {
            Add("7045", "Сатин (Шампань) SU", 0xD5C9B6);
            database.ChampagneBoardInitialized = true;
        }
        if (!database.KronospanColorRangeInitialized)
        {
            foreach (var (code, name, rgb) in new (string, string, int)[]
            {
                ("K110", "Белый", 0xF5F4F2), ("K101", "Белый фасадный", 0xEEEDE8),
                ("K8100", "Белый жемчуг", 0xECEAE2), ("K8681", "Белый бриллиант", 0xFAFAF8),
                ("K564", "Миндаль", 0xD6C6AD), ("K7031", "Кремовый", 0xE2D6BE),
                ("0522", "Бежевый", 0xCBB99F), ("K191", "Холодный серый", 0xBEC1C2),
                ("K112", "Каменный серый", 0xADA9A2), ("0540", "Серый Манхэттен", 0x9E9C99),
                ("K1700", "Стальной серый", 0x878A8B), ("K197", "Серая шиншилла", 0xB8B8B3),
                ("K171", "Сланцевый серый", 0x626664), ("K162", "Графитовый серый", 0x515354),
                ("0515", "Песочный", 0xCBBDA6), ("K8533", "Макиато", 0xAD9784),
                ("K7166", "Латте", 0xB6A690), ("K7190", "Зелёная мамба", 0x7F9D52),
                ("K9551", "Красный оксид", 0x925346), ("K5982", "Мидия", 0xD6CBC0),
                ("0244", "Петроль", 0x345D64), ("K301", "Капучино", 0xA89480),
                ("K6299", "Кобальтовый серый", 0x777A80), ("K096", "Глинистый серый", 0x938B81),
                ("K097", "Сумеречный синий", 0x666F82), ("K098", "Керамический красный", 0xA96657),
                ("K5994", "Синий Алби", 0x637A92), ("K7181", "Тёмный шоколад", 0x52403A),
                ("K166", "Базальт", 0x5E5C57), ("K512", "Нежный розовый", 0xC79791),
                ("K513", "Маршмеллоу", 0xE7CCC6), ("K514", "Глубокая Сахара", 0xB98562),
                ("K515", "Пряный красный", 0x984E46), ("K516", "Ириска", 0xBB8755),
                ("K517", "Лазурный синий", 0x4D82A5), ("K518", "Синий прибой", 0x81A4B5),
                ("K521", "Дымчатый зелёный", 0x758578), ("K680", "Каменный бежевый", 0xC1B5A4),
                ("K681", "Макадамия", 0xBDAB96), ("K682", "Альпака", 0x9C8C7A),
                ("K683", "Каджун", 0xA77562), ("K684", "Чёрный трюфель", 0x49443F),
                ("K685", "Стальной синий", 0x617383), ("K687", "Тёмный лес", 0x414F43),
                ("K522", "Алюминий флэш", 0xA8A9A7), ("K523", "Платиновый диск", 0xB5B4AE)
            })
                Add(code, name, rgb);
            database.KronospanColorRangeInitialized = true;
        }
        if (database.ColoredBoardsInitialized) return;
        foreach (var (code, name, rgb) in new (string, string, int)[]
        {
            ("K8685", "Снежно-белый", 0xF5F4ED), ("K5981", "Кашемир", 0xC8BCAE),
            ("K519", "Мышиный серый", 0xA6A39D), ("K164", "Антрацит", 0x45464A),
            ("K190", "Чёрный", 0x232326), ("0514", "Слоновая кость", 0xE9DAB9),
            ("K134", "Солнечный жёлтый", 0xE9BA38), ("K132", "Оранжевый", 0xE17A32),
            ("K7113", "Красный чили", 0xB83C38), ("K686", "Пудровый розовый", 0xD6ABB0),
            ("K125", "Королевский синий", 0x355293), ("K8984", "Тёмно-синий", 0x29354C),
            ("K7063", "Пастельный зелёный", 0xA6B99E), ("K520", "Тёмный изумруд", 0x33564F),
            ("K9561", "Оксид зелёный", 0x6E7860)
        })
            Add(code, name, rgb);
        database.ColoredBoardsInitialized = true;

        void Add(string code, string name, int rgb)
        {
            var id = $"kronospan-uni-16-{code}";
            if (database.Materials.Values.SelectMany(items => items).Any(item => item.Id == id)) return;
            database.Materials[category].Add(new Material
            {
                Id = id, Group = Group, Name = $"{code} {name}", Unit = "m2",
                SheetLength = 2800, SheetWidth = 2070, EdgeBandingEnabled = true, Texture = Swatch(rgb)
            });
        }
    }

    public static string Swatch(int rgb)
    {
        // A 1x1 24-bit BMP; the existing texture pipeline scales it for each surface.
        byte[] bmp = [66, 77, 58, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0,
            40, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 24, 0, 0, 0,
            0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            (byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16), 0];
        return "data:image/bmp;base64," + Convert.ToBase64String(bmp);
    }
}

public sealed class Project
{
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = "Новый проект";
    public string Counterparty { get; set; } = "Частный заказчик";
    public string Address { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.MinValue;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public List<Product> Products { get; set; } = [];
    public List<Payroll> Payrolls { get; set; } = [];
    public List<CutLayoutOverride> CutLayout { get; set; } = [];
    public List<SavedCutPlan> CutPlans { get; set; } = [];
    public string ActiveCutPlanId { get; set; } = "";
    public List<SavedCutPlan> AdditionalCutPlans { get; set; } = [];
    public string ActiveAdditionalCutPlanId { get; set; } = "";
}

public sealed class SavedCutPlan
{
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = "";
    public string Algorithm { get; set; } = "";
    public bool Automatic { get; set; }
    public string InputSignature { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public List<CutLayoutOverride> Layout { get; set; } = [];
    public Dictionary<string, int> SheetCounts { get; set; } = [];
}

public sealed class CutLayoutOverride
{
    public string MaterialId { get; set; } = "";
    public int SheetNumber { get; set; }
    public string InstanceId { get; set; } = "";
    public double BaseLength { get; set; }
    public double BaseWidth { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Length { get; set; }
    public double Width { get; set; }
    public bool Rotated { get; set; }
}
public sealed class AppPreferences
{
    public string UpdateChannel { get; set; } = "release";
    public bool ReceiveHotfixes { get; set; } = true;
    public string Language { get; set; } = "ru";
    public string MaterialPickerOrder { get; set; } = "alphabetical";
    public string Theme { get; set; } = "auto";
    public string AccentColor { get; set; } = "system";
    public bool CompactMode { get => InterfaceScale != "large"; set => InterfaceScale = value ? "normal" : "large"; }
    public string InterfaceScale { get; set; } = "normal";
    public bool MoreTransparency { get; set; }
    public string BackgroundMotion { get; set; } = "waves";
    public double AnimationSpeed { get; set; } = 1;
    public double CursorRevealRadius { get; set; } = 1;
    public string CutFileNameFormat { get; set; } = "project-date";
    public string DetailingFileNameFormat { get; set; } = "project-date";
    public string RemainderColor { get; set; } = "green";
    public bool ContrastCutLines { get; set; }
    public bool AcrylicBackgroundEnabled { get; set; } = true;
    public bool AnimationsEnabled { get; set; } = true;
    public bool CursorRevealEnabled { get; set; } = true;
    public string CutPalette { get; set; } = "blue";
    public string CutExportFormat { get; set; } = "pdf";
    public string DetailingExportFormat { get; set; } = "pdf";
    public bool DetailingIncludeImages { get; set; } = true;
    public double CutTrim { get; set; } = 10;
    public double CutGap { get; set; } = 6;
    public double CutUsefulRemainder { get; set; } = 200;
    public int CloudPublishIntervalMinutes { get; set; } = 15;
    public bool RotationDefaultsMigrated { get; set; }
    public bool SystemThemeDefaultMigrated { get; set; }
    public int ThemeDefaultsVersion { get; set; }
}

public sealed class Product
{
    public string Id { get; set; } = Ids.NewId();
    public string Group { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.MinValue;
    public string SourceCatalogProductId { get; set; } = "";
    public string Name { get; set; } = "Новое изделие";
    public string Image { get; set; } = "";
    public double Length { get; set; } = 600;
    public double Depth { get; set; } = 500;
    public double Height { get; set; } = 720;
    public double Qty { get; set; } = 1;
    public bool HasLegs { get; set; }
    public double LegHeight { get; set; } = 100;
    public List<FixedSize> FixedSizes { get; set; } = [];
    public List<Detail> Details { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public string DimensionsText => $"{Length:0.##} × {Depth:0.##} × {Height:0.##} мм";

    [System.Text.Json.Serialization.JsonIgnore]
    public string SizeText => $"{DimensionsText} · {Qty:0.##} шт.";

    public override string ToString() => $"{Name} · {Length:0} x {Depth:0} x {Height:0} · {Qty:0} шт.";
}

public sealed class Detail
{
    public double? ProjectUnitPrice { get; set; }
    public string ProjectPriceMaterialId { get; set; } = "";
    public string ProjectPriceUnit { get; set; } = "";
    public string ProjectPriceMode { get; set; } = "";
    public double ProjectPriceQuantity { get; set; } = 1;
    public bool? ProjectPriceIsManual { get; set; }
    public double ProjectWasteAllowancePercent { get; set; }
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = "Новая деталь";
    public double Qty { get; set; } = 1;
    public string Type { get; set; } = "ЛДСП";
    public string MaterialId { get; set; } = "";
    public string LengthExpr { get; set; } = "длина изделия";
    public string WidthExpr { get; set; } = "глубина изделия";
    public bool AllowRotation { get; set; } = true;
    public List<DetailEdgeBand> EdgeBands { get; set; } = [];
    public bool IsGeneratedEdgeBand { get; set; }
    public bool IsGeneratedLeg { get; set; }

    public override string ToString() => $"{Name} · {LengthExpr} x {WidthExpr} · {Qty:0} шт.";
}

public sealed class DetailEdgeBand
{
    public string Side { get; set; } = "";
    public string MaterialId { get; set; } = "";
    public string Type { get; set; } = "Кромка";
}

public sealed class Material
{
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = "Новый материал";
    public string Group { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public double Cost { get; set; }
    public double WasteAllowancePercent { get; set; }
    public string Unit { get; set; } = "pc";
    public string PriceMode { get; set; } = "unit";
    public double RollLength { get; set; }
    public double SheetLength { get; set; }
    public double SheetWidth { get; set; }
    public bool TextureDirection { get; set; }
    public string Texture { get; set; } = "";
    public bool EdgeBandingEnabled { get; set; }
}

public sealed class FixedSize
{
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = "";
    public double Value { get; set; }
}

public sealed class Payroll
{
    public string Id { get; set; } = Ids.NewId();
    public string Mode { get; set; } = "fixed";
    public double Amount { get; set; }
    public double Rate { get; set; }
    public string Scope { get; set; } = "all-dsp";
    public string Note { get; set; } = "";
}

public sealed record MaterialChoice(string Type, Material Material)
{
    public override string ToString() => Material.Name;

    private static string UnitLabel(string unit) => unit switch
    {
        "m2" => "м²",
        "lm" => "пог. м",
        _ => "шт."
    };
}

public sealed record CustomerProductItem(string Counterparty, Project? Project, Product Product)
{
    public string CustomerName => Counterparty;
    public string ProductName => Product.Name;
    public string ProjectName => Project?.Name ?? "Каталог";
    public string SizeText => $"{Product.Length:0} x {Product.Depth:0} x {Product.Height:0} · {Product.Qty:0} шт.";

    public override string ToString() => $"{Product.Name} · {ProjectName} · {SizeText}";
}

public sealed record DetailCalc(double Length, double Width, double Qty, double Area, double RawArea, double Usage, double Cost, Material? Material, string Error = "");
public sealed record Totals(double Area, double RawArea, double ProductCost, double Payroll, double Cost);

public static class Ids
{
    public static string NewId() => Guid.NewGuid().ToString("N")[..12];
}
