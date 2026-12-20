using HtmlAgilityPack;
using Scraping.Managers;
using Scraping.Models;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Scraping.Common
{
    // Contenido de una sección en el orden de la página. Es solo una representación intermedia:
    // luego se convierte en Description (texto y listas) e Images.
    public enum WikiBlockKind { Text, List, Image, Note }

    public sealed class WikiBlock
    {
        public WikiBlockKind Kind;
        public string Text = string.Empty;
        public List<string> Items = new List<string>();
        public string Image = string.Empty;
        public string Caption = string.Empty;
        public string Link = string.Empty;
        // Número de tablas de la sección que hay antes de este bloque (p. ej. las notas al pie van tras la tabla)
        public int TablesBefore;
    }

    // Árbol intermedio de la página: cada encabezado abre una sección que recoge su contenido en orden.
    public sealed class WikiSectionNode
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public int Level;
        public List<WikiBlock> Blocks = new List<WikiBlock>();
        public List<HtmlNode> Tables = new List<HtmlNode>();
        public List<WikiSectionNode> Children = new List<WikiSectionNode>();
    }

    /// <summary>
    /// Convierte una página de la wiki en un árbol de secciones (h2..h6) con sus párrafos, listas,
    /// imágenes y tablas, y ofrece las utilidades de texto comunes a los managers que lo usan.
    /// </summary>
    public static class WikiPageParser
    {
        // Elementos que la wiki deja "sueltos" (sin <p>) entre bloques y que forman un párrafo
        private static readonly HashSet<string> InlineTags = new HashSet<string> { "a", "b", "i", "em", "strong", "u", "small", "span", "sup", "sub", "br", "abbr", "code", "cite", "font" };

        // Ruido que no forma parte del texto visible: estilos, citas [1], valores ocultos de ordenación (data-sort-value="...">), etc.
        private const string NoiseXPath = ".//style|.//script|.//link|.//sup[contains(@class,'reference')]|.//span[contains(translate(@style,' ',''),'display:none')]|.//span[contains(@class,'mw-editsection')]|.//div[contains(@class,'magnify')]";

        private static readonly Regex HeadingRegex = new Regex(@"^h([2-6])$", RegexOptions.Compiled);
        private static readonly Regex PriceRegex = new Regex(@"\d[\d\s.,]*", RegexOptions.Compiled);

        // MARK: - Page parsing

        /// <summary>
        /// Recorre de forma lineal el contenido de la página (todo cuelga de .mw-parser-output) y lo organiza
        /// en un árbol de secciones según los encabezados h2..h6. Se ignoran las secciones h2 indicadas
        /// (Referencias, Historial...).
        /// </summary>
        public static WikiSectionNode ParsePage(HtmlDocument doc, IEnumerable<string> skipSectionIds)
        {
            var root = new WikiSectionNode
            {
                Level = 1,
                Title = GetText(doc.DocumentNode.SelectSingleNode("//h1[@id='firstHeading']"))
            };

            var content = doc.DocumentNode.SelectSingleNode("//div[@id='mw-content-text']/div[contains(@class,'mw-parser-output')]");
            if (content == null) return root;

            var skipIds = new HashSet<string>(skipSectionIds.Select(BaseManager.NormalizeAnchor));
            var stack = new Stack<WikiSectionNode>();
            stack.Push(root);
            var inlineRun = new List<HtmlNode>();
            var skipping = false;

            void FlushInline()
            {
                if (inlineRun.Count > 0 && !skipping)
                {
                    var paragraph = HtmlNode.CreateNode("<p>" + string.Concat(inlineRun.Select(n => n.OuterHtml)) + "</p>");
                    int first = stack.Peek().Blocks.Count;
                    AddParagraph(stack.Peek(), paragraph);
                    MarkTablesBefore(stack.Peek(), first);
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

                    if (level == 2) skipping = skipIds.Contains(BaseManager.NormalizeAnchor(id));
                    if (skipping) continue;

                    while (stack.Peek().Level >= level) stack.Pop();
                    var section = new WikiSectionNode { Id = id, Title = GetText(headline ?? headingNode), Level = level };
                    stack.Peek().Children.Add(section);
                    stack.Push(section);
                    continue;
                }

                if (skipping) continue;
                var current = stack.Peek();
                int firstBlock = current.Blocks.Count;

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
                        // El índice de contenidos no aporta datos. Un div que envuelve tablas (p. ej. para el scroll
                        // horizontal) aporta esas tablas; el resto de divs solo interesan si llevan imágenes.
                        if (node.GetAttributeValue("id", "") == "toc") break;
                        var wrappedTables = node.Descendants("table")
                            .Where(t => t.HasClass("wikitable") && !t.Ancestors("table").Any())
                            .ToList();
                        if (wrappedTables.Count > 0) current.Tables.AddRange(wrappedTables);
                        else AddImagesFromDiv(current, node);
                        break;
                }
                MarkTablesBefore(current, firstBlock);
            }

            FlushInline();
            return root;
        }

        private static void MarkTablesBefore(WikiSectionNode section, int firstBlock)
        {
            for (int i = firstBlock; i < section.Blocks.Count; i++) section.Blocks[i].TablesBefore = section.Tables.Count;
        }

        private static void AddParagraph(WikiSectionNode section, HtmlNode paragraph)
        {
            string text = GetText(paragraph);
            if (text.Length > 0) section.Blocks.Add(new WikiBlock { Kind = WikiBlockKind.Text, Text = text });

            // Párrafo sin texto: solo contiene una imagen (p. ej. la imagen del caballo o de los cuervos).
            // En párrafos con texto se ignoran los iconos de moneda/objeto/estadística y se conservan el resto (p. ej. el icono del mapache).
            string imageXPath = text.Length == 0
                ? ".//img"
                : ".//img[not(ancestor::span[contains(@class,'no-wrap') or contains(@class,'nametemplate')])]";
            var images = paragraph.SelectNodes(imageXPath);
            if (images == null) return;
            foreach (var img in images) AddImage(section, img, string.Empty);
        }

        private static void AddList(WikiSectionNode section, HtmlNode list)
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
            if (items.Count > 0) section.Blocks.Add(new WikiBlock { Kind = WikiBlockKind.List, Items = items });

            // Algunos elementos de lista (p. ej. en "Bugs") llevan capturas con pie de foto anidadas
            var thumbs = list.SelectNodes(".//figure|.//div[contains(concat(' ', normalize-space(@class), ' '), ' thumb ')]");
            if (thumbs == null) return;
            foreach (var thumb in thumbs) AddImagesFromDiv(section, thumb);
        }

        private static void CollectListItems(HtmlNode list, List<string> items)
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

        private static void AddDefinitionList(WikiSectionNode section, HtmlNode list)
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
                    section.Blocks.Add(new WikiBlock { Kind = WikiBlockKind.Note, Text = text, Link = link });
                }
                else
                {
                    section.Blocks.Add(new WikiBlock { Kind = WikiBlockKind.Text, Text = text });
                }
            }
        }

        private static void AddImagesFromDiv(WikiSectionNode section, HtmlNode div)
        {
            var images = div.SelectNodes(".//img");
            if (images == null) return;

            string caption = GetText(div.SelectSingleNode(".//figcaption|.//div[contains(@class,'thumbcaption')]"));
            foreach (var img in images) AddImage(section, img, caption);
        }

        private static void AddImage(WikiSectionNode section, HtmlNode img, string caption)
        {
            string url = ToFullSizeImageUrl(img.GetAttributeValue("src", ""));
            if (url.Length == 0) return;
            section.Blocks.Add(new WikiBlock { Kind = WikiBlockKind.Image, Image = url, Caption = caption });
        }

        // MARK: - Section helpers

        /// <summary>Busca una sección por id en cualquier nivel y la separa del árbol.</summary>
        public static WikiSectionNode? TakeSection(WikiSectionNode parent, string id, string name, string pageName)
        {
            var found = FindAndDetach(parent, id);
            if (found == null) Console.WriteLine($"[AVISO] No se encontró la sección '{name}' (id '{id}') en la página de {pageName}.");
            return found;
        }

        // Los ids se comparan normalizados: la wiki puede escribirlos con entidades o anclas antiguas
        // ("Fruit_Quality_&amp;_Price", "Oto.C3.B1o").
        private static WikiSectionNode? FindAndDetach(WikiSectionNode parent, string id)
            => FindAndDetachNormalized(parent, BaseManager.NormalizeAnchor(id));

        private static WikiSectionNode? FindAndDetachNormalized(WikiSectionNode parent, string normalizedId)
        {
            foreach (var child in parent.Children.ToList())
            {
                if (BaseManager.NormalizeAnchor(child.Id) == normalizedId)
                {
                    parent.Children.Remove(child);
                    return child;
                }
                var found = FindAndDetachNormalized(child, normalizedId);
                if (found != null) return found;
            }
            return null;
        }

        public static IEnumerable<WikiSectionNode> Flatten(WikiSectionNode section)
        {
            yield return section;
            foreach (var child in section.Children)
                foreach (var descendant in Flatten(child))
                    yield return descendant;
        }

        public static WikiSectionModel? ToSection(WikiSectionNode? section)
        {
            if (section == null) return null;

            return new WikiSectionModel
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
        public static string RenderText(IEnumerable<WikiBlock> blocks)
        {
            var text = new StringBuilder();
            WikiBlock? previous = null;

            foreach (var block in blocks)
            {
                string piece = block.Kind switch
                {
                    WikiBlockKind.Text or WikiBlockKind.Note => block.Text,
                    WikiBlockKind.List => string.Join("\n", block.Items.Select(i => "- " + i)),
                    _ => string.Empty
                };
                if (piece.Length == 0) continue;

                if (previous != null)
                {
                    bool listAfterText = block.Kind == WikiBlockKind.List && previous.Kind != WikiBlockKind.List;
                    text.Append(listAfterText ? "\n" : "\n\n");
                }
                text.Append(piece);
                previous = block;
            }

            return text.ToString();
        }

        public static List<WikiImageModel> ToImages(IEnumerable<WikiBlock> blocks)
        {
            return blocks
                .Where(b => b.Kind == WikiBlockKind.Image)
                .Select(b => new WikiImageModel { Image = b.Image, Description = b.Caption })
                .ToList();
        }

        // MARK: - Text helpers

        /// <summary>Copia el nodo sin el ruido de la wiki (estilos, citas, valores ocultos de ordenación).</summary>
        public static HtmlNode CleanClone(HtmlNode node)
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
        public static string GetText(HtmlNode? node, bool ownTextOnly = false)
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

            return TidyText(WebUtility.HtmlDecode(clone.InnerText));
        }

        /// <summary>Normaliza los espacios de un texto de la wiki (en una sola línea).</summary>
        public static string TidyText(string text)
        {
            text = Regex.Replace(text.Replace('\u00A0', ' '), @"\s+", " ");
            // Los enlaces/iconos dejan espacios sueltos: "gatos ." / "( 600 + 1 )" / "(+1.4) ,"
            text = Regex.Replace(text, @"\s+([,.;:!?)])", "$1");
            text = Regex.Replace(text, @"\(\s+", "(");
            return text.Trim();
        }

        /// <summary>Extrae el número de un precio: "1,040g" → 1040, "10 400o" → 10400, "N/A" → null.</summary>
        public static int? ParsePrice(string text)
        {
            var match = PriceRegex.Match(text);
            if (!match.Success) return null;

            string digits = Regex.Replace(match.Value, @"\D", "");
            return int.TryParse(digits, out int value) ? value : null;
        }

        /// <summary>Las imágenes de la wiki vienen como miniatura (/thumb/x/xy/Nombre.png/48px-Nombre.png): se recupera el original.</summary>
        public static string ToFullSizeImageUrl(string? src)
        {
            if (string.IsNullOrEmpty(src)) return string.Empty;
            string fullSize = Regex.Replace(src, @"/thumb/(\w/\w\w/[^/]+)/[^/]+$", "/$1");
            return BaseManager.ToAbsoluteUrl(fullSize);
        }
    }
}
