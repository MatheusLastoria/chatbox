using Microsoft.AspNetCore.SignalR;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddSingleton<ChatHistoryStore>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHub<ChatHub>("/chat");

app.Run();

public record ChatMessage(string User, string Message, string Time);

public class ChatHub : Hub
{
    private readonly ChatHistoryStore _store;

    public ChatHub(ChatHistoryStore store)
    {
        _store = store;
    }

    public async Task JoinRoom(string room)
    {
        room = (room ?? "").Trim();
        if (string.IsNullOrWhiteSpace(room)) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, room);

        // Envia histórico para quem acabou de entrar
        var history = await _store.LoadAsync(room);
        await Clients.Caller.SendAsync("History", history);

        await Clients.Group(room).SendAsync("SystemMessage", $"Alguém entrou na sala: {room}");
    }

    public async Task LeaveRoom(string room)
    {
        room = (room ?? "").Trim();
        if (string.IsNullOrWhiteSpace(room)) return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, room);
        await Clients.Group(room).SendAsync("SystemMessage", $"Alguém saiu da sala: {room}");
    }

    public async Task SendMessage(string room, string user, string message)
    {
        room = (room ?? "").Trim();
        user = string.IsNullOrWhiteSpace(user) ? "Anônimo" : user.Trim();
        message = (message ?? "").Trim();

        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(message))
            return;

        var msg = new ChatMessage(user, message, DateTime.Now.ToString("HH:mm"));

        await _store.AppendAsync(room, msg);
        await Clients.Group(room).SendAsync("ReceiveMessage", msg.User, msg.Message, msg.Time);
    }
    public async Task DeleteRoomHistory(string room)
{
    room = (room ?? "").Trim();
    if (string.IsNullOrWhiteSpace(room)) return;

    // protege as salas padrão
    var lower = room.ToLowerInvariant();
    if (lower == "CHAT 1" || lower == "CHAT 2") return;

    await _store.DeleteAsync(room);
}

}

public class ChatHistoryStore
{
    private readonly string _basePath;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly object Locker = new();

    public ChatHistoryStore(IWebHostEnvironment env)
    {
        _basePath = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(_basePath);

        // LOG para você ver onde está salvando
        Console.WriteLine($"[CHAT] Salvando histórico em: {_basePath}");
    }

    private string FileForRoom(string room)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            room = room.Replace(c, '_');

        return Path.Combine(_basePath, $"{room}.json");
    }

    public Task<List<ChatMessage>> LoadAsync(string room)
    {
        lock (Locker)
        {
            try
            {
                var path = FileForRoom(room);

                if (!File.Exists(path))
                    return Task.FromResult(new List<ChatMessage>());

                var json = File.ReadAllText(path);
                var list = JsonSerializer.Deserialize<List<ChatMessage>>(json) ?? new List<ChatMessage>();

                return Task.FromResult(list.TakeLast(200).ToList());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CHAT] ERRO ao carregar histórico: {ex.Message}");
                return Task.FromResult(new List<ChatMessage>());
            }
        }
    }

    public Task AppendAsync(string room, ChatMessage message)
    {
        lock (Locker)
        {
            try
            {
                var path = FileForRoom(room);

                List<ChatMessage> list;
                if (File.Exists(path))
                {
                    var jsonOld = File.ReadAllText(path);
                    list = JsonSerializer.Deserialize<List<ChatMessage>>(jsonOld) ?? new List<ChatMessage>();
                }
                else
                {
                    list = new List<ChatMessage>();
                }

                list.Add(message);
                list = list.TakeLast(200).ToList();

                var jsonNew = JsonSerializer.Serialize(list, JsonOpts);
                File.WriteAllText(path, jsonNew);

                Console.WriteLine($"[CHAT] Salvou mensagem em: {path}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CHAT] ERRO ao salvar mensagem: {ex.Message}");
            }

            return Task.CompletedTask;
        }
    }
    public Task DeleteAsync(string room)
{
    lock (Locker)
    {
        try
        {
            var path = FileForRoom(room);
            if (File.Exists(path))
                File.Delete(path);

            Console.WriteLine($"[CHAT] Histórico apagado: {path}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CHAT] ERRO ao apagar histórico: {ex.Message}");
        }

        return Task.CompletedTask;
    }
}

}
