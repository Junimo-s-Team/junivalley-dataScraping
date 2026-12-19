namespace Scraping.Models
{
    /// <summary>
    /// Tabla de la wiki sin una estructura fija (p. ej. "Cultivos gigantes" o "Semillas variadas").
    /// Las celdas combinadas (rowspan/colspan) se repiten en cada fila y columna que ocupan.
    /// </summary>
    public class WikiTableModel
    {
        // Cabecera que ocupa todo el ancho de la tabla ("Giant Crops", "Example: Cranberries")
        public string Title { get; set; } = string.Empty;
        // Última fila de cabeceras antes de los datos ("Season", "Seeds")
        public List<string> Headers { get; set; } = new List<string>();
        public List<List<WikiTableCellModel>> Rows { get; set; } = new List<List<WikiTableCellModel>>();
    }

    public class WikiTableCellModel
    {
        // Texto visible; los párrafos y saltos de línea se separan con '\n'
        public string Text { get; set; } = string.Empty;
        // Objetos enlazados con su icono ("Cauliflower Seeds" + Cauliflower_Seeds.png)
        public List<WikiItemModel> Items { get; set; } = new List<WikiItemModel>();
        // Imágenes que no son el icono de un objeto (p. ej. Giant_Cauliflower.png)
        public List<string> Images { get; set; } = new List<string>();
    }

    public class WikiItemModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
    }
}
