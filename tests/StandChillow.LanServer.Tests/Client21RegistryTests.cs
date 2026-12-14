using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Версия клиента — индивидуальная и по каждому входу. Ключ — ник: он единственный
/// общий признак между лобби и матч-каналом (разные сокеты). Адрес не годится — два
/// клиента на одном телефоне делят IP.
/// </summary>
[Collection("client21-registry")]
public sealed class Client21RegistryTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

    public Client21RegistryTests()
    {
        Client21Registry.Clear();
        Client21Registry.SetClock(() => Start);
    }

    public void Dispose()
    {
        Client21Registry.Clear();
        Client21Registry.SetClock(null);
    }

    [Fact]
    public void PlayerJoinedWith21_IsTreatedAs21()
    {
        Client21Registry.Set("YummyKitchen52", true);

        Assert.True(Client21Registry.Is21("YummyKitchen52"));
    }

    [Fact]
    public void UnknownPlayer_Is207()
    {
        Client21Registry.Set("YummyKitchen52", true);

        Assert.False(Client21Registry.Is21("GrittyBomber79"));
        Assert.False(Client21Registry.Is21(null));
        Assert.False(Client21Registry.Is21(""));
    }

    [Fact]
    public void SameNickRejoiningWith207_SwitchesTo207()
    {
        Client21Registry.Set("YummyKitchen52", true);
        Client21Registry.Set("YummyKitchen52", false);

        Assert.False(Client21Registry.Is21("YummyKitchen52"));
    }

    [Fact]
    public void SameNickRejoiningWith21_SwitchesBackTo21()
    {
        Client21Registry.Set("YummyKitchen52", false);
        Client21Registry.Set("YummyKitchen52", true);

        Assert.True(Client21Registry.Is21("YummyKitchen52"));
    }

    [Fact]
    public void HundredPlayersOnDifferentVersions_DoNotInterfere()
    {
        // Половина сервера на 2.1, половина на 2.07 — у каждого своя запись.
        for (var i = 0; i < 100; i++)
            Client21Registry.Set($"player{i}", is21: i % 2 == 0);

        for (var i = 0; i < 100; i++)
            Assert.Equal(i % 2 == 0, Client21Registry.Is21($"player{i}"));

        Assert.Equal(100, Client21Registry.Count);
    }

    [Fact]
    public void NickIsMatchedRegardlessOfCaseAndSpaces()
    {
        Client21Registry.Set("  Yummy Kitchen 52 ", true);

        Assert.True(Client21Registry.Is21("yummy kitchen 52"));
    }

    [Fact]
    public void EntryExpires_AfterTtl()
    {
        var now = Start;
        Client21Registry.SetClock(() => now);
        Client21Registry.Set("YummyKitchen52", true);
        now = now.AddHours(9);

        Assert.False(Client21Registry.Is21("YummyKitchen52"));
    }
}
