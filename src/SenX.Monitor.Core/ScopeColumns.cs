#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SenX.Monitor.Core;

/// <summary>
/// Time per tree scope, in 100 ns units: one plain field per <see cref="Scope"/> id from 0 to <see cref="Scope.Count"/> - 1,
/// in id order, so a record keeps the layout and the columns the fixed buffer it replaced had. The indexer picks the field
/// with a switch. Field 0 is <see cref="Scope.None"/>, which nothing writes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ScopeColumns
{
    /// <summary>How many columns there are, the same as <see cref="Scope.Count"/>.</summary>
    public const int Count = 45;

    public uint S00;
    public uint S01;
    public uint S02;
    public uint S03;
    public uint S04;
    public uint S05;
    public uint S06;
    public uint S07;
    public uint S08;
    public uint S09;
    public uint S10;
    public uint S11;
    public uint S12;
    public uint S13;
    public uint S14;
    public uint S15;
    public uint S16;
    public uint S17;
    public uint S18;
    public uint S19;
    public uint S20;
    public uint S21;
    public uint S22;
    public uint S23;
    public uint S24;
    public uint S25;
    public uint S26;
    public uint S27;
    public uint S28;
    public uint S29;
    public uint S30;
    public uint S31;
    public uint S32;
    public uint S33;
    public uint S34;
    public uint S35;
    public uint S36;
    public uint S37;
    public uint S38;
    public uint S39;
    public uint S40;
    public uint S41;
    public uint S42;
    public uint S43;
    public uint S44;

    public uint this[int scope]
    {
        readonly get
        {
            switch (scope)
            {
                case 0: return S00;
                case 1: return S01;
                case 2: return S02;
                case 3: return S03;
                case 4: return S04;
                case 5: return S05;
                case 6: return S06;
                case 7: return S07;
                case 8: return S08;
                case 9: return S09;
                case 10: return S10;
                case 11: return S11;
                case 12: return S12;
                case 13: return S13;
                case 14: return S14;
                case 15: return S15;
                case 16: return S16;
                case 17: return S17;
                case 18: return S18;
                case 19: return S19;
                case 20: return S20;
                case 21: return S21;
                case 22: return S22;
                case 23: return S23;
                case 24: return S24;
                case 25: return S25;
                case 26: return S26;
                case 27: return S27;
                case 28: return S28;
                case 29: return S29;
                case 30: return S30;
                case 31: return S31;
                case 32: return S32;
                case 33: return S33;
                case 34: return S34;
                case 35: return S35;
                case 36: return S36;
                case 37: return S37;
                case 38: return S38;
                case 39: return S39;
                case 40: return S40;
                case 41: return S41;
                case 42: return S42;
                case 43: return S43;
                case 44: return S44;
                default: throw OutOfRange(scope);
            }
        }

        set
        {
            switch (scope)
            {
                case 0: S00 = value; break;
                case 1: S01 = value; break;
                case 2: S02 = value; break;
                case 3: S03 = value; break;
                case 4: S04 = value; break;
                case 5: S05 = value; break;
                case 6: S06 = value; break;
                case 7: S07 = value; break;
                case 8: S08 = value; break;
                case 9: S09 = value; break;
                case 10: S10 = value; break;
                case 11: S11 = value; break;
                case 12: S12 = value; break;
                case 13: S13 = value; break;
                case 14: S14 = value; break;
                case 15: S15 = value; break;
                case 16: S16 = value; break;
                case 17: S17 = value; break;
                case 18: S18 = value; break;
                case 19: S19 = value; break;
                case 20: S20 = value; break;
                case 21: S21 = value; break;
                case 22: S22 = value; break;
                case 23: S23 = value; break;
                case 24: S24 = value; break;
                case 25: S25 = value; break;
                case 26: S26 = value; break;
                case 27: S27 = value; break;
                case 28: S28 = value; break;
                case 29: S29 = value; break;
                case 30: S30 = value; break;
                case 31: S31 = value; break;
                case 32: S32 = value; break;
                case 33: S33 = value; break;
                case 34: S34 = value; break;
                case 35: S35 = value; break;
                case 36: S36 = value; break;
                case 37: S37 = value; break;
                case 38: S38 = value; break;
                case 39: S39 = value; break;
                case 40: S40 = value; break;
                case 41: S41 = value; break;
                case 42: S42 = value; break;
                case 43: S43 = value; break;
                case 44: S44 = value; break;
                default: throw OutOfRange(scope);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ArgumentOutOfRangeException OutOfRange(int scope) => new(nameof(scope), "No such scope.");
}
