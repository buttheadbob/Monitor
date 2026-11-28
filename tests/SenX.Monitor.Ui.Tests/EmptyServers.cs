using System.Reflection;
using SenX.Monitor.Contracts;
using SenX.Monitor.Services;

namespace SenX.Monitor.Ui.Tests;

/// <summary>
/// A server list that answers every question with an empty answer, for a tab that asks straight away. The servers it lists
/// are set; everything else comes back as a new, empty response of whatever type was asked for.
/// </summary>
public class EmptyServers : DispatchProxy
{
    public IReadOnlyList<MonitorServer> Listed { get; set; } = [];

    /// <summary>Asked first about every call. A non-null answer is used, and null leaves it to the empty one.</summary>
    public Func<MethodInfo, object?[]?, object?>? Intercept { get; set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod == null)
            return null;

        object? answered = Intercept?.Invoke(targetMethod, args);

        if (answered != null)
            return answered;

        Type returns = targetMethod.ReturnType;

        if (targetMethod.Name == nameof(IMonitorServers.Connected))
            return Listed;

        if (returns == typeof(Task))
            return Task.CompletedTask;

        if (returns.IsGenericType && returns.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type result = returns.GetGenericArguments()[0];
            object? value = result.IsValueType || result.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(result) : null;

            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [value]);
        }

        return returns != typeof(void) && returns.IsValueType ? Activator.CreateInstance(returns) : null;
    }
}
