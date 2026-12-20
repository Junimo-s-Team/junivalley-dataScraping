using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiCellParser;
using static Scraping.Common.WikiPageParser;

namespace Scraping.Managers
{
    public class FruitTreesManager : BaseManager
    {
        private const string PageName = "árboles frutales";

        // Secciones de temporada con su clave independiente del idioma, en el orden de la página
        private static readonly string[] SeasonKeys = { "Spring", "Summer", "Fall" };

        // Separador de un rango de precios: "1,500–2,500g" / "1.500 – 2.500o"
        private static readonly Regex RangeSeparatorRegex = new Regex(@"\s*[–-]\s*", RegexOptions.Compiled);

        public FruitTreesManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveFruitTrees(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/%C3%81rboles_Frutales" : "https://stardewvalleywiki.com/Fruit_Trees";
            HtmlDocument doc = await GetDocument(url);
            var keys = WikiKeys.GetKeys(languageCode);

            var root = ParsePage(doc, new[] { keys["References"], keys["History"] });

            var qualityAndPrice = TakeSection(root, keys["FruitTreesQualityPrice"], "FruitTreesQualityPrice", PageName);
            var seasons = SeasonKeys
                .Select(key => (Key: key, Section: TakeSection(root, keys["FruitTrees" + key], "FruitTrees" + key, PageName)))
                .Where(s => s.Section != null)
                .Select(s => ScrapeSeason(s.Key, s.Section!))
                .ToList();
            var weather = TakeSection(root, keys["FruitTreesWeather"], "FruitTreesWeather", PageName);
            // "Tips" solo existe en la wiki inglesa: si falta no es un error
            var tips = HasSection(root, keys["FruitTreesTips"]) ? TakeSection(root, keys["FruitTreesTips"], "FruitTreesTips", PageName) : null;
            var bugs = TakeSection(root, keys["FruitTreesBugs"], "FruitTreesBugs", PageName);

            var page = new FruitTreesPageModel
            {
                Title = root.Title,
                Description = RenderText(root.Blocks),
                Images = ToImages(root.Blocks),
                FruitQualityAndPrice = ToContentSection(qualityAndPrice),
                Seasons = seasons,
                Weather = ToContentSection(weather),
                Tips = ToContentSection(tips),
                Bugs = ToContentSection(bugs),
                AdditionalSections = root.Children.Select(c => ToContentSection(c)!).ToList()
            };

            SaveDataToJson(page, "FruitTrees", languageCode, OutputPaths.FruitTrees);
        }

        private static bool HasSection(WikiSectionNode root, string id)
            => Flatten(root).Any(s => NormalizeAnchor(s.Id) == NormalizeAnchor(id));

        private static FruitTreeSeasonModel ScrapeSeason(string key, WikiSectionNode section)
        {
            return new FruitTreeSeasonModel
            {
                Key = key,
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Trees = section.Children.Select(ScrapeTree).ToList()
            };
        }

        // MARK: - Tree

        // Cada árbol tiene dos tablas: la de crecimiento (fases, total y estación) y la de datos
        // (brote y sus precios, fruta, precio de venta, energía/salud y usos).
        private static FruitTreeModel ScrapeTree(WikiSectionNode section)
        {
            var tree = new FruitTreeModel { Name = section.Title };

            var stageTable = section.Tables.FirstOrDefault(IsStageTable);
            var infoTable = section.Tables.FirstOrDefault(t => t != stageTable && t.SelectSingleNode(".//td//table") != null);
            int lastTableIndex = section.Tables.Count == 0 ? int.MaxValue : new[] { stageTable, infoTable }
                .Where(t => t != null).Select(t => section.Tables.IndexOf(t!)).DefaultIfEmpty(-1).Max();

            // Lo que va antes de las tablas es la descripción; lo que va detrás, notas.
            var before = section.Blocks.Where(b => b.TablesBefore == 0).ToList();
            var after = section.Blocks.Where(b => b.TablesBefore > lastTableIndex).ToList();
            tree.Description = RenderText(before);
            tree.Images = ToImages(section.Blocks);
            tree.Notes = after.Where(b => b.Kind != WikiBlockKind.Image && b.Kind != WikiBlockKind.List).Select(b => b.Text)
                .Concat(after.Where(b => b.Kind == WikiBlockKind.List).SelectMany(b => b.Items))
                .ToList();

            if (stageTable != null) ParseStageTable(stageTable, tree);
            if (infoTable != null) ParseInfoTable(infoTable, tree);

            tree.Tables = section.Tables.Where(t => t != stageTable && t != infoTable).Select(ParseWikiTable).ToList();
            tree.Sections = section.Children.Select(c => ToContentSection(c)!).ToList();
            return tree;
        }

        // La tabla de crecimiento tiene en su primera fila de datos las imágenes de cada fase.
        private static bool IsStageTable(HtmlNode table)
        {
            var rows = GetTableRows(table);
            return rows.Count >= 2 && rows[0].Count > 0 && rows[0].All(IsImageOnlyCell);
        }

        /// <summary>
        /// Cabecera: Fase 1..4 | Fase 5 (árbol maduro) | Cosecha.
        /// Filas: imágenes de cada columna; días de cada fase | Total | estación de la cosecha.
        /// </summary>
        private static void ParseStageTable(HtmlNode table, FruitTreeModel tree)
        {
            var rows = GetTableRows(table);
            var images = rows[0];
            var durations = rows[1];
            var headers = GetHeaderCells(table);

            int harvestColumn = images.Count - 1;
            int matureColumn = harvestColumn - 1;

            for (int i = 0; i < matureColumn; i++)
            {
                string days = i < durations.Count ? GetDurationText(durations[i]) : string.Empty;
                tree.Stages.Add(new WikiGrowthStageModel
                {
                    Image = GetCellImage(images[i]),
                    Days = days,
                    DaysValue = ParseDays(days)
                });
            }

            if (matureColumn >= 0)
            {
                tree.MatureTitle = matureColumn < headers.Count ? GetText(headers[matureColumn]) : string.Empty;
                tree.MatureImage = GetCellImage(images[matureColumn]);
                if (matureColumn < durations.Count)
                {
                    tree.TotalDays = GetDurationText(durations[matureColumn]);
                    tree.TotalDaysValue = ParseDays(tree.TotalDays);
                }
            }

            tree.HarvestImage = GetCellImage(images[harvestColumn]);
            if (harvestColumn < durations.Count)
            {
                var season = durations[harvestColumn];
                tree.HarvestSeason = new WikiItemModel
                {
                    Name = GetText(season),
                    Image = ToFullSizeImageUrl(season.SelectSingleNode(".//img")?.GetAttributeValue("src", ""))
                };
            }
        }

        /// <summary>
        /// Columnas: Brote | una columna de precio por tienda (Pierre, Carro ambulante, Comerciante isleño) |
        /// Fruta | Precio de venta por calidad | Energía/Salud por calidad | Usos de la fruta.
        /// </summary>
        private static void ParseInfoTable(HtmlNode table, FruitTreeModel tree)
        {
            var row = GetTableRows(table).FirstOrDefault();
            if (row == null || row.Count < 5) return;
            var headers = GetHeaderCells(table);

            int fruitColumn = row.Count - 4;

            var saplingCell = row[0];
            tree.Sapling = new FruitTreeSaplingModel
            {
                Name = GetText(saplingCell),
                Image = GetCellImage(saplingCell)
            };
            tree.Id = Path.GetFileNameWithoutExtension(tree.Sapling.Image.Split('/').Last());

            for (int i = 1; i < fruitColumn; i++)
                tree.Sapling.Sources.Add(ParseSaplingSource(i < headers.Count ? headers[i] : null, row[i]));

            var fruitCell = row[fruitColumn];
            tree.Fruit = new WikiItemModel
            {
                Name = GetText(fruitCell),
                Image = ToFullSizeImageUrl(fruitCell.SelectSingleNode(".//img")?.GetAttributeValue("src", ""))
            };
            tree.SellPrices = ParseQualityPrices(row[fruitColumn + 1]);
            tree.Edibility = ParseEdibility(row[fruitColumn + 2]);
            tree.UsedIn = ParseUsedIn(row[fruitColumn + 3]);
        }

        // La tienda sale de la cabecera ("Pierre's Price" → enlace "Pierre's"); el precio, de la celda.
        private static FruitTreeSaplingSourceModel ParseSaplingSource(HtmlNode? header, HtmlNode cell)
        {
            var link = header?.SelectSingleNode(".//a[not(contains(@class,'mw-file-description'))]");
            string price = GetText(cell);
            bool paidInGold = cell.Descendants("img").Any(IsGoldIcon);
            var itemIcon = cell.Descendants("img").FirstOrDefault(i => !IsGoldIcon(i));

            var source = new FruitTreeSaplingSourceModel
            {
                Name = link != null ? GetText(link) : GetText(header),
                Image = ToFullSizeImageUrl(header?.SelectSingleNode(".//img")?.GetAttributeValue("src", "")),
                Price = price,
                PriceImage = ToFullSizeImageUrl(itemIcon?.GetAttributeValue("src", ""))
            };

            if (paidInGold && price.Length > 0)
            {
                var parts = RangeSeparatorRegex.Split(price);
                source.PriceValue = ParsePrice(parts[0]);
                if (parts.Length > 1) source.PriceMaxValue = ParsePrice(parts[1]);
            }
            return source;
        }

        // Celdas de la cabecera de la tabla (primera fila, todas <th>), expandiendo colspan.
        private static List<HtmlNode> GetHeaderCells(HtmlNode table)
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
    }
}
