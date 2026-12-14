using System.Collections.Concurrent;

namespace StandChillow.LanServer.Net.Lobby;

/// <summary>
/// Каким клиентом вошёл каждый игрок. Версия — вещь индивидуальная: на сервере может
/// быть сто человек, половина на 2.07, половина на 2.1.
///
/// Ключ — ник: он приходит и в лобби (JoinLobbyRequest), и в матч-канале
/// (<c>JoinRoomRequest.room</c>), а матч — отдельный сокет, других общих признаков нет.
/// Адрес не годится: два клиента на одном телефоне делят IP, и 2.07-пир получал карту
/// 2.1-формата. Запись перезаписывается на КАЖДОМ входе в лобби, в обе стороны:
/// вошёл 2.07 после 2.1 — значит для него снова 2.07.
/// </summary>
public static class Client21Registry
{
    /// <summary>Запись живёт ограниченно: забытый ник через сутки ни на кого не влияет.</summary>
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(8);

    private sealed record Entry(bool Is21, DateTime At);

    private static readonly ConcurrentDictionary<string, Entry> ByNick =
        new(StringComparer.OrdinalIgnoreCase);

    private static Func<DateTime> _clock = () => DateTime.UtcNow;

    /// <summary>Часы подменяются только в тестах.</summary>
    public static void SetClock(Func<DateTime>? clock) =>
        _clock = clock ?? (() => DateTime.UtcNow);

    private static string Key(string? nick) =>
        nick is { Length: > 0 } ? NickPolicy.Canonical(nick) : string.Empty;

    /// <summary>
    /// Запоминает версию игрока на этот заход. Пишется всегда (2.1 и 2.07), поэтому
    /// смена версии тем же ником подхватывается со следующего входа в лобби.
    /// </summary>
    public static void Set(string? nick, bool is21)
    {
        var key = Key(nick);
        if (key.Length == 0) return;
        ByNick[key] = new Entry(is21, _clock());
    }

    /// <summary>Игрок вошёл клиентом 2.1. Ничего не знаем — значит 2.07.</summary>
    public static bool Is21(string? nick)
    {
        var key = Key(nick);
        if (key.Length == 0) return false;
        if (!ByNick.TryGetValue(key, out var entry)) return false;
        if (_clock() - entry.At > Ttl)
        {
            ByNick.TryRemove(key, out _);
            return false;
        }
        return entry.Is21;
    }

    public static int Count => ByNick.Count;

    public static void Clear() => ByNick.Clear();
}
