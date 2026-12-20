using HtmlAgilityPack;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static Scraping.Common.WikiCellParser;
using static Scraping.Common.WikiPageParser;

namespace Scraping.Managers
{
    public class ArtisanGoodsManager : BaseManager
    {
        private const string PageName = "productos artesanales";

        // Precio fijo: "1,065g", "10 400o". Lo demás ("2 × Base Fruit Price + 50") es una fórmula.
        private static readonly Regex PlainPriceRegex = new Regex(@"^[\d][\d.,\s]*[go]$", RegexOptions.Compiled);
        private static readonly Regex PlainNumberRegex = new Regex(@"^[−-]?\d+$", RegexOptions.Compiled);

        // Papel de cada columna de la tabla de productos, según su cabecera
        private enum Column { Image, Name, Description, Ingredients, Time, Availability, SellPrice, Edibility, AgedPrice, Other }

        public ArtisanGoodsManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveArtisanGoods(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Productos_artesanales" : "https://stardewvalleywiki.com/Artisan_Goods";
            HtmlDocument doc = await GetDocument(url);
            var keys = WikiKeys.GetKeys(languageCode);

            var root = ParsePage(doc, new[] { keys["References"], keys["History"] });

            var processingTime = TakeSection(root, keys["ArtisanProcessingTime"], "ArtisanProcessingTime", PageName);
            var production = TakeSection(root, keys["ArtisanProductionMachines"], "ArtisanProductionMachines", PageName);
            var processing = TakeSection(root, keys["ArtisanProcessingMachines"], "ArtisanProcessingMachines", PageName);

            var page = new ArtisanGoodsPageModel
            {
                Title = root.Title,
                Description = RenderText(root.Blocks),
                ProcessingTime = ToContentSection(processingTime),
                ProductionMachines = ToMachineGroup(production),
                ProcessingMachines = ToMachineGroup(processing),
                AdditionalSections = root.Children.Select(c => ToContentSection(c)!).ToList()
            };

            SaveDataToJson(page, "ArtisanGoods", languageCode, OutputPaths.ArtisanGoods);
        }

        private static ArtisanMachineGroupModel? ToMachineGroup(WikiSectionNode? section)
        {
            if (section == null) return null;
            return new ArtisanMachineGroupModel
            {
                Title = section.Title,
                Description = RenderText(section.Blocks),
                Machines = section.Children.Select(ScrapeMachine).ToList()
            };
        }

        // MARK: - Machine

        // Cada máquina tiene dos tablas: su ficha (una fila: imagen, nombre, descripción, materiales, receta)
        // y la de los productos que fabrica.
        private static ArtisanMachineModel ScrapeMachine(WikiSectionNode section)
        {
            var machine = new ArtisanMachineModel { Name = section.Title };

            var infoTable = section.Tables.FirstOrDefault(t => GetTableRows(t).Count == 1);
            var productsTable = section.Tables.FirstOrDefault(t => t != infoTable);
            int lastTableIndex = new[] { infoTable, productsTable }.Where(t => t != null)
                .Select(t => section.Tables.IndexOf(t!)).DefaultIfEmpty(-1).Max();

            var before = section.Blocks.Where(b => b.TablesBefore == 0).ToList();
            var after = section.Blocks.Where(b => b.TablesBefore > lastTableIndex).ToList();
            machine.Description = RenderText(before);
            machine.Images = ToImages(section.Blocks);
            machine.Notes = after.Where(b => b.Kind != WikiBlockKind.Image && b.Kind != WikiBlockKind.List).Select(b => b.Text)
                .Concat(after.Where(b => b.Kind == WikiBlockKind.List).SelectMany(b => b.Items))
                .Where(t => t.Length > 0)
                .ToList();

            if (infoTable != null)
            {
                machine.Machine = ParseMachineInfo(infoTable);
                machine.Id = Path.GetFileNameWithoutExtension(machine.Machine.Image.Split('/').Last());
            }
            if (productsTable != null)
            {
                machine.ProductColumns = GetHeaderCells(productsTable).Distinct().Select(h => GetText(h)).ToList();
                machine.Products = ParseProducts(productsTable);
            }

            machine.Tables = section.Tables.Where(t => t != infoTable && t != productsTable).Select(ParseWikiTable).ToList();
            machine.Sections = section.Children.Select(c => ToContentSection(c)!).ToList();
            return machine;
        }

        // Columnas: Imagen | Nombre | Descripción | Materiales | Origen de la receta.
        private static ArtisanMachineInfoModel ParseMachineInfo(HtmlNode table)
        {
            var row = GetTableRows(table)[0];
            var info = new ArtisanMachineInfoModel();
            if (row.Count > 0) info.Image = GetCellImage(row[0]);
            if (row.Count > 1) info.Name = GetText(row[1]);
            if (row.Count > 2) info.Description = GetText(row[2]);
            if (row.Count > 3)
            {
                info.Ingredients = ParseUsedIn(row[3]);
                info.IngredientsText = CellText(row[3]);
            }
            if (row.Count > 4)
            {
                var source = row[4];
                info.RecipeSource = new WikiItemModel
                {
                    Name = GetText(source),
                    Image = ToFullSizeImageUrl(source.Descendants("img").FirstOrDefault(i => !IsGoldIcon(i))?.GetAttributeValue("src", ""))
                };
            }
            return info;
        }

        // MARK: - Products

        private static List<ArtisanProductModel> ParseProducts(HtmlNode table)
        {
            var headers = GetHeaderCells(table);
            var roles = headers.Select((h, i) => GetColumnRole(h, i)).ToList();
            var rows = GetTableRows(table);
            int nameColumn = roles.IndexOf(Column.Name);
            if (nameColumn < 0) return new List<ArtisanProductModel>();

            // Filas consecutivas que comparten la celda del nombre (rowspan) son el mismo producto
            var groups = new List<List<List<HtmlNode>>>();
            foreach (var row in rows.Where(r => r.Count > nameColumn))
            {
                if (groups.Count > 0 && groups.Last()[0][nameColumn] == row[nameColumn]) groups.Last().Add(row);
                else groups.Add(new List<List<HtmlNode>> { row });
            }

            return groups.Select(g => ParseProduct(g, headers, roles)).ToList();
        }

        private static ArtisanProductModel ParseProduct(List<List<HtmlNode>> rows, List<HtmlNode> headers, List<Column> roles)
        {
            var product = new ArtisanProductModel();
            var first = rows[0];
            int columns = Math.Min(first.Count, roles.Count);

            // Una columna "varía" si alguna fila del producto tiene otra celda en ella
            bool Varies(int column) => rows.Any(r => column >= r.Count || r[column] != first[column]);

            for (int i = 0; i < columns; i++)
            {
                // Dos columnas seguidas bajo la misma cabecera de precio (colmena): la primera es el tipo
                bool isVariantName = roles[i] == Column.SellPrice && i + 1 < columns && headers[i + 1] == headers[i];
                if (Varies(i) || isVariantName) continue;

                var cell = first[i];
                switch (roles[i])
                {
                    case Column.Image:
                        product.Image = GetCellImage(cell);
                        product.Id = Path.GetFileNameWithoutExtension(product.Image.Split('/').Last());
                        break;
                    case Column.Name:
                        product.Name = GetText(cell);
                        break;
                    case Column.Description:
                        product.Description = GetText(cell);
                        break;
                    case Column.Ingredients:
                        product.Ingredients = ParseIngredients(cell);
                        product.IngredientsText = CellText(cell);
                        break;
                    case Column.Time:
                        product.ProcessingTime = GetText(cell);
                        break;
                    case Column.Availability:
                        product.Availability = GetText(cell);
                        break;
                    case Column.SellPrice:
                        ParseSellPrice(cell, product);
                        break;
                    case Column.Edibility:
                        ParseEdibilityCell(cell, product);
                        break;
                    case Column.AgedPrice:
                        product.AgedPrices.Add(ParseAgedPrice(cell));
                        break;
                    default:
                        product.OtherColumns.Add(new ArtisanExtraColumnModel { Header = GetText(headers[i]), Text = CellText(cell), Items = ParseUsedIn(cell) });
                        break;
                }
            }

            // Variantes: una por fila, con solo las columnas que cambian
            var varying = Enumerable.Range(0, columns).Where(i => Varies(i) || (roles[i] == Column.SellPrice && i + 1 < columns && headers[i + 1] == headers[i])).ToList();
            if (rows.Count > 1 || varying.Any(i => roles[i] == Column.SellPrice))
            {
                foreach (var row in rows)
                {
                    var variant = new ArtisanProductVariantModel();
                    foreach (int i in varying.Where(i => i < row.Count))
                    {
                        var cell = row[i];
                        bool isVariantName = roles[i] == Column.SellPrice && i + 1 < columns && headers[i + 1] == headers[i];
                        if (isVariantName)
                        {
                            variant.Name = GetText(cell);
                            variant.Image = GetIcon(cell);
                            continue;
                        }
                        switch (roles[i])
                        {
                            case Column.Availability:
                                variant.Availability = GetText(cell);
                                variant.AvailabilityImage = GetIcon(cell);
                                break;
                            case Column.Ingredients:
                                variant.Ingredients = ParseIngredients(cell);
                                variant.IngredientsText = CellText(cell);
                                break;
                            case Column.Time:
                                variant.ProcessingTime = GetText(cell);
                                break;
                            case Column.SellPrice:
                                variant.Price = GetText(cell);
                                variant.PriceValue = ParsePlainPrice(variant.Price);
                                break;
                            default:
                                // Cualquier otra columna que cambie se guarda en el producto como columna extra
                                product.OtherColumns.Add(new ArtisanExtraColumnModel { Header = GetText(headers[i]), Text = CellText(cell), Items = ParseUsedIn(cell) });
                                break;
                        }
                    }
                    product.Variants.Add(variant);
                }
            }

            return product;
        }

        private static Column GetColumnRole(HtmlNode header, int index)
        {
            string text = Normalize(GetText(header));
            if (index == 0 && (text.StartsWith("image") || text.StartsWith("imagen"))) return Column.Image;
            if (text is "name" or "nombre") return Column.Name;
            if (text.StartsWith("descrip")) return Column.Description;
            if (text.StartsWith("ingredient")) return Column.Ingredients;
            if (text.Contains("time") || text.Contains("tiempo")) return Column.Time;
            if (text.StartsWith("availab") || text.StartsWith("disponib")) return Column.Availability;
            if (text.Contains("quality") || text.Contains("star") || text.Contains("calidad")) return Column.AgedPrice;
            if (text.Contains("price") || text.Contains("precio")) return Column.SellPrice;
            if (text.Contains("energ") || text.Contains("health") || text.Contains("salud") || text.Contains("recupera")
                || text.Contains("restaura") || text.Contains("curativo") || text.Contains("efecto")) return Column.Edibility;
            return Column.Other;
        }

        // Minúsculas y sin tildes, para comparar cabeceras de los dos idiomas
        private static string Normalize(string text)
        {
            var builder = new StringBuilder();
            foreach (char c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
            }
            return builder.ToString().Trim();
        }

        // MARK: - Cells

        // Ingredientes con icono, uno por línea ("Hops (1)"); los conectores sin icono ("or", "One of:") quedan en el texto.
        private static List<WikiItemModel> ParseIngredients(HtmlNode cell)
            => ParseUsedIn(cell).Where(i => i.Image.Length > 0).ToList();

        // Precio por calidad (subtabla), un precio fijo, o una fórmula.
        private static void ParseSellPrice(HtmlNode cell, ArtisanProductModel product)
        {
            if (cell.SelectSingleNode(".//table") != null)
            {
                product.SellPrices = ParseQualityPrices(cell);
                return;
            }

            string text = GetText(cell);
            int? value = ParsePlainPrice(text);
            if (value == null)
            {
                product.SellPriceText = text;
                return;
            }
            product.SellPrices.Add(new WikiQualityPriceModel { Quality = "Base", Image = product.Image, Price = text, PriceValue = value });
        }

        // Energía/salud por calidad (subtabla), o valores sueltos con su icono (energía, salud, veneno),
        // o texto ("Inedible", fórmulas). Los demás iconos son efectos ("Speed (+1)").
        private static void ParseEdibilityCell(HtmlNode cell, ArtisanProductModel product)
        {
            if (cell.SelectSingleNode(".//table") != null)
            {
                product.Edibility = ParseEdibility(cell);
                return;
            }

            var edibility = new WikiEdibilityModel { Quality = "Base" };
            bool hasValues = false, isFormula = false;
            foreach (var span in CleanClone(cell).ChildNodes.Where(n => n.Name == "span" && n.Descendants("img").Any()))
            {
                string icon = Path.GetFileNameWithoutExtension(span.Descendants("img").First().GetAttributeValue("src", ""));
                string value = GetText(span);
                if (icon.EndsWith("Energy") && !icon.Contains("Max_Energy") || icon.EndsWith("Poison") || icon.Contains("Health"))
                {
                    if (!PlainNumberRegex.IsMatch(value)) { isFormula = true; continue; }
                    hasValues = true;
                    if (icon.Contains("Health")) edibility.Health = ParseInt(value);
                    else edibility.Energy = ParseInt(value);
                }
                else
                {
                    product.Buffs.Add(new WikiItemModel { Name = value, Image = GetIcon(span) });
                }
            }

            if (hasValues && !isFormula) product.Edibility.Add(edibility);
            else product.EdibilityText = SpanLinesText(cell);
        }

        // Tonel: subtabla con el icono de calidad y el precio, y debajo "Aged: N Days" / "Total: N Days".
        private static ArtisanAgedPriceModel ParseAgedPrice(HtmlNode cell)
        {
            var price = ParseQualityPrices(cell).FirstOrDefault();
            var aged = new ArtisanAgedPriceModel
            {
                Quality = price?.Quality ?? "Base",
                Image = price?.Image ?? string.Empty,
                Price = price?.Price ?? string.Empty,
                PriceValue = price != null ? ParsePlainPrice(price.Price) : null
            };

            var clone = CleanClone(cell);
            clone.SelectSingleNode(".//table")?.Remove();
            var lines = CellText(clone).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            foreach (var line in lines)
            {
                if (line.StartsWith("Total", StringComparison.OrdinalIgnoreCase))
                {
                    aged.Total = line;
                    aged.TotalDaysValue = ParseDays(line);
                }
                else if (aged.Aged.Length == 0)
                {
                    aged.Aged = line;
                    aged.AgedDaysValue = ParseDays(line);
                }
            }
            return aged;
        }

        // Texto visible de una celda, con una línea por renglón ("One of:\nAny vegetable (1)\n...")
        private static string CellText(HtmlNode cell)
            => string.Join("\n", GetVisibleText(cell).Split('\n').Select(TidyText).Where(l => l.Length > 0));

        // Texto de una celda en la que cada valor con icono es un <span> propio ("1.75 × Base Fruit Energy" /
        // "1.75 × Base Fruit Health"): cada span va en su línea para que no se peguen.
        private static string SpanLinesText(HtmlNode cell)
        {
            var lines = new List<string>();
            var current = new List<string>();
            void Flush()
            {
                string line = TidyText(string.Join(" ", current));
                if (line.Length > 0) lines.Add(line);
                current.Clear();
            }

            foreach (var child in CleanClone(cell).ChildNodes)
            {
                if (child.Name == "br") Flush();
                else if (child.Name == "span" && child.Descendants("img").Any())
                {
                    Flush();
                    current.Add(GetText(child));
                    Flush();
                }
                else current.Add(GetText(child));
            }
            Flush();
            return string.Join("\n", lines);
        }

        private static int? ParsePlainPrice(string text)
            => PlainPriceRegex.IsMatch(text.Trim()) ? ParsePrice(text) : null;

        private static string GetIcon(HtmlNode cell)
            => ToFullSizeImageUrl(cell.Descendants("img").FirstOrDefault(i => !IsGoldIcon(i))?.GetAttributeValue("src", ""));
    }
}
