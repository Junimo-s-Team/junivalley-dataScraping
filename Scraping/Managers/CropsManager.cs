using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Globalization;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiPageParser;

namespace Scraping.Managers
{
    public class CropsManager : BaseManager
    {
        private const string PageName = "cultivos";

        // Secciones de temporada con su clave independiente del idioma, en el orden de la página
        private static readonly string[] SeasonKeys = { "Spring", "Summer", "Fall", "Winter", "Special" };

        // Marca de nota al pie al final de un texto: "20.77g/d 2" o "57.14g/d*"
        private static readonly Regex FootnoteMarkRegex = new Regex(@"\s*(\*+|\d+)$", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"[−-]?\d[\d.,\s]*", RegexOptions.Compiled);

        public CropsManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveCrops(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Cultivos" : "https://stardewvalleywiki.com/Crops";
            HtmlDocument doc = await GetDocument(url);
            var keys = WikiKeys.GetKeys(languageCode);

            var root = ParsePage(doc, new[] { keys["References"], keys["History"] });

            var basics = TakeSection(root, keys["CropsBasics"], "CropsBasics", PageName);
            var seasons = SeasonKeys
                .Select(key => (Key: key, Section: TakeSection(root, keys[key + "Crops"], key + "Crops", PageName)))
                .Where(s => s.Section != null)
                .Select(s => ScrapeSeason(s.Key, s.Section!, languageCode))
                .ToList();
            var artisanGoods = TakeSection(root, keys["CropsArtisanGoods"], "CropsArtisanGoods", PageName);
            var achievements = TakeSection(root, keys["CropsAchievements"], "CropsAchievements", PageName);
            var notes = TakeSection(root, keys["CropsNotes"], "CropsNotes", PageName);
            var externalLinks = TakeSection(root, keys["CropsExternalLinks"], "CropsExternalLinks", PageName);

            var cropsPage = new CropsPageModel
            {
                Title = root.Title,
                Description = RenderText(root.Blocks),
                Basics = ToCropsSection(basics),
                Seasons = seasons,
                ArtisanGoods = ToCropsSection(artisanGoods),
                Achievements = ToCropsSection(achievements),
                Notes = ToCropsSection(notes),
                ExternalLinks = ToCropsSection(externalLinks),
                AdditionalSections = root.Children.Select(c => ToCropsSection(c)!).ToList()
            };

            SaveDataToJson(cropsPage, "Crops", languageCode, OutputPaths.Crops);
        }

        // MARK: - Sections

        private static CropsSectionModel? ToCropsSection(WikiSectionNode? section)
        {
            if (section == null) return null;

            return new CropsSectionModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Images = ToImages(section.Blocks),
                Tables = section.Tables.Select(ParseWikiTable).ToList(),
                Sections = section.Children.Select(c => ToCropsSection(c)!).ToList()
            };
        }

        private CropSeasonModel ScrapeSeason(string key, WikiSectionNode section, string languageCode)
        {
            return new CropSeasonModel
            {
                Key = key,
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Crops = section.Children.Select(c => ScrapeCrop(c, languageCode)).ToList()
            };
        }

        // MARK: - Crop

        private CropModel ScrapeCrop(WikiSectionNode section, string languageCode)
        {
            var crop = new CropModel { Name = section.Title };

            var cropTable = section.Tables.FirstOrDefault(IsCropTable);
            int cropTableIndex = cropTable != null ? section.Tables.IndexOf(cropTable) : int.MaxValue;

            // Lo que va antes de la tabla del cultivo es su descripción; lo que va detrás, notas al pie.
            var before = section.Blocks.Where(b => b.TablesBefore <= cropTableIndex).ToList();
            var after = section.Blocks.Where(b => b.TablesBefore > cropTableIndex).ToList();
            crop.Description = RenderText(before);
            crop.Images = ToImages(section.Blocks);
            crop.Notes = after.Where(b => b.Kind != WikiBlockKind.Image && b.Kind != WikiBlockKind.List).Select(b => b.Text)
                .Concat(after.Where(b => b.Kind == WikiBlockKind.List).SelectMany(b => b.Items))
                .ToList();

            if (cropTable != null) ParseCropTable(cropTable, crop, languageCode);

            crop.Tables = section.Tables.Where(t => t != cropTable).Select(ParseWikiTable).ToList();
            crop.Sections = section.Children.Select(c => ToCropsSection(c)!).ToList();
            return crop;
        }

        // La tabla del cultivo tiene en su primera fila de datos las imágenes de cada fase.
        private static bool IsCropTable(HtmlNode table)
        {
            var rows = GetTableRows(table);
            return rows.Count >= 2 && rows[0].Skip(1).Any(IsImageOnlyCell);
        }

        // Celda que solo contiene la imagen de una fase (sin texto). Normalmente es un <figure>, pero alguna
        // página tiene la imagen suelta en un <span> (p. ej. la fase 1 de la uva en ES).
        private static bool IsImageOnlyCell(HtmlNode cell)
            => cell.SelectSingleNode(".//img") != null && cell.SelectSingleNode(".//table") == null && GetText(cell).Length == 0;

        /// <summary>
        /// Columnas: Semillas | Fase 1..N | Cosecha (2 columnas si rebrota) | Venta | Energía/Salud | [Se usa en].
        /// Segunda fila: días de cada fase | Total | [Rebrote] | Oro por día (si la celda de venta no ocupa las dos filas).
        /// </summary>
        private void ParseCropTable(HtmlNode table, CropModel crop, string languageCode)
        {
            var rows = GetTableRows(table);
            var images = rows[0];
            var durations = rows[1];

            // Columnas de fases + cosecha: las celdas seguidas que solo tienen imagen
            int imageColumns = images.Skip(1).TakeWhile(IsImageOnlyCell).Count();
            int harvestColumns = GetHarvestColumns(table, imageColumns);
            int stageCount = imageColumns - harvestColumns;
            int sellColumn = 1 + imageColumns;

            crop.Seed = ParseSeed(images[0]);
            crop.Id = Path.GetFileNameWithoutExtension(crop.Seed.Image.Split('/').Last());

            for (int i = 1; i <= stageCount; i++)
            {
                string days = i < durations.Count && durations[i] != images[i] ? GetDurationText(durations[i]) : string.Empty;
                crop.Stages.Add(new CropStageModel
                {
                    Image = GetCellImage(images[i]),
                    Days = days,
                    DaysValue = ParseDays(days)
                });
            }

            crop.HarvestImage = GetCellImage(images[stageCount + 1]);
            if (harvestColumns > 1) crop.RegrowthImage = GetCellImage(images[stageCount + 2]);

            crop.TotalDays = GetDurationText(durations[stageCount + 1]);
            crop.TotalDaysValue = ParseDays(crop.TotalDays);
            if (harvestColumns > 1)
            {
                crop.Regrowth = GetDurationText(durations[stageCount + 2]);
                crop.RegrowthDaysValue = ParseDays(crop.Regrowth);
            }

            var footnotes = ParseFootnotes(table);

            if (sellColumn < images.Count)
            {
                crop.SellPrices = ParseSellPrices(images[sellColumn]);
                // Si la celda de venta no ocupa las dos filas, debajo está el oro por día
                if (sellColumn < durations.Count && durations[sellColumn] != images[sellColumn])
                    crop.GoldPerDay = ParseGoldPerDay(durations[sellColumn], footnotes, languageCode);
            }
            if (sellColumn + 1 < images.Count)
            {
                crop.Edibility = ParseEdibility(images[sellColumn + 1]);
                if (crop.Edibility.Count == 0) crop.EdibilityText = GetText(images[sellColumn + 1]);
            }
            if (sellColumn + 2 < images.Count)
            {
                crop.UsedIn = ParseUsedIn(images[sellColumn + 2]);
            }
        }

        // Columnas que ocupa la cabecera "Cosecha": la que cubre la última columna de imágenes.
        private static int GetHarvestColumns(HtmlNode table, int imageColumns)
        {
            var header = (table.SelectNodes("./tr | ./tbody/tr") ?? Enumerable.Empty<HtmlNode>()).FirstOrDefault();
            if (header == null) return 1;

            int column = 0;
            foreach (var cell in header.ChildNodes.Where(c => c.Name is "th" or "td"))
            {
                int span = Math.Max(1, cell.GetAttributeValue("colspan", 1));
                if (imageColumns >= column && imageColumns < column + span) return span;
                column += span;
            }
            return 1;
        }

        // MARK: - Cells

        private CropSeedModel ParseSeed(HtmlNode cell)
        {
            var seed = new CropSeedModel { Image = GetCellImage(cell) };

            // Nombre: el texto de la celda sin el bloque de fuentes
            var clone = CleanClone(cell);
            foreach (var div in clone.SelectNodes("./div") ?? Enumerable.Empty<HtmlNode>()) div.Remove();
            seed.Name = GetText(clone);

            // Fuentes: una por línea ("icono Tienda: precio")
            var sources = cell.SelectSingleNode("./div");
            if (sources == null) return seed;

            foreach (var segment in SplitByLineBreaks(CleanClone(sources)))
            {
                string text = TidyText(string.Join(" ", segment.Select(n => GetText(n)).Where(s => s.Length > 0)));
                if (text.Length == 0) continue;

                // Primer icono: la tienda o fuente. Si hay otro, es el objeto con el que se paga (Seta magmática, Fragmento de hueso...)
                var icons = segment.SelectMany(n => n.DescendantsAndSelf()).Where(n => n.Name == "img" && !IsGoldIcon(n)).ToList();
                int colon = text.IndexOf(':');
                string name = colon >= 0 ? text.Substring(0, colon).Trim() : text;
                string price = colon >= 0 ? text.Substring(colon + 1).Trim() : string.Empty;

                seed.Sources.Add(new CropSeedSourceModel
                {
                    Name = name,
                    Image = ToFullSizeImageUrl(icons.FirstOrDefault()?.GetAttributeValue("src", "")),
                    Price = price,
                    // Solo los precios en oro tienen valor numérico (no "Magma Cap (1)")
                    PriceValue = price.Length > 0 && segment.SelectMany(n => n.DescendantsAndSelf()).Any(n => n.Name == "img" && IsGoldIcon(n)) ? ParsePrice(price) : null,
                    PriceImage = ToFullSizeImageUrl(icons.Skip(1).FirstOrDefault()?.GetAttributeValue("src", ""))
                });
            }
            return seed;
        }

        // Precio por calidad: subtabla con una fila por calidad (icono + precio). Sin subtabla, el texto de la celda.
        private List<CropSellPriceModel> ParseSellPrices(HtmlNode cell)
        {
            var prices = new List<CropSellPriceModel>();
            var rows = cell.SelectNodes(".//table//tr");
            if (rows == null)
            {
                string text = GetText(cell);
                if (text.Length == 0) return prices;
                var icon = cell.Descendants("img").FirstOrDefault(i => !IsGoldIcon(i));
                prices.Add(new CropSellPriceModel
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
                prices.Add(new CropSellPriceModel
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
        private static List<CropEdibilityModel> ParseEdibility(HtmlNode cell)
        {
            var values = new List<CropEdibilityModel>();
            var rows = cell.SelectNodes(".//table//tr");
            if (rows == null) return values;

            foreach (var row in rows)
            {
                var cells = row.SelectNodes("./td");
                if (cells == null || cells.Count < 4) continue;
                values.Add(new CropEdibilityModel
                {
                    Quality = GetQuality(cells[0]),
                    Energy = ParseInt(GetText(cells[1])),
                    Health = ParseInt(GetText(cells[3]))
                });
            }
            return values;
        }

        // Una entrada por línea (cada objeto, lote o aldeano), con su texto completo ("Vincent (Le encanta)") y su icono.
        private static List<WikiItemModel> ParseUsedIn(HtmlNode cell)
        {
            var items = new List<WikiItemModel>();
            foreach (var line in SplitIntoLines(CleanClone(cell)))
            {
                string text = TidyText(string.Join(" ", line.Select(n => GetText(n)).Where(t => t.Length > 0)));
                if (text.Length == 0) continue;
                var icon = line.SelectMany(n => n.DescendantsAndSelf()).FirstOrDefault(n => n.Name == "img" && !IsGoldIcon(n));
                items.Add(new WikiItemModel { Name = text, Image = ToFullSizeImageUrl(icon?.GetAttributeValue("src", "")) });
            }
            return items;
        }

        // Líneas de una celda: se separan por <br>, y cada párrafo, bloque u objeto (span.nametemplate) es una línea propia.
        private static List<List<HtmlNode>> SplitIntoLines(HtmlNode node)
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

        private static List<CropGoldPerDayModel> ParseGoldPerDay(HtmlNode cell, Dictionary<string, string> footnotes, string languageCode)
        {
            var values = new List<CropGoldPerDayModel>();
            foreach (var segment in SplitByLineBreaks(CleanClone(cell)))
            {
                string text = TidyText(string.Join(" ", segment.Select(n => GetText(n)).Where(s => s.Length > 0)));
                if (text.Length == 0) continue;

                // La marca de la nota (<sup>1</sup> o "*") se separa del valor
                string note = string.Empty;
                var mark = FootnoteMarkRegex.Match(text);
                if (mark.Success && (text.EndsWith("*") || segment.Any(n => n.Name == "sup")))
                {
                    footnotes.TryGetValue(mark.Groups[1].Value, out var noteText);
                    note = noteText ?? string.Empty;
                    text = text.Substring(0, mark.Index).Trim();
                }

                values.Add(new CropGoldPerDayModel
                {
                    Value = Regex.Replace(text, @"\s+/", "/"),
                    GoldValue = ParseDecimal(text, languageCode),
                    Note = note
                });
            }
            return values;
        }

        // Notas al pie que siguen a la tabla: "<sup>1</sup> texto" o "*texto".
        private static Dictionary<string, string> ParseFootnotes(HtmlNode table)
        {
            var notes = new Dictionary<string, string>();
            var next = table.NextSibling;
            while (next != null && next.NodeType != HtmlNodeType.Element) next = next.NextSibling;
            if (next == null || next.Name != "dl") return notes;

            foreach (var entry in next.SelectNodes("./dd") ?? Enumerable.Empty<HtmlNode>())
            {
                var sup = entry.SelectSingleNode("./sup");
                string text = GetText(entry);
                if (sup != null)
                {
                    string mark = GetText(sup);
                    var clone = entry.CloneNode(true);
                    clone.SelectSingleNode("./sup")?.Remove();
                    notes[mark] = GetText(clone);
                }
                else if (text.StartsWith("*"))
                {
                    string mark = new string(text.TakeWhile(c => c == '*').ToArray());
                    notes[mark] = text.Substring(mark.Length).Trim();
                }
            }
            return notes;
        }

        // MARK: - Helpers

        // Trozos de un nodo separados por <br> (cada trozo es una lista de nodos hermanos).
        private static List<List<HtmlNode>> SplitByLineBreaks(HtmlNode node)
        {
            var segments = new List<List<HtmlNode>> { new List<HtmlNode>() };
            foreach (var child in node.ChildNodes)
            {
                if (child.Name == "br") segments.Add(new List<HtmlNode>());
                else segments.Last().Add(child);
            }
            return segments.Where(s => s.Count > 0).ToList();
        }

        // Calidad según el icono superpuesto (Silver_Quality_Icon, Gold_Quality_Icon...). Sin icono: Base.
        private static string GetQuality(HtmlNode cell)
        {
            string src = cell.SelectSingleNode(".//div[contains(@class,'foreimage')]//img")?.GetAttributeValue("src", "") ?? string.Empty;
            foreach (var quality in new[] { "Silver", "Gold", "Iridium" })
            {
                if (src.Contains($"/{quality}_Quality_Icon", StringComparison.OrdinalIgnoreCase) || src.Contains($"-{quality}_Quality_Icon", StringComparison.OrdinalIgnoreCase))
                    return quality;
            }
            return "Base";
        }

        private static string GetCellImage(HtmlNode cell)
            => ToFullSizeImageUrl((cell.SelectSingleNode(".//figure//img") ?? cell.SelectSingleNode(".//img"))?.GetAttributeValue("src", ""));

        // Texto de una celda de duración: las marcas de nota se muestran como "(1)" y, cuando un salto de línea
        // separa dos valores con nota, como " / ": "2 days (1) / 1 day (2)" (sin regar / regado).
        private static string GetDurationText(HtmlNode cell)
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

        // Primer número seguido de "day(s)"/"día(s)": "Total: 7 days" → 7, "1-2 días" → 1, "Up to the 21st" → null.
        private static int? ParseDays(string text)
        {
            var match = Regex.Match(text, @"(\d+)(?:\s*[-–]\s*\d+)?\s*(?:days?|días?|dias?)\b", RegexOptions.IgnoreCase);
            return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        }

        private static int? ParseInt(string text)
        {
            var match = Regex.Match(text, @"[−-]?\d+");
            if (!match.Success) return null;
            return int.Parse(match.Value.Replace('−', '-'), CultureInfo.InvariantCulture);
        }

        // "≈ 2.86g/d" → 2.86 (EN) / "−20,74o/d" → -20.74 (ES): en español la coma es el separador decimal.
        private static decimal? ParseDecimal(string text, string languageCode)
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
