using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using static Scraping.Common.WikiPageParser;
using System.Net;
using System.Text.RegularExpressions;

namespace Scraping.Managers
{
    public class AnimalsManager : BaseManager
    {
        private static readonly Regex QuantityRegex = new Regex(@"\((\d+(?:-\d+)?)\)", RegexOptions.Compiled);

        public AnimalsManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveAnimals(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Animales" : "https://stardewvalleywiki.com/Animals";
            HtmlDocument doc = await GetDocument(url);
            var keys = WikiKeys.GetKeys(languageCode);

            var root = ParsePage(doc, new[] { keys["References"], keys["History"] });

            // "Vender animales" es una sección propia en EN pero una subsección de "Cuidado animal" en ES,
            // así que se extrae primero para no duplicarla dentro de AnimalCare.
            var selling = TakeSection(root, keys["SellingAnimals"], "SellingAnimals", "animales");
            var pets = TakeSection(root, keys["Pets"], "Pets", "animales");
            var horse = TakeSection(root, keys["Horse"], "Horse", "animales");
            var care = TakeSection(root, keys["AnimalCare"], "AnimalCare", "animales");
            var coop = TakeSection(root, keys["CoopAnimals"], "CoopAnimals", "animales");
            var barn = TakeSection(root, keys["BarnAnimals"], "BarnAnimals", "animales");
            var slimeHutch = TakeSection(root, keys["SlimeHutch"], "SlimeHutch", "animales");
            var other = TakeSection(root, keys["OtherAnimals"], "OtherAnimals", "animales");
            var bugs = TakeSection(root, keys["Bugs"], "Bugs", "animales");

            var animalPage = new AnimalPageModel
            {
                Title = root.Title,
                Description = RenderText(root.Blocks),
                Pets = ScrapePets(pets, keys),
                PetsInfo = ToSection(pets),
                Horse = ScrapeHorse(horse),
                AnimalCare = ToSection(care),
                SellingAnimals = ToSection(selling),
                CoopAnimals = ScrapeFarmAnimals(coop),
                BarnAnimals = ScrapeFarmAnimals(barn),
                SlimeHutch = ToSection(slimeHutch),
                OtherAnimals = ScrapeOtherAnimals(other),
                Bugs = ToSection(bugs),
                AdditionalSections = root.Children.Select(c => ToSection(c)!).ToList()
            };

            SaveDataToJson(animalPage, "Animals", languageCode, OutputPaths.Animals);
        }

        // MARK: - Pets

        private List<PetModel> ScrapePets(WikiSectionNode? section, Dictionary<string, string> keys)
        {
            var pets = new List<PetModel>();
            if (section == null) return pets;

            var cat = new PetModel { Type = "Cat" };
            var dog = new PetModel { Type = "Dog" };
            var turtle = new PetModel { Type = "Turtle" };
            var petsByKeyword = new List<(string Keyword, PetModel Pet)>
            {
                (keys["CatName"], cat),
                (keys["DogName"], dog),
                (keys["TurtleName"], turtle)
            };

            var allSections = Flatten(section).ToList();

            // --- Imágenes: se reparten por el nombre del archivo (Cat_1.png, Dog.gif, Iridium_Turtle.png...) ---
            foreach (var block in allSections.SelectMany(s => s.Blocks).Where(b => b.Kind == WikiBlockKind.Image))
            {
                string fileName = Path.GetFileName(block.Image);
                foreach (var pet in new[] { cat, dog, turtle })
                {
                    if (fileName.Contains(pet.Type, StringComparison.OrdinalIgnoreCase) && !pet.Images.Contains(block.Image))
                        pet.Images.Add(block.Image);
                }
            }

            // --- Regalos: tabla colapsable que contiene una subtabla por mascota ---
            var giftTables = allSections
                .SelectMany(s => s.Tables)
                .Where(t => t.HasClass("mw-collapsible"))
                .SelectMany(t => (IEnumerable<HtmlNode>?)t.SelectNodes(".//td/table") ?? Enumerable.Empty<HtmlNode>());

            foreach (var table in giftTables)
            {
                string header = GetText(table.SelectSingleNode(".//th"));
                var target = petsByKeyword.FirstOrDefault(p => header.Contains(p.Keyword, StringComparison.OrdinalIgnoreCase)).Pet;
                if (target == null) continue;

                var rows = table.SelectNodes(".//tr");
                if (rows == null) continue;

                foreach (var row in rows)
                {
                    var cells = row.SelectNodes("td");
                    if (cells == null) continue; // fila de encabezado

                    if (cells.Count == 1)
                    {
                        // Nota al pie de la tabla (celda que ocupa todas las columnas)
                        string note = GetText(cells[0]);
                        if (note.Length > 0) target.Notes.Add(note);
                        continue;
                    }

                    target.Gifts.Add(ParsePetGift(cells[0], cells[1]));
                }
            }

            if (cat.Images.Any() || cat.Gifts.Any()) pets.Add(cat);
            if (dog.Images.Any() || dog.Gifts.Any()) pets.Add(dog);
            if (turtle.Images.Any() || turtle.Gifts.Any()) pets.Add(turtle);

            return pets;
        }

        private PetGiftModel ParsePetGift(HtmlNode giftCell, HtmlNode chanceCell)
        {
            string text = GetText(giftCell);
            var img = giftCell.SelectSingleNode(".//img");
            string itemName = GetText(giftCell.SelectSingleNode(".//a"));
            var quantity = QuantityRegex.Match(text);

            return new PetGiftModel
            {
                Image = ToFullSizeImageUrl(img?.GetAttributeValue("src", "")),
                ItemName = itemName.Length > 0 ? itemName : QuantityRegex.Replace(text, "").Trim(),
                Quantity = quantity.Success ? quantity.Groups[1].Value : string.Empty,
                Chance = GetText(chanceCell),
                // Las filas con icono son un objeto concreto; las de texto libre ("Cualquier pez de...") conservan la frase completa
                Description = img == null ? text : string.Empty
            };
        }

        // MARK: - Horse

        private HorseModel? ScrapeHorse(WikiSectionNode? section)
        {
            if (section == null) return null;

            var blocks = Flatten(section).SelectMany(s => s.Blocks).ToList();
            return new HorseModel
            {
                Image = blocks.FirstOrDefault(b => b.Kind == WikiBlockKind.Image)?.Image ?? string.Empty,
                Description = RenderText(blocks)
            };
        }

        // MARK: - Coop and barn animals

        private FarmAnimalGroupModel? ScrapeFarmAnimals(WikiSectionNode? section)
        {
            if (section == null) return null;

            return new FarmAnimalGroupModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Species = section.Children.Select(ScrapeSpecies).ToList()
            };
        }

        private FarmAnimalSpeciesModel ScrapeSpecies(WikiSectionNode section)
        {
            var blocks = Flatten(section).SelectMany(s => s.Blocks).ToList();

            // El enlace "Artículo principal" se guarda aparte en lugar de como parte del texto
            var mainArticle = blocks.FirstOrDefault(b => b.Kind == WikiBlockKind.Note && b.Link.Length > 0);
            if (mainArticle != null) blocks.Remove(mainArticle);

            return new FarmAnimalSpeciesModel
            {
                Name = section.Title,
                MainArticle = mainArticle?.Link ?? string.Empty,
                Description = RenderText(blocks),
                Animals = Flatten(section).SelectMany(s => s.Tables).SelectMany(ParseAnimalTable).ToList()
            };
        }

        /// <summary>
        /// Columnas: Imagen | Nombre | Coste | [Requisitos] | Produce | Venta con 5 corazones.
        /// Requisitos solo existe en algunas tablas (patos, cabras...), por eso se localizan por posición.
        /// </summary>
        private List<FarmAnimalModel> ParseAnimalTable(HtmlNode table)
        {
            var animals = new List<FarmAnimalModel>();

            foreach (var row in BuildGrid(table))
            {
                if (row.Count < 5) continue;
                if (row.All(c => c == null || c.Name == "th")) continue; // encabezado

                int last = row.Count - 1;
                string cost = GetText(row[2]);
                string sellPrice = GetText(row[last]);
                var img = row[0]?.SelectSingleNode(".//img");

                animals.Add(new FarmAnimalModel
                {
                    Name = GetText(row[1]),
                    Variant = GetVariant(img),
                    Image = ToFullSizeImageUrl(img?.GetAttributeValue("src", "")),
                    Cost = cost,
                    CostValue = ParsePrice(cost),
                    Requirements = row.Count >= 6 ? GetText(row[3]) : string.Empty,
                    Produce = ParseProducts(row[last - 1]),
                    SellPrice = sellPrice,
                    SellPriceValue = ParsePrice(sellPrice)
                });
            }

            return animals;
        }

        /// <summary>
        /// Expande la tabla a una cuadrícula regular resolviendo rowspan/colspan, de modo que una celda combinada
        /// (p. ej. los productos de la vaca blanca y la marrón) se repita en cada fila que ocupa.
        /// </summary>
        private static List<List<HtmlNode?>> BuildGrid(HtmlNode table)
        {
            var grid = new List<List<HtmlNode?>>();
            var carried = new Dictionary<int, (HtmlNode Cell, int Remaining)>();

            var rows = table.SelectNodes(".//tr");
            if (rows == null) return grid;

            foreach (var tr in rows)
            {
                var line = new List<HtmlNode?>();
                int col = 0;

                void FillCarried()
                {
                    while (carried.TryGetValue(col, out var pending) && pending.Remaining > 0)
                    {
                        line.Add(pending.Cell);
                        carried[col] = (pending.Cell, pending.Remaining - 1);
                        col++;
                    }
                }

                foreach (var cell in tr.ChildNodes.Where(n => n.Name == "td" || n.Name == "th"))
                {
                    FillCarried();

                    int colspan = Math.Max(1, cell.GetAttributeValue("colspan", 1));
                    int rowspan = Math.Max(1, cell.GetAttributeValue("rowspan", 1));
                    for (int i = 0; i < colspan; i++)
                    {
                        line.Add(cell);
                        if (rowspan > 1) carried[col] = (cell, rowspan - 1);
                        col++;
                    }
                }
                FillCarried();

                grid.Add(line);
            }

            return grid;
        }

        /// <summary>
        /// Cada producto es un segmento separado por &lt;br&gt; o &lt;li&gt;: icono + "Nombre - precio".
        /// </summary>
        private List<AnimalProductModel> ParseProducts(HtmlNode? cell)
        {
            var products = new List<AnimalProductModel>();
            if (cell == null) return products;

            var clone = CleanClone(cell);
            var text = new System.Text.StringBuilder();
            string image = string.Empty;

            void Flush()
            {
                string segment = Regex.Replace(WebUtility.HtmlDecode(text.ToString()).Replace(' ', ' '), @"\s+", " ").Trim();
                text.Clear();
                string segmentImage = image;
                image = string.Empty;
                if (segment.Length == 0 && segmentImage.Length == 0) return;

                string name = segment, price = string.Empty;
                int separator = segment.LastIndexOf(" - ", StringComparison.Ordinal);
                if (separator >= 0)
                {
                    name = segment.Substring(0, separator).Trim();
                    price = segment.Substring(separator + 3).Trim();
                }

                products.Add(new AnimalProductModel
                {
                    Name = name.Trim('-', ' '),
                    Image = segmentImage,
                    Price = price,
                    PriceValue = ParsePrice(price)
                });
            }

            foreach (var node in clone.Descendants().ToList())
            {
                if (node.Name == "br" || node.Name == "li")
                {
                    Flush();
                }
                else if (node.Name == "img")
                {
                    // El icono de oro que acompaña a los precios no es un producto
                    string alt = node.GetAttributeValue("alt", "");
                    if (image.Length == 0 && !alt.Equals("Gold.png", StringComparison.OrdinalIgnoreCase))
                        image = ToFullSizeImageUrl(node.GetAttributeValue("src", ""));
                }
                else if (node.NodeType == HtmlNodeType.Text)
                {
                    text.Append(node.InnerText).Append(' ');
                }
            }
            Flush();

            return products;
        }

        /// <summary>
        /// Variante según la imagen ("White Chicken", "Brown Cow"). La wiki ya no siempre pone alt,
        /// así que si falta se usa el nombre del archivo (White_Chicken.png).
        /// </summary>
        private static string GetVariant(HtmlNode? img)
        {
            if (img == null) return string.Empty;

            string name = WebUtility.HtmlDecode(img.GetAttributeValue("alt", ""));
            if (string.IsNullOrWhiteSpace(name))
            {
                string src = Regex.Replace(img.GetAttributeValue("src", ""), @"/thumb/(\w/\w\w/[^/]+)/[^/]+$", "/$1");
                name = WebUtility.UrlDecode(Path.GetFileName(src)).Replace('_', ' ');
            }
            return Regex.Replace(name, @"\.\w{3,4}$", "").Trim();
        }

        // MARK: - Other animals

        private OtherAnimalsModel? ScrapeOtherAnimals(WikiSectionNode? section)
        {
            if (section == null) return null;

            return new OtherAnimalsModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Animals = section.Children.Select(child =>
                {
                    var blocks = Flatten(child).SelectMany(s => s.Blocks).ToList();
                    var images = ToImages(blocks);
                    return new OtherAnimalModel
                    {
                        Name = child.Title,
                        Image = images.FirstOrDefault()?.Image ?? string.Empty,
                        Images = images,
                        Description = RenderText(blocks)
                    };
                }).ToList()
            };
        }
    }
}
