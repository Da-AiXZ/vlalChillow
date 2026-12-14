using System.Text;

namespace StandChillow.LanServer.Net.Lobby;

/// <summary>Чем именно принята версия клиента.</summary>
public enum ClientVersionMatch
{
    /// <summary>Хеш не принят — вход в лобби закрыт.</summary>
    None,

    /// <summary>Встроенная версия 2.07 (всегда принята).</summary>
    Builtin,

    /// <summary>Строка из <c>lan.acceptedVersions</c> (MD5 посчитан сервером).</summary>
    ConfiguredVersion,

    /// <summary>Сырой хеш из <c>lan.acceptedVersionHashes</c>.</summary>
    ConfiguredHash,
}

/// <summary>
/// Набор принятых хешей версии клиента: встроенная 2.07 + дополнительные версии
/// из <c>config.json</c>. Создаётся один раз на старте (и при <c>config reload</c>),
/// затем только читается — гейт лобби не парсит конфиг на каждый JoinRequest.
/// </summary>
/// <remarks>
/// <para>
/// Сравнение — по нормализованному uppercase hex, без выхода из цикла на первом
/// несовпадении (constant-time-ish): гейт не должен подсказывать, какой символ хеша
/// не сошёлся. Длина и формат проверяются до сравнения.
/// </para>
/// <para>
/// Кривые записи конфига не роняют сервер: пустая строка, не-32-hex и дубликаты
/// пропускаются с предупреждением через <c>warn</c>. Встроенная 2.07 добавить
/// нельзя «сломать»: она лежит отдельно и в конфиг не пишется.
/// </para>
/// </remarks>
public sealed class ClientVersionAcceptance
{
    private const int Md5HexLength = 32;

    private readonly string[] _hashes;
    private readonly Dictionary<string, string> _labels;

    private ClientVersionAcceptance(string[] hashes, Dictionary<string, string> labels)
    {
        _hashes = hashes;
        _labels = labels;
    }

    /// <summary>Встроенная версия (2.07): принята всегда.</summary>
    public static string BuiltinVersion => LobbyAuth.GameVersion;

    /// <summary>Хеш встроенной версии (2.07).</summary>
    public static string BuiltinHash => LobbyAuth.VersionHash;

    /// <summary>Сколько дополнительных записей реально принято (после валидации).</summary>
    public int ConfiguredCount => _hashes.Length;

    /// <summary>Все принятые хеши: сначала встроенный, затем дополнительные.</summary>
    public IReadOnlyList<string> Hashes
    {
        get
        {
            var all = new List<string>(_hashes.Length + 1) { BuiltinHash };
            all.AddRange(_hashes);
            return all;
        }
    }

    /// <summary>Только дополнительные хеши (без встроенной 2.07).</summary>
    public IReadOnlyList<string> ConfiguredHashes => _hashes;

    /// <summary>Набор только со встроенной 2.07 — дефолт без конфига.</summary>
    public static ClientVersionAcceptance BuiltinOnly { get; } =
        Create(null, null, null);

    /// <summary>
    /// Собирает набор из строк версий и сырых хешей. Никогда не бросает:
    /// плохие записи уходят в <paramref name="warn"/>, рабочие — в набор.
    /// </summary>
    public static ClientVersionAcceptance Create(
        IEnumerable<string>? versions,
        IEnumerable<string>? hashes,
        Action<string>? warn = null)
    {
        var accepted = new List<string>();
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);

        if (versions is not null)
        {
            foreach (var raw in versions)
            {
                var version = raw?.Trim() ?? string.Empty;
                if (version.Length == 0)
                {
                    warn?.Invoke("lan.acceptedVersions: пустая строка — пропущена");
                    continue;
                }

                var hash = LobbyAuth.Md5Hex(version);
                if (labels.TryAdd(hash, $"{version} (MD5)"))
                    accepted.Add(hash);
            }
        }

        if (hashes is not null)
        {
            foreach (var raw in hashes)
            {
                var text = raw?.Trim() ?? string.Empty;
                if (text.Length == 0)
                {
                    warn?.Invoke("lan.acceptedVersionHashes: пустая строка — пропущена");
                    continue;
                }

                var hash = NormalizeHex(text);
                if (hash is null)
                {
                    warn?.Invoke(
                        $"lan.acceptedVersionHashes: '{text}' — не 32 hex-символа, пропущено");
                    continue;
                }

                if (labels.TryAdd(hash, $"hash {hash}"))
                    accepted.Add(hash);
            }
        }

        return new ClientVersionAcceptance(accepted.ToArray(), labels);
    }

    /// <summary>Принят ли хеш с провода (trim + uppercase, затем сравнение).</summary>
    public bool IsAccepted(string? wire) => Match(wire) != ClientVersionMatch.None;

    /// <summary>Чем принят хеш с провода; <see cref="ClientVersionMatch.None"/> — отказ.</summary>
    public ClientVersionMatch Match(string? wire)
    {
        var normalized = NormalizeHex(wire);
        if (normalized is null)
            return ClientVersionMatch.None;

        // Проходим весь список без early-exit: время ответа не зависит от того,
        // на какой записи совпало (и совпало ли вообще).
        var configuredHit = false;
        foreach (var hash in _hashes)
            configuredHit |= FixedTimeEquals(hash, normalized);

        var builtinHit = FixedTimeEquals(BuiltinHash, normalized);

        if (!configuredHit && !builtinHit)
            return ClientVersionMatch.None;
        if (builtinHit)
            return ClientVersionMatch.Builtin;

        return _labels.TryGetValue(normalized, out var label)
               && label.StartsWith("hash ", StringComparison.Ordinal)
            ? ClientVersionMatch.ConfiguredHash
            : ClientVersionMatch.ConfiguredVersion;
    }

    /// <summary>Человеческое описание набора для строки старта.</summary>
    public string Describe()
    {
        var sb = new StringBuilder();
        sb.Append($"{BuiltinVersion} (встроенная)");
        if (_hashes.Length == 0)
        {
            sb.Append(" + 0 из конфига");
            return sb.ToString();
        }

        sb.Append($" + {_hashes.Length} из конфига: ");
        for (var i = 0; i < _hashes.Length; i++)
        {
            if (i > 0)
                sb.Append(", ");
            sb.Append(_labels.TryGetValue(_hashes[i], out var label) ? label : _hashes[i]);
        }

        return sb.ToString();
    }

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
