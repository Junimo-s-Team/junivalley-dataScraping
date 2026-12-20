namespace Scraping.Models
{
    public class ArtisanGoodsPageModel
    {
        public string Title { get; set; } = string.Empty;
        // Introducción: calidad de los ingredientes, profesión Artesano, Piña Colada...
        public string Description { get; set; } = string.Empty;

        public WikiContentSectionModel? ProcessingTime { get; set; }
        // Máquinas que producen solas (Colmena) y máquinas que transforman un objeto (Tonel, Barril...)
        public ArtisanMachineGroupModel? ProductionMachines { get; set; }
        public ArtisanMachineGroupModel? ProcessingMachines { get; set; }

        // Secciones de primer nivel de la wiki que no encajan en ninguna de las anteriores (red de seguridad)
        public List<WikiContentSectionModel> AdditionalSections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class ArtisanMachineGroupModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<ArtisanMachineModel> Machines { get; set; } = new List<ArtisanMachineModel>();
    }

    public class ArtisanMachineModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen de la máquina ("Bee_House")
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        // Texto de la sección ("Artículo principal: ...", notas sobre la calidad...)
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        public ArtisanMachineInfoModel? Machine { get; set; }
        // Cabeceras de la tabla de productos tal cual, en orden
        public List<string> ProductColumns { get; set; } = new List<string>();
        public List<ArtisanProductModel> Products { get; set; } = new List<ArtisanProductModel>();

        // Texto posterior a las tablas, otras tablas y subapartados (red de seguridad)
        public List<string> Notes { get; set; } = new List<string>();
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    /// <summary>Ficha de la máquina: lo que cuesta fabricarla y de dónde sale la receta.</summary>
    public class ArtisanMachineInfoModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        // Materiales con su cantidad ("Wood (40)") e icono
        public List<WikiItemModel> Ingredients { get; set; } = new List<WikiItemModel>();
        public string IngredientsText { get; set; } = string.Empty;
        // "Farming Level 3", "Pierre's for 10,000g"... con su icono
        public WikiItemModel? RecipeSource { get; set; }
    }

    public class ArtisanProductModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen del producto ("Pale_Ale")
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Ingredientes con icono ("Hops (1)") y el texto completo de la celda ("Milk (1) or Large Milk (1)")
        public List<WikiItemModel> Ingredients { get; set; } = new List<WikiItemModel>();
        public string IngredientsText { get; set; } = string.Empty;
        public string ProcessingTime { get; set; } = string.Empty;
        // Solo en la colmena ("All but Winter")
        public string Availability { get; set; } = string.Empty;

        // Precio de venta por calidad (o uno solo, como "Base")
        public List<WikiQualityPriceModel> SellPrices { get; set; } = new List<WikiQualityPriceModel>();
        // Precio cuando es una fórmula ("2 × Base Fruit Price + 50")
        public string SellPriceText { get; set; } = string.Empty;

        // Energía y salud por calidad (o una sola, como "Base")
        public List<WikiEdibilityModel> Edibility { get; set; } = new List<WikiEdibilityModel>();
        // Texto cuando no son valores fijos ("Inedible", "2 × Base Fruit Energy...")
        public string EdibilityText { get; set; } = string.Empty;
        // Efectos al consumirlo ("Speed (+1)", "Max Energy (+30)")
        public List<WikiItemModel> Buffs { get; set; } = new List<WikiItemModel>();

        // Solo en el tonel: precio y días de añejamiento para cada calidad
        public List<ArtisanAgedPriceModel> AgedPrices { get; set; } = new List<ArtisanAgedPriceModel>();

        // Filas del mismo producto que cambian en alguna columna (tipos de miel, ingredientes del aceite...)
        public List<ArtisanProductVariantModel> Variants { get; set; } = new List<ArtisanProductVariantModel>();

        // Columnas que no encajan en los campos anteriores (red de seguridad)
        public List<ArtisanExtraColumnModel> OtherColumns { get; set; } = new List<ArtisanExtraColumnModel>();
    }

    public class ArtisanAgedPriceModel
    {
        // Base, Silver, Gold o Iridium
        public string Quality { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        // Precio tal cual ("375g", "(3 x Base) x 1.25"); valor solo si es un precio fijo
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
        // Días desde la calidad anterior ("Aged: 9 Days") y desde el principio ("Total: 17 Days")
        public string Aged { get; set; } = string.Empty;
        public int? AgedDaysValue { get; set; }
        public string Total { get; set; } = string.Empty;
        public int? TotalDaysValue { get; set; }
    }

    public class ArtisanProductVariantModel
    {
        // Solo se rellenan las columnas que cambian entre filas del producto
        public string Availability { get; set; } = string.Empty;
        public string AvailabilityImage { get; set; } = string.Empty;
        // Tipo de la variante ("Tulip" en la miel) con su icono
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public List<WikiItemModel> Ingredients { get; set; } = new List<WikiItemModel>();
        public string IngredientsText { get; set; } = string.Empty;
        public string ProcessingTime { get; set; } = string.Empty;
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
    }

    public class ArtisanExtraColumnModel
    {
        public string Header { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public List<WikiItemModel> Items { get; set; } = new List<WikiItemModel>();
    }
}
