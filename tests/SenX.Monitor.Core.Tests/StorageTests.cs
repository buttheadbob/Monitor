using System;
using System.Globalization;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

public class StorageTests
{
    public StorageTests() => TestSetup.Reset();

    private static void Write(RecordRing<long> ring, long value)
    {
        ring.Reserve() = value;
        ring.Commit();
    }

    [Fact]
    public void Ring_rejects_a_capacity_that_is_not_a_power_of_two() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new RecordRing<long>(100));

    [Fact]
    public void Ring_returns_what_was_written_in_order()
    {
        var ring = new RecordRing<long>(16);
        for (long i = 0; i < 10; i++)
            Write(ring, i * 3);

        long value;
        for (long i = 0; i < 10; i++)
        {
            Assert.True(ring.TryCopy(i, out value));
            Assert.Equal(i * 3, value);
        }
    }

    [Fact]
    public void Ring_refuses_records_not_written_yet()
    {
        var ring = new RecordRing<long>(16);
        Write(ring, 1L);

        long value;
        Assert.False(ring.TryCopy(1L, out value));
        Assert.False(ring.TryCopy(-1L, out value));
    }

    [Fact]
    public void Ring_refuses_overwritten_records_rather_than_returning_wrong_ones()
    {
        var ring = new RecordRing<long>(16);
        for (long i = 0; i < 100; i++)
            Write(ring, i);

        long value;
        Assert.False(ring.TryCopy(10L, out value));
        Assert.Equal(100L - 16L + 2L, ring.Oldest);
        Assert.True(ring.TryCopy(ring.Oldest, out value));
        Assert.Equal(ring.Oldest, value);
    }

    [Fact]
    public void Histogram_buckets_rise_with_value_and_contain_it()
    {
        int previous = -1;
        for (long value = 0; value < 2_000_000; value = value * 11 / 10 + 1)
        {
            int bucket = LogHistogram.BucketFor(value);
            Assert.True(bucket >= previous);
            Assert.True(LogHistogram.LowerBound(bucket) <= value);
            Assert.True(bucket + 1 == LogHistogram.BucketCount || LogHistogram.LowerBound(bucket + 1) > value);
            previous = bucket;
        }
    }

    [Fact]
    public void Histogram_handles_extreme_values()
    {
        Assert.Equal(0, LogHistogram.BucketFor(-5L));
        Assert.Equal(LogHistogram.BucketCount - 1, LogHistogram.BucketFor(long.MaxValue));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.95)]
    [InlineData(0.99)]
    public void Histogram_percentiles_are_within_resolution(double quantile)
    {
        var histogram = new LogHistogram();
        for (long value = 1; value <= 100_000; value++)
            histogram.Record(value);

        double expected = quantile * 100_000;
        double actual = histogram.Percentile(quantile);
        Assert.InRange(actual, expected * 0.93, expected * 1.07);
    }

    [Fact]
    public void Histogram_is_empty_after_clear()
    {
        var histogram = new LogHistogram();
        histogram.Record(100L);
        histogram.Clear();

        Assert.Equal(0L, histogram.Count);
        Assert.Equal(0L, histogram.Percentile(0.5));
    }

    private static uint[] Series(int rows, int columns, int seed)
    {
        var random = new Random(seed);
        var data = new uint[rows * columns];
        var level = new double[columns];

        for (int c = 0; c < columns; c++)
            level[c] = random.Next(5, 4000);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
                data[r * columns + c] = (uint)(level[c] * (0.9 + random.NextDouble() * 0.2));
        }

        return data;
    }

    [Fact]
    public void Codec_round_trips_a_time_series()
    {
        const int rows = 30;
        const int columns = 40;
        uint[] source = Series(rows, columns, 8);
        var decoded = new uint[source.Length];
        var encoded = new byte[source.Length * 5];
        var writePrevious = new uint[columns];
        var readPrevious = new uint[columns];

        int length = DeltaCodec.Encode(source, rows, columns, writePrevious, encoded);
        Assert.True(length > 0);
        Assert.True(DeltaCodec.Decode(encoded.AsSpan(0, length), rows, columns, readPrevious, decoded));

        Assert.Equal(source, decoded);
    }

    [Fact]
    public void Codec_survives_the_largest_possible_swings()
    {
        uint[] source = { 0u, uint.MaxValue, 0u, uint.MaxValue, 1u, uint.MaxValue - 1 };
        var decoded = new uint[source.Length];
        var encoded = new byte[64];
        var writePrevious = new uint[1];
        var readPrevious = new uint[1];

        int length = DeltaCodec.Encode(source, source.Length, 1, writePrevious, encoded);
        Assert.True(length > 0);
        Assert.True(DeltaCodec.Decode(encoded.AsSpan(0, length), source.Length, 1, readPrevious, decoded));

        Assert.Equal(source, decoded);
    }

    [Fact]
    public void Codec_batches_continue_from_the_previous_row()
    {
        const int columns = 8;
        uint[] source = Series(10, columns, 9);
        var decoded = new uint[source.Length];
        var encoded = new byte[source.Length * 5];
        var writePrevious = new uint[columns];
        var readPrevious = new uint[columns];

        int first = DeltaCodec.Encode(source, 6, columns, writePrevious, encoded);
        int second = DeltaCodec.Encode(source.AsSpan(6 * columns), 4, columns, writePrevious, encoded.AsSpan(first));

        Assert.True(DeltaCodec.Decode(encoded.AsSpan(0, first), 6, columns, readPrevious, decoded));
        Assert.True(DeltaCodec.Decode(encoded.AsSpan(first, second), 4, columns, readPrevious, decoded.AsSpan(6 * columns)));

        Assert.Equal(source, decoded);
    }

    [Fact]
    public void Codec_reports_a_full_buffer_instead_of_overrunning()
    {
        uint[] source = Series(10, 8, 10);
        var encoded = new byte[8];
        var previous = new uint[8];

        Assert.Equal(-1, DeltaCodec.Encode(source, 10, 8, previous, encoded));
    }

    [Fact]
    public void Codec_rejects_truncated_input()
    {
        uint[] source = Series(4, 8, 11);
        var encoded = new byte[256];
        var writePrevious = new uint[8];
        var readPrevious = new uint[8];
        var decoded = new uint[source.Length];

        int length = DeltaCodec.Encode(source, 4, 8, writePrevious, encoded);
        Assert.False(DeltaCodec.Decode(encoded.AsSpan(0, length / 2), 4, 8, readPrevious, decoded));
    }

    [Fact]
    public void Codec_output_is_much_smaller_than_json()
    {
        const int rows = 30;
        const int columns = 40;
        uint[] source = Series(rows, columns, 12);
        var encoded = new byte[source.Length * 5];
        var previous = new uint[columns];

        int length = DeltaCodec.Encode(source, rows, columns, previous, encoded);

        // The length of the numbers written out with a comma between each, as JSON would hold them.
        int json = source.Length - 1;

        foreach (uint value in source)
            json += value.ToString(CultureInfo.InvariantCulture).Length;

        Assert.True(length < json / 2, $"Encoded {length.ToString(CultureInfo.InvariantCulture)} bytes against {json.ToString(CultureInfo.InvariantCulture)} of JSON.");
    }
}
