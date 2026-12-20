using HtmlAgilityPack;
using Scraping.Managers;
using Scraping.Models;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiPageParser;

namespace Scraping.Common
{
    /// <summary>
    /// Lectura de las celdas que comparten las tablas de cultivos y árboles frutales:
    /// fases de crecimiento, precio y energía/salud por calidad, "se usa en"...
    /// </summary>
    public static class WikiCellParser
    {
        private static readonly Regex NumberRegex = new Regex(@"[−-]?\d[\d.,\s]*", RegexOptions.Compiled);

        // MARK: - Sections

        public static WikiContentSectionModel? ToContentSection(WikiSectionNode? section)
        {
            if (section == null) return null;

            return new WikiContentSectionModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Images = ToImages(section.Blocks),
                Tables = section.Tables.Select(BaseManager.ParseWikiTable).ToList(),
                Sections = section.Children.Select(c => ToContentSection(c)!).ToList()
            };
        }

        // MARK: - Cells

        // Texto visible de una celda, con una línea por renglón ("One of:\nAny vegetable (1)\n...")
        public static string GetCellText(HtmlNode cell)
            => string.Join("\n", BaseManager.GetVisibleText(cell).Split('\n').Select(TidyText).Where(l => l.Length > 0));

        // Cabecera en minúsculas y sin tildes, para reconocer la misma columna en los dos idiomas
        public static string NormalizeHeader(string text)
        {
            var builder = new StringBuilder();
            foreach (char c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
            }
            return builder.ToString().Trim();
        }

        // Celdas de la cabecera de la tabla (primera fila, todas <th>), expandiendo colspan.
        public static List<HtmlNode> GetHeaderCells(HtmlNode table)
        {
            var header = table.SelectSingleNode("./tr | ./tbody/tr");
            var cells = new List<HtmlNode>();
            if (header == null) return cells;
            foreach (var cell in header.ChildNodes.Where(c => c.Name is "th" or "td"))
            {
                int span = Math.Max(1, cell.GetAttributeValue("colspan", 1));
                for (int i = 0; i < span; i++) cells.Add(cell);
            }
            return cells;
        }

        // Celda que solo contiene la imagen de una fase (sin texto). Normalmente es un <figure>, pero alguna
        // página tiene la imagen suelta en un <span> (p. ej. la fase 1 de la uva en ES).
        public static bool IsImageOnlyCell(HtmlNode cell)
            => cell.SelectSingleNode(".//img") != null && cell.SelectSingleNode(".//table") == null && GetText(cell).Length == 0;

        public static string GetCellImage(HtmlNode cell)
            => ToFullSizeImageUrl((cell.SelectSingleNode(".//figure//img") ?? cell.SelectSingleNode(".//img"))?.GetAttributeValue("src", ""));

        // Precio por calidad: subtabla con una fila por calidad (icono + precio). Sin subtabla, el texto de la celda.
        public static List<WikiQualityPriceModel> ParseQualityPrices(HtmlNode cell)
        {
            var prices = new List<WikiQualityPriceModel>();
            var rows = cell.SelectNodes(".//table//tr");
            if (rows == null)
            {
                string text = GetText(cell);
                if (text.Length == 0) return prices;
                var icon = cell.Descendants("img").FirstOrDefault(i => !BaseManager.IsGoldIcon(i));
                prices.Add(new WikiQualityPriceModel
                {
                    Quality = "Base",
                    Image = ToFullSizeImageUrl(icon?.GetAttributeValue("src", "")),
                    Price = text,
                    PriceValue = ParsePrice(text)
                });
                return prices;
            }

            foreach (var row in rows)
            {
                var cells = row.SelectNodes("./td");
                if (cells == null || cells.Count < 2) continue;
                string price = GetText(cells[1]);
                prices.Add(new WikiQualityPriceModel
                {
                    Quality = GetQuality(cells[0]),
                    Image = ToFullSizeImageUrl(cells[0].SelectSingleNode(".//div[contains(@class,'backimage')]//img")?.GetAttributeValue("src", "")),
                    Price = price,
                    PriceValue = ParsePrice(price)
                });
            }
            return prices;
        }

        // Energía y salud por calidad: subtabla con filas [icono energía, valor, icono salud, valor].
        public static List<WikiEdibilityModel> ParseEdibility(HtmlNode cell)
        {
            var values = new List<WikiEdibilityModel>();
            var rows = cell.SelectNodes(".//table//tr");
            if (rows == null) return values;

            foreach (var row in rows)
            {
                var cells = row.SelectNodes("./td");
                if (cells == null || cells.Count < 4) continue;
                values.Add(new WikiEdibilityModel
                {
                    Quality = GetQuality(cells[0]),
                    Energy = ParseInt(GetText(cells[1])),
                    Health = ParseInt(GetText(cells[3]))
                });
            }
            return values;
        }

        // Una entrada por línea (cada objeto, lote o aldeano), con su texto completo ("Vincent (Le encanta)") y su icono.
        public static List<WikiItemModel> ParseUsedIn(HtmlNode cell)
        {
            var items = new List<WikiItemModel>();
            foreach (var line in SplitIntoLines(CleanClone(cell)))
            {
                string text = TidyText(string.Join(" ", line.Select(n => GetText(n)).Where(t => t.Length > 0)));
                if (text.Length == 0) continue;
                var icon = line.SelectMany(n => n.DescendantsAndSelf()).FirstOrDefault(n => n.Name == "img" && !BaseManager.IsGoldIcon(n));
                items.Add(new WikiItemModel { Name = text, Image = ToFullSizeImageUrl(icon?.GetAttributeValue("src", "")) });
            }
            return items;
        }

        // Texto de una celda de duración: las marcas de nota se muestran como "(1)" y, cuando un salto de línea
        // separa dos valores con nota, como " / ": "2 days (1) / 1 day (2)" (sin regar / regado).
        public static string GetDurationText(HtmlNode cell)
        {
            var clone = CleanClone(cell);
            foreach (var br in clone.SelectNodes(".//br")?.ToList() ?? new List<HtmlNode>())
            {
                var previous = br.PreviousSibling;
                while (previous != null && previous.NodeType == HtmlNodeType.Text && previous.InnerText.Trim().Length == 0) previous = previous.PreviousSibling;
                bool separatesValues = previous != null && previous.Name == "sup";
                br.ParentNode.ReplaceChild(clone.OwnerDocument.CreateTextNode(separatesValues ? " / " : " "), br);
            }
            foreach (var sup in clone.SelectNodes(".//sup")?.ToList() ?? new List<HtmlNode>())
                sup.ParentNode.ReplaceChild(clone.OwnerDocument.CreateTextNode($" ({GetText(sup)})"), sup);
            return GetText(clone);
        }

        // Calidad según el icono superpuesto (Silver_Quality_Icon, Gold_Quality_Icon...). Sin icono: Base.
        public static string GetQuality(HtmlNode cell)
        {
            string src = cell.SelectSingleNode(".//div[contains(@class,'foreimage')]//img")?.GetAttributeValue("src", "") ?? string.Empty;
            foreach (var quality in new[] { "Silver", "Gold", "Iridium" })
            {
                if (src.Contains($"/{quality}_Quality_Icon", StringComparison.OrdinalIgnoreCase) || src.Contains($"-{quality}_Quality_Icon", StringComparison.OrdinalIgnoreCase))
                    return quality;
            }
            return "Base";
        }

        // MARK: - Lines

        // Líneas de una celda: se separan por <br>, y cada párrafo, bloque u objeto (span.nametemplate) es una línea propia.
        public static List<List<HtmlNode>> SplitIntoLines(HtmlNode node)
        {
            var lines = new List<List<HtmlNode>> { new List<HtmlNode>() };
            foreach (var child in node.ChildNodes)
            {
                bool ownLine = child.Name is "p" or "div" or "ul" or "ol" or "li" || (child.Name == "span" && child.HasClass("nametemplate"));
                if (child.Name == "br")
                {
                    lines.Add(new List<HtmlNode>());
                }
                else if (ownLine)
                {
                    lines.Add(new List<HtmlNode> { child });
                    lines.Add(new List<HtmlNode>());
                }
                else
                {
                    lines.Last().Add(child);
                }
            }
            return lines.Where(l => l.Count > 0).ToList();
        }

        // Trozos de un nodo separados por <br> (cada trozo es una lista de nodos hermanos).
        public static List<List<HtmlNode>> SplitByLineBreaks(HtmlNode node)
        {
            var segments = new List<List<HtmlNode>> { new List<HtmlNode>() };
            foreach (var child in node.ChildNodes)
            {
                if (child.Name == "br") segments.Add(new List<HtmlNode>());
                else segments.Last().Add(child);
            }
            return segments.Where(s => s.Count > 0).ToList();
        }

        // MARK: - Numbers

        // Primer número seguido de "day(s)"/"día(s)": "Total: 7 days" → 7, "1-2 días" → 1, "Up to the 21st" → null.
        public static int? ParseDays(string text)
        {
            var match = Regex.Match(text, @"(\d+)(?:\s*[-–]\s*\d+)?\s*(?:days?|días?|dias?)\b", RegexOptions.IgnoreCase);
            return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        }

        public static int? ParseInt(string text)
        {
            var match = Regex.Match(text, @"[−-]?\d+");
            if (!match.Success) return null;
            return int.Parse(match.Value.Replace('−', '-'), CultureInfo.InvariantCulture);
        }

        // "≈ 2.86g/d" → 2.86 (EN) / "−20,74o/d" → -20.74 (ES): en español la coma es el separador decimal.
        public static decimal? ParseDecimal(string text, string languageCode)
        {
            var match = NumberRegex.Match(text);
            if (!match.Success) return null;

            string number = Regex.Replace(match.Value, @"\s", string.Empty).Replace('−', '-');
            number = languageCode.ToUpper() == "ES"
                ? number.Replace(".", string.Empty).Replace(',', '.')
                : number.Replace(",", string.Empty);
            return decimal.TryParse(number.TrimEnd('.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        }
    }
}
