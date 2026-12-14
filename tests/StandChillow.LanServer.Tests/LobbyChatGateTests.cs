using System;
using System.Collections.Generic;
using StandChillow.LanServer.Net.Lobby;
using Xunit;

namespace StandChillow.LanServer.Tests;

/// <summary>
/// Очередь серверного чата на время загрузки лобби у клиента.
/// </summary>
/// <remarks>
/// Клиент 2.1 теряет кадры чата, отправленные сразу после <c>JoinResponse</c>: экран
/// ещё строится. Очередь держит текст до сигнала от клиента либо до аварийного таймера.
/// Тесты фиксируют поведение с точки зрения игрока: «строки пришли, по порядку, не
/// раньше прогрева и не потерялись», а не факт вызова методов.
/// </remarks>
public sealed class LobbyChatGateTests
{
    private static readonly DateTime T0 = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Min = TimeSpan.FromSeconds(1.2);

    private static byte[] Frame(byte marker) => new[] { (byte)LobbyOpcode.OpChatMessageEvent, marker };

    [Fact]
    public void ArmedPeerTextIsHeldInsteadOfSent()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("p", T0, Min, TimeSpan.FromSeconds(1.35));

        Assert.True(gate.IsArmed("p"));
        Assert.True(gate.TryHold("p", Frame(1)));
        Assert.True(gate.TryHold("p", Frame(2)));
        Assert.Equal(2, gate.CountPending("p"));

        // Раньше прогрева не отдаём даже по сигналу клиента.
        Assert.Empty(gate.NoteAlive("p", T0 + TimeSpan.FromMilliseconds(300)));
        Assert.Equal(2, gate.CountPending("p"));
    }

    [Fact]
    public void SignalAfterWarmupDeliversInOriginalOrder()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("p", T0, Min, TimeSpan.FromSeconds(4));
        gate.TryHold("p", Frame(1));
        gate.TryHold("p", Frame(2));
        gate.TryHold("p", Frame(3));

        var frames = gate.NoteAlive("p", T0 + TimeSpan.FromSeconds(1.3));

        Assert.Equal(3, frames.Count);
        Assert.Equal(1, frames[0][1]);
        Assert.Equal(2, frames[1][1]);
        Assert.Equal(3, frames[2][1]);
        Assert.False(gate.IsArmed("p"));
        Assert.Equal(0, gate.CountPending("p"));
    }

    [Fact]
    public void SlowClientStillGetsTextByFallbackTimer()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("p", T0, Min, TimeSpan.FromSeconds(4));
        gate.TryHold("p", Frame(7));

        Assert.Empty(gate.DueKeys(T0 + TimeSpan.FromSeconds(3)));
        Assert.Equal(new List<string> { "p" }, gate.DueKeys(T0 + TimeSpan.FromSeconds(4)));

        var frames = gate.Take("p");
        Assert.Single(frames);
        Assert.Equal(7, frames[0][1]);
        Assert.Empty(gate.Take("p"));
    }

    [Fact]
    public void PeerThatLeftWhileLoadingLeavesNoQueue()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("p", T0, Min, TimeSpan.FromSeconds(4));
        gate.TryHold("p", Frame(1));

        gate.Forget("p");

        Assert.False(gate.IsArmed("p"));
        Assert.Equal(0, gate.ArmedCount);
        Assert.False(gate.TryHold("p", Frame(2)));
        Assert.Empty(gate.NoteAlive("p", T0 + TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void PeerOutsideWarmupIsSentImmediately()
    {
        var gate = new LobbyChatGate<string>();
        Assert.False(gate.TryHold("p", Frame(1)));
        Assert.Equal(0, gate.ArmedCount);
    }

    [Fact]
    public void SecondJoinRestartsWarmupAndDropsStaleText()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("p", T0, Min, TimeSpan.FromSeconds(1.35));
        gate.TryHold("p", Frame(1));

        // Человек перезашёл: старые строки к новому экрану не относятся.
        gate.Arm("p", T0 + TimeSpan.FromSeconds(5), Min, TimeSpan.FromSeconds(1.35));
        Assert.Equal(0, gate.CountPending("p"));
        gate.TryHold("p", Frame(2));

        Assert.Empty(gate.NoteAlive("p", T0 + TimeSpan.FromSeconds(5.5)));
        var frames = gate.NoteAlive("p", T0 + TimeSpan.FromSeconds(6.3));
        Assert.Single(frames);
        Assert.Equal(2, frames[0][1]);
    }

    [Fact]
    public void FallbackNeverFiresBeforeWarmup()
    {
        var gate = new LobbyChatGate<string>();
        // Таймер короче прогрева — не должен выдать текст раньше Min.
        gate.Arm("p", T0, Min, TimeSpan.FromMilliseconds(100));
        gate.TryHold("p", Frame(1));

        Assert.Empty(gate.DueKeys(T0 + TimeSpan.FromMilliseconds(500)));
        Assert.Single(gate.DueKeys(T0 + TimeSpan.FromSeconds(1.2)));
    }

    [Fact]
    public void PeersDoNotAffectEachOther()
    {
        var gate = new LobbyChatGate<string>();
        gate.Arm("slow", T0, Min, TimeSpan.FromSeconds(4));
        gate.Arm("fast", T0, Min, TimeSpan.FromSeconds(1.35));
        gate.TryHold("slow", Frame(1));
        gate.TryHold("fast", Frame(2));

        var fast = gate.NoteAlive("fast", T0 + TimeSpan.FromSeconds(1.3));
        Assert.Single(fast);
        Assert.Equal(1, gate.CountPending("slow"));
        Assert.True(gate.IsArmed("slow"));
    }
}
