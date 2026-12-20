using PuppeteerSharp;
using Scraping.Common;
using Scraping.Managers;
using Scraping.Models;
using System.Collections.Concurrent;

while (true)
{
    Console.WriteLine("\n--- Stardew Valley Scraper ---");
    Console.WriteLine("¿Qué te gustaría extraer?");
    Console.WriteLine("  1. Datos de Aldeanos (Villagers)");
    Console.WriteLine("  2. Datos de Misiones (Quests)");
    Console.WriteLine("  3. Datos de la Casa de Campo (Farmhouse)");
    Console.WriteLine("  4. Datos de Animales (Animals)");
    Console.WriteLine("  5. Datos de Cultivos (Crops)");
    Console.WriteLine("  6. Datos de Árboles Frutales (Fruit Trees)");
    Console.WriteLine("  7. Datos de Productos Artesanales (Artisan Goods)");
    Console.WriteLine("  8. Datos de Peces, Cebos y Aparejos (Fish)");
    Console.WriteLine("  9. Extraer todo");
    Console.WriteLine("  10. Salir");
    Console.Write("Elige una opción y pulsa Intro: ");

    string? choice = Console.ReadLine();

    switch (choice)
    {
        case "1":
            await ProcessVillagers();
            break;
        case "2":
            await ProcessQuests();
            break;
        case "3":
            await ProcessFarmhouse();
            break;
        case "4":
            await ProcessAnimals();
            break;
        case "5":
            await ProcessCrops();
            break;
        case "6":
            await ProcessFruitTrees();
            break;
        case "7":
            await ProcessArtisanGoods();
            break;
        case "8":
            await ProcessFish();
            break;
        case "9":
            await ProcessQuests();
            await ProcessVillagers();
            await ProcessFarmhouse();
            await ProcessAnimals();
            await ProcessCrops();
            await ProcessFruitTrees();
            await ProcessArtisanGoods();
            await ProcessFish();
            break;
        case "10":
            Console.WriteLine("Saliendo del programa...");
            return;
        default:
            Console.WriteLine("Opción no válida. Por favor, elige un número del 1 al 10.");
            break;
    }
}

async Task ProcessVillagers()
{
    var villagerTimeout = TimeSpan.FromMinutes(3);
    var villagersFailure = new ConcurrentBag<string>();
    var jobs = new List<(VillagerModel villager, string languagePrefix)>();

    // 1. Preparamos todos los trabajos de scraping
    foreach (var villager in GeneralConstants.VILLAGERS)
    {
        foreach (var languagePrefix in GeneralConstants.LANGUAGES)
        {
            jobs.Add((villager, languagePrefix));
        }
    }

    // 2. Descargamos el navegador una sola vez y vaciamos las carpetas de salida,
    //    para que solo queden los JSON de esta ejecución.
    using var browserFetcher = new BrowserFetcher();
    await browserFetcher.DownloadAsync();
    foreach (var languagePrefix in GeneralConstants.LANGUAGES)
    {
        OutputPaths.ResetFolder(GetLanguageCode(languagePrefix), OutputPaths.Villagers);
    }

    // 3. Procesamos los trabajos en paralelo con un límite de concurrencia
    await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (job, token) =>
    {
        var (villager, languagePrefix) = job;
        string languageCode = GetLanguageCode(languagePrefix);
        const int maxRetries = 3;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            // Límite de tiempo por intento, arranque del navegador incluido: a veces Chromium arrancaba o
            // una descarga se quedaba esperando para siempre sin dar error y bloqueaba toda la extracción.
            // Al vencer se mata el navegador, se cuenta como fallo y se reintenta.
            var launcher = new Launcher();
            IBrowser? browser = null;
            try
            {
                var attemptTask = Task.Run(async () =>
                {
                    browser = await launcher.LaunchAsync(new LaunchOptions { Headless = true });
                    var manager = new VillagerManager(browser);

                    string villagerNameForUrl = VillagerLanguageNames.GetTranslatedName(villager.Name, languageCode);
                    string url = $"https://{languagePrefix.ToLower()}{GeneralConstants.BASE_URL}/{villagerNameForUrl}";

                    VillagerModel data = await manager.GetVillagerPrimaryData(url, villager, languageCode);
                    manager.ConvertToJson(data, data.Language);
                    return data;
                });

                if (await Task.WhenAny(attemptTask, Task.Delay(villagerTimeout)) != attemptTask)
                {
                    // Al matar el navegador la tarea colgada termina con error: se observa para que no quede suelta.
                    _ = attemptTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException($"Sin respuesta tras {villagerTimeout.TotalMinutes} minutos.");
                }

                VillagerModel villagerData = await attemptTask;
                Console.WriteLine($"[ÉXITO] Guardado: {villager.Name} en idioma {villagerData.Language}");
                break; // Éxito, salimos del bucle de reintentos
            }
            catch (Exception ex)
            {
                // Los fallos suelen ser transitorios (el navegador se desconecta, timeouts...): reintentamos.
                Console.WriteLine($"[ERROR] {villager.Name} ({languageCode}). Intento {attempt}/{maxRetries}. {ex.GetType().Name}: {ex.Message}");
                if (attempt == maxRetries) villagersFailure.Add($"{villager.Name} ({languageCode})");
            }
            finally
            {
                await CloseBrowserAsync(browser);
                // Si el navegador no llegó a arrancar del todo (o arrancó tras vencer el plazo), se mata su proceso igualmente.
                if (launcher.Process is { HasExited: false })
                {
                    try { await launcher.Process.KillAsync(); } catch { /* Ya no existe */ }
                }
            }
        }
    });

    if (villagersFailure.IsEmpty)
    {
        Console.WriteLine("--- Aldeanos: todos guardados correctamente ---");
    }
    else
    {
        Console.WriteLine($"--- Aldeanos que han fallado tras 3 intentos: {string.Join(", ", villagersFailure.OrderBy(n => n))} ---");
    }
}

async Task ProcessQuests()
{
    Console.WriteLine("--- Iniciando Scraper de Misiones ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new QuestsManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo misiones para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.Quests);
            await manager.ScrapeAndSaveQuests(langCode);
            Console.WriteLine($"[ÉXITO] Misiones guardadas para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de misiones falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Misiones Finalizado ---");
    }
}

async Task ProcessFarmhouse()
{
    Console.WriteLine("--- Iniciando Scraper de la Casa de Campo ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new FarmhouseManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de la casa de campo para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.General);
            await manager.ScrapeAndSaveFarmhouse(langCode);
            Console.WriteLine($"[ÉXITO] Datos de la casa de campo guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de la casa de campo falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de la Casa de Campo Finalizado ---");
    }
}

// "" -> "EN", "ES." -> "ES"
string GetLanguageCode(string languagePrefix)
{
    string code = languagePrefix.Replace(".", "").ToUpper();
    return string.IsNullOrEmpty(code) ? "EN" : code;
}

// Cerrar un navegador que se ha desconectado puede no terminar nunca y dejar el programa
// colgado: si no se cierra en 10 segundos, matamos su proceso.
async Task CloseBrowserAsync(IBrowser? browser)
{
    if (browser == null) return;
    try
    {
        var closeTask = browser.CloseAsync();
        if (await Task.WhenAny(closeTask, Task.Delay(TimeSpan.FromSeconds(10))) == closeTask) return;
    }
    catch
    {
        // Si falla al cerrar, lo matamos igualmente.
    }

    try
    {
        browser.Process?.Kill(entireProcessTree: true);
    }
    catch
    {
        // El proceso ya no existe.
    }
}

async Task ProcessAnimals()
{
    Console.WriteLine("--- Iniciando Scraper de Animales ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new AnimalsManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de animales para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.Animals);
            await manager.ScrapeAndSaveAnimals(langCode);
            Console.WriteLine($"[ÉXITO] Datos de animales guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de animales falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Animales Finalizado ---");
    }
}

async Task ProcessCrops()
{
    Console.WriteLine("--- Iniciando Scraper de Cultivos ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new CropsManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de cultivos para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.Crops);
            await manager.ScrapeAndSaveCrops(langCode);
            Console.WriteLine($"[ÉXITO] Datos de cultivos guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de cultivos falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Cultivos Finalizado ---");
    }
}

async Task ProcessFruitTrees()
{
    Console.WriteLine("--- Iniciando Scraper de Árboles Frutales ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new FruitTreesManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de árboles frutales para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.FruitTrees);
            await manager.ScrapeAndSaveFruitTrees(langCode);
            Console.WriteLine($"[ÉXITO] Datos de árboles frutales guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de árboles frutales falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Árboles Frutales Finalizado ---");
    }
}

async Task ProcessArtisanGoods()
{
    Console.WriteLine("--- Iniciando Scraper de Productos Artesanales ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new ArtisanGoodsManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de productos artesanales para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.ArtisanGoods);
            await manager.ScrapeAndSaveArtisanGoods(langCode);
            Console.WriteLine($"[ÉXITO] Datos de productos artesanales guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de productos artesanales falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Productos Artesanales Finalizado ---");
    }
}

async Task ProcessFish()
{
    Console.WriteLine("--- Iniciando Scraper de Peces, Cebos y Aparejos ---");
    IBrowser? browser = null;
    try
    {
        using var browserFetcher = new BrowserFetcher();
        await browserFetcher.DownloadAsync();
        browser = await Puppeteer.LaunchAsync(new LaunchOptions { Headless = true });
        var manager = new FishManager(browser);

        foreach (var lang in GeneralConstants.LANGUAGES)
        {
            string langCode = GetLanguageCode(lang);
            Console.WriteLine($"Extrayendo datos de peces, cebos y aparejos para el idioma: {langCode}");
            OutputPaths.ResetFolder(langCode, OutputPaths.Fish);
            await manager.ScrapeAndSaveFish(langCode);
            Console.WriteLine($"[ÉXITO] Datos de peces, cebos y aparejos guardados para el idioma {langCode}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR FATAL] El scraper de peces, cebos y aparejos falló: {ex.Message}");
    }
    finally
    {
        await CloseBrowserAsync(browser);
        Console.WriteLine("--- Scraper de Peces, Cebos y Aparejos Finalizado ---");
    }
}
