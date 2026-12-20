namespace Scraping.Models
{
    public class FruitTreesPageModel
    {
        public string Title { get; set; } = string.Empty;
        // Introducción: maduración, espacio libre alrededor, invernadero, talar...
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        public WikiContentSectionModel? FruitQualityAndPrice { get; set; }

        // Primavera, Verano y Otoño, en el orden de la página
        public List<FruitTreeSeasonModel> Seasons { get; set; } = new List<FruitTreeSeasonModel>();

        public WikiContentSectionModel? Weather { get; set; }
        // Solo existe en la wiki inglesa
        public WikiContentSectionModel? Tips { get; set; }
        public WikiContentSectionModel? Bugs { get; set; }

        // Secciones de primer nivel de la wiki que no encajan en ninguna de las anteriores (red de seguridad)
        public List<WikiContentSectionModel> AdditionalSections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FruitTreeSeasonModel
    {
        // Clave independiente del idioma: Spring, Summer, Fall
        public string Key { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<FruitTreeModel> Trees { get; set; } = new List<FruitTreeModel>();
    }

    public class FruitTreeModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen del brote ("Apricot_Sapling")
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        // Fases 1 a 4, con los días que dura cada una
        public List<WikiGrowthStageModel> Stages { get; set; } = new List<WikiGrowthStageModel>();
        // Árbol maduro (fase 5) y su cabecera tal cual ("Stage 5 - Spring, Summer, Fall, Winter")
        public string MatureTitle { get; set; } = string.Empty;
        public string MatureImage { get; set; } = string.Empty;
        public string TotalDays { get; set; } = string.Empty;
        public int? TotalDaysValue { get; set; }
        // Árbol con fruta y estación en que la da
        public string HarvestImage { get; set; } = string.Empty;
        public WikiItemModel? HarvestSeason { get; set; }

        public FruitTreeSaplingModel? Sapling { get; set; }
        public WikiItemModel? Fruit { get; set; }
        public List<WikiQualityPriceModel> SellPrices { get; set; } = new List<WikiQualityPriceModel>();
        public List<WikiEdibilityModel> Edibility { get; set; } = new List<WikiEdibilityModel>();
        public List<WikiItemModel> UsedIn { get; set; } = new List<WikiItemModel>();

        // Texto posterior a las tablas, otras tablas y subapartados (red de seguridad)
        public List<string> Notes { get; set; } = new List<string>();
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FruitTreeSaplingModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public List<FruitTreeSaplingSourceModel> Sources { get; set; } = new List<FruitTreeSaplingSourceModel>();
    }

    public class FruitTreeSaplingSourceModel
    {
        // Tienda, tomada de la cabecera de la columna ("Pierre's", "Traveling Cart", "Island Trader")
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        // Precio tal cual ("2,000g", "1,500–2,500g", "Dragon Tooth (5)")
        public string Price { get; set; } = string.Empty;
        // Solo para precios en oro; en un rango, el mínimo y el máximo
        public int? PriceValue { get; set; }
        public int? PriceMaxValue { get; set; }
        // Icono del objeto con el que se paga, si el precio no es en oro
        public string PriceImage { get; set; } = string.Empty;
    }
}
