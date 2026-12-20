namespace Scraping.Common
{
    // Carpeta donde se guardan los JSON. Por defecto: ~/Documents/JuniValley/Scrapping.
    // Se puede cambiar con la variable de entorno SCRAPING_OUTPUT_DIR (útil para probar sin
    // tocar los ficheros de Documents).
    public static class OutputPaths
    {
        public const string Villagers = "villagers";
        public const string Quests = "quests";
        public const string General = "general";
        public const string Animals = "animals";
        public const string Crops = "crops";
        public const string FruitTrees = "fruit-trees";
        public const string ArtisanGoods = "artisan-goods";
        public const string Fish = "fish";

        public static string Root
        {
            get
            {
                string? custom = Environment.GetEnvironmentVariable("SCRAPING_OUTPUT_DIR");
                return !string.IsNullOrWhiteSpace(custom)
                    ? custom
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "JuniValley", "Scrapping");
            }
        }

        public static string GetFolder(string languageCode, string category)
            => Path.Combine(Root, languageCode.ToUpper(), category);

        // Borra los JSON de una categoría antes de volver a generarla, para que no queden ficheros antiguos
        public static void ResetFolder(string languageCode, string category)
        {
            string folder = GetFolder(languageCode, category);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
            Directory.CreateDirectory(folder);
        }
    }
}
