namespace Scraping.Models
{
    public class FishPageModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        // Minijuego de pesca, con sus apartados (tutorial, comportamientos)
        public WikiContentSectionModel? FishingMiniGame { get; set; }
        // Tipos de peces: caña, mercado nocturno, legendarios, trampa para cangrejos, otras capturas
        public string CategoriesTitle { get; set; } = string.Empty;
        public List<FishCategoryModel> Categories { get; set; } = new List<FishCategoryModel>();
        public FishRecipesModel? Recipes { get; set; }
        // Tabla de cuándo compensa convertir el pescado en sashimi
        public WikiContentSectionModel? Sashimi { get; set; }

        // Secciones de primer nivel que no encajan en las anteriores (red de seguridad)
        public List<WikiContentSectionModel> AdditionalSections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FishCategoryModel
    {
        public string Title { get; set; } = string.Empty;
        // Texto anterior a la tabla
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();
        // Cabeceras de la tabla tal cual, en orden
        public List<string> Columns { get; set; } = new List<string>();
        public List<FishModel> Fish { get; set; } = new List<FishModel>();
        // Texto posterior a la tabla
        public List<string> Notes { get; set; } = new List<string>();

        // Otras tablas y subapartados (red de seguridad)
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FishModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen ("Pufferfish")
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Precio de venta por calidad: sin profesión, con Pescador (+25%) y con Pesquero (+50%)
        public List<WikiQualityPriceModel> SellPrices { get; set; } = new List<WikiQualityPriceModel>();
        public List<WikiQualityPriceModel> FisherSellPrices { get; set; } = new List<WikiQualityPriceModel>();
        public List<WikiQualityPriceModel> AnglerSellPrices { get; set; } = new List<WikiQualityPriceModel>();

        // Dónde y cuándo se pesca, tal cual en la web (una línea por renglón)
        public string Location { get; set; } = string.Empty;
        public string Time { get; set; } = string.Empty;
        // Estaciones y clima con su icono ("Summer"), y el texto completo de la celda
        public List<WikiItemModel> Seasons { get; set; } = new List<WikiItemModel>();
        public string SeasonsText { get; set; } = string.Empty;
        public List<WikiItemModel> Weather { get; set; } = new List<WikiItemModel>();
        public string WeatherText { get; set; } = string.Empty;

        // Tamaño tal cual ("1–37", en pulgadas en EN y centímetros en ES) y sus extremos
        public string Size { get; set; } = string.Empty;
        public int? SizeMinValue { get; set; }
        public int? SizeMaxValue { get; set; }

        // Dificultad y comportamiento en el minijuego ("80 floater")
        public string DifficultyAndBehavior { get; set; } = string.Empty;
        public int? DifficultyValue { get; set; }
        public string Behavior { get; set; } = string.Empty;
        public string BaseXp { get; set; } = string.Empty;
        public int? BaseXpValue { get; set; }

        // Solo trampa para cangrejos: probabilidad sin y con la profesión Marinero
        public List<FishTrapChanceModel> TrapChances { get; set; } = new List<FishTrapChanceModel>();

        // Lotes, recetas, regalos y misiones en los que se usa
        public List<WikiItemModel> UsedIn { get; set; } = new List<WikiItemModel>();

        // Columnas que no encajan en los campos anteriores (red de seguridad)
        public List<WikiExtraColumnModel> OtherColumns { get; set; } = new List<WikiExtraColumnModel>();
    }

    public class FishTrapChanceModel
    {
        // Subcabecera tal cual ("Non-Mariner", "Con prof. Marino")
        public string Label { get; set; } = string.Empty;
        public string Chance { get; set; } = string.Empty;
    }

    public class FishRecipesModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        // Cabeceras de la tabla tal cual, en orden
        public List<string> Columns { get; set; } = new List<string>();
        public List<FishRecipeModel> Recipes { get; set; } = new List<FishRecipeModel>();
        public List<string> Notes { get; set; } = new List<string>();
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FishRecipeModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiItemModel> Ingredients { get; set; } = new List<WikiItemModel>();
        public List<WikiEdibilityModel> Edibility { get; set; } = new List<WikiEdibilityModel>();
        // Texto cuando no son valores (p. ej. "N/A" en el fertilizante)
        public string EdibilityText { get; set; } = string.Empty;
        // Dónde se aprende la receta ("The Queen of Sauce 21 Summer, Year 1", "Stardrop Saloon for 300g")
        public List<WikiItemModel> RecipeSources { get; set; } = new List<WikiItemModel>();
        public List<WikiQualityPriceModel> SellPrices { get; set; } = new List<WikiQualityPriceModel>();
        public List<WikiExtraColumnModel> OtherColumns { get; set; } = new List<WikiExtraColumnModel>();
    }
}
