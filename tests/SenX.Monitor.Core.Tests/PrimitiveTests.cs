using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

public class PrimitiveTests
{
    public PrimitiveTests() => TestSetup.Reset();

    [Fact]
    public void Log2_is_exact_around_every_power_of_two()
    {
        for (int shift = 0; shift < 64; shift++)
        {
            ulong power = 1UL << shift;
            Assert.Equal(shift, Bits.Log2(power));

            if (shift > 0)
                Assert.Equal(shift - 1, Bits.Log2(power - 1));

            if (shift > 1)
                Assert.Equal(shift, Bits.Log2(power + 1));
        }
    }

    [Fact]
    public void Clock_treats_negative_durations_as_zero()
    {
        Assert.Equal(0L, Clock.ToUnits(-5L));
        Assert.Equal(0L, Clock.ToUnits(0L));
    }

    [Fact]
    public void Clock_converts_one_second_to_ten_million_units()
    {
        long units = Clock.ToUnits(Stopwatch.Frequency);
        Assert.InRange(units, Clock.UnitsPerSecond - 1, Clock.UnitsPerSecond + 1);
    }

    [Fact]
    public void A_new_table_is_empty()
    {
        OpenTable<KeySlot> table = new OpenTable<KeySlot>(1024);

        for (int i = 0; i < table.Capacity; i++)
            Assert.Equal(0L, table.At(i).Key);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(1023)]
    public void Clearing_slots_covers_exactly_the_requested_slots(int count)
    {
        OpenTable<KeySlot> table = new OpenTable<KeySlot>(2048);
        for (int i = 0; i < count + 16; i++)
            table.At(i).Samples = 0xAB;

        table.ClearSlots(0, count);

        for (int i = 0; i < count; i++)
            Assert.Equal(0U, table.At(i).Samples);
        for (int i = count; i < count + 16; i++)
            Assert.Equal(0xABU, table.At(i).Samples);
    }

    [Fact]
    public void Gates_start_closed_and_clamp_their_shift()
    {
        Assert.Equal(Gates.Closed, Gates.Read(5));

        Gates.Open(5, 3);
        Assert.Equal(3, Gates.Read(5));

        Gates.Open(5, 99);
        Assert.Equal(Gates.MaxShift, Gates.Read(5));

        Gates.Open(5, -1);
        Assert.Equal(0, Gates.Read(5));

        Gates.Close(5);
        Assert.Equal(Gates.Closed, Gates.Read(5));
    }

    [Fact]
    public void Slot_layouts_match_the_design()
    {
        Assert.Equal(96, Marshal.SizeOf<EntitySlot>());
        Assert.Equal(40, Marshal.SizeOf<KeySlot>());
        Assert.Equal(32, Marshal.SizeOf<SlowEntry>());
        Assert.Equal(EntitySlot.Size, Marshal.SizeOf<EntitySlot>());
        Assert.Equal(KeySlot.Size, Marshal.SizeOf<KeySlot>());
        Assert.Equal(SlowEntry.Size, Marshal.SizeOf<SlowEntry>());

        // The key stays first, and the phases keep the place the fixed buffer had.
        Assert.Equal(0, (int)Marshal.OffsetOf<EntitySlot>(nameof(EntitySlot.Id)));
        Assert.Equal(0, (int)Marshal.OffsetOf<KeySlot>(nameof(KeySlot.Key)));
        Assert.Equal(40, (int)Marshal.OffsetOf<EntitySlot>(nameof(EntitySlot.PhaseTicks)));
        Assert.Equal(Phase.Count * sizeof(long), Marshal.SizeOf<PhaseColumns>());
    }

    [Fact]
    public void Each_phase_has_its_own_column()
    {
        var phases = default(PhaseColumns);

        for (int phase = 0; phase < Phase.Count; phase++)
            phases.Add(phase, phase + 1L);

        for (int phase = 0; phase < Phase.Count; phase++)
            Assert.Equal(phase + 1L, phases[phase]);

        Assert.Throws<ArgumentOutOfRangeException>(() => phases[Phase.Count]);
    }

    [Fact]
    public void Each_scope_has_its_own_column()
    {
        var scopes = default(ScopeColumns);

        for (int scope = 0; scope < Scope.Count; scope++)
            scopes[scope] = (uint)(scope * 3 + 1);

        for (int scope = 0; scope < Scope.Count; scope++)
            Assert.Equal((uint)(scope * 3 + 1), scopes[scope]);

        Assert.Equal(Scope.Count, ScopeColumns.Count);
        Assert.Equal(Scope.Count * sizeof(uint), Marshal.SizeOf<ScopeColumns>());
        Assert.Throws<ArgumentOutOfRangeException>(() => scopes[Scope.Count]);
    }

    [Fact]
    public void Default_layout_fits_the_memory_budget()
    {
        // 32 workers is a 16 core server. Merge space still has to fit under the 96 MB budget. The Who allocates table is made apart from this layout and adds about 7 MB.
        long bytes = DetailLayout.Default(32).TotalBytes;
        Assert.True(bytes < 96L * 1024 * 1024, $"Layout needs {(bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)} MB.");
    }
}
