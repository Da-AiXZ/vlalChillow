using System.Collections.Concurrent;

namespace StandChillow.LanServer.Net.Lobby;

/// <summary>
/// Кто из подключённых клиентов вошёл версией 2.1. Матч-канал (7777) — отдельный сокет,
/// поэтому версию запоминаем на входе в лобби по адресу пира и читаем при сборке его
/// ответа JoinRoomResponse.
///
/// Ключ — IP, а не ник: ник вводит человек, и он же остаётся в памяти после выхода.
/// Раньше ключом был ник, из-за чего 2.07-клиент с тем же ником получал 2.1-карту и
/// падал на «Failed to find level». Теперь решает последний вход с этого адреса:
/// 2.07 перезаписывает запись на «не 2.1», поэтому 2.07-путь всегда байт-в-байт прежний.
/// </summary>
public static class Client21Registry
{
    /// <summary>Запись живёт ограниченно: забытый адрес через сутки не влияет ни на кого.</summary>
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(4);

    private sealed record Entry(bool Is21, DateTime At);

    private static readonly ConcurrentDictionary<string, Entry> ByAddress =
        new(StringComparer.OrdinalIgnoreCase);

    private static Func<DateTime> _clock = () => DateTime.UtcNow;

    /// <summary>Часы подменяются только в тестах.</summary>
    public static void SetClock(Func<DateTime>? clock) =>
        _clock = clock ?? (() => DateTime.UtcNow);

    public static void Set(string? address, bool is21)
    {
        if (string.IsNullOrWhiteSpace(address)) return;
        var key = address.Trim();
        if (is21)
            ByAddress[key] = new Entry(true, _clock());
        else
            ByAddress.TryRemove(key, out _);
    }

    public static bool Is21(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        if (!ByAddress.TryGetValue(address.Trim(), out var entry)) return false;
        if (_clock() - entry.At > Ttl)
        {
            ByAddress.TryRemove(address.Trim(), out _);
            return false;
        }
        return entry.Is21;
    }

    public static int Count => ByAddress.Count;

    public static void Clear() => ByAddress.Clear();
}
