using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiCellParser;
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
                Basics = ToContentSection(basics),
                Seasons = seasons,
                ArtisanGoods = ToContentSection(artisanGoods),
                Achievements = ToContentSection(achievements),
                Notes = ToContentSection(notes),
                ExternalLinks = ToContentSection(externalLinks),
                AdditionalSections = root.Children.Select(c => ToContentSection(c)!).ToList()
            };

            SaveDataToJson(cropsPage, "Crops", languageCode, OutputPaths.Crops);
        }

        // MARK: - Sections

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
            crop.Sections = section.Children.Select(c => ToContentSection(c)!).ToList();
            return crop;
        }

        // La tabla del cultivo tiene en su primera fila de datos las imágenes de cada fase.
        private static bool IsCropTable(HtmlNode table)
        {
            var rows = GetTableRows(table);
            return rows.Count >= 2 && rows[0].Skip(1).Any(IsImageOnlyCell);
        }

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
                crop.Stages.Add(new WikiGrowthStageModel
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
                crop.SellPrices = ParseQualityPrices(images[sellColumn]);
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
    }
}
