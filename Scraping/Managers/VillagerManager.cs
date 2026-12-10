using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Net;

namespace Scraping.Managers
{
    public class VillagerManager : BaseManager
    {
        // Constructor para recibir la instancia del navegador
        public VillagerManager(IBrowser browser) : base(browser)
        {
        }

        //Villager Detail
        public async Task<VillagerModel> GetVillagerPrimaryData(string url, VillagerModel villager, string languageCode)
        {
            HtmlDocument htmlDocument = await GetDocument(url);

            // Obtenemos el diccionario de claves para el idioma actual
            var keys = WikiKeys.GetKeys(languageCode);

            // Usamos un anclaje robusto: la tabla "infobox"
            HtmlNode infoboxNode = htmlDocument.DocumentNode.SelectSingleNode("//table[@id='infoboxtable']");
            if (infoboxNode == null) throw new Exception("No se pudo encontrar la tabla 'infobox' en la página.");

            // Buscamos elementos por su contenido, no por su posición.
            HtmlNode GetInfoboxNode(string translatedKey) => infoboxNode.SelectSingleNode($".//td[@id='infoboxsection' and starts-with(normalize-space(.), '{translatedKey}')]/following-sibling::td[1]");
            string GetInfoboxValue(string translatedKey) => GetVisibleText(GetInfoboxNode(translatedKey));
            string GetInfoboxText(string translatedKey) => GetVisibleText(GetInfoboxNode(translatedKey));

            string birthdayValue = GetInfoboxText(keys["Birthday"]);
            var addressCell = GetInfoboxNode(keys["Address"]);
            // El enlace solo sirve para buscar las imágenes de la casa: la dirección es el texto completo de la celda,
            // porque a veces no lleva enlace (Krobus, Enano, Leo en ES) o tiene varias líneas (Leo en EN)
            var addressNode = addressCell?.SelectSingleNode(".//a");
            string addressValue = GetAddressText(addressCell);
            string clinicVisitValue = GetInfoboxText(keys["Clinic"]);
            string addressValueUrl = addressNode?.GetAttributeValue("href", string.Empty) ?? string.Empty;

            VillagerModel newVillager = new VillagerModel
            {
                Id = villager.Id,
                Name = villager.Name,
                Language = languageCode,
                Birthday = birthdayValue,
                Address = addressValue,
                HasFamily = villager.HasFamily,
                Family = villager.HasFamily ? GetFamilyPeopleForVillager(infoboxNode, keys) : new List<FamilyModel>(),
                LivesIn = GetInfoboxValue(keys["LivesIn"]),
                HasClinicVisit = villager.HasClinicVisit,
                ClinicVisit = clinicVisitValue,
                BestGifts = GetBestGiftsForVillager(infoboxNode, keys),
                TimeLocation = GetTimeLocation(htmlDocument, keys),
                // Usamos las claves correctas que corresponden a los IDs de los spans
                LovedGifts = GetGiftsForVillager(htmlDocument, keys["Love"]),
                LikedGifts = GetGiftsForVillager(htmlDocument, keys["Like"]),
                NeutralGifts = GetGiftsForVillager(htmlDocument, keys["Neutral"]),
                DislikeGifts = GetGiftsForVillager(htmlDocument, keys["Dislike"]),
                HateGifts = GetGiftsForVillager(htmlDocument, keys["Hate"]),
                Movies = GetMoviesForVillager(htmlDocument, keys),
                Concessions = GetConcessionsForVillager(htmlDocument, keys),
                HeartEvents = GetHeartEventsForVillager(htmlDocument, keys),
                CanBeMarriage = villager.CanBeMarriage,
                Portraits = GetPortraitsForVillager(htmlDocument, keys),
                SpousePatios = villager.CanBeMarriage ? GetSpousePatios(htmlDocument, keys) : new List<SpousePatioModel>()
            };

            // Scrape and assign properties that are not in the infobox
            newVillager.Description = GetDescription(htmlDocument);
            newVillager.TimeLine = GetTimelineImage(htmlDocument, keys);

            var houseImages = await GetHouseImages(addressValueUrl, keys, languageCode);
            newVillager.OutsideHouseImage = houseImages.outside;
            newVillager.MapHouseImage = houseImages.map;
            newVillager.InsideHouseImage = houseImages.interior;

            return newVillager;
        }
        //Time location depends on seasons
        private List<TimeLocationModel> GetTimeLocation(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            List<TimeLocationModel> timeLocationList = new List<TimeLocationModel>();

            // 1. Nodos de la sección "Schedule" (hasta el siguiente encabezado del mismo nivel).
            var contentNodes = GetSectionNodes(htmlDocument, keys["Schedule"]);
            if (!contentNodes.Any()) return timeLocationList;

            // 2. Tablas de horarios. Pueden ser:
            //    - Desplegables (una por estación/situación) con subtablas dentro, precedidas de
            //      un párrafo en negrita que indica el día o la condición ("Monday", "Rain"...).
            //    - Desplegables con las filas de horario directamente.
            //    - Tablas sueltas, con la condición en el párrafo en negrita anterior.
            foreach (var table in contentNodes.Where(n => n.Name == "table" && (n.HasClass("wikitable") || n.HasClass("mw-collapsible"))))
            {
                if (table.HasClass("mw-collapsible"))
                {
                    string mainContext = GetLabel(table.SelectSingleNode(".//th"));
                    if (mainContext.Length == 0) mainContext = "Unknown";

                    var contentCells = table.SelectNodes("./tbody/tr/td | ./tr/td")?.ToList() ?? new List<HtmlNode>();
                    if (contentCells.Any(c => c.SelectSingleNode(".//table[contains(@class, 'wikitable')]") != null))
                    {
                        // Recorremos todas las celdas en orden: los párrafos en negrita cambian la
                        // condición actual y cada subtabla aporta sus filas con esa condición.
                        string currentCondition = "Regular";
                        foreach (var cell in contentCells)
                        {
                            WalkScheduleCell(cell, ref currentCondition, mainContext, timeLocationList);
                        }
                    }
                    else
                    {
                        AddScheduleRows(table, mainContext, timeLocationList);
                    }
                }
                else
                {
                    // Tabla suelta: la condición es el párrafo en negrita que la precede, si existe.
                    var previousParagraph = table.SelectSingleNode("preceding-sibling::p[1]");
                    string condition = previousParagraph?.SelectSingleNode(".//b") != null ? GetLabel(previousParagraph) : "Regular";
                    AddScheduleRows(table, condition, timeLocationList);
                }
            }

            // 3. Horarios escritos como texto, sin tablas (como Sandy o el Mago).
            if (!timeLocationList.Any())
            {
                var scheduleTextNodes = contentNodes.Where(n => n.Name == "p" || n.Name == "ul");
                string fullScheduleText = string.Join(" ", scheduleTextNodes.Select(n => GetVisibleText(n).Replace("\n", " ")).Where(t => t.Length > 0));

                if (!string.IsNullOrWhiteSpace(fullScheduleText))
                {
                    timeLocationList.Add(new TimeLocationModel { Day = "All Seasons - Regular", Time = "All Day", Location = fullScheduleText });
                }
            }

            return timeLocationList;
        }

        // Recorre una celda de un desplegable de horarios en orden de documento.
        private void WalkScheduleCell(HtmlNode node, ref string currentCondition, string mainContext, List<TimeLocationModel> timeLocationList)
        {
            foreach (var child in node.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element))
            {
                if (child.Name == "table" && child.HasClass("wikitable"))
                {
                    string day = currentCondition.StartsWith(mainContext, StringComparison.OrdinalIgnoreCase) ? currentCondition : $"{mainContext} - {currentCondition}";
                    AddScheduleRows(child, day, timeLocationList);
                }
                else if (child.Name == "p" && child.SelectSingleNode(".//b") != null)
                {
                    currentCondition = GetLabel(child);
                }
                else
                {
                    WalkScheduleCell(child, ref currentCondition, mainContext, timeLocationList);
                }
            }
        }

        // Filas "hora | lugar" de una tabla de horario (solo las suyas, no las de tablas anidadas).
        private static void AddScheduleRows(HtmlNode table, string day, List<TimeLocationModel> timeLocationList)
        {
            foreach (var cells in GetTableRows(table).Where(c => c.Count >= 2 && c[0].Name == "td" && c[1].Name == "td"))
            {
                timeLocationList.Add(new TimeLocationModel
                {
                    Day = day,
                    Time = GetVisibleText(cells[0]).Replace("\n", " "),
                    Location = GetVisibleText(cells[1]).Replace("\n", " ")
                });
            }
        }

        // Texto de una etiqueta (día, estación, condición) en una sola línea.
        private static string GetLabel(HtmlNode? node) => string.Join(" / ", GetVisibleText(node).Split('\n'));

        //GET Heart Events
        private List<HeartEventsModel> GetHeartEventsForVillager(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            List<HeartEventsModel> heartEventList = new List<HeartEventsModel>();

            // 1. Nodos de la sección "Heart Events". Cada evento es un subencabezado (h3/h4).
            var sectionNodes = GetSectionNodes(htmlDocument, keys["HeartEvents"]);

            // Un subencabezado sin contenido propio agrupa a los siguientes, más profundos
            // (p. ej. "Eight Hearts" > "Art Show"): su título se usa como prefijo.
            var groupTitles = new SortedDictionary<int, string>();

            foreach (var headingBlock in sectionNodes.Where(n => HeadingLevel(n) > 0))
            {
                int level = HeadingLevel(headingBlock);
                foreach (var deeper in groupTitles.Keys.Where(l => l >= level).ToList()) groupTitles.Remove(deeper);

                string title = GetVisibleText(headingBlock);
                var ownContent = GetOwnContent(headingBlock);
                if (ownContent.Count == 0)
                {
                    groupTitles[level] = title;
                    continue;
                }

                // 2. Imagen de corazones: el primer párrafo que solo contiene una imagen.
                var imageParagraph = ownContent.FirstOrDefault(n => n.Name == "p" && n.SelectSingleNode(".//img") != null && GetVisibleText(n).Length == 0);

                // 3. "place": cómo se activa el evento (todo el texto fuera del desplegable).
                //    "details": el contenido del desplegable "Details".
                var detailTables = ownContent.Where(n => n.Name == "table" && n.HasClass("mw-collapsible")).ToList();
                var placeTexts = ownContent.Where(n => n != imageParagraph && !detailTables.Contains(n)).Select(GetVisibleText);
                var detailTexts = detailTables.SelectMany(t => t.SelectNodes("./tbody/tr/td | ./tr/td") ?? Enumerable.Empty<HtmlNode>())
                                              .Select(GetVisibleText);

                heartEventList.Add(new HeartEventsModel
                {
                    Title = string.Join(" - ", groupTitles.Values.Append(title)),
                    HeartsImage = GetImageUrl(imageParagraph),
                    Place = string.Join("\n", placeTexts.Where(t => t.Length > 0)),
                    Details = string.Join("\n", detailTexts.Where(t => t.Length > 0))
                });
            }

            return heartEventList;
        }

        // Elementos que siguen a un encabezado hasta el siguiente encabezado de cualquier nivel.
        private static List<HtmlNode> GetOwnContent(HtmlNode headingBlock)
        {
            var nodes = new List<HtmlNode>();
            for (var node = headingBlock.NextSibling; node != null && HeadingLevel(node) == 0; node = node.NextSibling)
            {
                if (node.NodeType == HtmlNodeType.Element && node.Name is not ("link" or "style")) nodes.Add(node);
            }
            return nodes;
        }

        //GET Family
        private List<FamilyModel> GetFamilyPeopleForVillager(HtmlNode infoboxNode, Dictionary<string, string> keys)
        {
            List<FamilyModel> familyList = new List<FamilyModel>();

            // 1. Buscar la celda de la familia usando su título traducido
            HtmlNode familyCell = infoboxNode.SelectSingleNode($".//td[@id='infoboxsection' and contains(., '{keys["Family"]}')]/following-sibling::td[1]");
            if (familyCell == null) return familyList;

            // 2. Iterar sobre cada miembro de la familia, que está en un párrafo <p>
            foreach (HtmlNode pNode in familyCell.SelectNodes(".//p"))
            {
                var nameNode = pNode.SelectSingleNode(".//a");
                if (nameNode != null)
                {
                    string name = nameNode.InnerText.Trim();
                    // Lógica mejorada: Decodifica el HTML, resta el nombre y limpia todos los caracteres extra.
                    string fullText = WebUtility.HtmlDecode(pNode.InnerText);
                    string description = fullText.Replace(name, "").Trim(' ', '(', ')', '\u00A0');

                    FamilyModel person = new FamilyModel
                    {
                        Image = ToAbsoluteUrl(pNode.SelectSingleNode(".//img")?.GetAttributeValue("src", string.Empty)),
                        Name = name,
                        Description = description
                    };
                    familyList.Add(person);
                }
            }

            return familyList;
        }

        //GET Best Gifts
        private List<BestGiftsModel> GetBestGiftsForVillager(HtmlNode infoboxNode, Dictionary<string, string> keys)
        {
            List<BestGiftsModel> bestGifts = new List<BestGiftsModel>();
            
            // 1. Buscar la celda que contiene los mejores regalos usando su título
            HtmlNode bestGiftsCell = infoboxNode.SelectSingleNode($".//td[@id='infoboxsection' and contains(., '{keys["BestGifts"]}')]/following-sibling::td[1]");
            // Fallback: Si no encuentra "Best Gifts", busca "Loved Gifts" (inconsistencia de la wiki)
            if (bestGiftsCell == null)
            {
                bestGiftsCell = infoboxNode.SelectSingleNode($".//td[@id='infoboxsection' and contains(., 'Loved Gifts')]/following-sibling::td[1]");
            }

            if (bestGiftsCell == null) return bestGifts;

            // 2. Iterar sobre cada regalo, que está dentro de un <span>
            foreach (var giftSpan in bestGiftsCell.SelectNodes(".//span") ?? Enumerable.Empty<HtmlNode>())
            {
                var nameNode = giftSpan.SelectSingleNode(".//a");
                var imageNode = giftSpan.SelectSingleNode(".//img");

                if (nameNode != null && imageNode != null)
                {
                    bestGifts.Add(new BestGiftsModel
                    {
                        Name = nameNode.InnerText.Trim(),
                        Image = ToAbsoluteUrl(imageNode.GetAttributeValue("src", string.Empty))
                    });
                }
            }
            return bestGifts;
        }

        //GET Gifts
        private List<ItemsClass> GetGiftsForVillager(HtmlDocument htmlDocument, string translatedGiftType)
        {
             List<ItemsClass> giftList = new List<ItemsClass>();

            // 1. Buscamos el encabezado de la sección por su ID (Love, Like, etc.).
            var giftHeadingNode = FindSectionHeading(htmlDocument, translatedGiftType);
            if (giftHeadingNode == null) return giftList;

            // 2. La tabla de regalos es la primera 'wikitable' que sigue al encabezado.
            var giftTableNode = giftHeadingNode.SelectSingleNode("following-sibling::table[contains(@class, 'wikitable')]");
            if (giftTableNode == null) return giftList;

            // 3. Iteramos sobre cada fila de la tabla, saltando la cabecera (th).
            var itemRows = giftTableNode.SelectNodes(".//tr[td]");
            if (itemRows == null) return giftList;

            foreach (var row in itemRows)
            {
                var cells = row.SelectNodes("td");
                if (cells == null) continue;

                // Maneja filas especiales como "All Universal Loves" que solo tienen una o dos celdas.
                // El texto está en la última celda (la primera suele ser solo la imagen) y puede
                // ser una lista: "All Universal Likes", "All Eggs"... Cada elemento es una entrada.
                if (cells.Count < 4)
                {
                    var textCell = cells[cells.Count - 1];
                    // Solo los <li> de primer nivel: los anidados forman parte del texto de su padre.
                    var specialNodes = textCell.SelectNodes(".//li[not(ancestor::li)]")?.ToList() ?? new List<HtmlNode> { textCell };
                    foreach (var specialNode in specialNodes)
                    {
                        var specialItemText = GetVisibleText(specialNode);
                        if (!string.IsNullOrEmpty(specialItemText))
                        {
                            giftList.Add(new ItemsClass { Name = specialItemText });
                        }
                    }
                    continue;
                }

                // Procesa una fila de regalo normal.
                var item = new ItemsClass
                {
                    Id = giftList.Count,
                    Image = ToAbsoluteUrl(cells[0].SelectSingleNode(".//img")?.GetAttributeValue("src", string.Empty)),
                    Name = GetVisibleText(cells[1]),
                    Description = GetVisibleText(cells[2]),
                    Source = GetVisibleText(cells[3]),
                    Ingredients = (cells.Count > 4) ? GetIngredientsModel(cells[4]) : new List<IngredientsModel>()
                };
                giftList.Add(item);
            }

            return giftList;
        }

        //GET Ingredients
        private List<IngredientsModel> GetIngredientsModel(HtmlNode tdNodes)
        {
            List<IngredientsModel> ingredientList = new List<IngredientsModel>();
            if (tdNodes == null) return ingredientList;

            // Busca todos los spans que contienen un ingrediente.
            var ingredientSpans = tdNodes.SelectNodes(".//span[@class='nametemplate']");
            if (ingredientSpans == null) return ingredientList;

            foreach (var span in ingredientSpans)
            {
                var text = WebUtility.HtmlDecode(span.InnerText).Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    // Extrae la cantidad del final del texto, si existe: "Melon (1)".
                    string quantity = "1"; // Por defecto es 1
                    string nameFromText = text;
                    if (text.Contains('(') && text.EndsWith(')'))
                    {
                        int openParen = text.LastIndexOf('(');
                        quantity = text.Substring(openParen + 1, text.Length - openParen - 2).Trim();
                        nameFromText = text.Substring(0, openParen).Trim();
                    }

                    // El nombre suele ser el texto del enlace. Los ingredientes genéricos
                    // ("Any Fruit", "Cualquier fruta"...) pueden no llevar enlace: en ese caso
                    // usamos el propio texto, así funcionan en cualquier idioma.
                    string? linkName = span.SelectSingleNode(".//a")?.InnerText.Trim();

                    IngredientsModel ingredientsModel = new IngredientsModel
                    {
                        Image = ToAbsoluteUrl(span.SelectSingleNode(".//img")?.GetAttributeValue("src", string.Empty)),
                        Name = string.IsNullOrEmpty(linkName) ? nameFromText : linkName,
                        Quantity = quantity
                    };
                    ingredientList.Add(ingredientsModel);
                }
            }
            return ingredientList;
        }

        //GET Movies
        private List<MoviesConcessionsModel> GetMoviesForVillager(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            // La sección tiene dos 'wikitable': la primera es la de películas.
            var tables = GetMoviesAndConcessionsTables(htmlDocument, keys);
            return ParseMoviesConcessionsTable(tables.ElementAtOrDefault(0));
        }

        //GET Concessions
        private List<MoviesConcessionsModel> GetConcessionsForVillager(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            // La segunda 'wikitable' de la sección es la de refrigerios.
            var tables = GetMoviesAndConcessionsTables(htmlDocument, keys);
            return ParseMoviesConcessionsTable(tables.ElementAtOrDefault(1));
        }

        private static List<HtmlNode> GetMoviesAndConcessionsTables(HtmlDocument htmlDocument, Dictionary<string, string> keys)
            => GetSectionNodes(htmlDocument, keys["MoviesAndConcessions"])
                .Where(n => n.NodeType == HtmlNodeType.Element)
                .SelectMany(n => n.DescendantsAndSelf())
                .Where(n => n.Name == "table" && n.HasClass("wikitable"))
                .ToList();

        private List<MoviesConcessionsModel> ParseMoviesConcessionsTable(HtmlNode? tableNode)
        {
            var items = new List<MoviesConcessionsModel>();
            if (tableNode == null) return items;

            string currentType = string.Empty;
            foreach (var row in tableNode.SelectNodes(".//tr") ?? Enumerable.Empty<HtmlNode>())
            {
                // Las filas de cabecera indican el tipo: "Love", "Like", "Dislike" / "Le Encanta"...
                var headerCell = row.SelectSingleNode("th");
                if (headerCell != null)
                {
                    currentType = GetVisibleText(headerCell);
                    continue;
                }

                var dataCell = row.SelectSingleNode("td");
                if (dataCell == null) continue;

                // Cada entrada es una imagen seguida de su título; van separadas por <p> o <br>.
                // Trabajamos sobre una copia para no modificar el documento.
                var cell = dataCell.CloneNode(true);
                cell.SelectNodes(".//p|.//br")?.ToList().ForEach(n =>
                {
                    n.ParentNode.InsertBefore(cell.OwnerDocument.CreateTextNode(EntrySeparator), n);
                    if (n.Name == "br") n.Remove();
                });

                foreach (var entry in cell.InnerHtml.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    var tempDoc = new HtmlDocument();
                    tempDoc.LoadHtml(entry);
                    var text = GetVisibleText(tempDoc.DocumentNode).Replace("\n", " ");

                    if (!string.IsNullOrEmpty(text) && text != "Everything else")
                    {
                        items.Add(new MoviesConcessionsModel
                        {
                            Type = currentType,
                            Title = text,
                            Image = GetImageUrl(tempDoc.DocumentNode)
                        });
                    }
                }
            }
            return items;
        }

        private const string EntrySeparator = "␞";

        //GET Portraits Images
        private List<string> GetPortraitsForVillager(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            // Todas las imágenes de las galerías de la sección "Portraits".
            return GetSectionNodes(htmlDocument, keys["Portraits"])
                .Where(n => n.NodeType == HtmlNodeType.Element)
                .SelectMany(n => n.DescendantsAndSelf())
                .Where(n => n.Name == "li" && n.HasClass("gallerybox"))
                .Select(GetImageUrl)
                .Where(url => url.Length > 0)
                .ToList();
        }

        //GET Spouse Patios
        private List<SpousePatioModel> GetSpousePatios(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            // Imágenes de la sección "Marriage", con su texto: elementos de galería (gallerytext)
            // o figuras con pie de foto (figcaption), según cómo esté escrita la página.
            var spousePatios = new List<SpousePatioModel>();
            var images = GetSectionNodes(htmlDocument, keys["Marriage"])
                .Where(n => n.NodeType == HtmlNodeType.Element)
                .SelectMany(n => n.DescendantsAndSelf())
                .Where(n => (n.Name == "li" && n.HasClass("gallerybox")) || n.Name == "figure");

            foreach (var image in images)
            {
                var caption = image.Name == "figure"
                    ? image.SelectSingleNode(".//figcaption")
                    : image.SelectSingleNode(".//div[contains(@class, 'gallerytext')]");

                string imageUrl = GetImageUrl(image);
                if (imageUrl.Length == 0) continue;

                spousePatios.Add(new SpousePatioModel
                {
                    Image = imageUrl,
                    Description = GetVisibleText(caption)
                });
            }
            return spousePatios;
        }

        private string GetDescription(HtmlDocument htmlDocument)
        {
            var descriptionNode = htmlDocument.DocumentNode.SelectSingleNode("//div[@id='infoboxborder']/following-sibling::table[1]//td[contains(@class, 'quotetext')]");
            return descriptionNode != null ? WebUtility.HtmlDecode(descriptionNode.InnerText).Trim() : string.Empty;
        }

        private string GetTimelineImage(HtmlDocument htmlDocument, Dictionary<string, string> keys)
        {
            // Primera imagen de la sección "Timeline" (solo la tienen algunos aldeanos).
            var sectionNodes = GetSectionNodes(htmlDocument, keys["Timeline"]);
            return GetImageUrl(FindInSection(sectionNodes, n => n.Name == "img"));
        }

        // Texto de la celda de dirección; los iconos de corazón ("Hut (<6 ❤)") se conservan como ❤
        private string GetAddressText(HtmlNode? cell)
        {
            if (cell == null) return string.Empty;

            var clone = cell.CloneNode(true);
            var hearts = clone.SelectNodes(".//img[contains(@src, 'HeartIcon')]");
            if (hearts != null)
            {
                foreach (var heart in hearts.ToList())
                {
                    heart.ParentNode.ReplaceChild(clone.OwnerDocument.CreateTextNode("❤"), heart);
                }
            }
            return GetVisibleText(clone);
        }

        private async Task<(string outside, string map, string interior)> GetHouseImages(string addressUrlPart, Dictionary<string, string> keys, string languageCode)
        {
            if (string.IsNullOrEmpty(addressUrlPart))
            {
                return (string.Empty, string.Empty, string.Empty);
            }

            string baseUrl = languageCode.ToUpper() == "ES" ? "es.stardewvalleywiki.com" : GeneralConstants.BASE_URL;
            string addressUrl = $"https://{baseUrl}{addressUrlPart}";

            // Navigate and wait for the map selector.
            HtmlDocument htmlDocumentAddressDetail = await GetDocument(addressUrl, "div.mapcontainer img");

            // Exterior: la imagen de la ficha. Mapa: la imagen del mapa (no el marcador de ubicación).
            var outsideHouseImageNode = htmlDocumentAddressDetail.DocumentNode.SelectSingleNode("//td[@id='locationimg']//img")
                ?? htmlDocumentAddressDetail.DocumentNode.SelectSingleNode("//div[@id='infoboxborder']//figure//img");
            var mapHouseImageNode = htmlDocumentAddressDetail.DocumentNode.SelectSingleNode("//div[contains(@class, 'mapcontainer')]//img[not(ancestor::div[contains(@class, 'maplocation')])]");

            // Interior: primera imagen de la sección "Interior".
            var interiorImageNode = FindInSection(GetSectionNodes(htmlDocumentAddressDetail, keys["Interior"]), n => n.Name == "img");

            return (GetImageUrl(outsideHouseImageNode), GetImageUrl(mapHouseImageNode), GetImageUrl(interiorImageNode));
        }
    }
}
