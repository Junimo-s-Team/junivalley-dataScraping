namespace Scraping.Models
{
    /// <summary>
    /// Sección de texto de la wiki. Description une los párrafos con líneas en blanco y muestra las listas
    /// como líneas "- elemento", en el mismo orden en que aparecen en la página.
    /// </summary>
    public class WikiSectionModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();
        public List<WikiSectionModel> Sections { get; set; } = new List<WikiSectionModel>();
    }

    public class WikiImageModel
    {
        public string Image { get; set; } = string.Empty;
        // Pie de foto
        public string Description { get; set; } = string.Empty;
    }
}
