namespace Scraping.Models
{
    /// <summary>Páginas de cebos y de aparejos: texto, la tabla de objetos y el resto de secciones.</summary>
    public class FishingEquipmentPageModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<WikiImageModel> Images { get; set; } = new List<WikiImageModel>();

        // Cabeceras de la tabla de objetos tal cual, en orden
        public List<string> Columns { get; set; } = new List<string>();
        public List<FishingEquipmentItemModel> Items { get; set; } = new List<FishingEquipmentItemModel>();

        // Secciones de la página (usos, apilamiento, rentabilidad, errores...), sin la tabla de objetos
        public List<WikiContentSectionModel> Sections { get; set; } = new List<WikiContentSectionModel>();
    }

    public class FishingEquipmentItemModel
    {
        // Clave independiente del idioma: nombre del archivo de la imagen ("Dressed_Spinner")
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;

        // Precio de compra tal cual ("1,000g", "5" en gemas Qi, "N/A"); valor solo si es un número
        public string Purchase { get; set; } = string.Empty;
        public int? PurchaseValue { get; set; }
        // Icono de la moneda cuando no es oro (Qi_Gem)
        public string PurchaseCurrencyImage { get; set; } = string.Empty;

        // Materiales de fabricación con su icono y el texto completo de la celda ("N/A" si no se fabrica)
        public List<WikiItemModel> Crafting { get; set; } = new List<WikiItemModel>();
        public string CraftingText { get; set; } = string.Empty;

        // Columnas que no encajan en los campos anteriores (red de seguridad)
        public List<WikiExtraColumnModel> OtherColumns { get; set; } = new List<WikiExtraColumnModel>();
    }
}
