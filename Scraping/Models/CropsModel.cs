namespace Scraping.Models
{
    public class CropsPageModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Lo básico: monstruos, cuervos, fertilizar, espalderas, tiempos, cultivos gigantes, calidad, oro por día...
        public CropsSectionModel? Basics { get; set; }

        // Primavera, Verano, Otoño, Invierno y Especiales, en el orden de la página
        public List<CropSeasonModel> Seasons { get; set; } = new List<CropSeasonModel>();

        public CropsSectionModel? ArtisanGoods { get; set; }
        public CropsSectionModel? Achievements { get; set; }
        public CropsSectionModel? Notes { get; set; }
        public CropsSectionModel? ExternalLinks { get; set; }

        // Secciones de primer nivel de la wiki que no encajan en ninguna de las anteriores (red de seguridad)
        public List<CropsSectionModel> AdditionalSections { get; set; } = new List<CropsSectionModel>();
    }

    /// <summary>Sección de texto que además conserva sus tablas (p. ej. "Cultivos gigantes" en Lo básico).</summary>
    public class CropsSectionModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<CropsSectionModel> Sections { get; set; } = new List<CropsSectionModel>();
    }

    public class CropSeasonModel
    {
        // Clave independiente del idioma: Spring, Summer, Fall, Winter, Special
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<CropModel> Crops { get; set; } = new List<CropModel>();
    }

    public class CropModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen de la semilla ("Jazz_Seeds").
        // Vacía en los apartados sin tabla de cultivo (Semillas variadas, Semillas silvestres...).
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        // Párrafos anteriores a la tabla
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        public CropSeedModel? Seed { get; set; }
        public List<CropStageModel> Stages { get; set; } = new List<CropStageModel>();
        public string HarvestImage { get; set; } = string.Empty;
        // Imagen de la planta tras la cosecha, solo en cultivos que vuelven a producir
        public string RegrowthImage { get; set; } = string.Empty;
        public string TotalDays { get; set; } = string.Empty;
        public int? TotalDaysValue { get; set; }
        public string Regrowth { get; set; } = string.Empty;
        public int? RegrowthDaysValue { get; set; }

        public List<CropSellPriceModel> SellPrices { get; set; } = new List<CropSellPriceModel>();
        // Energía y salud por calidad; vacío si no es comestible
        public List<CropEdibilityModel> Edibility { get; set; } = new List<CropEdibilityModel>();
        // Texto de la celda cuando no hay valores ("Inedible" / "Incomible")
        public string EdibilityText { get; set; } = string.Empty;
        public List<WikiItemModel> UsedIn { get; set; } = new List<WikiItemModel>();
        public List<CropGoldPerDayModel> GoldPerDay { get; set; } = new List<CropGoldPerDayModel>();

        // Notas al pie de la tabla y cualquier texto posterior a ella
        public List<string> Notes { get; set; } = new List<string>();
        // Otras tablas del apartado (p. ej. las semillas en que se convierten las Semillas variadas)
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<CropsSectionModel> Sections { get; set; } = new List<CropsSectionModel>();
    }

    public class CropSeedModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public List<CropSeedSourceModel> Sources { get; set; } = new List<CropSeedSourceModel>();
    }

    public class CropSeedSourceModel
    {
        // Tienda o fuente ("Pierre's", "JojaMart", "Dust Sprite (1% chance)")
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        // Precio tal cual ("30g", "Free"); vacío si la fuente no tiene precio
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
        // Icono del objeto con el que se paga, si el precio no es en oro ("Magma Cap (1)")
        public string PriceImage { get; set; } = string.Empty;
    }

    public class CropStageModel
    {
        public string Image { get; set; } = string.Empty;
        public string Days { get; set; } = string.Empty;
        public int? DaysValue { get; set; }
    }

    public class CropSellPriceModel
    {
        // Base, Silver, Gold o Iridium
        public string Quality { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
    }

    public class CropEdibilityModel
    {
        // Base, Silver, Gold o Iridium
        public string Quality { get; set; } = string.Empty;
        public int? Energy { get; set; }
        public int? Health { get; set; }
    }

    public class CropGoldPerDayModel
    {
        // Tal cual la wiki ("≈ 2.86g/d", "−20.74g/d")
        public string Value { get; set; } = string.Empty;
        public decimal? GoldValue { get; set; }
        // Texto de la nota al pie a la que remite el valor (1, 2, *), si la hay
        public string Note { get; set; } = string.Empty;
    }
}
