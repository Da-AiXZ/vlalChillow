using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Память «этот адрес — клиент 2.1». Ключ — адрес пира, ник не участвует: иначе 2.07-клиент
/// с тем же ником, что и вышедший 2.1, получал бы 2.1-карту и падал на «Failed to find level».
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
    public void AddressJoinedWith21_IsTreatedAs21()
    {
        Client21Registry.Set("192.168.1.5", true);

        Assert.True(Client21Registry.Is21("192.168.1.5"));
    }

    [Fact]
    public void UnknownAddress_Is207()
    {
        Client21Registry.Set("192.168.1.5", true);

        Assert.False(Client21Registry.Is21("192.168.1.6"));
        Assert.False(Client21Registry.Is21(null));
        Assert.False(Client21Registry.Is21(""));
        Assert.False(Client21Registry.Is21("   "));
    }

    [Fact]
    public void SameAddressJoiningWith207_Overwrites21()
    {
        Client21Registry.Set("192.168.1.5", true);
        Client21Registry.Set("192.168.1.5", false);

        Assert.False(Client21Registry.Is21("192.168.1.5"));
    }

    [Fact]
    public void NickChangeDoesNotMatter_BecauseNickIsNotTheKey()
    {
        // 2.1-клиент зашёл, вышел и вернулся 2.07 с другим ником — с того же адреса.
        Client21Registry.Set("192.168.1.5", true);
        Client21Registry.Set("192.168.1.5", false);

        Assert.False(Client21Registry.Is21("192.168.1.5"));
        // Другой 2.1-клиент рядом продолжает получать своё.
        Client21Registry.Set("192.168.1.7", true);
        Assert.True(Client21Registry.Is21("192.168.1.7"));
    }

    [Fact]
    public void EntryExpires_AfterTtl()
    {
        var now = Start;
        Client21Registry.SetClock(() => now);
        Client21Registry.Set("192.168.1.5", true);
        now = now.AddHours(5);

        Assert.False(Client21Registry.Is21("192.168.1.5"));
    }
}
