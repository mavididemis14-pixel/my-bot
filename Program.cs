using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

Console.WriteLine("Бот запущен...");

string token = "9287846474:AAFesIkduDd8mlj3J5QQt6fGXIE62y7RXHM";

var bot = new TelegramBotClient(token);
var saved = new Dictionary<long, List<Tovar>>();

bot.StartReceiving(UpdateHandler, ErrorHandler);
Console.WriteLine("Нажми Enter чтобы выключить");
Console.ReadLine();

async Task UpdateHandler(ITelegramBotClient bot, Update update, CancellationToken ct)
{
    if (update.Message is not { } message) return;
    if (message.Text is not { } text) return;

    long chatId = message.Chat.Id;

    if (!saved.ContainsKey(chatId))
        saved[chatId] = new List<Tovar>();

    if (text == "/start")
    {
        await bot.SendMessage(chatId, "Привет! 👋\nОтправь мне ссылку на товар, я сохраню её.\n\n/list - показать все\n/clear - удалить все", cancellationToken: ct);
    }
    else if (text == "/list")
    {
        if (saved[chatId].Count == 0)
        {
            await bot.SendMessage(chatId, "Пока пусто. Отправь ссылку!", cancellationToken: ct);
        }
        else
        {
            string all = "Твои товары:\n\n";
            for (int i = 0; i < saved[chatId].Count; i++)
                all += $"{i + 1}. {saved[chatId][i].Link}\n";
            await bot.SendMessage(chatId, all, cancellationToken: ct);
        }
    }
    else if (text == "/clear")
    {
        saved[chatId].Clear();
        await bot.SendMessage(chatId, "Всё удалено ✅", cancellationToken: ct);
    }
    else if (text.StartsWith("http"))
    {
        saved[chatId].Add(new Tovar { Link = text });
        await bot.SendMessage(chatId, $"Сохранил ✅ Всего: {saved[chatId].Count}", cancellationToken: ct);
    }
    else
    {
        await bot.SendMessage(chatId, "Отправь ссылку, она начинается с http", cancellationToken: ct);
    }
}

Task ErrorHandler(ITelegramBotClient bot, Exception ex, CancellationToken ct)
{
    Console.WriteLine($"Ошибка: {ex.Message}");
    return Task.CompletedTask;
}

class Tovar
{
    public string Link = "";
}