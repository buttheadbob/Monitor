#nullable enable
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using NLog;
using SenX.Monitor.Contracts;
using SenX.Monitor.Core;
using SenX.Monitor.Magnetar.Patching;
using Torch;
using Torch.API.Managers;
using Torch.API.Plugins;
using Torch.Managers.PatchManager;
using Torch.Managers.PatchManager.MSIL;

namespace SenX.Monitor.Magnetar
{
    /// <summary>
    /// Plugin logging, into Torch's log. Info and warning lines are written only while Debug logs is on, and errors
    /// always. <see cref="Always"/> and <see cref="AlwaysWarning"/> are for lines an admin must see whatever that setting
    /// says, at the level they really are, as on Magnetar. Torch's own rules write Info and up. Never called on a hot path.
    /// </summary>
    internal static class MonitorLog
    {
        private static readonly Logger s_log = LogManager.GetLogger("Monitor");

        public static void Info(string message)
        {
            if (MonitorDebugLogs.On)
                s_log.Info(CultureInfo.InvariantCulture, message);
        }

        public static void Warning(string message)
        {
            if (MonitorDebugLogs.On)
                s_log.Warn(CultureInfo.InvariantCulture, message);
        }

        /// <summary>A warning with the exception that caused it, in full, so the log has its type and stack.</summary>
        public static void Warning(string message, Exception exception)
        {
            if (MonitorDebugLogs.On)
                s_log.Warn(exception, CultureInfo.InvariantCulture, message);
        }

        /// <summary>
        /// A note written whatever the Debug logs setting says, at Info level, because it isn't a failure: who did what to
        /// the live server, and other facts an admin must be able to find.
        /// </summary>
        public static void Always(string message) => s_log.Info(CultureInfo.InvariantCulture, message);

        /// <summary>A warning written whatever the Debug logs setting says: something an admin must know that isn't a failure of Monitor's.</summary>
        public static void AlwaysWarning(string message) => s_log.Warn(CultureInfo.InvariantCulture, message);

        public static void Error(string message, Exception exception) => s_log.Error(exception, CultureInfo.InvariantCulture, message);
    }
}

namespace SenX.Monitor.Magnetar.Hooks
{
    /// <summary>
    /// Called by Torch around a plugin's Update. Public, because generated code calls these. Torch gives the two calls
    /// shared locals by name: the clock when it started, or zero when this call isn't timed, and the thread's allocated
    /// bytes then for "Who allocates", or a negative number when they aren't being measured.
    /// </summary>
    public static class PluginUpdateShims
    {
        public static void Prefix(object __instance, ref long __local_started, ref long __local_monitorAllocated)
        {
            byte gate = Gates.Read(Site.PluginUpdate);

            if (gate == Gates.Closed || !Sampler.Hit(RuntimeHelpers.GetHashCode(__instance), Site.PluginUpdate, gate))
            {
                __local_started = 0L;
                return;
            }

            // A plugin's Update runs outside every other timed call, so what it allocates is counted here or nowhere.
            __local_monitorAllocated = Allocations.Before();
            __local_started = Clock.Now();
        }

        public static void Suffix(object __instance, ref long __local_started, ref long __local_monitorAllocated)
        {
            if (__local_started == 0L)
                return;

            long ticks = Clock.Now() - __local_started;
            long allocated = Allocations.Since(__local_monitorAllocated);
            byte gate = Gates.Read(Site.PluginUpdate);

            if (gate != Gates.Closed)
                KeyedRecord.AddType(Site.PluginUpdate, __instance.GetType(), ticks, gate, allocated);
        }
    }

    /// <summary>
    /// Times each plugin's own Update. Torch calls them one after another from its plugin manager, inside
    /// the game's own plugin update, and timing a call once a frame per plugin costs next to nothing.
    /// </summary>
    internal static class PluginHooks
    {
        private static readonly MethodInfo s_prefix = typeof(PluginUpdateShims).GetMethod(nameof(PluginUpdateShims.Prefix))!;
        private static readonly MethodInfo s_suffix = typeof(PluginUpdateShims).GetMethod(nameof(PluginUpdateShims.Suffix))!;
        private static readonly PostTranspiler s_keepLeaves = new(typeof(PluginHooks), nameof(KeepLeavesFirst), nameof(KeepLeaves));

        /// <summary>Hooks what it can, one at a time, and returns how many. A plugin that won't take it only loses its own row.</summary>
        public static int Apply(PatchContext context, PatchManager manager, IEnumerable<Type> plugins)
        {
            int hooked = 0;
            var done = new HashSet<MethodInfo>();

            foreach (Type plugin in plugins)
            {
                MethodInfo? update = null;

                try
                {
                    update = UpdateOf(plugin);

                    if (update == null || update.IsAbstract || !done.Add(update))
                        continue;

                    MethodRewritePattern all = manager.GetPattern(update);

                    if (WhyNot(update, all) is { } problem)
                    {
                        // Written whatever Debug logs says, as on Magnetar: part of the game not being measured is something an
                        // admin must know. It's a warning, because Monitor chose not to, to keep that plugin working as it was.
                        MonitorLog.AlwaysWarning("Monitor can't time " + plugin.Name + "'s Update, so that plugin isn't measured, because " + problem + ".");
                        continue;
                    }

                    MethodRewritePattern pattern = context.GetPattern(update);
                    pattern.Prefixes.Add(s_prefix);
                    pattern.Suffixes.Add(s_suffix);

                    if (TorchIl.LosesALeave(update))
                        s_keepLeaves.Add(pattern, all);

                    manager.Commit();
                    hooked++;
                }
                catch (Exception exception)
                {
                    // Written whatever Debug logs says, as on Magnetar: part of the game not being measured is something an admin must know.
                    MonitorLog.Error("Monitor can't time " + plugin.Name + "'s Update, so that plugin isn't measured: " + exception.Message, exception);

                    if (update != null)
                        Unhook(context, manager, update);
                }
            }

            return hooked;
        }

        private static string? WhyNot(MethodInfo update, MethodRewritePattern all)
        {
            if (TorchIl.HasSiblingCatches(update))
                return "Torch rebuilding it would change how its catches work";

            bool safe = TorchIl.TakesAnotherEntry(all.Prefixes) && TorchIl.TakesAnotherEntry(all.Suffixes) && TorchIl.TakesAnotherEntry(all.PostTranspilers);

            return safe ? null : "another plugin's patch on it has a negative priority";
        }

        [PatchPriority(int.MaxValue)]
        private static List<MsilInstruction> KeepLeavesFirst(IEnumerable<MsilInstruction> instructions) => KeepLeaves(instructions);

        private static List<MsilInstruction> KeepLeaves(IEnumerable<MsilInstruction> instructions) => TorchIl.KeepLeaves(instructions.ToList());

        // Left waiting, these would go in by themselves the next time anything commits.
        private static void Unhook(PatchContext context, PatchManager manager, MethodInfo update)
        {
            try
            {
                MethodRewritePattern pattern = context.GetPattern(update);
                pattern.Prefixes.Remove(s_prefix);
                pattern.Suffixes.Remove(s_suffix);
                s_keepLeaves.Remove(pattern);
                PatchEngine.CommitRemaining();
            }
            catch (Exception exception)
            {
                MonitorLog.Warning("Monitor could not take a hook back out: " + exception.Message, exception);
            }
        }

        /// <summary>The method that really runs for a plugin's Update, or null if it never wrote one.</summary>
        public static MethodInfo? UpdateOf(Type plugin)
        {
            InterfaceMapping map = plugin.GetInterfaceMap(typeof(ITorchPlugin));
            int index = Array.FindIndex(map.InterfaceMethods, method => method.Name == nameof(ITorchPlugin.Update));

            if (index < 0)
                return null;

            MethodInfo update = map.TargetMethods[index];
            return update.DeclaringType == typeof(TorchPluginBase) ? null : update;
        }
    }
}

namespace SenX.Monitor.Magnetar.World
{
    /// <summary>Finding Torch's plugins, which its plugin manager simply lists.</summary>
    internal static partial class ServerInventory
    {
        public static void ReadPlugins()
        {
            try
            {
                var plugins = new List<RuntimeItem>();
                var types = new List<Type>();

                foreach (ITorchPlugin plugin in TorchBase.Instance.Managers.GetManager<IPluginManager>().Plugins.Values)
                {
                    plugins.Add(new RuntimeItem { Id = plugin.Id.ToString(), Name = plugin.Name + " " + plugin.Version });

                    // Timing Monitor's own Update would only measure the measuring.
                    if (plugin.GetType().Assembly != typeof(ServerInventory).Assembly)
                        types.Add(plugin.GetType());
                }

                s_plugins = plugins;
                s_pluginTypes = types;
            }
            catch (Exception exception)
            {
                MonitorLog.Error("Monitor could not list this server's plugins, so it won't mark changes to them.", exception);
            }
        }
    }
}
