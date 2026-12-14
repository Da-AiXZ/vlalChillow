using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Проба-клиент на проводе: профиль ровно такой, какой сервер шлёт для своего слота.
/// 2.1 без аватара и агента остаётся «пустым игроком», 2.07-провод при этом не меняется.
/// </summary>
public sealed class ProbeProfileTests
{
    private sealed record Parsed(byte[]? Avatar, List<(string Key, LobbyVariant Value)> Props, int Length);

    /// <summary>Разбор того, что реально уходит в сокет (не сборка объекта, а байты).</summary>
    private static Parsed ParseWire(byte[] payload)
    {
        var r = new LobbyReader(payload);
        Assert.Equal((byte)LobbyOpcode.OpJoinLobbyRequest, r.ReadByte());
        r.ReadString(); // hash версии
        r.ReadString(); // hash авторизации
        r.ReadString(); // ник
        byte[]? avatar = r.ReadByte() != 0 ? r.ReadBytes(r.ReadInt32()) : null;
        var count = r.ReadInt16();
        var props = new List<(string, LobbyVariant)>(count);
        for (var i = 0; i < count; i++)
        {
            var key = r.ReadString();
            props.Add((key, r.ReadFzp()));
        }
        return new Parsed(avatar, props, payload.Length);
    }

    [Fact]
    public void Probe21_SendsServerAvatarAndLoadout()
    {
        var (avatar, props) = Lobby21.ProbeProfile(is21: true);
        var wire = ParseWire(LobbyCodec.BuildJoinRequest("YummyKitchen52", avatar, props));

        Assert.NotNull(wire.Avatar);
        Assert.Equal(Lobby21.ServerAvatar, wire.Avatar);
        var prop = Assert.Single(wire.Props);
        Assert.Equal("character_loadout", prop.Key);
        Assert.Equal(LobbyVariantKind.String, prop.Value.Kind);
        Assert.Contains("\"dkqi\":", prop.Value.String);
    }

    [Fact]
    public void Probe207_SendsNoAvatarAndNoProps()
    {
        var (avatar, props) = Lobby21.ProbeProfile(is21: false);
        var wire = ParseWire(LobbyCodec.BuildJoinRequest("207-probe", avatar, props));

        Assert.Null(wire.Avatar);
        Assert.Empty(wire.Props);
    }

    [Fact]
    public void ServerAvatar_IsRealJpeg()
    {
        var avatar = Lobby21.ServerAvatar;

        Assert.NotNull(avatar);
        Assert.True(avatar!.Length > 1000, $"аватар подозрительно мал: {avatar.Length}B");
        Assert.Equal(0xFF, avatar[0]);
        Assert.Equal(0xD8, avatar[1]);
    }

    [Fact]
    public void LoadoutCarriesAgentAndSide()
    {
        var (_, props) = Lobby21.ProbeProfile(is21: true);

        var loadout = Assert.Single(props!).Value.String!;
        // Сторона выбирается случайно, но одна из двух — как у серверного слота.
        Assert.True(loadout.Contains("\"dkqi\":1") || loadout.Contains("\"dkqi\":2"), loadout);
        Assert.Contains("\"dkqj\":", loadout);
        Assert.Contains("\"dkqk\":", loadout);
    }
}
