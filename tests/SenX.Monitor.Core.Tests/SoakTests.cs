using System;
using System.Collections.Generic;
using System.Globalization;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>
/// The Phase 2 gate, with no server needed. A whole day of frames, census passes and history pulls
/// goes through the real code as fast as it can run. Quasar's side is the real reader, pulling as it
/// will in production. A day needs to end with every second accounted for and nothing allocated by the worker, so
/// there is nothing it could leak. A leak of one small object a second would be megabytes over the day, far over the
/// limit below even on .NET Framework.
/// </summary>
public class SoakTests
{
    private const int Seconds = 24 * 60 * 60;
    private const int FramesPerSecond = 60;
    private const int PullEverySeconds = 30;
    private const int Stretches = 4;
    private const int MaxPullsToCatchUp = 100;

    // The runtime can allocate a little on this thread once, for itself. On .NET Framework, in about one run in four,
    // the counter moves by up to 15 KB at one moment. On .NET 10 it moves by a few hundred bytes to 8 KB in half the
    // full test runs, never when this test runs alone: inside 60 frames that take well under a millisecond, with no GC,
    // no exception and no second committed, at a different second each time, with every Monitor setting off. That's
    // the same late runtime work Allocation.Measure allows for. Monitor's own garbage would repeat: per frame it would
    // show in every one of the day's 86,400 seconds, per census pass or pull in thousands of them. So the day may have
    // at most two windows where the counter moved, and 64 KB in all.
    private const long MaxWorkerBytes = 64 * 1024;
    private const int MaxAllocatingWindows = 2;

    private readonly struct SoakWorld : ICensusSource
    {
        public int Snapshot() => 500;

        public void Visit(int index) => Census.AddGrid(1L + (index % 20), 50, 25);

        public void Finish()
        {
            for (int i = 1; i <= 40; i++)
                Census.AddPlayer(1000L + i, 1L + (i % 20), 30 + (i % 9));

            Census.SetFactionCount(20);
        }
    }

    private struct Totals
    {
        public long RollupsReceived;
        public long CensusReceived;
        public long DetailsReceived;
        public long Gaps;
        public long Repeats;
        public long LargestBatch;
        public long Unreadable;

        /// <summary>Bytes the worker itself allocated. The reader and this test's bookkeeping don't count.</summary>
        public long WorkerBytes;

        /// <summary>Where the first of those bytes came from, so a failure says where to look.</summary>
        public string? FirstAllocation;

        /// <summary>How many measured windows allocated anything. Garbage of Monitor's would make this thousands.</summary>
        public int AllocatingWindows;

        public void Count(long bytes, string where)
        {
            if (bytes != 0L)
            {
                FirstAllocation ??= where;
                AllocatingWindows++;
            }

            WorkerBytes += bytes;
        }
    }

    [Fact]
    public void A_day_of_running_loses_nothing_and_allocates_nothing()
    {
        TestSetup.Reset();
        FrameEngine.Initialize();
        FrameEngine.Start();
        HistoryWriter.StartedUtcTicks = 42L;

        var buffer = new byte[HistoryWriter.MaxBytes];
        var world = default(SoakWorld);
        var totals = default(Totals);

        long nextRollup = FrameEngine.Rollups.Head;
        long nextCensus = Census.Rows.Head;
        long nextDetail = Census.DetailSequence;
        long firstRollup = nextRollup;

        // Warm up, so anything allocated once isn't blamed on the soak.
        RunSeconds(120, ref world, buffer, ref nextRollup, ref nextCensus, ref nextDetail, ref totals);

        totals.WorkerBytes = 0L;
        totals.FirstAllocation = null;
        totals.AllocatingWindows = 0;

        for (int stretch = 0; stretch < Stretches; stretch++)
            RunSeconds(Seconds / Stretches, ref world, buffer, ref nextRollup, ref nextCensus, ref nextDetail, ref totals);

        long expectedRows = FrameEngine.Rollups.Head - firstRollup;

        // Nothing allocated means nothing for the GC to do on Monitor's account. Counting gen2 collections
        // here would measure the reader and the test host, which aren't in the game process on a real server.
        string allocated = "The worker allocated " + totals.WorkerBytes.ToString(CultureInfo.InvariantCulture) + " bytes in "
                           + totals.AllocatingWindows.ToString(CultureInfo.InvariantCulture) + " windows, first in " + totals.FirstAllocation + ".";
        Assert.True(totals.AllocatingWindows <= MaxAllocatingWindows, allocated);
        Assert.True(totals.WorkerBytes <= MaxWorkerBytes, allocated);
        Assert.True(totals.Gaps == 0L, totals.Gaps.ToString(CultureInfo.InvariantCulture) + " gaps in history.");
        Assert.True(totals.Repeats == 0L, totals.Repeats.ToString(CultureInfo.InvariantCulture) + " repeated rows.");
        Assert.True(totals.Unreadable == 0L, totals.Unreadable.ToString(CultureInfo.InvariantCulture) + " unreadable batches.");
        Assert.Equal(expectedRows, totals.RollupsReceived);
        Assert.Equal(Census.Rows.Head, nextCensus);
        Assert.True(totals.CensusReceived >= Seconds / Census.PeriodSeconds, "Got " + totals.CensusReceived.ToString(CultureInfo.InvariantCulture) + " census rows.");
        Assert.True(totals.DetailsReceived >= Seconds / Census.PeriodSeconds, "Got " + totals.DetailsReceived.ToString(CultureInfo.InvariantCulture) + " details.");
        Assert.True(totals.LargestBatch <= HistoryWriter.MaxBytes);
    }

    private static void OneFrame()
    {
        TreeCounters.Calls![Scope.Components] = 1L;
        TreeCounters.Add(Scope.Physics, 1000L);
        FrameEngine.OnFrameEnd(Clock.Now());
    }

    private static void RunSeconds(
        int seconds,
        ref SoakWorld world,
        byte[] buffer,
        ref long nextRollup,
        ref long nextCensus,
        ref long nextDetail,
        ref Totals totals)
    {
        for (int second = 1; second <= seconds; second++)
        {
            long allocated = GcProbe.AllocatedOnThread();

            for (int frame = 0; frame < FramesPerSecond; frame++)
                OneFrame();

            totals.Count(GcProbe.AllocatedOnThread() - allocated, "frames, second " + second.ToString(CultureInfo.InvariantCulture));

            allocated = GcProbe.AllocatedOnThread();
            FrameEngine.CommitSecondNow();
            totals.Count(GcProbe.AllocatedOnThread() - allocated, "commit, second " + second.ToString(CultureInfo.InvariantCulture));

            allocated = GcProbe.AllocatedOnThread();

            if (second % Census.PeriodSeconds == 0)
            {
                Census.MakeDue();
                do
                {
                    Census.Step(ref world, paused: false);
                }
                while (Census.Walking);
            }

            totals.Count(GcProbe.AllocatedOnThread() - allocated, "census, second " + second.ToString(CultureInfo.InvariantCulture));

            if (second % PullEverySeconds == 0)
                Pull(buffer, ref nextRollup, ref nextCensus, ref nextDetail, ref totals);
        }
    }

    // What Quasar's collector does: pull from where it got to, until it's caught up.
    private static void Pull(byte[] buffer, ref long nextRollup, ref long nextCensus, ref long nextDetail, ref Totals totals)
    {
        // Catching up takes a few batches at most. A pull that never ends should fail here, not hang.
        for (int attempt = 0; attempt < MaxPullsToCatchUp; attempt++)
        {
            int length;
            long allocated = GcProbe.AllocatedOnThread();

                length = HistoryWriter.Write(nextRollup, nextCensus, nextDetail, buffer, Sweep.Rows.Head, fromBlockTypes: Census.TypeRows.Head);

            totals.Count(GcProbe.AllocatedOnThread() - allocated, "history write");
            totals.LargestBatch = Math.Max(totals.LargestBatch, length);

            var bytes = new byte[length];
            Buffer.BlockCopy(buffer, 0, bytes, 0, length);

            // The base64 string is the one allocation a real pull can't avoid. It's short-lived and under the LOH limit.
            HistoryBatch? batch = HistoryReader.Read(Convert.FromBase64String(Convert.ToBase64String(bytes)));
            if (batch == null)
            {
                totals.Unreadable++;
                return;
            }

            if (batch.RollupFirst > nextRollup)
                totals.Gaps++;

            if (batch.RollupFirst < nextRollup)
                totals.Repeats++;

            totals.RollupsReceived += batch.Rollups.Count;
            totals.CensusReceived += batch.Census.Count;
            if (batch.HasDetail)
                totals.DetailsReceived++;

            nextRollup = batch.NextRollup;
            nextCensus = batch.NextCensus;
            nextDetail = batch.DetailSequence;

            if (nextRollup >= batch.RollupHead && nextCensus >= batch.CensusHead)
                return;
        }

        totals.Repeats++;
    }
}
