using System;
using System.Collections.Generic;
using System.Linq;
using BenchmarkDotNet.Attributes;
using SenX.Monitor.Core;

namespace SenX.Monitor.Benchmarks;

/// <summary>
/// What counting blocks by type adds to the census's visit of one grid. A busy base has about thirty types of block
/// with logic. The census stops after 30 µs a frame and carries on in the next, so this changes how long a pass
/// takes to finish, not how long a frame takes.
/// </summary>
[MemoryDiagnoser]
public class CensusBenchmarks
{
    private const int TypesOnGrid = 30;

    private long[] _keys = Array.Empty<long>();
    private Dictionary<Type, int> _counters = new();

    [GlobalSetup]
    public void Setup()
    {
        MonitorCore.Initialize();

        // Real types, so their handles are real addresses, as the game's block type ids are.
        Type[] types = typeof(object).Assembly.GetTypes().Where(type => type.IsPublic).Take(TypesOnGrid).ToArray();
        _keys = types.Select(type => type.TypeHandle.Value.ToInt64()).ToArray();
        _counters = types.ToDictionary(type => type, _ => 4);

        // Every type is already known, as it is on a server that has been up a while.
        foreach (long key in _keys)
            Census.AddBlockType(key, 1);
    }

    [Benchmark(Description = "Add 30 block types for one grid")]
    public void AddTypes()
    {
        long[] keys = _keys;

        for (int i = 0; i < keys.Length; i++)
            Census.AddBlockType(keys[i], 4);
    }

    [Benchmark(Description = "One grid's 30 types, from its own counts, as the walker reads them")]
    public void CountFromGrid()
    {
        foreach (KeyValuePair<Type, int> pair in _counters)
            Census.AddBlockType(pair.Key.TypeHandle.Value.ToInt64(), pair.Value);
    }

    [Benchmark(Baseline = true, Description = "One grid without types, for comparison")]
    public void AddGrid() => Census.AddGrid(100L, 120, 2000, gridId: 1234L, ownerId: 99L);
}
