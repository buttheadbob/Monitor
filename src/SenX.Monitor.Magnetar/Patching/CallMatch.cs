#nullable enable
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace SenX.Monitor.Magnetar.Patching;

/// <summary>Which calls a table entry means, and whether a hook can stand in for one. Both rewriters use these, and only Magnetar's looks for other plugins' stand-ins.</summary>
internal static class CallMatch
{
    public static bool Matches(OpCode opCode, object? operand, CallTarget target)
    {
        if (opCode != OpCodes.Call && opCode != OpCodes.Callvirt)
            return false;

        return operand is MethodInfo method &&
               method.Name == target.Method &&
               method.DeclaringType?.FullName == target.Type &&
               method.GetParameters().Length == target.Parameters &&
               (target.SecondParameter == null || method.GetParameters()[1].ParameterType.Name == target.SecondParameter);
    }

    /// <summary>
    /// True for a call to another plugin's stand-in for a target: a static method of the same name that takes the entity and
    /// makes the same call inside. Quasar's cluster plugin puts one in place of every entity update.
    /// </summary>
    public static bool IsStandIn(OpCode opCode, object? operand, CallTarget target) =>
        opCode == OpCodes.Call
        && target is { StandIn: not null, Hook: not null }
        && operand is MethodInfo { IsStatic: true, IsGenericMethod: false } method
        && method.Name == target.Method
        && method.DeclaringType?.FullName != target.Type
        && Fits(target.Hook, method)
        && Makes(method, target);

    // Read while the game's method is being rewritten, where throwing would cost every other site in it.
    private static bool Makes(MethodInfo method, CallTarget target)
    {
        try
        {
            return PatchEngine.ReadIl(method).Any(step => Matches(step.OpCode, step.Operand, target));
        }
        catch (Exception exception)
        {
            MonitorLog.Warning("Monitor could not read " + method.Name + " of another plugin, so it isn't timed: " + exception.Message, exception);
            return false;
        }
    }

    /// <summary>True when the hook takes exactly what the call leaves on the stack and returns the same.</summary>
    public static bool Fits(MethodInfo hook, MethodInfo call)
    {
        if (hook.ReturnType != call.ReturnType)
            return false;

        ParameterInfo[] hookParameters = hook.GetParameters();
        ParameterInfo[] callParameters = call.GetParameters();
        int receiver = call.IsStatic ? 0 : 1;

        if (hookParameters.Length != callParameters.Length + receiver)
            return false;

        if (receiver == 1 && !hookParameters[0].ParameterType.IsAssignableFrom(call.DeclaringType))
            return false;

        for (int i = 0; i < callParameters.Length; i++)
        {
            if (hookParameters[i + receiver].ParameterType != callParameters[i].ParameterType)
                return false;
        }

        return true;
    }
}
