#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Magnetar.World;

/// <summary>
/// What the census's block type keys are called. A name is made once, the first time a type is seen, and never on
/// the census's usual path. It holds types only, which live as long as the game does, and at most as many as the
/// census counts one by one.
/// </summary>
internal static class CensusTypes
{
    private static readonly object s_gate = new();
    private static readonly Dictionary<long, string> s_names = new();

    /// <summary>
    /// Notes a type the census has just seen for the first time in a pass. The census starts its type table again each
    /// pass, so this is called again for every type every pass: a type already named returns before a name is made,
    /// so after the first pass it allocates nothing.
    /// </summary>
    public static void Note(long key, Type type)
    {
        lock (s_gate)
        {
            if (s_names.ContainsKey(key))
                return;
        }

        string name = BlockTypeNames.Plain(type.Name);

        lock (s_gate)
            s_names[key] = name;
    }


    /// <summary>What a block type row is called, such as "Assembler".</summary>
    public static string NameOf(long key)
    {
        if (BlockTypeNames.Shared(key) is { } shared)
            return shared;

        lock (s_gate)
        {
            if (s_names.TryGetValue(key, out string? name))
                return name;
        }

        return "(type " + key.ToString("x", CultureInfo.InvariantCulture) + ")";
    }
}
