using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Принятые версии клиента: ровно 2.07 (встроенная) + то, что перечислено в
/// <c>lan.acceptedVersions</c> / <c>lan.acceptedVersionHashes</c>.
/// </summary>
/// <remarks>
/// Главный инвариант — гейт не «открывается» сам: пустой конфиг пускает только 2.07,
/// добавление 2.1 не делает 2.06 допустимой. Сравнение — по uppercase hex, мусор в
/// конфиге не роняет сервер. Глобальный набор трогает только тест обоих входов
/// (коллекция <c>config-file</c>): остальные работают на локальных наборах и не мешают
/// параллельным тестам протокола.
/// </remarks>
[Collection("config-file")]
public sealed class AcceptedClientVersionsTests
{
    private const string Hash207 = "7F8A3CB21BF6C31961C634036D0CFAB6";
    private const string Hash206 = "9C08D5D96080EDBF4720031F88424DC3";
    private const string Hash21Live = "CFB79534874676F3389BF74ABBE2E80E";

    [Fact]
    public void DefaultConfig_Accepts207_AndRejects21And206()
    {
        var accepted = ClientVersionAcceptance.BuiltinOnly;

        Assert.Equal(ClientVersionMatch.Builtin, accepted.Match(Hash207));
        Assert.Equal(ClientVersionMatch.None, accepted.Match(Hash21Live));
        Assert.Equal(ClientVersionMatch.None, accepted.Match(Hash206));
        Assert.Equal(0, accepted.ConfiguredCount);
    }

    [Fact]
    public void ConfiguredRawHash_Accepts21WithoutTouching207()
    {
        var warnings = new List<string>();
        var accepted = ClientVersionAcceptance.Create(
            versions: null,
            hashes: new[] { Hash21Live },
            warn: warnings.Add);

        Assert.Empty(warnings);
        Assert.Equal(1, accepted.ConfiguredCount);
        Assert.Equal(ClientVersionMatch.ConfiguredHash, accepted.Match(Hash21Live));
        Assert.Equal(ClientVersionMatch.Builtin, accepted.Match(Hash207));
        Assert.Equal(ClientVersionMatch.None, accepted.Match(Hash206));
    }

    [Fact]
    public void ConfiguredVersionString_IsHashedLikeTheClient()
    {
        var accepted = ClientVersionAcceptance.Create(
            versions: new[] { "2.1" },
            hashes: null);

        // MD5("2.1"), а не «2.1» на проводе: клиент шлёт uppercase hex.
        Assert.Equal("08207D752D8A566368D1FD97B6142FA3", LobbyAuth.Md5Hex("2.1"));
        Assert.Equal(ClientVersionMatch.ConfiguredVersion, accepted.Match("08207d752d8a566368d1fd97b6142fa3"));
        Assert.Equal(ClientVersionMatch.Builtin, accepted.Match(Hash207));
        Assert.Equal(ClientVersionMatch.None, accepted.Match(Hash206));
    }

    [Fact]
    public void LowercaseAndWhitespace_AreNormalized()
    {
        var accepted = ClientVersionAcceptance.Create(
            versions: null,
            hashes: new[] { "  cfb79534874676f3389bf74abbe2e80e  " });

        Assert.Equal(ClientVersionMatch.ConfiguredHash, accepted.Match(" CFB79534874676F3389BF74ABBE2E80E "));
        Assert.Equal(ClientVersionMatch.Builtin, accepted.Match(" 7f8a3cb21bf6c31961c634036d0cfab6"));
        Assert.Null(ClientVersionAcceptance.NormalizeHex("CFB79534874676F3389BF74ABBE2E80"));
        Assert.Null(ClientVersionAcceptance.NormalizeHex("CFB79534874676F3389BF74ABBE2E80Z"));
    }

    [Fact]
    public void MalformedEntries_AreIgnoredWithWarning()
    {
        var warnings = new List<string>();
        var accepted = ClientVersionAcceptance.Create(
            versions: new[] { " ", "2.1" },
            hashes: new[] { "", "не-хеш", "CFB79534874676F3389BF74ABBE2E80" },
            warn: warnings.Add);

        Assert.Equal(4, warnings.Count); // пустая версия + пустой/кривой/короткий хеш
        Assert.Contains(warnings, w => w.Contains("acceptedVersionHashes", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("acceptedVersions", StringComparison.Ordinal));
        Assert.Equal(1, accepted.ConfiguredCount); // только строка "2.1"
        Assert.Equal(ClientVersionMatch.Builtin, accepted.Match(Hash207));
        Assert.Equal(ClientVersionMatch.None, accepted.Match(Hash21Live));
    }

    [Fact]
    public void DuplicateEntries_DoNotGrowTheSet()
    {
        var accepted = ClientVersionAcceptance.Create(
            versions: new[] { "2.1", " 2.1 " },
            hashes: new[] { Hash21Live, Hash21Live.ToLowerInvariant() });

        Assert.Equal(2, accepted.ConfiguredCount);
    }

    [Fact]
    public void BothLobbyJoinGates_UseTheAcceptedSet()
    {
        var previous = LobbyAuth.AcceptedVersions;
        try
        {
            LobbyAuth.ConfigureAcceptedVersions(
                versions: null,
                hashes: new[] { Hash21Live },
                warn: _ => { });

            Assert.Equal(ClientVersionMatch.Builtin, LobbyAuth.MatchVersion(Hash207));
            Assert.Equal(ClientVersionMatch.ConfiguredHash, LobbyAuth.MatchVersion(Hash21Live));
            Assert.False(LobbyAuth.IsAcceptedVersionHash(Hash206));

            // Оба входа (обычный и теневой) проверяют версию через этот же помощник:
            // LobbySession.cs — HandleJoinRequest и HandleShadowJoinRequest.
            Assert.True(LobbySession.IsJoinVersionAccepted(Request(Hash207)));
            Assert.True(LobbySession.IsJoinVersionAccepted(Request(Hash21Live)));
            Assert.False(LobbySession.IsJoinVersionAccepted(Request(Hash206)));
        }
        finally
        {
            LobbyAuth.ConfigureAcceptedVersions(
                versions: null,
                hashes: previous.ConfiguredHashes,
                warn: _ => { });
        }
    }

    private static JoinLobbyRequest Request(string versionHash) =>
        new(versionHash, LobbyAuth.AuthHash, new LobbyProfile { Name = "probe" });
}
