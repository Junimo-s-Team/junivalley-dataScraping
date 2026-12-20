namespace Scraping.Common
{
    public static class WikiKeys
    {
        private static readonly Dictionary<string, Dictionary<string, string>> Translations = new Dictionary<string, Dictionary<string, string>>
        {
            // MARK: - Villagers

            // Claves para el Infobox
            { "Birthday", new Dictionary<string, string> { { "EN", "Birthday" }, { "ES", "Cumpleaños" } } },
            { "Address", new Dictionary<string, string> { { "EN", "Address" }, { "ES", "Dirección" } } },
            { "LivesIn", new Dictionary<string, string> { { "EN", "Lives In" }, { "ES", "Vive en" } } },
            { "Family", new Dictionary<string, string> { { "EN", "Family" }, { "ES", "Familia" } } },
            { "Clinic", new Dictionary<string, string> { { "EN", "Clinic" }, { "ES", "Clínica" } } },
            { "BestGifts", new Dictionary<string, string> { { "EN", "Best Gifts" }, { "ES", "Mejores regalos" } } },

            // Claves para encabezados de sección (IDs o texto)
            { "HeartEvents", new Dictionary<string, string> { { "EN", "Heart_Events" }, { "ES", "Eventos_de_Corazón|Evento_de_Corazón|Evento_de_Corazones|Eventos_del_Corazón" } } },
            { "Gifts", new Dictionary<string, string> { { "EN", "Gifts" }, { "ES", "Regalos" } } },
            { "Schedule", new Dictionary<string, string> { { "EN", "Schedule" }, { "ES", "Agenda|Calendario" } } },
            { "MoviesAndConcessions", new Dictionary<string, string> { { "EN", "Movies_&_Concessions" }, { "ES", "Películas_y_Refrigerios" } } },
            { "Portraits", new Dictionary<string, string> { { "EN", "Portraits" }, { "ES", "Retratos" } } },
            { "Marriage", new Dictionary<string, string> { { "EN", "Marriage" }, { "ES", "Matrimonio" } } },
            { "Timeline", new Dictionary<string, string> { { "EN", "Timeline" }, { "ES", "Línea_de_Tiempo" } } },
            { "Interior", new Dictionary<string, string> { { "EN", "Interior|Interior_Layout" }, { "ES", "Interior" } } },

            // Claves para tipos de regalos
            { "Love", new Dictionary<string, string> { { "EN", "Love" }, { "ES", "Le_encanta" } } },
            { "Like", new Dictionary<string, string> { { "EN", "Like" }, { "ES", "Le_gusta" } } },
            { "Neutral", new Dictionary<string, string> { { "EN", "Neutral" }, { "ES", "Neutral" } } },
            { "Dislike", new Dictionary<string, string> { { "EN", "Dislike" }, { "ES", "No_le_gusta" } } },
            { "Hate", new Dictionary<string, string> { { "EN", "Hate" }, { "ES", "Odia" } } },

            // MARK: - Missions
            
            { "StoryQuests", new Dictionary<string, string> { { "EN", "List_of_Story_Quests" }, { "ES", "Lista_de_misiones_de_historia" } } },
            { "SpecialOrders", new Dictionary<string, string> { { "EN", "List_of_Special_Orders" }, { "ES", "Lista_de_pedidos_especiales" } } },
            { "QiSpecialOrders", new Dictionary<string, string> { { "EN", "List_of_Mr._Qi's_Special_Orders" }, { "ES", "Lista_de_pedidos_especiales_del_Sr._Qi" } } },
            { "QuestItems", new Dictionary<string, string> { { "EN", "List_of_Quest_Items" }, { "ES", "Lista_de_objetos_de_misión" } } },

            // MARK: - Farmhouse
            { "FarmhouseUpgrades", new Dictionary<string, string> { { "EN", "Upgrades" }, { "ES", "Mejoras" } } },
            { "FarmhouseRenovations", new Dictionary<string, string> { { "EN", "Renovations" }, { "ES", "Renovaciones" } } },
            { "SpouseRooms", new Dictionary<string, string> { { "EN", "Spouse/Roommate_Rooms" }, { "ES", "Habitaciones_para_cónyuges/compañeros" } } },

            // MARK: - Animals
            { "Pets", new Dictionary<string, string> { { "EN", "Pets" }, { "ES", "Mascotas" } } },
            { "Horse", new Dictionary<string, string> { { "EN", "Horse" }, { "ES", "Caballo" } } },
            { "CoopAnimals", new Dictionary<string, string> { { "EN", "Coop_Animals" }, { "ES", "Animales_de_corral" } } },
            { "BarnAnimals", new Dictionary<string, string> { { "EN", "Barn_Animals" }, { "ES", "Animales_de_establo" } } },
            { "OtherAnimals", new Dictionary<string, string> { { "EN", "Other_Animals" }, { "ES", "Otros_animales" } } },
            { "AnimalCare", new Dictionary<string, string> { { "EN", "Animal_Care" }, { "ES", "Cuidado_animal" } } },
            { "SellingAnimals", new Dictionary<string, string> { { "EN", "Selling_Animals" }, { "ES", "Vendiendo_animales" } } },
            { "SlimeHutch", new Dictionary<string, string> { { "EN", "Slime_Hutch" }, { "ES", "Criadero_de_babas" } } },
            { "Bugs", new Dictionary<string, string> { { "EN", "Bugs" }, { "ES", "Errores" } } },
            { "References", new Dictionary<string, string> { { "EN", "References" }, { "ES", "Referencias" } } },
            { "History", new Dictionary<string, string> { { "EN", "History" }, { "ES", "Historial" } } },
            // Texto (no id) con el que aparece cada mascota en los encabezados de las tablas de regalos
            { "CatName", new Dictionary<string, string> { { "EN", "Cat" }, { "ES", "Gato" } } },
            { "DogName", new Dictionary<string, string> { { "EN", "Dog" }, { "ES", "Perro" } } },
            { "TurtleName", new Dictionary<string, string> { { "EN", "Turtle" }, { "ES", "Tortuga" } } },
            { "CatGifts", new Dictionary<string, string> { { "EN", "Cat Gifts" }, { "ES", "Regalos_de_gatos" } } },
            { "PetGifts", new Dictionary<string, string> { { "EN", "Pet Gifts" }, { "ES", "Regalos de mascotas" } } },
            { "DogGifts", new Dictionary<string, string> { { "EN", "Dog Gifts" }, { "ES", "Regalos_de_perros" } } },
            { "TurtleGifts", new Dictionary<string, string> { { "EN", "Turtle Gifts" }, { "ES", "Regalos_de_tortuga" } } },

            // MARK: - Crops
            { "CropsBasics", new Dictionary<string, string> { { "EN", "Basics" }, { "ES", "Lo_básico" } } },
            { "SpringCrops", new Dictionary<string, string> { { "EN", "Spring_Crops" }, { "ES", "Cultivos_de_primavera" } } },
            { "SummerCrops", new Dictionary<string, string> { { "EN", "Summer_Crops" }, { "ES", "Cultivos_de_verano" } } },
            { "FallCrops", new Dictionary<string, string> { { "EN", "Fall_Crops" }, { "ES", "Cultivos_de_otoño" } } },
            { "WinterCrops", new Dictionary<string, string> { { "EN", "Winter_Crops" }, { "ES", "Cultivos_de_invierno" } } },
            { "SpecialCrops", new Dictionary<string, string> { { "EN", "Special_Crops" }, { "ES", "Cultivos_especiales" } } },
            { "CropsArtisanGoods", new Dictionary<string, string> { { "EN", "Artisan_Goods" }, { "ES", "Productos_artesanales" } } },
            { "CropsAchievements", new Dictionary<string, string> { { "EN", "Achievements" }, { "ES", "Logros" } } },
            { "CropsNotes", new Dictionary<string, string> { { "EN", "Notes" }, { "ES", "Notas" } } },
            { "CropsExternalLinks", new Dictionary<string, string> { { "EN", "External_Links" }, { "ES", "Otras_fuentes" } } },

            // MARK: - Fruit Trees
            { "FruitTreesQualityPrice", new Dictionary<string, string> { { "EN", "Fruit_Quality_&_Price" }, { "ES", "Calidad_y_Precio_de_la_Fruta" } } },
            { "FruitTreesSpring", new Dictionary<string, string> { { "EN", "Spring" }, { "ES", "Primavera" } } },
            { "FruitTreesSummer", new Dictionary<string, string> { { "EN", "Summer" }, { "ES", "Verano" } } },
            { "FruitTreesFall", new Dictionary<string, string> { { "EN", "Fall" }, { "ES", "Otoño" } } },
            { "FruitTreesWeather", new Dictionary<string, string> { { "EN", "Weather" }, { "ES", "Clima" } } },
            { "FruitTreesTips", new Dictionary<string, string> { { "EN", "Tips" }, { "ES", "Consejos" } } },
            { "FruitTreesBugs", new Dictionary<string, string> { { "EN", "Bugs" }, { "ES", "Errores" } } },

            // Artisan Goods
            { "ArtisanProcessingTime", new Dictionary<string, string> { { "EN", "Processing_Time" }, { "ES", "Tiempo_de_procesamiento" } } },
            { "ArtisanProductionMachines", new Dictionary<string, string> { { "EN", "Production_Machines" }, { "ES", "Máquinas_de_producción" } } },
            { "ArtisanProcessingMachines", new Dictionary<string, string> { { "EN", "Processing_Machines" }, { "ES", "Máquinas_de_procesamiento" } } },

            // Fish
            { "FishMiniGame", new Dictionary<string, string> { { "EN", "Fishing_Mini-Game" }, { "ES", "Minijuego" } } },
            { "FishTypes", new Dictionary<string, string> { { "EN", "Fish_Types" }, { "ES", "Tipos_de_peces" } } },
            { "FishRecipes", new Dictionary<string, string> { { "EN", "Recipes" }, { "ES", "Recetas" } } },
            { "FishSashimi", new Dictionary<string, string> { { "EN", "When_to_turn_fish_into_Sashimi" }, { "ES", "Cuándo_convertir_tu_pescado_en_Sashimi" } } },
        };

        /// <summary>
        /// Obtiene un diccionario con las claves traducidas para un idioma específico.
        /// </summary>
        /// <param name="languageCode">El código de idioma (ej. "ES", "EN").</param>
        /// <returns>Un diccionario con las claves traducidas.</returns>
        public static Dictionary<string, string> GetKeys(string languageCode)
        {
            if (string.IsNullOrEmpty(languageCode) || languageCode.ToUpper() == "EN")
            {
                languageCode = "EN"; // Inglés por defecto
            }
            else
            {
                languageCode = languageCode.ToUpper();
            }

            var translatedKeys = new Dictionary<string, string>();
            foreach (var keyPair in Translations)
            {
                // Si existe una traducción para el idioma, la usa. Si no, usa inglés como fallback.
                translatedKeys[keyPair.Key] = keyPair.Value.GetValueOrDefault(languageCode, keyPair.Value["EN"]);
            }
            return translatedKeys;
        }
    }
}