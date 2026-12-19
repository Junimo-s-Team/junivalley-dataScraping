using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Net;
using System.Text.RegularExpressions;

namespace Scraping.Managers
{
    public class AnimalsManager : BaseManager
    {
        // Elementos que la wiki deja "sueltos" (sin <p>) entre bloques y que forman un párrafo
        private static readonly HashSet<string> InlineTags = new HashSet<string> { "a", "b", "i", "em", "strong", "u", "small", "span", "sup", "sub", "br", "abbr", "code", "cite", "font" };

        // Ruido que no forma parte del texto visible: estilos, citas [1], valores ocultos de ordenación (data-sort-value="...">), etc.
        private const string NoiseXPath = ".//style|.//script|.//link|.//sup[contains(@class,'reference')]|.//span[contains(translate(@style,' ',''),'display:none')]|.//span[contains(@class,'mw-editsection')]|.//div[contains(@class,'magnify')]";

        private static readonly Regex HeadingRegex = new Regex(@"^h([2-6])$", RegexOptions.Compiled);
        private static readonly Regex QuantityRegex = new Regex(@"\((\d+(?:-\d+)?)\)", RegexOptions.Compiled);
        private static readonly Regex PriceRegex = new Regex(@"\d[\d\s.,]*", RegexOptions.Compiled);

        // Contenido de una sección en el orden de la página. Es solo una representación intermedia:
        // luego se convierte en Description (texto y listas) e Images.
        private enum BlockKind { Text, List, Image, Note }

        private sealed class Block
        {
            public BlockKind Kind;
            public string Text = string.Empty;
            public List<string> Items = new List<string>();
            public string Image = string.Empty;
            public string Caption = string.Empty;
            public string Link = string.Empty;
        }

        // Árbol intermedio de la página: cada encabezado abre una sección que recoge su contenido en orden.
        private sealed class SectionNode
        {
            public string Id = string.Empty;
            public string Title = string.Empty;
            public int Level;
            public List<Block> Blocks = new List<Block>();
            public List<HtmlNode> Tables = new List<HtmlNode>();
            public List<SectionNode> Children = new List<SectionNode>();
        }

        public AnimalsManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveAnimals(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Animales" : "https://stardewvalleywiki.com/Animals";
            HtmlDocument doc = await GetDocument(url);
            var keys = WikiKeys.GetKeys(languageCode);

            var root = ParsePage(doc, keys);

            // "Vender animales" es una sección propia en EN pero una subsección de "Cuidado animal" en ES,
            // así que se extrae primero para no duplicarla dentro de AnimalCare.
            var selling = TakeSection(root, keys["SellingAnimals"], "SellingAnimals");
            var pets = TakeSection(root, keys["Pets"], "Pets");
            var horse = TakeSection(root, keys["Horse"], "Horse");
            var care = TakeSection(root, keys["AnimalCare"], "AnimalCare");
            var coop = TakeSection(root, keys["CoopAnimals"], "CoopAnimals");
            var barn = TakeSection(root, keys["BarnAnimals"], "BarnAnimals");
            var slimeHutch = TakeSection(root, keys["SlimeHutch"], "SlimeHutch");
            var other = TakeSection(root, keys["OtherAnimals"], "OtherAnimals");
            var bugs = TakeSection(root, keys["Bugs"], "Bugs");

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

        // MARK: - Page parsing

        /// <summary>
        /// Recorre de forma lineal el contenido de la página (todo cuelga de .mw-parser-output) y lo organiza
        /// en un árbol de secciones según los encabezados h2..h6. Se ignoran Referencias e Historial.
        /// </summary>
        private SectionNode ParsePage(HtmlDocument doc, Dictionary<string, string> keys)
        {
            var root = new SectionNode
            {
                Level = 1,
                Title = GetText(doc.DocumentNode.SelectSingleNode("//h1[@id='firstHeading']"))
            };

            var content = doc.DocumentNode.SelectSingleNode("//div[@id='mw-content-text']/div[contains(@class,'mw-parser-output')]");
            if (content == null) return root;

            var skipIds = new HashSet<string> { keys["References"], keys["History"] };
            var stack = new Stack<SectionNode>();
            stack.Push(root);
            var inlineRun = new List<HtmlNode>();
            var skipping = false;

            void FlushInline()
            {
                if (inlineRun.Count > 0 && !skipping)
                {
                    var paragraph = HtmlNode.CreateNode("<p>" + string.Concat(inlineRun.Select(n => n.OuterHtml)) + "</p>");
                    AddParagraph(stack.Peek(), paragraph);
                }
                inlineRun.Clear();
            }

            foreach (var node in content.ChildNodes)
            {
                if (node.NodeType == HtmlNodeType.Comment) continue;

                if (node.NodeType == HtmlNodeType.Text || InlineTags.Contains(node.Name))
                {
                    inlineRun.Add(node);
                    continue;
                }

                FlushInline();

                // Formato actual de la wiki: el encabezado va dentro de <div class="mw-heading mw-heading2"><h2 id="...">
                var headingNode = node.Name == "div" && node.HasClass("mw-heading")
                    ? node.SelectSingleNode("./h2|./h3|./h4|./h5|./h6") ?? node
                    : node;

                var heading = HeadingRegex.Match(headingNode.Name);
                if (heading.Success)
                {
                    int level = int.Parse(heading.Groups[1].Value);
                    var headline = headingNode.SelectSingleNode(".//span[contains(@class,'mw-headline')]");
                    string id = headline?.GetAttributeValue("id", "") ?? "";
                    if (string.IsNullOrEmpty(id)) id = headingNode.GetAttributeValue("id", "");

                    if (level == 2) skipping = skipIds.Contains(id);
                    if (skipping) continue;

                    while (stack.Peek().Level >= level) stack.Pop();
                    var section = new SectionNode { Id = id, Title = GetText(headline ?? headingNode), Level = level };
                    stack.Peek().Children.Add(section);
                    stack.Push(section);
                    continue;
                }

                if (skipping) continue;
                var current = stack.Peek();

                switch (node.Name)
                {
                    case "p":
                        AddParagraph(current, node);
                        break;
                    case "ul":
                    case "ol":
                        AddList(current, node);
                        break;
                    case "dl":
                        AddDefinitionList(current, node);
                        break;
                    case "table":
                        current.Tables.Add(node);
                        break;
                    case "figure":
                        // Imagen con pie de foto en el formato actual de la wiki (antes div.thumb)
                        AddImagesFromDiv(current, node);
                        break;
                    case "div":
                        // El índice de contenidos no aporta datos; el resto de divs solo interesan si llevan imágenes.
                        if (node.GetAttributeValue("id", "") != "toc") AddImagesFromDiv(current, node);
                        break;
                }
            }

            FlushInline();
            return root;
        }

        private void AddParagraph(SectionNode section, HtmlNode paragraph)
        {
            string text = GetText(paragraph);
            if (text.Length > 0) section.Blocks.Add(new Block { Kind = BlockKind.Text, Text = text });

            // Párrafo sin texto: solo contiene una imagen (p. ej. la imagen del caballo o de los cuervos).
            // En párrafos con texto se ignoran los iconos de moneda/objeto/estadística y se conservan el resto (p. ej. el icono del mapache).
            string imageXPath = text.Length == 0
                ? ".//img"
                : ".//img[not(ancestor::span[contains(@class,'no-wrap') or contains(@class,'nametemplate')])]";
            var images = paragraph.SelectNodes(imageXPath);
            if (images == null) return;
            foreach (var img in images) AddImage(section, img, string.Empty);
        }

        private void AddList(SectionNode section, HtmlNode list)
        {
            if (list.HasClass("gallery"))
            {
                var boxes = list.SelectNodes("./li");
                if (boxes == null) return;
                foreach (var box in boxes)
                {
                    var img = box.SelectSingleNode(".//img");
                    if (img == null) continue;
                    AddImage(section, img, GetText(box.SelectSingleNode(".//div[contains(@class,'gallerytext')]")));
                }
                return;
            }

            var items = new List<string>();
            CollectListItems(list, items);
            if (items.Count > 0) section.Blocks.Add(new Block { Kind = BlockKind.List, Items = items });

            // Algunos elementos de lista (p. ej. en "Bugs") llevan capturas con pie de foto anidadas
            var thumbs = list.SelectNodes(".//figure|.//div[contains(concat(' ', normalize-space(@class), ' '), ' thumb ')]");
            if (thumbs == null) return;
            foreach (var thumb in thumbs) AddImagesFromDiv(section, thumb);
        }

        private void CollectListItems(HtmlNode list, List<string> items)
        {
            var listItems = list.SelectNodes("./li");
            if (listItems == null) return;

            foreach (var li in listItems)
            {
                string text = GetText(li, ownTextOnly: true);
                if (text.Length > 0) items.Add(text);

                var nested = li.SelectNodes("./ul|./ol");
                if (nested == null) continue;
                foreach (var sub in nested) CollectListItems(sub, items);
            }
        }

        private void AddDefinitionList(SectionNode section, HtmlNode list)
        {
            var entries = list.SelectNodes("./dd|./dt");
            if (entries == null) return;

            foreach (var entry in entries)
            {
                string text = GetText(entry);
                if (text.Length == 0) continue;

                // "Artículo principal: X" / "Véase: X" es una nota en cursiva con un enlace; el resto son párrafos sangrados.
                bool isHatnote = entry.ChildNodes.Count(n => n.NodeType == HtmlNodeType.Element) == 1 && entry.SelectSingleNode("./i/a") != null;
                if (isHatnote)
                {
                    string link = WebUtility.HtmlDecode(entry.SelectSingleNode(".//a")?.GetAttributeValue("title", "") ?? "");
                    section.Blocks.Add(new Block { Kind = BlockKind.Note, Text = text, Link = link });
                }
                else
                {
                    section.Blocks.Add(new Block { Kind = BlockKind.Text, Text = text });
                }
            }
        }

        private void AddImagesFromDiv(SectionNode section, HtmlNode div)
        {
            var images = div.SelectNodes(".//img");
            if (images == null) return;

            string caption = GetText(div.SelectSingleNode(".//figcaption|.//div[contains(@class,'thumbcaption')]"));
            foreach (var img in images) AddImage(section, img, caption);
        }

        private void AddImage(SectionNode section, HtmlNode img, string caption)
        {
            string url = ToFullSizeImageUrl(img.GetAttributeValue("src", ""));
            if (url.Length == 0) return;
            section.Blocks.Add(new Block { Kind = BlockKind.Image, Image = url, Caption = caption });
        }

        // MARK: - Section helpers

        /// <summary>Busca una sección por id en cualquier nivel y la separa del árbol.</summary>
        private static SectionNode? TakeSection(SectionNode parent, string id, string name)
        {
            var found = FindAndDetach(parent, id);
            if (found == null) Console.WriteLine($"[AVISO] No se encontró la sección '{name}' (id '{id}') en la página de animales.");
            return found;
        }

        private static SectionNode? FindAndDetach(SectionNode parent, string id)
        {
            foreach (var child in parent.Children.ToList())
            {
                if (child.Id == id)
                {
                    parent.Children.Remove(child);
                    return child;
                }
                var found = FindAndDetach(child, id);
                if (found != null) return found;
            }
            return null;
        }

        private static IEnumerable<SectionNode> Flatten(SectionNode section)
        {
            yield return section;
            foreach (var child in section.Children)
                foreach (var descendant in Flatten(child))
                    yield return descendant;
        }

        private static AnimalSectionModel? ToSection(SectionNode? section)
        {
            if (section == null) return null;

            return new AnimalSectionModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Images = ToImages(section.Blocks),
                Sections = section.Children.Select(c => ToSection(c)!).ToList()
            };
        }

        /// <summary>
        /// Texto de una sección: párrafos separados por una línea en blanco y listas como líneas "- elemento",
        /// pegadas al párrafo que las introduce.
        /// </summary>
        private static string RenderText(IEnumerable<Block> blocks)
        {
            var text = new System.Text.StringBuilder();
            Block? previous = null;

            foreach (var block in blocks)
            {
                string piece = block.Kind switch
                {
                    BlockKind.Text or BlockKind.Note => block.Text,
                    BlockKind.List => string.Join("\n", block.Items.Select(i => "- " + i)),
                    _ => string.Empty
                };
                if (piece.Length == 0) continue;

                if (previous != null)
                {
                    bool listAfterText = block.Kind == BlockKind.List && previous.Kind != BlockKind.List;
                    text.Append(listAfterText ? "\n" : "\n\n");
                }
                text.Append(piece);
                previous = block;
            }

            return text.ToString();
        }

        private static List<AnimalImageModel> ToImages(IEnumerable<Block> blocks)
        {
            return blocks
                .Where(b => b.Kind == BlockKind.Image)
                .Select(b => new AnimalImageModel { Image = b.Image, Description = b.Caption })
                .ToList();
        }

        // MARK: - Pets

        private List<PetModel> ScrapePets(SectionNode? section, Dictionary<string, string> keys)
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
            foreach (var block in allSections.SelectMany(s => s.Blocks).Where(b => b.Kind == BlockKind.Image))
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

        private HorseModel? ScrapeHorse(SectionNode? section)
        {
            if (section == null) return null;

            var blocks = Flatten(section).SelectMany(s => s.Blocks).ToList();
            return new HorseModel
            {
                Image = blocks.FirstOrDefault(b => b.Kind == BlockKind.Image)?.Image ?? string.Empty,
                Description = RenderText(blocks)
            };
        }

        // MARK: - Coop and barn animals

        private FarmAnimalGroupModel? ScrapeFarmAnimals(SectionNode? section)
        {
            if (section == null) return null;

            return new FarmAnimalGroupModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Species = section.Children.Select(ScrapeSpecies).ToList()
            };
        }

        private FarmAnimalSpeciesModel ScrapeSpecies(SectionNode section)
        {
            var blocks = Flatten(section).SelectMany(s => s.Blocks).ToList();

            // El enlace "Artículo principal" se guarda aparte en lugar de como parte del texto
            var mainArticle = blocks.FirstOrDefault(b => b.Kind == BlockKind.Note && b.Link.Length > 0);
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

        private OtherAnimalsModel? ScrapeOtherAnimals(SectionNode? section)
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

        // MARK: - Text helpers

        /// <summary>Copia el nodo sin el ruido de la wiki (estilos, citas, valores ocultos de ordenación).</summary>
        private static HtmlNode CleanClone(HtmlNode node)
        {
            var clone = node.CloneNode(true);
            var noise = clone.SelectNodes(NoiseXPath);
            if (noise != null)
            {
                foreach (var n in noise.ToList()) n.Remove();
            }
            return clone;
        }

        /// <summary>
        /// Texto visible del nodo, decodificado y con los espacios normalizados.
        /// Con ownTextOnly se excluyen las listas/divs/tablas anidadas (para elementos de lista).
        /// </summary>
        private static string GetText(HtmlNode? node, bool ownTextOnly = false)
        {
            if (node == null) return string.Empty;

            var clone = CleanClone(node);

            if (ownTextOnly)
            {
                var nested = clone.SelectNodes(".//ul|.//ol|.//div|.//table");
                if (nested != null)
                {
                    foreach (var n in nested.ToList()) n.Remove();
                }
            }

            var breaks = clone.SelectNodes(".//br");
            if (breaks != null)
            {
                foreach (var br in breaks.ToList())
                    br.ParentNode?.ReplaceChild(clone.OwnerDocument.CreateTextNode(" "), br);
            }

            string text = WebUtility.HtmlDecode(clone.InnerText).Replace(' ', ' ');
            text = Regex.Replace(text, @"\s+", " ");
            // Los enlaces/iconos dejan espacios sueltos: "gatos ." / "( 600 + 1 )" / "(+1.4) ,"
            text = Regex.Replace(text, @"\s+([,.;:!?)])", "$1");
            text = Regex.Replace(text, @"\(\s+", "(");
            return text.Trim();
        }

        /// <summary>Extrae el número de un precio: "1,040g" → 1040, "10 400o" → 10400, "N/A" → null.</summary>
        private static int? ParsePrice(string text)
        {
            var match = PriceRegex.Match(text);
            if (!match.Success) return null;

            string digits = Regex.Replace(match.Value, @"\D", "");
            return int.TryParse(digits, out int value) ? value : null;
        }

        /// <summary>Las imágenes de la wiki vienen como miniatura (/thumb/x/xy/Nombre.png/48px-Nombre.png): se recupera el original.</summary>
        private string ToFullSizeImageUrl(string? src)
        {
            if (string.IsNullOrEmpty(src)) return string.Empty;
            string fullSize = Regex.Replace(src, @"/thumb/(\w/\w\w/[^/]+)/[^/]+$", "/$1");
            return ToAbsoluteUrl(fullSize);
        }
    }
}
