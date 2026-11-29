using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

class Program
{
    static string Token = Environment.GetEnvironmentVariable("BOT_TOKEN") ?? "9287846474:AAGIHuJVu6nILOQupHTfrlr3xV8uq-W6E0g";
    static string FileName = "stores.json";
    static HttpClient client = new HttpClient();
    static long LastUpdateId = 0;

    static async Task Main()
    {
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Linux; Android 13; Pixel 7) AppleWebKit/537.36 Chrome/120.0 Mobile Safari/537.36");
        Console.WriteLine("Мониторинг магазинов запущен.");

        while (true)
        {
            await CheckTelegramCommands();
            await CheckAllStores();
            await Task.Delay(1800000);
        }
    }

    // --- МОДЕЛИ ---
    class Store
    {
        public string OwnerChatId { get; set; } = "";
        public string StoreUrl { get; set; } = "";
        public string MerchantId { get; set; } = "";
        public List<Product> Products { get; set; } = new List<Product>();
    }

    class Product
    {
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public int MyPrice { get; set; }
    }

    static List<Store> Load()
    {
        if (!File.Exists(FileName)) return new List<Store>();
        return JsonSerializer.Deserialize<List<Store>>(File.ReadAllText(FileName)) ?? new List<Store>();
    }

    static void Save(List<Store> stores)
    {
        File.WriteAllText(FileName, JsonSerializer.Serialize(stores, new JsonSerializerOptions { WriteIndented = true }));
    }

    static async Task SendTelegram(string chatId, string text)
    {
        var content = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("chat_id", chatId),
            new KeyValuePair<string, string>("text", text)
        });
        await client.PostAsync($"https://api.telegram.org/bot{Token}/sendMessage", content);
    }

    // --- ГЛАВНОЕ: ПОЛУЧАЕМ ВСЕ ТОВАРЫ МАГАЗИНА ПО ССЫЛКЕ ---
    static async Task<List<Product>> GetStoreProducts(string storeUrl)
    {
        // Из ссылки вытаскиваем ID продавца / магазина
        var match = Regex.Match(storeUrl, @"merchant[:=](\d+)|/shop/.*?(\d+)");
        string merchantId = match.Groups[1].Value;
        if (string.IsNullOrEmpty(merchantId)) merchantId = match.Groups[2].Value;

        var products = new List<Product>();
        try
        {
            // API Kaspi: все товары этого продавца
            string apiUrl = $"https://kaspi.kz/shop/api/products?merchantId={merchantId}&limit=100&page=0";
            string json = await client.GetStringAsync(apiUrl);
            using JsonDocument doc = JsonDocument.Parse(json);

            foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                products.Add(new Product
                {
                    Name = item.GetProperty("name").GetString() ?? "",
                    Url = "https://kaspi.kz/shop/p/" + item.GetProperty("id").GetString() + "/",
                    MyPrice = item.GetProperty("price").GetInt32()
                });
            }
        }
        catch (Exception ex) { Console.WriteLine($"Ошибка загрузки магазина: {ex.Message}"); }
        return products;
    }

    static async Task<(int price, string shop)?> GetLowestPrice(string url)
    {
        var match = Regex.Match(url, @"-(\d+)/?$|/p/.*?(\d+)");
        string productId = match.Groups[1].Value;
        if (string.IsNullOrEmpty(productId)) productId = match.Groups[2].Value;
        try
        {
            string apiUrl = $"https://kaspi.kz/shop/api/products/{productId}/offers?limit=20&page=0";
            string json = await client.GetStringAsync(apiUrl);
            using JsonDocument doc = JsonDocument.Parse(json);
            int lowest = int.MaxValue;
            string shopName = "";
            foreach (var offer in doc.RootElement.GetProperty("offers").EnumerateArray())
            {
                int price = offer.GetProperty("price").GetInt32();
                string shop = offer.GetProperty("merchant").GetProperty("name").GetString() ?? "";
                if (price < lowest) { lowest = price; shopName = shop; }
            }
            if (lowest == int.MaxValue) return null;
            return (lowest, shopName);
        }
        catch { return null; }
    }

    static async Task CheckAllStores()
    {
        var stores = Load();
        foreach (var store in stores)
        {
            foreach (var p in store.Products)
            {
                var result = await GetLowestPrice(p.Url);
                if (result == null) continue;
                if (result.Value.price < p.MyPrice)
                {
                    await SendTelegram(store.OwnerChatId,
                        $"Уведомление об изменении цены\n\n" +
                        $"Магазин: {store.StoreUrl}\n" +
                        $"Товар: {p.Name}\n" +
                        $"Ваша цена: {p.MyPrice} ₸\n" +
                        $"Цена конкурента: {result.Value.price} ₸\n" +
                        $"Разница: {p.MyPrice - result.Value.price} ₸\n\n" +
                        $"Ссылка: {p.Url}");
                }
            }
        }
    }

    static async Task CheckTelegramCommands()
    {
        try
        {
            string json = await client.GetStringAsync($"https://api.telegram.org/bot{Token}/getUpdates?offset={LastUpdateId + 1}&timeout=5");
            using JsonDocument doc = JsonDocument.Parse(json);
            foreach (var upd in doc.RootElement.GetProperty("result").EnumerateArray())
            {
                LastUpdateId = upd.GetProperty("update_id").GetInt64();
                if (!upd.TryGetProperty("message", out var message)) continue;
                if (!message.TryGetProperty("text", out var textEl)) continue;
                string text = textEl.GetString() ?? "";
                string chatId = message.GetProperty("chat").GetProperty("id").ToString();

                if (text == "/start")
                {
                    await SendTelegram(chatId, "Отправьте ссылку на ваш магазин Kaspi.\n\nПример:\nhttps://kaspi.kz/shop/p/ваш-магазин/\n\nЯ сам заберу все товары и буду следить за ценами.");
                    continue;
                }

                if (text.Contains("kaspi.kz/shop/"))
                {
                    var products = await GetStoreProducts(text);
                    if (products.Count == 0)
                    {
                        await SendTelegram(chatId, "Не удалось загрузить товары по этой ссылке. Проверьте, что ссылка на магазин правильная.");
                        continue;
                    }
                    var stores = Load();
                    stores.RemoveAll(s => s.OwnerChatId == chatId);
                    stores.Add(new Store { OwnerChatId = chatId, StoreUrl = text, Products = products });
                    Save(stores);
                    await SendTelegram(chatId, $"Магазин добавлен в мониторинг.\n\nНайдено товаров: {products.Count}\nТеперь я буду следить за всеми ценами в вашем магазине.");
                }
            }
        }
        catch (Exception ex) { Console.WriteLine($"Ошибка: {ex.Message}"); }
    }
}