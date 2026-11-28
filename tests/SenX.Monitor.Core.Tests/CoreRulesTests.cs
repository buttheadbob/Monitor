using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using SenX.Monitor.Core;
using Xunit;

namespace SenX.Monitor.Core.Tests;

/// <summary>
/// Rules for Core that the banned-symbol list can't enforce. A C# lock statement compiles to calls to Monitor.Enter and
/// Monitor.Exit that the analyser never sees as written references, and a method marked Synchronized takes a lock with
/// no call at all, so this reads Core's compiled code instead. It fails on a Synchronized method and on any call to a
/// lock type, however it got there. Core is hot-path code, and the few settings-path members that need to agree across
/// threads do it with Interlocked, so Core has no lock at all.
/// </summary>
public sealed class CoreRulesTests
{
    private static readonly Dictionary<short, OpCode> s_opCodes = OpCodesByValue();

    // Every type whose methods take or wait on a lock, by name, so one a runtime doesn't have (System.Threading.Lock is
    // .NET 9 and later) is still found on the runtime that does.
    private static readonly HashSet<string> s_lockTypes = new(StringComparer.Ordinal)
    {
        "System.Threading.Monitor",
        "System.Threading.Lock",
        "System.Threading.Lock+Scope",
        "System.Threading.SpinLock",
        "System.Threading.Mutex",
        "System.Threading.Semaphore",
        "System.Threading.SemaphoreSlim",
        "System.Threading.ReaderWriterLock",
        "System.Threading.ReaderWriterLockSlim",
    };

    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;

    [Fact]
    public void Core_has_no_lock_anywhere()
    {
        var found = new List<string>();
        Module module = typeof(Recorder).Module;

        foreach (Type type in typeof(Recorder).Assembly.GetTypes())
        {
            foreach (MethodBase method in MethodsOf(type))
                found.AddRange(LocksIn(module, method));
        }

        Assert.True(found.Count == 0, "Core must not lock. Use Interlocked on a settings path instead:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Theory]
    [InlineData(nameof(Locks))]
    [InlineData(nameof(Synchronized))]
    [InlineData(nameof(SlimSemaphore))]
    [InlineData(nameof(Spins))]
    public void The_check_finds_each_kind_of_lock(string name)
    {
        Assert.NotEmpty(LocksIn(typeof(CoreRulesTests).Module, typeof(CoreRulesTests).GetMethod(name, Private)!));
    }

    [Fact]
    public void The_check_passes_code_with_no_lock()
    {
        Assert.Empty(LocksIn(typeof(CoreRulesTests).Module, typeof(CoreRulesTests).GetMethod(nameof(NoLock), Private)!));
    }

    private static readonly object s_gate = new();
    private static int s_count;

    private static int Locks()
    {
        lock (s_gate)
            return 1;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
    private static int Synchronized() => 1;

    // Releasing takes the semaphore's lock as much as waiting does, and making one is a call to the type too.
    private static int SlimSemaphore()
    {
        using var semaphore = new SemaphoreSlim(0, 1);
        return semaphore.Release();
    }

    private static int Spins()
    {
        var spinLock = new SpinLock(false);
        bool taken = false;
        spinLock.Enter(ref taken);

        if (taken)
            spinLock.Exit();

        return 1;
    }

    private static int NoLock() => Interlocked.Increment(ref s_count);

    // What in one method takes a lock: the method itself, when it's Synchronized, and every call to a lock type.
    private static List<string> LocksIn(Module module, MethodBase method)
    {
        var found = new List<string>();
        string name = method.DeclaringType?.FullName + "." + method.Name;

        if (method.MethodImplementationFlags.HasFlag(MethodImplAttributes.Synchronized))
            found.Add(name + " is Synchronized, which locks on every call");

        foreach (MethodBase called in Calls(module, method))
        {
            if (called.DeclaringType?.FullName is { } type && s_lockTypes.Contains(type))
                found.Add(name + " calls " + type + "." + called.Name);
        }

        return found;
    }

    private static IEnumerable<MethodBase> MethodsOf(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (MethodInfo method in type.GetMethods(all))
            yield return method;

        foreach (ConstructorInfo constructor in type.GetConstructors(all))
            yield return constructor;
    }

    // Walks the method's IL one instruction at a time, so an operand's bytes are never taken for an opcode.
    private static IEnumerable<MethodBase> Calls(Module module, MethodBase method)
    {
        byte[]? il = method.GetMethodBody()?.GetILAsByteArray();
        if (il == null)
            yield break;

        Type[]? typeArguments = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        int at = 0;

        while (at < il.Length)
        {
            short value = il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at];
            at += il[at] == 0xFE ? 2 : 1;
            OpCode code = s_opCodes[value];

            if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase? called = module.ResolveMethod(BitConverter.ToInt32(il, at), typeArguments, methodArguments);
                if (called != null)
                    yield return called;
            }

            at += OperandSize(code, il, at);
        }
    }

    private static int OperandSize(OpCode code, byte[] il, int at)
    {
        switch (code.OperandType)
        {
            case OperandType.InlineNone:
                return 0;
            case OperandType.ShortInlineBrTarget:
            case OperandType.ShortInlineI:
            case OperandType.ShortInlineVar:
                return 1;
            case OperandType.InlineVar:
                return 2;
            case OperandType.InlineI8:
            case OperandType.InlineR:
                return 8;
            case OperandType.InlineSwitch:
                return 4 + (BitConverter.ToInt32(il, at) * 4);
            default:
                return 4;
        }
    }

    private static Dictionary<short, OpCode> OpCodesByValue()
    {
        var codes = new Dictionary<short, OpCode>();
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode code)
                codes[code.Value] = code;
        }

        return codes;
    }
}
