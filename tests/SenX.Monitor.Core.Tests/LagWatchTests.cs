using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

public class LagWatchTests
{
    private readonly List<(LagReason Reason, double Value)> _trips = new();
    private long _now;

    public LagWatchTests()
    {
        TestSetup.Reset();
        FrameEngine.Initialize();
        FrameEngine.Start();
        DetailController.Configure(new[] { Site.EntityBefore });
        Markers.Flush();

        // Well past any save an earlier test wrote, unless a test says otherwise.
        _now = Clock.Now() + (Clock.Frequency * 60L);
        LagWatch.Tripped = (reason, value) => _trips.Add((reason, value));
    }

    private void Second(uint frames = 60U, uint p95Ms = 10U, uint worstMs = 16U)
    {
        var row = new RollupRecord
        {
            Frames = frames,
            SimulatedFrames = frames,
            WindowUnits = (uint)Clock.UnitsPerSecond,
            FrameP95 = p95Ms * 10000U,
            FrameMax = worstMs * 10000U,
        };

        LagWatch.OnSecond(ref row, _now);
        _now += Clock.Frequency;
    }

    private void SlowSeconds(int count)
    {
        for (int i = 0; i < count; i++)
            Second(frames: 30U);
    }

    [Fact]
    public void Sim_speed_staying_low_trips_it()
    {
        SlowSeconds(5);

        (LagReason reason, double value) = Assert.Single(_trips);
        Assert.Equal(LagReason.SimSpeed, reason);
        Assert.Equal(0.5d, value, 6);
    }

    [Fact]
    public void One_second_short_doesnt()
    {
        SlowSeconds(4);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Slow_seconds_from_before_an_idle_time_dont_count_after_it()
    {
        SlowSeconds(4);
        LagWatch.OnIdle();
        SlowSeconds(4);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Lag_is_over_once_the_server_has_nothing_to_run()
    {
        SlowSeconds(5);
        Assert.True(LagWatch.AwaitingRecovery);

        LagWatch.OnIdle();

        Assert.False(LagWatch.AwaitingRecovery);
    }

    [Fact]
    public void A_good_second_starts_the_count_again()
    {
        SlowSeconds(4);
        Second();
        SlowSeconds(4);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Lag_that_carries_on_doesnt_trip_again_without_recovering()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        SlowSeconds(5);
        Assert.Single(_trips);
        Assert.True(LagWatch.AwaitingRecovery);

        // Long past the cooldown, and still lagging the whole time.
        SlowSeconds(600);
        Assert.Single(_trips);
    }

    [Fact]
    public void Sim_speed_between_the_limits_isnt_recovery()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        SlowSeconds(5);

        // 0.93: over the trip limit of 0.9, but not over the recovery limit of 0.95.
        for (int i = 0; i < 100; i++)
            Second(frames: 56U);

        SlowSeconds(10);

        Assert.Single(_trips);
        Assert.True(LagWatch.AwaitingRecovery);
    }

    [Fact]
    public void Recovering_rearms_it()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        SlowSeconds(5);
        Second();
        Assert.False(LagWatch.AwaitingRecovery);

        // The cooldown is only the least gap between runs.
        _now += Clock.Frequency * 60L;
        SlowSeconds(5);

        Assert.Equal(2, _trips.Count);
    }

    [Fact]
    public void Lag_after_recovery_trips_again_inside_the_old_cooldown()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 300 };

        SlowSeconds(5);

        // Recovered during the cooldown, which counts.
        Second();
        Second();

        // 400 s after the first trip: inside the old 900 s cooldown, past the new 300 s one.
        _now += Clock.Frequency * 393L;
        SlowSeconds(5);

        Assert.Equal(2, _trips.Count);
    }

    [Fact]
    public void Recovery_doesnt_skip_the_cooldown()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 300 };

        SlowSeconds(5);
        Second();
        SlowSeconds(20);

        Assert.Single(_trips);
    }

    [Fact]
    public void The_hold_time_counts_again_after_recovery()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        SlowSeconds(5);
        SlowSeconds(70);
        Second();

        // Slow seconds before the recovery don't count toward the next trip.
        SlowSeconds(4);
        Assert.Single(_trips);

        SlowSeconds(1);
        Assert.Equal(2, _trips.Count);
    }

    [Fact]
    public void A_spike_needs_no_recovery()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        Second(worstMs: 1500U);
        Assert.False(LagWatch.AwaitingRecovery);

        _now += Clock.Frequency * 61L;
        Second(worstMs: 1500U);

        Assert.Equal(2, _trips.Count);
    }

    [Fact]
    public void A_spike_keeps_its_cooldown()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };

        Second(worstMs: 1500U);
        Second(worstMs: 1500U);

        Assert.Single(_trips);
    }

    [Fact]
    public void Frame_time_is_off_until_its_set()
    {
        for (int i = 0; i < 10; i++)
            Second(p95Ms: 100U);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Frame_time_trips_it_once_set()
    {
        LagWatch.Limits = new LagLimits { FrameP95AboveMs = 20d };

        for (int i = 0; i < 5; i++)
            Second(p95Ms: 25U);

        (LagReason reason, double value) = Assert.Single(_trips);
        Assert.Equal(LagReason.FrameTime, reason);
        Assert.Equal(25d, value, 6);
    }

    [Fact]
    public void A_spike_trips_it_straight_away()
    {
        Second(worstMs: 1500U);

        (LagReason reason, double value) = Assert.Single(_trips);
        Assert.Equal(LagReason.Spike, reason);
        Assert.Equal(1500d, value, 6);
    }

    [Fact]
    public void A_spike_of_zero_means_off()
    {
        LagWatch.Limits = new LagLimits { SpikeMs = 0d };

        Second(worstMs: 5000U);

        Assert.Empty(_trips);
    }

    [Fact]
    public void A_save_about_to_be_written_isnt_a_spike()
    {
        Markers.NoteSave(succeeded: true);

        Second(worstMs: 5000U);

        Assert.Empty(_trips);
        Markers.Flush();
    }

    [Fact]
    public void A_save_just_written_isnt_a_spike()
    {
        Markers.NoteSave(succeeded: true);
        Markers.Flush();
        _now = Clock.Now();

        Second(worstMs: 5000U);

        Assert.Empty(_trips);
    }

    [Fact]
    public void A_spike_long_after_a_save_counts()
    {
        Markers.NoteSave(succeeded: true);
        Markers.Flush();
        _now = Clock.Now() + (Clock.Frequency * 10L);

        Second(worstMs: 5000U);

        Assert.Single(_trips);
    }

    [Fact]
    public void A_spike_just_after_a_spawn_is_a_join_hitch_not_lag()
    {
        var hitches = new List<double>();
        LagWatch.JoinHitch = ms => hitches.Add(ms);
        Markers.NoteSpawn();
        _now = Clock.Now() + (Clock.Frequency * 6L);
        long marked = Markers.Rows.Head;

        Second(worstMs: 6000U);

        Assert.Empty(_trips);
        Assert.Equal(6000d, Assert.Single(hitches), 6);
        Assert.Equal(marked + 1, Markers.Rows.Head);
    }

    [Fact]
    public void A_join_hitch_leaves_the_cooldown_for_real_lag()
    {
        Markers.NoteSpawn();
        _now = Clock.Now() + (Clock.Frequency * 6L);
        Second(worstMs: 6000U);

        _now += Clock.Frequency * 20L;
        Second(worstMs: 1500U);

        (LagReason reason, _) = Assert.Single(_trips);
        Assert.Equal(LagReason.Spike, reason);
    }

    [Fact]
    public void A_spike_after_the_grace_is_lag_again()
    {
        LagWatch.Limits = new LagLimits { JoinGraceSeconds = 15 };
        Markers.NoteSpawn();
        _now = Clock.Now() + (Clock.Frequency * 16L);

        Second(worstMs: 6000U);

        Assert.Single(_trips);
    }

    [Fact]
    public void A_grace_of_zero_treats_a_join_spike_as_lag()
    {
        LagWatch.Limits = new LagLimits { JoinGraceSeconds = 0 };
        Markers.NoteSpawn();

        // Past an earlier test's save grace, and well inside the default join grace.
        _now = Clock.Now() + (Clock.Frequency * 5L);

        Second(worstMs: 6000U);

        Assert.Single(_trips);
    }

    [Fact]
    public void A_players_spawn_opens_the_grace()
    {
        Markers.NoteCharacterSpawn(npc: false, steamId: 76561198000000001UL, serialId: 0);
        _now = Clock.Now() + (Clock.Frequency * 6L);

        Second(worstMs: 6000U);

        Assert.Empty(_trips);
    }

    [Theory]
    [InlineData(true, 0UL, 0)] // An NPC identity, as MES and other mods spawn
    [InlineData(false, 0UL, 0)] // An identity with no player
    [InlineData(false, 90000000000000001UL, 3)] // One of the game's bots, on the server's Steam id
    [InlineData(true, 76561198000000001UL, 0)] // Marked NPC whatever else it has
    public void An_npc_spawn_doesnt_open_the_grace(bool npc, ulong steamId, int serialId)
    {
        Markers.NoteCharacterSpawn(npc, steamId, serialId);
        _now = Clock.Now() + (Clock.Frequency * 6L);

        Second(worstMs: 6000U);

        Assert.Equal(LagReason.Spike, Assert.Single(_trips).Reason);
    }

    [Fact]
    public void Only_game_thread_frames_can_trip_it()
    {
        LagWatch.Limits = new LagLimits { FrameP95AboveMs = 20d };

        // Network and worker figures share the row, and none of them is lag on its own.
        for (int i = 0; i < 30; i++)
        {
            var row = new RollupRecord
            {
                Frames = 60U,
                SimulatedFrames = 60U,
                WindowUnits = (uint)Clock.UnitsPerSecond,
                FrameP95 = 10U * 10000U,
                FrameMax = 16U * 10000U,
            };
            FillOtherThreads(ref row);

            LagWatch.OnSecond(ref row, _now);
            _now += Clock.Frequency;
        }

        Assert.Empty(_trips);
    }

    // Every other field set high: network, RPCs, worker-thread scope time, GC and the other percentiles.
    private static void FillOtherThreads(ref RollupRecord row)
    {
        var frames = new RollupRecord
        {
            Frames = row.Frames,
            SimulatedFrames = row.SimulatedFrames,
            WindowUnits = row.WindowUnits,
            FrameP95 = row.FrameP95,
            FrameMax = row.FrameMax,
        };

        Span<RollupRecord> filled = stackalloc RollupRecord[1];
        MemoryMarshal.AsBytes(filled).Fill(0x7F);
        row = filled[0];

        row.Frames = frames.Frames;
        row.SimulatedFrames = frames.SimulatedFrames;
        row.WindowUnits = frames.WindowUnits;
        row.FrameP95 = frames.FrameP95;
        row.FrameMax = frames.FrameMax;
    }

    [Fact]
    public void Low_sim_speed_after_a_spawn_is_still_lag()
    {
        Markers.NoteSpawn();
        _now = Clock.Now();

        SlowSeconds(5);

        Assert.Equal(LagReason.SimSpeed, Assert.Single(_trips).Reason);
    }

    [Fact]
    public void Switching_it_off_stops_it()
    {
        LagWatch.Limits = new LagLimits { Enabled = false };

        SlowSeconds(10);
        Second(worstMs: 5000U);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Nothing_trips_before_detail_has_started()
    {
        DetailController.Configure(Array.Empty<int>());

        SlowSeconds(10);

        Assert.Empty(_trips);
    }

    [Fact]
    public void A_runs_own_cost_isnt_lag()
    {
        Assert.Equal(CaptureStart.Started, Capture.TryStart(60, null, _ => { }));

        SlowSeconds(10);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Recovery_during_a_run_counts()
    {
        LagWatch.Limits = new LagLimits { CooldownSeconds = 60 };
        SlowSeconds(5);
        Assert.Single(_trips);

        // The trip's run is measuring, and sim speed recovers while it does.
        Assert.Equal(CaptureStart.Started, Capture.TryStart(60, null, _ => { }));
        Second();
        Assert.False(LagWatch.AwaitingRecovery);

        // Lag that comes back after the run and the cooldown is a new alert, not the first one going on.
        Capture.ResetForTests();
        _now += Clock.Frequency * 60L;
        SlowSeconds(5);

        Assert.Equal(2, _trips.Count);
    }

    [Fact]
    public void Slow_seconds_during_a_run_dont_count_afterwards()
    {
        Assert.Equal(CaptureStart.Started, Capture.TryStart(60, null, _ => { }));
        SlowSeconds(4);

        Capture.ResetForTests();
        SlowSeconds(4);

        Assert.Empty(_trips);
    }

    [Fact]
    public void Nobody_listening_is_not_a_fault()
    {
        LagWatch.Tripped = null;

        Exception? thrown = Record.Exception(() => SlowSeconds(10));

        Assert.Null(thrown);
        Assert.False(LagWatch.AwaitingRecovery);
    }

    [Fact]
    public void Checking_a_second_allocates_nothing()
    {
        long bytes = Allocation.Measure(() =>
        {
            for (int i = 0; i < 1000; i++)
                Second();
        });

        Assert.Equal(0L, bytes);
    }
}
