using System;
using System.Collections.Generic;

namespace StandChillow.LanServer.Net.Lobby;

/// <summary>
/// Очередь серверного чата для пира, который ещё строит экран лобби.
/// </summary>
/// <remarks>
/// <para>
/// Клиент 2.1 при подключении ещё грузит лобби и теряет кадры чата, отправленные сразу
/// после <c>JoinResponse</c>. Поэтому текст придерживается до одного из двух событий:
/// от пира пришёл любой пакет и прогрев уже прошёл, либо истёк аварийный таймер
/// (клиент мог вообще ничего не прислать).
/// </para>
/// <para>
/// Ключ — сам пир (в тестах строка): сети здесь нет, чтобы логику можно было проверить
/// без сокетов. Потокобезопасно: очередь трогают и poll-поток, и колбэки LiteNetLib.
/// </para>
/// </remarks>
public sealed class LobbyChatGate<TKey> where TKey : notnull
{
    private sealed class Pending
    {
        public DateTime ReadyAt;
        public DateTime FallbackAt;
        public List<byte[]> Frames = new();
    }

    private readonly Dictionary<TKey, Pending> _pending = new();
    private readonly object _sync = new();

    /// <summary>
    /// Поставить пира на паузу: до <paramref name="minReady"/> текст не отдаём ни при
    /// каком сигнале, <paramref name="fallback"/> — когда отдаём сами, без сигнала.
    /// </summary>
    public void Arm(TKey key, DateTime now, TimeSpan minReady, TimeSpan fallback)
    {
        if (minReady < TimeSpan.Zero) minReady = TimeSpan.Zero;
        if (fallback < minReady) fallback = minReady;
        lock (_sync)
        {
            _pending[key] = new Pending
            {
                ReadyAt = now + minReady,
                FallbackAt = now + fallback,
            };
        }
    }

    /// <summary>Пир ждёт выдачи?</summary>
    public bool IsArmed(TKey key)
    {
        lock (_sync) return _pending.ContainsKey(key);
    }

    /// <summary>Сколько кадров лежит в очереди.</summary>
    public int CountPending(TKey key)
    {
        lock (_sync) return _pending.TryGetValue(key, out var pending) ? pending.Frames.Count : 0;
    }

    /// <summary>Сколько пиров на паузе.</summary>
    public int ArmedCount
    {
        get { lock (_sync) return _pending.Count; }
    }

    /// <summary>Придержать кадр. <c>false</c> — пир не на паузе, отправляй сразу.</summary>
    public bool TryHold(TKey key, byte[] payload)
    {
        lock (_sync)
        {
            if (!_pending.TryGetValue(key, out var pending)) return false;
            pending.Frames.Add(payload);
            return true;
        }
    }

    /// <summary>
    /// Пир подал признак жизни: если прогрев уже прошёл — отдаём накопленное, иначе
    /// продолжаем ждать (клиент мог ответить раньше, чем построил экран).
    /// </summary>
    public IReadOnlyList<byte[]> NoteAlive(TKey key, DateTime now)
    {
        lock (_sync)
        {
            if (!_pending.TryGetValue(key, out var pending) || now < pending.ReadyAt)
                return Array.Empty<byte[]>();
            return Detach(key, pending);
        }
    }

    /// <summary>Пиры, у которых истёк аварийный таймер.</summary>
    public List<TKey> DueKeys(DateTime now)
    {
        lock (_sync)
        {
            List<TKey>? due = null;
            foreach (var pair in _pending)
            {
                if (now < pair.Value.FallbackAt) continue;
                (due ??= new List<TKey>()).Add(pair.Key);
            }
            return due ?? new List<TKey>();
        }
    }

    /// <summary>Снять пира с паузы и забрать накопленное в исходном порядке.</summary>
    public IReadOnlyList<byte[]> Take(TKey key)
    {
        lock (_sync)
        {
            if (!_pending.TryGetValue(key, out var pending)) return Array.Empty<byte[]>();
            return Detach(key, pending);
        }
    }

    /// <summary>Забыть пира: он вышел, пока грузился — копить не для кого.</summary>
    public void Forget(TKey key)
    {
        lock (_sync) _pending.Remove(key);
    }

    // Вызывать только под _sync.
    private IReadOnlyList<byte[]> Detach(TKey key, Pending pending)
    {
        _pending.Remove(key);
        return pending.Frames.Count == 0 ? Array.Empty<byte[]>() : pending.Frames.ToArray();
    }
}
