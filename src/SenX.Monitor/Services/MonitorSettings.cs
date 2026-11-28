#nullable enable
using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>What an admin can change, kept beside the history it applies to.</summary>
public sealed class MonitorSettings(string directory)
{
    public const int DefaultRetentionDays = 3;
    public const int MaxRetentionDays = 7;

    private const int MaxTriggerSeconds = 600;
    private const int SettingsVersion = 2;
    private const int OldDefaultCooldownSeconds = 900;
    private const double LowestSim = 0.1d;
    private const double HighestTripSim = 0.98d;
    private const double HighestRecoverSim = 0.99d;
    private const double RecoverGap = 0.01d;
    private const int MaxTriggeredRunSeconds = 60;
    private const int MinCooldownSeconds = 60;
    private const int MaxCooldownSeconds = 86400;
    private const int MaxJoinGraceSeconds = 120;

    private readonly object _gate = new();
    private Saved? _saved;
    private string? _problem;
    private bool _holdSaves;
    private long _triggersVersion;

    // Kept apart, because this gets read from places that mustn't wait for settings being saved.
    private volatile int _retentionDays;

    private sealed class Saved
    {
        /// <summary>Which defaults the file was saved with. Files from before version 2 have none, which reads as 0.</summary>
        public int Version { get; set; }

        public int RetentionDays { get; set; } = DefaultRetentionDays;

        public TriggerSettings Triggers { get; set; } = new();

        /// <summary>For every server without its own.</summary>
        public string? DefaultWebhook { get; set; }

        public Dictionary<string, string> Webhooks { get; set; } = new(StringComparer.Ordinal);

        /// <summary>Quasar's address, ending in a slash, for links in alerts. Null means alerts have no link.</summary>
        public string? LinkAddress { get; set; }
    }

    private string Path => System.IO.Path.Combine(directory, "settings.json");

    /// <summary>How many days of history to keep, from 1 to <see cref="MaxRetentionDays"/>.</summary>
    public int RetentionDays
    {
        get
        {
            int days = _retentionDays;

            if (days != 0)
                return days;

            lock (_gate)
                return _retentionDays = Current.RetentionDays;
        }

        set
        {
            lock (_gate)
            {
                Current.RetentionDays = Limit(value);
                _retentionDays = Current.RetentionDays;
                Save();
            }
        }
    }

    public TimeSpan Retention => TimeSpan.FromDays(RetentionDays);

    /// <summary>What counts as lag on every server. This is a copy, so changing it takes setting it back.</summary>
    public TriggerSettings Triggers
    {
        get
        {
            lock (_gate)
                return Limit(Current.Triggers);
        }

        set
        {
            lock (_gate)
            {
                Current.Triggers = Limit(value);
                MonitorDebugLogs.On = Current.Triggers.DebugLogs;
                _triggersVersion++;
                Save();
            }
        }
    }

    /// <summary>
    /// Changes some of what counts as lag, leaving the rest as it is now, so a form saves only its own part and
    /// doesn't put back what another admin changed since. Returns a line for each value moved to fit its limits.
    /// </summary>
    public List<string> ChangeTriggers(Action<TriggerSettings> change)
    {
        lock (_gate)
        {
            TriggerSettings wanted = Limit(Current.Triggers);
            change(wanted);

            TriggerSettings limited = Limit(wanted);
            Current.Triggers = limited;
            MonitorDebugLogs.On = limited.DebugLogs;
            _triggersVersion++;
            Save();

            return Fitted(wanted, limited);
        }
    }

    /// <summary>Says which values had to change to fit their limits, such as "Sim speed was set to 0.10, the lowest allowed."</summary>
    public static List<string> Fitted(TriggerSettings wanted, TriggerSettings limited)
    {
        var notes = new List<string>();

        // Sim speed is kept to 4 decimals, so one that was only rounded to them was taken, not limited. Every other value
        // is kept as typed, so it was taken only when it's the same.
        void Check(string name, double asked, double got, string format, bool rounded = false)
        {
            if (Kept(asked, got) || (rounded && Math.Abs(Math.Round(asked, 4, MidpointRounding.ToEven) - got) < 0.000001d))
                return;

            string value = got.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
            notes.Add(name + " was set to " + value + (double.IsNaN(asked) || got > asked ? ", the lowest allowed." : ", the highest allowed."));
        }

        Check("Sim speed", wanted.SimBelow, limited.SimBelow, "0.00", rounded: true);
        Check("Recovered above", wanted.RecoverAbove, limited.RecoverAbove, "0.00");
        Check("Frame p95", wanted.FrameP95AboveMs, limited.FrameP95AboveMs, "0");
        Check("Seconds", wanted.Seconds, limited.Seconds, "0");
        Check("One frame over", wanted.SpikeMs, limited.SpikeMs, "0");
        Check("Run for", wanted.RunSeconds, limited.RunSeconds, "0");
        Check("At most every", wanted.CooldownSeconds, limited.CooldownSeconds, "0");
        Check("Not within", wanted.JoinGraceSeconds, limited.JoinGraceSeconds, "0");
        Check("Test length", wanted.PlayerTestSeconds, limited.PlayerTestSeconds, "0");
        Check("Time between tests", wanted.PlayerTestCooldownSeconds, limited.PlayerTestCooldownSeconds, "0");
        Check("Not under sim speed", wanted.PlayerTestLowestSim, limited.PlayerTestLowestSim, "0.00");
        return notes;
    }

    // What's saved is always a finite number: a limit moves a value to its bound, a real distance away, and a number that
    // isn't one to 0. So a value was kept as typed when it's finite and no further from what's saved than rounding noise.
    private static bool Kept(double asked, double got) =>
        !double.IsNaN(asked) && !double.IsInfinity(asked) && Math.Abs(asked - got) <= 1e-9d * Math.Max(1d, Math.Abs(asked));

    /// <summary>Where a server's alerts go, or null if nowhere. The URL is a secret, so it never goes back to a page.</summary>
    public string? WebhookFor(string serverId)
    {
        lock (_gate)
            return Current.Webhooks.GetValueOrDefault(serverId) ?? Current.DefaultWebhook;
    }

    /// <summary>True when this server has a webhook of its own.</summary>
    public bool HasOwnWebhook(string serverId)
    {
        lock (_gate)
            return Current.Webhooks.ContainsKey(serverId);
    }

    /// <summary>This server's own webhook, without falling back to the one for all servers. Never sent to a page.</summary>
    internal string? OwnWebhookUrl(string serverId)
    {
        lock (_gate)
            return Current.Webhooks.GetValueOrDefault(serverId);
    }

    /// <summary>The webhook for every server without its own. Never sent to a page.</summary>
    internal string? DefaultWebhookUrl
    {
        get
        {
            lock (_gate)
                return Current.DefaultWebhook;
        }
    }

    /// <summary>True when there's a webhook for every server without its own.</summary>
    public bool HasDefaultWebhook
    {
        get
        {
            lock (_gate)
                return Current.DefaultWebhook != null;
        }
    }

    /// <summary>
    /// Sets a webhook for one server, or for all without their own if the server is null. Null or empty
    /// removes it. Returns false for anything that isn't a Discord webhook, because this makes
    /// Quasar post to the address, and it mustn't be able to reach anything else.
    /// </summary>
    public bool SetWebhook(string? serverId, string? url)
    {
        bool remove = string.IsNullOrWhiteSpace(url);

        // The same check a post makes, so a URL that is saved is one that can be posted to, and the first alert doesn't
        // report a webhook that was never valid as one that no longer exists.
        if (!remove && !TryGetWebhookPath(url!, out _))
            return false;

        lock (_gate)
        {
            if (serverId == null)
                Current.DefaultWebhook = remove ? null : url!.Trim();
            else if (remove)
                Current.Webhooks.Remove(serverId);
            else
                Current.Webhooks[serverId] = url!.Trim();

            Save();
        }

        return true;
    }

    internal static bool IsDiscordWebhook(string? url) =>
        url is { } text
        && !string.IsNullOrWhiteSpace(text)
        && Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host is "discord.com" or "ptb.discord.com" or "canary.discord.com" or "discordapp.com"
        && uri.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal);

    /// <summary>
    /// The "{id}/{token}" part of a saved webhook URL, with "?thread_id=" when it posts in a thread. The URL must pass
    /// <see cref="IsDiscordWebhook"/>, the id and thread must be digits and the token may hold only letters, digits, '-'
    /// and '_', so nothing taken from the settings can change where a post goes. A URL saved with discordapp.com or a
    /// ptb or canary host gives the same path, and the post goes to discord.com, which serves them all.
    /// </summary>
    internal static bool TryGetWebhookPath(string url, out string path)
    {
        path = string.Empty;

        if (!IsDiscordWebhook(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
            return false;

        string[] parts = uri.AbsolutePath.Substring("/api/webhooks/".Length).TrimEnd('/').Split('/');

        if (parts.Length != 2 || !IsDigits(parts[0]) || parts[1].Length == 0 || !IsTokenText(parts[1]))
            return false;

        string? thread = QueryValue(uri.Query, "thread_id");

        if (thread != null && !IsDigits(thread))
            return false;

        path = parts[0] + "/" + parts[1] + (thread == null ? string.Empty : "?thread_id=" + thread);
        return true;
    }

    private static string? QueryValue(string query, string name)
    {
        string prefix = name + "=";

        foreach (string pair in query.TrimStart('?').Split('&'))
        {
            if (pair.StartsWith(prefix, StringComparison.Ordinal))
                return pair.Substring(prefix.Length);
        }

        return null;
    }

    private static bool IsDigits(string text)
    {
        if (text.Length == 0)
            return false;

        foreach (char c in text)
        {
            if (c is < '0' or > '9')
                return false;
        }

        return true;
    }

    private static bool IsTokenText(string text)
    {
        foreach (char c in text)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_'))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Quasar's address, ending in a slash, for the link to its incident in each alert. An admin sets it under Discord
    /// alerts. Null means alerts have no link. A page's own address is never used, because any viewer could set that.
    /// </summary>
    public string? LinkAddress
    {
        get
        {
            lock (_gate)
                return Current.LinkAddress;
        }
    }

    /// <summary>
    /// Sets Quasar's address for links in alerts. Null or empty removes it. Returns null when it's saved, or why it was
    /// refused, in words for the page.
    /// </summary>
    public string? SetLinkAddress(string? address)
    {
        string? saved = null;

        if (!string.IsNullOrWhiteSpace(address))
        {
            string? problem = LinkAddressProblem(address!, out saved);

            if (problem != null)
                return problem;
        }

        lock (_gate)
        {
            Current.LinkAddress = saved;
            Save();
        }

        return null;
    }

    internal const string NotAWebAddress = "That isn't a full web address. It must start with https:// or http://, such as https://quasar.example.com/.";
    internal const string NoSignInInAddress = "Leave the user name and password out of the address. It goes into every alert.";
    internal const string NoQueryInAddress = "Leave out anything after a ? or #. Use only the address Quasar opens at.";

    /// <summary>
    /// Why an address can't be used for links, or null with <paramref name="saved"/> set to it, ending in a slash.
    /// Only an absolute https:// or http:// address with a host is taken.
    /// </summary>
    internal static string? LinkAddressProblem(string address, out string? saved)
    {
        saved = null;

        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.Host.Length == 0)
            return NotAWebAddress;

        if (uri.UserInfo.Length > 0)
            return NoSignInInAddress;

        if (uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return NoQueryInAddress;

        string path = uri.GetLeftPart(UriPartial.Path);
        saved = path.EndsWith('/') ? path : path + "/";
        return null;
    }

    /// <summary>Changes when <see cref="Triggers"/> does, so the collector knows to tell the servers.</summary>
    public long TriggersVersion
    {
        get
        {
            lock (_gate)
                return _triggersVersion;
        }
    }

    private Saved Current => _saved ??= Load();

    private static int Limit(int days) => Math.Clamp(days, 1, MaxRetentionDays);

    // Sim speed is never over 1, so recovery has to be under it, and over the limit that trips.
    private static TriggerSettings Limit(TriggerSettings settings)
    {
        double simBelow = Math.Round(Math.Clamp(Finite(settings.SimBelow), LowestSim, HighestTripSim), 4, MidpointRounding.ToEven);

        return new TriggerSettings
        {
            Enabled = settings.Enabled,
            SimBelow = simBelow,
            RecoverAbove = Math.Clamp(Finite(settings.RecoverAbove), Math.Round(simBelow + RecoverGap, 4, MidpointRounding.ToEven), HighestRecoverSim),
            FrameP95AboveMs = Math.Max(Finite(settings.FrameP95AboveMs), 0d),
            Seconds = Math.Clamp(settings.Seconds, 1, MaxTriggerSeconds),
            SpikeMs = Math.Max(Finite(settings.SpikeMs), 0d),
            RunSeconds = Math.Clamp(settings.RunSeconds, 0, MaxTriggeredRunSeconds),
            CooldownSeconds = Math.Clamp(settings.CooldownSeconds, MinCooldownSeconds, MaxCooldownSeconds),
            JoinGraceSeconds = Math.Clamp(settings.JoinGraceSeconds, 0, MaxJoinGraceSeconds),
            TimeClusters = settings.TimeClusters,
            TellAdmins = settings.TellAdmins,
            PlayerMine = settings.PlayerMine,
            PlayerTest = settings.PlayerTest,
            PlayerTestSeconds = Math.Clamp(settings.PlayerTestSeconds, 1, MaxTriggeredRunSeconds),
            PlayerTestCooldownSeconds = Math.Clamp(settings.PlayerTestCooldownSeconds, MinCooldownSeconds, MaxCooldownSeconds),
            PlayerTestLowestSim = Math.Clamp(Finite(settings.PlayerTestLowestSim), 0d, 1d),
            NotRunning = settings.NotRunning,
            Allocations = settings.Allocations,
            DebugLogs = settings.DebugLogs,
        };
    }

    // A number that isn't one survives Clamp, and then can't be saved or sent to the server.
    private static double Finite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0d : value;

    private Saved Load()
    {
        if (!File.Exists(Path))
            return new Saved { Version = SettingsVersion };

        string text;

        try
        {
            text = ReadShared();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file may well be fine, so nothing is saved over it, and it's read again at the next start.
            _holdSaves = true;
            _problem = "Monitor could not read its settings, so it's using defaults until it restarts. They won't be saved, so the file stays as it was. " + DefaultsMean;
            return new Saved { RetentionDays = MaxRetentionDays, Version = SettingsVersion };
        }

        try
        {
            Saved? saved = StateJson.Deserialize<Saved>(text);

            if (saved == null || saved.RetentionDays < 1)
                return Damaged();

            saved.RetentionDays = Limit(saved.RetentionDays);
            saved.Triggers ??= new TriggerSettings();

            // Before version 2, lag could trip again once the cooldown ran out, so that was long. Now lag has to
            // recover first, and the cooldown is the least time between two trips, spikes included, whether or not a
            // run follows. An unchanged old default moves too.
            if (saved.Version < SettingsVersion)
            {
                if (saved.Triggers.CooldownSeconds == OldDefaultCooldownSeconds)
                    saved.Triggers.CooldownSeconds = new TriggerSettings().CooldownSeconds;

                saved.Version = SettingsVersion;
            }

            saved.Triggers = Limit(saved.Triggers);
            MonitorDebugLogs.On = saved.Triggers.DebugLogs;
            saved.Webhooks = (saved.Webhooks ?? new(StringComparer.Ordinal)).Where(entry => IsDiscordWebhook(entry.Value) && TryGetWebhookPath(entry.Value, out _)).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

            if (saved.DefaultWebhook != null && !(IsDiscordWebhook(saved.DefaultWebhook) && TryGetWebhookPath(saved.DefaultWebhook, out _)))
                saved.DefaultWebhook = null;

            // A hand-edited file could hold anything, and this goes into every alert.
            saved.LinkAddress = saved.LinkAddress != null && LinkAddressProblem(saved.LinkAddress, out string? link) == null ? link : null;

            return saved;
        }
        catch (InvalidDataException)
        {
            return Damaged();
        }
    }

    // Something else can have the file open, and that isn't damage. This reads alongside anything that lets others
    // read it, even one writing to it, so nothing has to wait. Only a program holding it shut is left, and then the
    // caller uses defaults for now and saves nothing over the file.
    // Only called through Current, with the settings lock held. Taking it again here keeps that true on its own.
    private string ReadShared()
    {
        lock (_gate)
        {
            using FileStream stream = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    private const string DefaultsMean =
        "Discord alerts are off until the webhook is set again. History is kept for 7 days for now, so nothing is deleted.";

    // Kept for an admin to look at, under a name of its own so a second time can't replace the first. Falling back
    // to a shorter retention would delete history for good, so this takes the longest.
    private Saved Damaged()
    {
        string kept = Path + ".damaged-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);

        try
        {
            File.Copy(Path, kept, overwrite: false);
            _problem = "Monitor could not read its settings, so they're back to defaults. " + DefaultsMean + " The old file is kept as " + System.IO.Path.GetFileName(kept) + ".";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Saving now would destroy the only copy.
            _holdSaves = true;
            _problem = "Monitor could not read its settings and could not keep a copy, so they won't be saved over. " + DefaultsMean;
        }

        return new Saved { RetentionDays = MaxRetentionDays, Version = SettingsVersion };
    }

    /// <summary>What went wrong reading or saving the settings, once, for the log.</summary>
    public string? TakeProblem()
    {
        lock (_gate)
        {
            // Reading them is what finds a problem, so this has to happen first.
            _ = Current;

            string? problem = _problem;
            _problem = null;
            return problem;
        }
    }

    private void Save()
    {
        if (_holdSaves)
        {
            _problem = "Monitor's settings changed but weren't saved, because the file on disk couldn't be read. Restart once that's fixed.";
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            StateFiles.Write(Path, StateJson.Serialize(Current));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It still applies until Monitor starts again.
            _problem = "Monitor could not save its settings, so a change will be lost at the next restart: " + exception.GetType().Name + ".";
        }
    }
}
