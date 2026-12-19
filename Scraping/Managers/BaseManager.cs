using HtmlAgilityPack;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using PuppeteerSharp;
using Scraping.Models;
using Scraping.Common;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Scraping.Managers
{
    public class BaseManager
    {
        private readonly IBrowser _browser;

        public BaseManager(IBrowser browser)
        {
            _browser = browser;
        }

        //Load document data about url
        public async Task<HtmlDocument> GetDocument(string url, string? waitForSelector = null)
        {
            // Reutilizamos la instancia del navegador en lugar de crear una nueva.
            await using var page = await _browser.NewPageAsync();

            // Hacemos que parezca un navegador normal
            await page.SetUserAgentAsync("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/117.0.0.0 Safari/537.36");

            // Sin JavaScript: leemos el HTML tal y como lo sirve la wiki. Con JavaScript, la wiki pliega
            // los desplegables (display:none) en un momento impredecible y su contenido se perdía unas
            // veces sí y otras no (p. ej. las soluciones de las misiones).
            await page.SetJavaScriptEnabledAsync(false);

            await page.GoToAsync(url, new NavigationOptions { Timeout = 60000 }); // Aumentamos el timeout a 60 segundos

            // Si se proporciona un selector, esperamos a que aparezca.
            // Si no aparece en el tiempo límite, continuamos sin lanzar un error.
            if (!string.IsNullOrEmpty(waitForSelector))
            {
                try
                {
                    await page.WaitForSelectorAsync(waitForSelector, new WaitForSelectorOptions { Timeout = 5000 });
                }
                catch (WaitTaskTimeoutException) { /* Ignoramos el timeout y continuamos */ }
            }

            string content = await page.GetContentAsync();

            HtmlDocument doc = new HtmlDocument();
            doc.LoadHtml(content);
            return await Task.FromResult(doc);
        }

        //Save generic data in json
        protected void SaveDataToJson<T>(T data, string fileName, string languageCode, string subfolder)
        {
            string fullFileName = $"{fileName}.json";
            string path = OutputPaths.GetFolder(languageCode, subfolder);
            string fullPath = Path.Combine(path, fullFileName);

            var serializerSettings = new JsonSerializerSettings
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver(),
                Formatting = Formatting.Indented
            };
            string json = JsonConvert.SerializeObject(data, serializerSettings);

            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
            File.WriteAllText(fullPath, json);
        }
        //Save villager data in json
        public void ConvertToJson(VillagerModel villagerData, string language)
        {
            string fileName = $"{villagerData.Name}.json";
            string path = OutputPaths.GetFolder(language, OutputPaths.Villagers);
            string fullFileName = Path.Combine(path, fileName);
            //lowercase
            var serializerSettings = new JsonSerializerSettings();
            serializerSettings.ContractResolver = new CamelCasePropertyNamesContractResolver();
            string json = JsonConvert.SerializeObject(villagerData, serializerSettings);

            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
            File.WriteAllText(fullFileName, json);
        }

        // Función de ayuda para convertir URLs relativas a absolutas
        public static string ToAbsoluteUrl(string? url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return string.Empty;
            }
            if (url.StartsWith("/mediawiki/"))
            {
                return $"https://{GeneralConstants.BASE_URL}{url}";
            }
            return url;
        }

        // MARK: - Secciones de la wiki

        // La wiki ha usado dos formatos de encabezado:
        //   antiguo: <h2><span class="mw-headline" id="Schedule">Schedule</span></h2>
        //   actual:  <div class="mw-heading mw-heading2"><h2 id="Schedule">Schedule</h2></div>
        // Además los IDs cambian entre páginas ("Eventos_de_Corazón", "Evento_de_corazon"...) y
        // las anclas antiguas van codificadas ("Movies_.26_Concessions"). Por eso los IDs se
        // comparan normalizados y cada clave admite alternativas separadas por '|'.

        // Devuelve el bloque del encabezado (el div.mw-heading o el propio hN) cuyos hermanos
        // siguientes son el contenido de la sección, o null si la página no tiene esa sección.
        protected static HtmlNode? FindSectionHeading(HtmlDocument htmlDocument, params string[] sectionIds)
        {
            var wanted = sectionIds
                .SelectMany(id => id.Split('|', StringSplitOptions.RemoveEmptyEntries))
                .Select(NormalizeAnchor)
                .ToHashSet();

            foreach (var node in htmlDocument.DocumentNode.Descendants())
            {
                if (node.NodeType != HtmlNodeType.Element) continue;
                string id = node.GetAttributeValue("id", string.Empty);
                if (id.Length == 0 || !wanted.Contains(NormalizeAnchor(id))) continue;

                var heading = HeadingLevelOfTag(node) > 0 ? node : node.Ancestors().FirstOrDefault(a => HeadingLevelOfTag(a) > 0);
                if (heading == null) continue; // Un id fuera de un encabezado no es una sección.

                var parent = heading.ParentNode;
                return parent != null && parent.Name == "div" && parent.HasClass("mw-heading") ? parent : heading;
            }
            return null;
        }

        // Nodos que forman la sección: todo lo que sigue al encabezado hasta el siguiente
        // encabezado del mismo nivel o superior.
        protected static List<HtmlNode> GetSectionNodes(HtmlNode? headingBlock)
        {
            var nodes = new List<HtmlNode>();
            if (headingBlock == null) return nodes;

            int level = HeadingLevel(headingBlock);
            for (var node = headingBlock.NextSibling; node != null; node = node.NextSibling)
            {
                int nodeLevel = HeadingLevel(node);
                if (nodeLevel > 0 && nodeLevel <= level) break;
                nodes.Add(node);
            }
            return nodes;
        }

        protected static List<HtmlNode> GetSectionNodes(HtmlDocument htmlDocument, params string[] sectionIds)
            => GetSectionNodes(FindSectionHeading(htmlDocument, sectionIds));

        // Primer nodo de la sección (o descendiente) que cumple la condición.
        protected static HtmlNode? FindInSection(IEnumerable<HtmlNode> sectionNodes, Func<HtmlNode, bool> predicate)
            => sectionNodes.Where(n => n.NodeType == HtmlNodeType.Element)
                           .SelectMany(n => n.DescendantsAndSelf())
                           .FirstOrDefault(predicate);

        // Nivel de un bloque de encabezado (1-6), o 0 si no es un encabezado.
        protected static int HeadingLevel(HtmlNode node)
        {
            if (node.NodeType != HtmlNodeType.Element) return 0;
            if (node.Name == "div" && node.HasClass("mw-heading"))
            {
                var inner = node.ChildNodes.FirstOrDefault(c => HeadingLevelOfTag(c) > 0);
                return inner != null ? HeadingLevelOfTag(inner) : 0;
            }
            return HeadingLevelOfTag(node);
        }

        private static int HeadingLevelOfTag(HtmlNode node)
            => node.Name.Length == 2 && node.Name[0] == 'h' && char.IsDigit(node.Name[1]) ? node.Name[1] - '0' : 0;

        // Normaliza un ID de sección: decodifica entidades y anclas antiguas (".C3.AD" -> "í"),
        // ignora mayúsculas, tildes y la diferencia entre espacio y guion bajo.
        protected static string NormalizeAnchor(string id)
        {
            string decoded = WebUtility.HtmlDecode(id);
            decoded = Regex.Replace(decoded, @"(?:\.[0-9A-F]{2})+", match =>
            {
                var bytes = match.Value.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(h => Convert.ToByte(h, 16)).ToArray();
                string text = Encoding.UTF8.GetString(bytes);
                return text.Contains('�') ? match.Value : text;
            });

            var builder = new StringBuilder();
            foreach (char c in decoded.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                builder.Append(c == ' ' ? '_' : char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }

        // MARK: - Texto e imágenes

        // Texto tal y como se ve en la wiki: sin elementos ocultos (display:none, como los
        // "data-sort-value" de las tablas), estilos ni notas de referencia, y con un salto de
        // línea entre bloques (párrafos, elementos de lista, <br>...).
        protected static string GetVisibleText(HtmlNode? node)
        {
            if (node == null) return string.Empty;

            var clone = node.CloneNode(true);
            foreach (var hidden in clone.DescendantsAndSelf().Where(IsHiddenNode).ToList())
            {
                hidden.Remove();
            }

            var document = clone.OwnerDocument;
            var blockTags = new HashSet<string> { "p", "li", "div", "tr", "dd", "dt", "ul", "ol", "dl", "table", "h1", "h2", "h3", "h4", "h5", "h6" };
            foreach (var element in clone.Descendants().Where(n => n.NodeType == HtmlNodeType.Element).ToList())
            {
                if (element.Name == "br")
                {
                    element.ParentNode.ReplaceChild(document.CreateTextNode("\n"), element);
                }
                else if (blockTags.Contains(element.Name))
                {
                    element.ParentNode.InsertBefore(document.CreateTextNode("\n"), element);
                    element.ParentNode.InsertAfter(document.CreateTextNode("\n"), element);
                }
            }

            string text = WebUtility.HtmlDecode(clone.InnerText).Replace(' ', ' ');
            var lines = text.Split('\n')
                .Select(line => Regex.Replace(line, @"[ \t\r\f\v]+", " ").Trim())
                .Where(line => line.Length > 0);
            return string.Join("\n", lines);
        }

        private static bool IsHiddenNode(HtmlNode node)
        {
            if (node.NodeType == HtmlNodeType.Comment) return true;
            if (node.NodeType != HtmlNodeType.Element) return false;
            if (node.Name is "style" or "script" or "link") return true;
            if (node.Name == "sup" && node.HasClass("reference")) return true;
            // Botones "Expand/Collapse" que añade el JavaScript de la wiki a los desplegables.
            if (node.HasClass("mw-collapsible-toggle")) return true;
            string style = node.GetAttributeValue("style", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
            return style.Contains("display:none");
        }

        // Primera tabla 'wikitable' de una sección.
        protected static HtmlNode? FindSectionTable(HtmlDocument htmlDocument, string sectionId)
            => FindInSection(GetSectionNodes(htmlDocument, sectionId), n => n.Name == "table" && n.HasClass("wikitable"));

        // Filas de datos de una tabla (se saltan las de solo cabecera), con las celdas que
        // ocupan varias filas o columnas (rowspan/colspan) repetidas donde corresponde, de modo
        // que cada fila tiene siempre todas sus columnas. Solo filas propias de la tabla, no
        // las de tablas anidadas dentro de sus celdas.
        protected static List<List<HtmlNode>> GetTableRows(HtmlNode? table)
        {
            var result = new List<List<HtmlNode>>();
            if (table == null) return result;

            var rows = table.SelectNodes("./tr | ./tbody/tr | ./thead/tr") ?? Enumerable.Empty<HtmlNode>();
            var pending = new Dictionary<int, (HtmlNode cell, int remaining)>();

            foreach (var row in rows)
            {
                var cells = row.ChildNodes.Where(c => c.Name is "td" or "th").ToList();
                if (cells.Count > 0 && cells.All(c => c.Name == "th") && pending.Count == 0) continue; // Cabecera

                var rowCells = new List<HtmlNode>();
                int column = 0, index = 0;
                while (index < cells.Count || pending.ContainsKey(column))
                {
                    if (pending.TryGetValue(column, out var spanned))
                    {
                        rowCells.Add(spanned.cell);
                        if (spanned.remaining <= 1) pending.Remove(column);
                        else pending[column] = (spanned.cell, spanned.remaining - 1);
                        column++;
                        continue;
                    }

                    var cell = cells[index++];
                    int rowSpan = Math.Max(1, cell.GetAttributeValue("rowspan", 1));
                    int colSpan = Math.Max(1, cell.GetAttributeValue("colspan", 1));
                    for (int i = 0; i < colSpan; i++)
                    {
                        rowCells.Add(cell);
                        if (rowSpan > 1) pending[column] = (cell, rowSpan - 1);
                        column++;
                    }
                }
                result.Add(rowCells);
            }
            return result;
        }

        // MARK: - Tablas genéricas

        // Tabla sin estructura fija: título (cabecera de una sola celda), última fila de cabeceras y celdas.
        protected static WikiTableModel ParseWikiTable(HtmlNode table)
        {
            var model = new WikiTableModel();
            var rows = table.SelectNodes("./tr | ./tbody/tr | ./thead/tr") ?? Enumerable.Empty<HtmlNode>();
            var headerRows = rows
                .Select(r => r.ChildNodes.Where(c => c.Name is "td" or "th").ToList())
                .TakeWhile(cells => cells.Count > 0 && cells.All(c => c.Name == "th"))
                .ToList();

            if (headerRows.Count > 0 && headerRows[0].Count == 1)
            {
                model.Title = WikiPageParser.GetText(headerRows[0][0]);
                headerRows.RemoveAt(0);
            }
            if (headerRows.Count > 0)
            {
                model.Headers = headerRows.Last().Select(c => WikiPageParser.GetText(c)).ToList();
            }

            model.Rows = GetTableRows(table).Select(cells => cells.Select(ParseWikiTableCell).ToList()).ToList();
            return model;
        }

        protected static WikiTableCellModel ParseWikiTableCell(HtmlNode cell)
        {
            var model = new WikiTableCellModel
            {
                Text = string.Join("\n", GetVisibleText(cell).Split('\n').Select(WikiPageParser.TidyText).Where(l => l.Length > 0))
            };
            var itemImages = new HashSet<HtmlNode>();
            foreach (var item in GetLinkedItems(cell))
            {
                model.Items.Add(new WikiItemModel { Name = item.Name, Image = WikiPageParser.ToFullSizeImageUrl(item.Image?.GetAttributeValue("src", "")) });
                if (item.Image != null) itemImages.Add(item.Image);
            }
            foreach (var img in cell.Descendants("img").Where(i => !itemImages.Contains(i) && !IsGoldIcon(i)))
            {
                model.Images.Add(WikiPageParser.ToFullSizeImageUrl(img.GetAttributeValue("src", "")));
            }
            return model;
        }

        // Objetos enlazados de un nodo: cada enlace (no de archivo) junto al icono que comparte su <span>
        // ("nametemplate"). Los enlaces sin icono también se devuelven, con Image = null.
        protected static List<(string Name, HtmlNode? Image)> GetLinkedItems(HtmlNode node)
        {
            var items = new List<(string Name, HtmlNode? Image)>();
            foreach (var link in node.Descendants("a"))
            {
                string href = link.GetAttributeValue("href", string.Empty);
                if (href.Contains("/File:") || link.SelectSingleNode(".//img") != null) continue;
                if (link.Ancestors("span").Any(a => a.GetAttributeValue("style", "").Replace(" ", "").Contains("display:none"))) continue;

                string name = WikiPageParser.GetText(link);
                if (name.Length == 0) continue;
                var parent = link.ParentNode;
                var image = parent != null && parent.Name == "span" ? parent.Descendants("img").FirstOrDefault(i => !IsGoldIcon(i)) : null;
                items.Add((name, image));
            }
            return items;
        }

        protected static bool IsGoldIcon(HtmlNode img)
            => Path.GetFileName(img.GetAttributeValue("src", string.Empty)).EndsWith("Gold.png", StringComparison.OrdinalIgnoreCase);

        // URL absoluta de la primera imagen dentro del nodo.
        protected string GetImageUrl(HtmlNode? node)
        {
            var img = node?.Name == "img" ? node : node?.SelectSingleNode(".//img");
            return ToAbsoluteUrl(img?.GetAttributeValue("src", string.Empty));
        }
    }
}
