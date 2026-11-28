using System;
using System.Reflection;
using SenX.Monitor.Magnetar.Reporting;
using Xunit;

namespace SenX.Monitor.Magnetar.Tests;

/// <summary>
/// Keeps each command's help in step with what it accepts, so help never offers an option the command refuses.
/// Shared with the Torch tests, because Torch has its own command class with its own help text.
/// </summary>
internal static class CommandHelp
{
    /// <summary>
    /// Checks that every lag-finding command on <paramref name="commands"/> lists exactly the options it takes, and returns
    /// how many it checked. Physics is left out, because its help puts its follow-ups after the result. The attribute is read
    /// by its constructor arguments, which are (name, description, help) on Magnetar and on Torch alike.
    /// </summary>
    public static int CheckOptions(Type commands)
    {
        int checkedCommands = 0;

        foreach (MethodInfo method in commands.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            foreach (CustomAttributeData attribute in method.GetCustomAttributesData())
            {
                if (attribute.AttributeType.Name != "CommandAttribute" || attribute.ConstructorArguments.Count < 3)
                    continue;

                if (!(attribute.ConstructorArguments[0].Value is string name) || !Enum.TryParse(name, true, out LagView view) || view == LagView.Physics)
                    continue;

                Assert.Equal("Options: " + LagRuns.OptionText(view), attribute.ConstructorArguments[2].Value as string);
                checkedCommands++;
            }
        }

        return checkedCommands;
    }
}
