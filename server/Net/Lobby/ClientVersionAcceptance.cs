namespace StandChillow.LanServer.Net.Lobby;

/// <summary>Чем именно принята версия клиента.</summary>
public enum ClientVersionMatch
{
    /// <summary>Хеш не принят — вход в лобби закрыт.</summary>
    None,

    /// <summary>Встроенная версия 2.07.</summary>
    Builtin,

    /// <summary>Встроенная версия 2.1 — принимается так же, как 2.07.</summary>
    Builtin21,
}

/// <summary>
/// Принятые версии клиента: 2.07 и 2.1. Обе встроены, настраивать нечего.
/// </summary>
/// <remarks>
/// <para>
/// Раньше дополнительные версии перечислялись в <c>config.json</c>
/// (<c>lan.acceptedVersions</c> / <c>lan.acceptedVersionHashes</c>). Это убрано: при
/// обновлении старого сервера новый клиент не появился бы сам, а случайно очищенный
/// список тихо закрыл бы 2.1. Версия клиента — часть протокола, а не настройка.
/// </para>
/// <para>
/// Сравнение — по нормализованному uppercase hex, без подсказки, какой символ не сошёлся.
/// 2.06 и всё остальное по-прежнему отклоняется.
/// </para>
/// </remarks>
public sealed class ClientVersionAcceptance
{
    private const int Md5HexLength = 32;

    /// <summary>Действующий набор: 2.07 и 2.1 (конфиг на него не влияет).</summary>
    public static ClientVersionAcceptance Current { get; } = new();

    /// <summary>Встроенная версия (2.07): принята всегда.</summary>
    public static string BuiltinVersion => LobbyAuth.GameVersion;

    /// <summary>Хеш встроенной версии (2.07).</summary>
    public static string BuiltinHash => LobbyAuth.VersionHash;

    /// <summary>Хеш второй встроенной версии (2.1).</summary>
    public static string Builtin21Hash => LobbyAuth.Client21VersionHash;

    /// <summary>Все принятые хеши: 2.07, затем 2.1.</summary>
    public IReadOnlyList<string> Hashes => new[] { BuiltinHash, Builtin21Hash };

    /// <summary>Принят ли хеш с провода (trim + uppercase, затем сравнение).</summary>
    public bool IsAccepted(string? wire) => Match(wire) != ClientVersionMatch.None;

    /// <summary>Какая это версия; <see cref="ClientVersionMatch.None"/> — отказ.</summary>
    public ClientVersionMatch Match(string? wire)
    {
        var normalized = NormalizeHex(wire);
        if (normalized is null)
            return ClientVersionMatch.None;

        // Обе версии встроенные: ничего не читается из конфига и не может «отключиться».
        var is21 = FixedTimeEquals(Builtin21Hash, normalized);
        var is207 = FixedTimeEquals(BuiltinHash, normalized);

        if (is21)
            return ClientVersionMatch.Builtin21;
        return is207 ? ClientVersionMatch.Builtin : ClientVersionMatch.None;
    }

    /// <summary>Человеческое описание набора для строки старта.</summary>
    public string Describe() =>
        $"{BuiltinVersion} и 2.1 (встроенные, настраивать нечего)";

    /// <summary>trim + uppercase; null — не 32 hex-символа.</summary>
    public static string? NormalizeHex(string? value)
    {
        var text = value?.Trim();
        if (text is null || text.Length != Md5HexLength)
            return null;

        foreach (var ch in text)
        {
            var isHex = ch is >= '0' and <= '9'
                        or >= 'a' and <= 'f'
                        or >= 'A' and <= 'F';
            if (!isHex)
                return null;
        }

        return text.ToUpperInvariant();
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        if (left.Length != right.Length)
            return false;

        var diff = 0;
        for (var i = 0; i < left.Length; i++)
            diff |= left[i] ^ right[i];
        return diff == 0;
    }
}
