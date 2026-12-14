using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Режимы, которых нет в клиенте 2.1. Проверяем не константы, а вход человека:
/// то, что он напишет в /join, должно попасть под запрет через каталог режимов.
/// </summary>
public sealed class Lobby21ModesTests
{
    [Theory]
    [InlineData("esc")]
    [InlineData("escalation")]
    [InlineData("2v2alt")]
    [InlineData("allies-alt")]
    public void UnsupportedAliases_ResolveToUnsupportedMode(string alias)
    {
        Assert.True(GameModeCatalog.TryResolveMode(alias, out var mode));
        Assert.True(Lobby21.IsModeUnsupported21(mode.GameModeId));
    }

    [Theory]
    [InlineData("2v2")]
    [InlineData("duel")]
    [InlineData("tdm")]
    [InlineData("defuse")]
    [InlineData("comp")]
    public void OtherModes_StayAvailable(string alias)
    {
        Assert.True(GameModeCatalog.TryResolveMode(alias, out var mode));
        Assert.False(Lobby21.IsModeUnsupported21(mode.GameModeId));
    }

    [Theory]
    [InlineData("Senator", false, "[2.07] Senator")]
    [InlineData("влал", true, "[2.1] влал")]
    [InlineData("Nick With Space", true, "[2.1] Nick With Space")]
    public void VersionTag_IsAddedInFrontOfNick(string nick, bool is21, string expected)
    {
        Assert.Equal(expected, Lobby21.WithVersionTag(nick, is21));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ranked2v2")]
    public void EmptyOrOtherIds_AreNotUnsupported(string? modeId)
    {
        Assert.False(Lobby21.IsModeUnsupported21(modeId));
    }
}
