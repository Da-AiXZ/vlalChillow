using System.Collections.Concurrent;

namespace StandChillow.LanServer.Net.Lobby;

/// <summary>
/// Кто в этой сессии вошёл клиентом 2.1. Матч-канал (7777) — отдельный сокет, поэтому
/// версию запоминаем по нику игрока при входе в лобби и читаем при сборке его ответа
/// JoinRoomResponse. 2.07-путь о записи ничего не знает и ничего не меняет.
/// </summary>
public static class Client21Registry
{
    private static readonly ConcurrentDictionary<string, bool> ByNick =
        new(StringComparer.OrdinalIgnoreCase);

    public static void Set(string? nick, bool is21)
    {
        if (string.IsNullOrWhiteSpace(nick)) return;
        if (is21) ByNick[nick] = true;
        else ByNick.TryRemove(nick, out _);
    }

    public static bool Is21(string? nick) =>
        !string.IsNullOrWhiteSpace(nick) && ByNick.ContainsKey(nick);

    public static int Count => ByNick.Count;

    public static void Clear() => ByNick.Clear();
}
