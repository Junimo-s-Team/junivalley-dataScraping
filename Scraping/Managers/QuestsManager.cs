using HtmlAgilityPack;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using PuppeteerSharp;
using Scraping.Common;
using Scraping.Models;
using System.Net;

namespace Scraping.Managers
{
    public class QuestsManager : BaseManager
    {
        public QuestsManager(IBrowser browser) : base(browser) { }

        public async Task ScrapeAndSaveQuests(string languageCode)
        {
            string url = languageCode.ToUpper() == "ES" ? "https://es.stardewvalleywiki.com/Misiones" : "https://stardewvalleywiki.com/Quests";
            HtmlDocument doc = await GetDocument(url);

            // Extraer Misiones de Historia
            var storyQuests = ScrapeStoryQuests(doc, languageCode);
            SaveDataToJson(storyQuests, "StoryQuests", languageCode);

            // Extraer Pedidos Especiales
            var specialOrders = ScrapeSpecialOrders(doc, languageCode);
            SaveDataToJson(specialOrders, "SpecialOrders", languageCode);

            // Extraer Pedidos Especiales del Sr. Qi
            var qiSpecialOrders = ScrapeQiSpecialOrders(doc, languageCode);
            SaveDataToJson(qiSpecialOrders, "QiSpecialOrders", languageCode);

            // Extraer Objetos de Misión
            var questItems = ScrapeQuestItems(doc, languageCode);
            SaveDataToJson(questItems, "QuestItems", languageCode);
        }

        private List<StoryQuestModel> ScrapeStoryQuests(HtmlDocument doc, string languageCode)
        {
            // Columnas: nombre, texto, quién la da, requisitos, recompensa. Algunas misiones
            // ocupan varias filas (rowspan): GetTableRows repite el nombre en cada una.
            var keys = WikiKeys.GetKeys(languageCode);
            return GetTableRows(FindSectionTable(doc, keys["StoryQuests"]))
                .Where(cells => cells.Count >= 5)
                .Select(cells => new StoryQuestModel
                {
                    Name = GetVisibleText(cells[0]),
                    QuestText = GetVisibleText(cells[1]),
                    GivenBy = GetVisibleText(cells[2]),
                    Requirements = GetVisibleText(cells[3]),
                    Reward = GetVisibleText(cells[4]),
                })
                .ToList();
        }

        private List<SpecialOrderModel> ScrapeSpecialOrders(HtmlDocument doc, string languageCode)
        {
            // Columnas: nombre, texto, quién lo da, prerrequisitos, tiempo, requisitos, recompensa, repetible.
            var keys = WikiKeys.GetKeys(languageCode);
            return GetTableRows(FindSectionTable(doc, keys["SpecialOrders"]))
                .Where(cells => cells.Count >= 8)
                .Select(cells => new SpecialOrderModel
                {
                    Name = GetVisibleText(cells[0]),
                    QuestText = GetVisibleText(cells[1]),
                    GivenBy = GetVisibleText(cells[2]),
                    Prerequisites = GetVisibleText(cells[3]),
                    TimeLimit = GetVisibleText(cells[4]),
                    Requirements = GetVisibleText(cells[5]),
                    Reward = GetVisibleText(cells[6]),
                    IsRepeatable = GetVisibleText(cells[7]),
                })
                .ToList();
        }

        private List<SpecialOrderModel> ScrapeQiSpecialOrders(HtmlDocument doc, string languageCode)
        {
            // La tabla del Sr. Qi tiene menos columnas: nombre, texto, tiempo, requisitos, recompensa.
            var keys = WikiKeys.GetKeys(languageCode);
            return GetTableRows(FindSectionTable(doc, keys["QiSpecialOrders"]))
                .Where(cells => cells.Count >= 5)
                .Select(cells => new SpecialOrderModel
                {
                    Name = GetVisibleText(cells[0]),
                    QuestText = GetVisibleText(cells[1]),
                    TimeLimit = GetVisibleText(cells[2]),
                    Requirements = GetVisibleText(cells[3]),
                    Reward = GetVisibleText(cells[4]),
                })
                .ToList();
        }

        private List<QuestItemModel> ScrapeQuestItems(HtmlDocument doc, string languageCode)
        {
            // Columnas: imagen, nombre, descripción, misión relacionada.
            var keys = WikiKeys.GetKeys(languageCode);
            return GetTableRows(FindSectionTable(doc, keys["QuestItems"]))
                .Where(cells => cells.Count >= 4)
                .Select(cells => new QuestItemModel
                {
                    Image = GetImageUrl(cells[0]),
                    Name = GetVisibleText(cells[1]),
                    Description = GetVisibleText(cells[2]),
                    RelatedQuest = GetVisibleText(cells[3])
                })
                .ToList();
        }

        private void SaveDataToJson<T>(List<T> data, string fileName, string languageCode)
        {
            string fullFileName = $"{fileName}.json";
            string path = OutputPaths.GetFolder(languageCode, OutputPaths.Quests);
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