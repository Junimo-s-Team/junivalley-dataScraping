﻿using HtmlAgilityPack;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Net;
using System.Text.RegularExpressions;

namespace Scraping.Managers
{
    public class FarmhouseManager : BaseManager
    {
        public FarmhouseManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveFarmhouse(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Casa_de_campo" : "https://stardewvalleywiki.com/Farmhouse";
            HtmlDocument doc = await GetDocument(url);

            var keys = WikiKeys.GetKeys(languageCode);

            var farmhouse = new FarmhouseModel
            {
                Name = GetVisibleText(doc.DocumentNode.SelectSingleNode("//h1[@id='firstHeading']")),
                Description = ScrapeDescription(doc),
                // Imagen de la ficha y mapa (la imagen del mapa, no el marcador de ubicación).
                Image = GetImageUrl(doc.DocumentNode.SelectSingleNode("//td[@id='locationimg']//img")),
                MapImage = GetImageUrl(doc.DocumentNode.SelectSingleNode("//div[contains(@class, 'mapcontainer')]//img[not(ancestor::div[contains(@class, 'maplocation')])]")),
                InitialInteriors = ScrapeGallery(doc, keys["Interior"]),
                Upgrades = ScrapeUpgradesTable(doc, keys["FarmhouseUpgrades"]),
                Renovations = ScrapeRenovationsTable(doc, keys["FarmhouseRenovations"]),
                SpouseRooms = ScrapeGallery(doc, keys["SpouseRooms"])
            };

            SaveDataToJson(farmhouse, "Farmhouse", languageCode, "general");
        }

        // Párrafos de introducción: los que hay tras la ficha y antes del primer encabezado.
        private string ScrapeDescription(HtmlDocument doc)
        {
            var infobox = doc.DocumentNode.SelectSingleNode("//div[@id='infoboxborder']");
            var paragraphs = new List<string>();
            for (var node = infobox?.NextSibling; node != null && HeadingLevel(node) == 0; node = node.NextSibling)
            {
                if (node.Name == "p") paragraphs.Add(GetVisibleText(node));
            }
            return string.Join("\n", paragraphs.Where(p => p.Length > 0));
        }

        // Elementos de las galerías de una sección: texto del pie e imagen.
        private List<FarmhouseDetailModel> ScrapeGallery(HtmlDocument doc, string headerId)
        {
            return GetSectionNodes(doc, headerId)
                .Where(n => n.NodeType == HtmlNodeType.Element)
                .SelectMany(n => n.DescendantsAndSelf())
                .Where(n => n.Name == "li" && n.HasClass("gallerybox"))
                .Select(item => new FarmhouseDetailModel
                {
                    Name = GetVisibleText(item.SelectSingleNode(".//div[contains(@class, 'gallerytext')]")),
                    Image = GetImageUrl(item)
                })
                .ToList();
        }

        private List<FarmhouseUpgradeModel> ScrapeUpgradesTable(HtmlDocument doc, string headerId)
        {
            // Columnas: mejora, imagen exterior, imagen interior, coste (precio y materiales), cambios.
            return GetTableRows(FindSectionTable(doc, headerId))
                .Where(cells => cells.Count >= 5)
                .Select(cells => new FarmhouseUpgradeModel
                {
                    Name = GetVisibleText(cells[0]),
                    ExteriorImage = GetImageUrl(cells[1]),
                    InteriorImage = GetImageUrl(cells[2]),
                    Price = GetPrice(cells[3]),
                    Materials = ParseMaterials(cells[3]),
                    Description = GetVisibleText(cells[4])
                })
                .ToList();
        }

        private List<FarmhouseUpgradeModel> ScrapeRenovationsTable(HtmlDocument doc, string headerId)
        {
            // Columnas: renovación, imagen, coste, comentarios.
            return GetTableRows(FindSectionTable(doc, headerId))
                .Where(cells => cells.Count >= 4)
                .Select(cells => new FarmhouseUpgradeModel
                {
                    Name = GetVisibleText(cells[0]),
                    InteriorImage = GetImageUrl(cells[1]),
                    Price = GetPrice(cells[2]),
                    Description = GetVisibleText(cells[3])
                })
                .ToList();
        }

        // El precio es el primer importe de la celda ("10,000g"); si no hay importe, el texto ("Free").
        private static string GetPrice(HtmlNode cell)
        {
            var amount = cell.SelectNodes(".//span[contains(@class, 'no-wrap')]")?.FirstOrDefault(n => n.SelectSingleNode("ancestor::span[@class='nametemplate']") == null);
            return amount != null ? GetVisibleText(amount) : GetVisibleText(cell);
        }

        private List<UpgradeMaterialModel> ParseMaterials(HtmlNode cell)
        {
            var materials = new List<UpgradeMaterialModel>();
            var materialNodes = cell.SelectNodes(".//span[@class='nametemplate']");
            if (materialNodes == null) return materials;

            foreach (var node in materialNodes)
            {
                var quantityMatch = Regex.Match(GetVisibleText(node), @"\(([\d.,\s]+)\)\s*$");
                string digits = quantityMatch.Success ? Regex.Replace(quantityMatch.Groups[1].Value, @"\D", string.Empty) : string.Empty;
                materials.Add(new UpgradeMaterialModel
                {
                    Name = GetVisibleText(node.SelectSingleNode(".//a")),
                    Image = GetImageUrl(node),
                    Quantity = digits.Length > 0 ? int.Parse(digits) : 0
                });
            }
            return materials;
        }

        private void SaveDataToJson<T>(T data, string fileName, string languageCode)
        {
            string fullFileName = $"{fileName}.json";
            string path = OutputPaths.GetFolder(languageCode, OutputPaths.General);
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
    }
}