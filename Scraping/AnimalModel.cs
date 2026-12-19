namespace Scraping.Models
{
    public class AnimalPageModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        // Mascotas: imágenes y regalos por tipo (Cat, Dog, Turtle) + el texto completo de la sección
        public List<PetModel> Pets { get; set; } = new List<PetModel>();
        public AnimalSectionModel? PetsInfo { get; set; }

        public HorseModel? Horse { get; set; }

        // Cuidado animal (amistad, ánimo, producción, calidad, comida...) y venta de animales
        public AnimalSectionModel? AnimalCare { get; set; }
        public AnimalSectionModel? SellingAnimals { get; set; }

        public FarmAnimalGroupModel? CoopAnimals { get; set; }
        public FarmAnimalGroupModel? BarnAnimals { get; set; }
        public AnimalSectionModel? SlimeHutch { get; set; }
        public OtherAnimalsModel? OtherAnimals { get; set; }
        public AnimalSectionModel? Bugs { get; set; }

        // Secciones de primer nivel de la wiki que no encajan en ninguna de las anteriores (red de seguridad)
        public List<AnimalSectionModel> AdditionalSections { get; set; } = new List<AnimalSectionModel>();
    }

    /// <summary>
    /// Sección de texto de la wiki. Description une los párrafos con líneas en blanco y muestra las listas
    /// como líneas "- elemento", en el mismo orden en que aparecen en la página.
    /// </summary>
    public class AnimalSectionModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<AnimalImageModel> Images { get; set; } = new List<AnimalImageModel>();
        public List<AnimalSectionModel> Sections { get; set; } = new List<AnimalSectionModel>();
    }

    public class AnimalImageModel
    {
        public string Image { get; set; } = string.Empty;
        // Pie de foto
        public string Description { get; set; } = string.Empty;
    }

    public class PetModel
    {
        public string Type { get; set; } = string.Empty;
        public List<string> Images { get; set; } = new List<string>();
        public List<PetGiftModel> Gifts { get; set; } = new List<PetGiftModel>();
        // Notas al pie de la tabla de regalos (p. ej. "* Nota: incluye Alga verde, Gelatina de río y Basura")
        public List<string> Notes { get; set; } = new List<string>();
    }

    public class PetGiftModel
    {
        public string Image { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        // Cantidad tal cual la muestra la wiki: "1", "2", "3-4"
        public string Quantity { get; set; } = string.Empty;
        public string Chance { get; set; } = string.Empty;
        // Solo para filas de texto libre (p. ej. "Cualquier pez de montaña actualmente capturable, excluyendo...")
        public string Description { get; set; } = string.Empty;
    }

    public class HorseModel
    {
        public string Image { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    public class FarmAnimalGroupModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<FarmAnimalSpeciesModel> Species { get; set; } = new List<FarmAnimalSpeciesModel>();
    }

    /// <summary>Un apartado por especie (Gallinas, Patos, Vacas...) con su texto y las filas de su tabla.</summary>
    public class FarmAnimalSpeciesModel
    {
        public string Name { get; set; } = string.Empty;
        public string MainArticle { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<FarmAnimalModel> Animals { get; set; } = new List<FarmAnimalModel>();
    }

    public class FarmAnimalModel
    {
        public string Name { get; set; } = string.Empty;
        // Variante según la imagen (p. ej. "White Chicken", "Brown Cow"), ya que el nombre puede repetirse
        public string Variant { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Cost { get; set; } = string.Empty;
        public int? CostValue { get; set; }
        // Edificio necesario (Big Coop, Deluxe Barn...). Vacío si la tabla no tiene esa columna
        public string Requirements { get; set; } = string.Empty;
        public List<AnimalProductModel> Produce { get; set; } = new List<AnimalProductModel>();
        // Precio de venta con 5 corazones de amistad
        public string SellPrice { get; set; } = string.Empty;
        public int? SellPriceValue { get; set; }
    }

    public class AnimalProductModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public string Price { get; set; } = string.Empty;
        public int? PriceValue { get; set; }
    }

    public class OtherAnimalsModel
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<OtherAnimalModel> Animals { get; set; } = new List<OtherAnimalModel>();
    }

    public class OtherAnimalModel
    {
        public string Name { get; set; } = string.Empty;
        public string Image { get; set; } = string.Empty;
        public List<AnimalImageModel> Images { get; set; } = new List<AnimalImageModel>();
        public string Description { get; set; } = string.Empty;
    }
}
