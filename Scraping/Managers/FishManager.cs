using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiCellParser;
using static Scraping.Common.WikiPageParser;

namespace Scraping.Managers
{
    /// <summary>Páginas de peces, cebos y aparejos.</summary>
    public class FishManager : BaseManager
    {
        private const string FishPageName = "peces";

        private static readonly Regex RangeRegex = new Regex(@"(\d+)\s*[–—-]\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex PlainPriceRegex = new Regex(@"^\d[\d.,\s]*[go]?$", RegexOptions.Compiled);

        // Papel de cada columna de las tablas de peces y recetas, según su cabecera
        private enum Column
        {
            Image, Name, Description, Price, FisherPrice, AnglerPrice, Location, Time, Season, Weather, Size,
            Difficulty, Xp, TrapChance, UsedIn, Ingredients, Edibility, RecipeSource, Notes, Purchase, Crafting, Other
        }

        public FishManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveFish(string languageCode)
        {
            bool isSpanish = languageCode.ToUpper() == "ES";
            var keys = WikiKeys.GetKeys(languageCode);
            var skipped = new[] { keys["References"], keys["History"] };

            var fishDoc = await GetDocument(isSpanish ? "https://es.stardewvalleywiki.com/Peces" : "https://stardewvalleywiki.com/Fish");
            SaveDataToJson(ScrapeFishPage(ParsePage(fishDoc, skipped), keys), "Fish", languageCode, OutputPaths.Fish);

            var baitDoc = await GetDocument(isSpanish ? "https://es.stardewvalleywiki.com/Cebo" : "https://stardewvalleywiki.com/Bait");
            SaveDataToJson(ScrapeEquipmentPage(ParsePage(baitDoc, skipped)), "Bait", languageCode, OutputPaths.Fish);

            var tackleDoc = await GetDocument(isSpanish ? "https://es.stardewvalleywiki.com/Aparejos" : "https://stardewvalleywiki.com/Tackle");
            SaveDataToJson(ScrapeEquipmentPage(ParsePage(tackleDoc, skipped)), "Tackle", languageCode, OutputPaths.Fish);
        }

        // MARK: - Fish page

        private static FishPageModel ScrapeFishPage(WikiSectionNode root, Dictionary<string, string> keys)
        {
            var miniGame = TakeSection(root, keys["FishMiniGame"], "FishMiniGame", FishPageName);
            var types = TakeSection(root, keys["FishTypes"], "FishTypes", FishPageName);
            var recipes = TakeSection(root, keys["FishRecipes"], "FishRecipes", FishPageName);
            var sashimi = TakeSection(root, keys["FishSashimi"], "FishSashimi", FishPageName);

            return new FishPageModel
            {
                Title = root.Title,
                Description = RenderText(root.Blocks),
                Images = ToImages(root.Blocks),
                FishingMiniGame = ToContentSection(miniGame),
                CategoriesTitle = types?.Title ?? string.Empty,
                Categories = types?.Children.Select(ScrapeCategory).ToList() ?? new List<FishCategoryModel>(),
                Recipes = ScrapeRecipes(recipes),
                Sashimi = ToContentSection(sashimi),
                AdditionalSections = root.Children.Select(c => ToContentSection(c)!).ToList()
            };
        }

        private static FishCategoryModel ScrapeCategory(WikiSectionNode section)
        {
            var category = new FishCategoryModel { Title = section.Title };
            var table = section.Tables.FirstOrDefault(t => GetRoles(t).Contains(Column.Name));

            SplitAroundTable(section, table, out var before, out var after);
            category.Description = RenderText(before);
            category.Images = ToImages(section.Blocks);
            category.Notes = ToNotes(after);

            if (table != null)
            {
                category.Columns = GetColumnTitles(table);
                category.Fish = ParseFishTable(table);
            }
            category.Tables = section.Tables.Where(t => t != table).Select(ParseWikiTable).ToList();
            category.Sections = section.Children.Select(c => ToContentSection(c)!).ToList();
            return category;
        }

        private static List<FishModel> ParseFishTable(HtmlNode table)
        {
            var headers = GetHeaderCells(table);
            var roles = GetRoles(table);
            var trapLabels = GetSubHeaderLabels(table);
            var fishList = new List<FishModel>();

            foreach (var row in GetDataRows(table, roles))
            {
                var fish = new FishModel();
                int trapIndex = 0;
                for (int i = 0; i < row.Count; i++)
                {
                    var cell = row[i];
                    var role = i < roles.Count ? roles[i] : Column.Other;
                    switch (role)
                    {
                        case Column.Image:
                            fish.Image = GetCellImage(cell);
                            fish.Id = ImageStem(fish.Image);
                            break;
                        case Column.Name: fish.Name = GetText(cell); break;
                        case Column.Description: fish.Description = GetText(cell); break;
                        case Column.Price: fish.SellPrices = ParseQualityPrices(cell); break;
                        case Column.FisherPrice: fish.FisherSellPrices = ParseQualityPrices(cell); break;
                        case Column.AnglerPrice: fish.AnglerSellPrices = ParseQualityPrices(cell); break;
                        case Column.Location: fish.Location = GetCellText(cell); break;
                        case Column.Time: fish.Time = GetCellText(cell); break;
                        case Column.Season:
                            fish.Seasons = ParseUsedIn(cell);
                            fish.SeasonsText = GetCellText(cell);
                            break;
                        case Column.Weather:
                            fish.Weather = ParseUsedIn(cell);
                            fish.WeatherText = GetCellText(cell);
                            break;
                        case Column.Size:
                            fish.Size = GetText(cell);
                            var range = RangeRegex.Match(fish.Size);
                            if (range.Success)
                            {
                                fish.SizeMinValue = int.Parse(range.Groups[1].Value);
                                fish.SizeMaxValue = int.Parse(range.Groups[2].Value);
                            }
                            break;
                        case Column.Difficulty:
                            fish.DifficultyAndBehavior = GetText(cell);
                            var difficulty = Regex.Match(fish.DifficultyAndBehavior, @"^(\d+)\s*(.*)$");
                            if (difficulty.Success)
                            {
                                fish.DifficultyValue = int.Parse(difficulty.Groups[1].Value);
                                fish.Behavior = difficulty.Groups[2].Value.Trim();
                            }
                            break;
                        case Column.Xp:
                            fish.BaseXp = GetText(cell);
                            fish.BaseXpValue = ParseInt(fish.BaseXp);
                            break;
                        case Column.TrapChance:
                            fish.TrapChances.Add(new FishTrapChanceModel
                            {
                                Label = trapIndex < trapLabels.Count ? trapLabels[trapIndex] : string.Empty,
                                Chance = GetText(cell)
                            });
                            trapIndex++;
                            break;
                        case Column.UsedIn: fish.UsedIn = ParseUsedIn(cell); break;
                        default:
                            AddOtherColumn(fish.OtherColumns, headers, i, cell);
                            break;
                    }
                }
                fishList.Add(fish);
            }
            return fishList;
        }

        private static FishRecipesModel? ScrapeRecipes(WikiSectionNode? section)
        {
            if (section == null) return null;
            var model = new FishRecipesModel { Title = section.Title };
            var table = section.Tables.FirstOrDefault(t => GetRoles(t).Contains(Column.Name));

            SplitAroundTable(section, table, out var before, out var after);
            model.Description = RenderText(before);
            model.Notes = ToNotes(after);

            if (table != null)
            {
                var headers = GetHeaderCells(table);
                var roles = GetRoles(table);
                model.Columns = GetColumnTitles(table);
                foreach (var row in GetDataRows(table, roles))
                {
                    var recipe = new FishRecipeModel();
                    for (int i = 0; i < row.Count; i++)
                    {
                        var cell = row[i];
                        switch (i < roles.Count ? roles[i] : Column.Other)
                        {
                            case Column.Image:
                                recipe.Image = GetCellImage(cell);
                                recipe.Id = ImageStem(recipe.Image);
                                break;
                            case Column.Name: recipe.Name = GetText(cell); break;
                            case Column.Description: recipe.Description = GetText(cell); break;
                            case Column.Ingredients: recipe.Ingredients = ParseUsedIn(cell); break;
                            case Column.Edibility:
                                recipe.Edibility = ParseEdibilityValues(cell);
                                if (recipe.Edibility.Count == 0) recipe.EdibilityText = GetCellText(cell);
                                break;
                            case Column.RecipeSource: recipe.RecipeSources = ParseUsedIn(WithHeartsAsText(cell)); break;
                            case Column.Price: recipe.SellPrices = ParseQualityPrices(cell); break;
                            default: AddOtherColumn(recipe.OtherColumns, headers, i, cell); break;
                        }
                    }
                    model.Recipes.Add(recipe);
                }
            }
            model.Tables = section.Tables.Where(t => t != table).Select(ParseWikiTable).ToList();
            model.Sections = section.Children.Select(c => ToContentSection(c)!).ToList();
            return model;
        }

        // Energía y salud: subtabla por calidad o dos valores sueltos con su icono ("100" / "45").
        private static List<WikiEdibilityModel> ParseEdibilityValues(HtmlNode cell)
        {
            if (cell.SelectSingleNode(".//table") != null) return ParseEdibility(cell);

            var values = SplitByLineBreaks(CleanClone(cell))
                .Select(line => TidyText(string.Join(" ", line.Select(n => GetText(n)))))
                .Where(t => t.Length > 0)
                .ToList();
            if (values.Count == 0 || ParseInt(values[0]) == null) return new List<WikiEdibilityModel>();
            return new List<WikiEdibilityModel>
            {
                new WikiEdibilityModel { Quality = "Base", Energy = ParseInt(values[0]), Health = values.Count > 1 ? ParseInt(values[1]) : null }
            };
        }

        // Los corazones de amistad son iconos ("Mail - 3+ ♥"): se cambian por "♥" para que no se pierdan del texto.
        private static HtmlNode WithHeartsAsText(HtmlNode cell)
        {
            var clone = cell.CloneNode(true);
            foreach (var img in clone.Descendants("img").Where(i => i.GetAttributeValue("src", "").Contains("HeartIcon")).ToList())
                img.ParentNode.ReplaceChild(clone.OwnerDocument.CreateTextNode("♥"), img);
            return clone;
        }

        // MARK: - Bait & Tackle pages

        // La tabla de objetos puede estar en una sección (EN) o en la introducción (aparejos en ES): se busca
        // por sus cabeceras en toda la página y el resto queda como secciones genéricas.
        private static FishingEquipmentPageModel ScrapeEquipmentPage(WikiSectionNode root)
        {
            var page = new FishingEquipmentPageModel
            {
                Title = root.Title,
                Images = ToImages(root.Blocks)
            };

            HtmlNode? table = null;
            WikiSectionNode? owner = null;
            foreach (var section in Flatten(root))
            {
                table = section.Tables.FirstOrDefault(t => GetRoles(t).Contains(Column.Notes) && GetRoles(t).Contains(Column.Name));
                if (table != null) { owner = section; break; }
            }

            if (table != null && owner != null)
            {
                page.Columns = GetColumnTitles(table);
                page.Items = ParseEquipmentTable(table);
                owner.Tables.Remove(table);
            }

            page.Description = RenderText(root.Blocks);
            page.Sections = root.Children.Select(c => ToContentSection(c)!).ToList();
            return page;
        }

        private static List<FishingEquipmentItemModel> ParseEquipmentTable(HtmlNode table)
        {
            var headers = GetHeaderCells(table);
            var roles = GetRoles(table);
            var items = new List<FishingEquipmentItemModel>();

            foreach (var row in GetDataRows(table, roles))
            {
                var item = new FishingEquipmentItemModel();
                for (int i = 0; i < row.Count; i++)
                {
                    var cell = row[i];
                    switch (i < roles.Count ? roles[i] : Column.Other)
                    {
                        case Column.Image:
                            item.Image = GetCellImage(cell);
                            item.Id = ImageStem(item.Image);
                            break;
                        case Column.Name: item.Name = GetText(cell); break;
                        case Column.Description: item.Description = GetText(cell); break;
                        case Column.Notes: item.Notes = GetCellText(cell); break;
                        case Column.Purchase:
                        case Column.Price:
                            item.Purchase = GetText(cell);
                            item.PurchaseValue = PlainPriceRegex.IsMatch(item.Purchase) ? ParsePrice(item.Purchase) : null;
                            item.PurchaseCurrencyImage = ToFullSizeImageUrl(cell.Descendants("img").FirstOrDefault(img => !IsGoldIcon(img))?.GetAttributeValue("src", ""));
                            break;
                        case Column.Crafting:
                            item.Crafting = ParseUsedIn(cell).Where(c => c.Image.Length > 0).ToList();
                            item.CraftingText = GetCellText(cell);
                            break;
                        default: AddOtherColumn(item.OtherColumns, headers, i, cell); break;
                    }
                }
                items.Add(item);
            }
            return items;
        }

        // MARK: - Columns

        private static List<Column> GetRoles(HtmlNode table)
            => GetHeaderCells(table).Select((h, i) => GetColumnRole(h, i)).ToList();

        private static Column GetColumnRole(HtmlNode header, int index)
        {
            string text = NormalizeHeader(GetText(header));
            if (index == 0 && (text.StartsWith("image") || text.StartsWith("imagen"))) return Column.Image;
            if (text is "name" or "nombre") return Column.Name;
            if (text.StartsWith("descrip")) return Column.Description;
            if (text.Contains("fisher") || text.Contains("pescador")) return Column.FisherPrice;
            if (text.Contains("angler") || text.Contains("pesquero")) return Column.AnglerPrice;
            if (text.Contains("chance") || text.Contains("posibilidad")) return Column.TrapChance;
            if (text.Contains("recipe") || text.Contains("receta")) return Column.RecipeSource;
            if (text.Contains("price") || text.Contains("precio")) return Column.Price;
            if (text.StartsWith("location") || text.StartsWith("localizacion") || text.StartsWith("lugar")) return Column.Location;
            // En ES "Tiempo" es el clima (la hora es "Hora del día" u "Horario")
            if (text.Contains("weather") || text.Contains("clima") || text == "tiempo") return Column.Weather;
            if (text == "time" || text.StartsWith("hora")) return Column.Time;
            if (text.StartsWith("season") || text.StartsWith("estacion")) return Column.Season;
            if (text.StartsWith("size") || text.StartsWith("tamano")) return Column.Size;
            if (text.StartsWith("difficulty") || text.StartsWith("dificultad")) return Column.Difficulty;
            if (text.Contains("xp")) return Column.Xp;
            if (text.StartsWith("used in") || text.StartsWith("se usa") || text.StartsWith("usado")) return Column.UsedIn;
            if (text.StartsWith("ingredient")) return Column.Ingredients;
            if (text.Contains("energ") || text.Contains("health") || text.Contains("salud")) return Column.Edibility;
            if (text.StartsWith("note") || text.StartsWith("nota")) return Column.Notes;
            if (text.StartsWith("purchase") || text.StartsWith("compra")) return Column.Purchase;
            if (text.StartsWith("crafting") || text.StartsWith("fabricacion")) return Column.Crafting;
            return Column.Other;
        }

        private static List<string> GetColumnTitles(HtmlNode table)
            => GetHeaderCells(table).Distinct().Select(h => GetText(h)).ToList();

        // Segunda fila de cabecera (solo <th>): etiquetas de las columnas agrupadas ("Non-Mariner", "Mariner").
        private static List<string> GetSubHeaderLabels(HtmlNode table)
        {
            var rows = table.SelectNodes("./tr | ./tbody/tr")?.ToList() ?? new List<HtmlNode>();
            if (rows.Count < 2) return new List<string>();
            var cells = rows[1].ChildNodes.Where(c => c.Name is "th" or "td").ToList();
            if (cells.Count == 0 || cells.Any(c => c.Name != "th")) return new List<string>();
            return cells.Select(c => GetText(c)).ToList();
        }

        // Filas con nombre. Las celdas vacías que sobran al final (errores de marcado de la wiki) se descartan.
        private static IEnumerable<List<HtmlNode>> GetDataRows(HtmlNode table, List<Column> roles)
        {
            int nameColumn = roles.IndexOf(Column.Name);
            foreach (var row in GetTableRows(table))
            {
                if (nameColumn < 0 || row.Count <= nameColumn || GetText(row[nameColumn]).Length == 0) continue;
                var cells = row.ToList();
                while (cells.Count > roles.Count && GetText(cells.Last()).Length == 0 && !cells.Last().Descendants("img").Any())
                    cells.RemoveAt(cells.Count - 1);
                yield return cells;
            }
        }

        private static void AddOtherColumn(List<WikiExtraColumnModel> columns, List<HtmlNode> headers, int index, HtmlNode cell)
        {
            columns.Add(new WikiExtraColumnModel
            {
                Header = index < headers.Count ? GetText(headers[index]) : string.Empty,
                Text = GetCellText(cell),
                Items = ParseUsedIn(cell)
            });
        }

        // MARK: - Helpers

        private static void SplitAroundTable(WikiSectionNode section, HtmlNode? table, out List<WikiBlock> before, out List<WikiBlock> after)
        {
            int index = table == null ? -1 : section.Tables.IndexOf(table);
            before = section.Blocks.Where(b => index < 0 || b.TablesBefore <= index).ToList();
            after = section.Blocks.Where(b => index >= 0 && b.TablesBefore > index).ToList();
        }

        private static List<string> ToNotes(List<WikiBlock> blocks)
            => blocks.Where(b => b.Kind != WikiBlockKind.Image)
                .SelectMany(b => b.Kind == WikiBlockKind.List ? b.Items : new List<string> { b.Text })
                .Where(t => t.Length > 0)
                .ToList();

        private static string ImageStem(string url)
            => Path.GetFileNameWithoutExtension(url.Split('/').Last());
    }
}
