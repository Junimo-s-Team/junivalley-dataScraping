namespace Scraping.Models
{
    /// <summary>Sección de texto que además conserva sus tablas (p. ej. "Cultivos gigantes" en Lo básico).</summary>
    public class WikiContentSectionModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();
        public List<WikiTableModel> Tables { get; set; } = new List<WikiTableModel>();
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    /// <summary>Fase de crecimiento de un cultivo o árbol: imagen y días que dura.</summary>
    public class WikiGrowthStageModel
    {
        public string Image { get; set; } = string.Empty;
        public string Days { get; set; } = string.Empty;
        public int? DaysValue { get; set; }
    }

    public class WikiQualityPriceModel
    {
        // Base, Silver, Gold o Iridium
        public string Quality { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
    }

    public class WikiEdibilityModel
    {
        // Base, Silver, Gold o Iridium
        public string Quality { get; set; } = string.Empty;
        public int? Energy { get; set; }
        public int? Health { get; set; }
    }

    // Columna de una tabla que no encaja en ningún campo del modelo: cabecera, texto y objetos con icono
    public class WikiExtraColumnModel
    {
        public string Header { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public List<WikiItemModel> Items { get; set; } = new List<WikiItemModel>();
    }
}
