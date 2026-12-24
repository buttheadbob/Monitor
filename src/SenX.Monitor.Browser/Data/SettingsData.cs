namespace SenX.Monitor.Browser.Data;

/// <summary>What counts as lag. Each form is a record, so one with changes that aren't saved can be told from one without.</summary>
public sealed record LagLimits
{
    public bool Enabled { get; set; }

    public double SimBelow { get; set; }

    public int Seconds { get; set; }

    public double FrameP95AboveMs { get; set; }

    public double SpikeMs { get; set; }

    public int JoinGraceSeconds { get; set; }

    public double RecoverAbove { get; set; }

    public int RunSeconds { get; set; }

    public int CooldownSeconds { get; set; }

    public bool TimeClusters { get; set; }

    public bool TellAdmins { get; set; }
}

/// <summary>What players can run in chat.</summary>
public sealed record PlayerLimits
{
    public bool Mine { get; set; }

    public bool Test { get; set; }

    public int TestSeconds { get; set; }

    public int TestCooldownSeconds { get; set; }

    public double TestLowestSim { get; set; }
}

public sealed record AdvancedLimits
{
    public bool NotRunning { get; set; }

    public bool Allocations { get; set; }
}

/// <summary>The settings for all servers as they are saved now.</summary>
public sealed record SettingsView
{
    public LagLimits Lag { get; init; } = new();

    public PlayerLimits Players { get; init; } = new();

    public AdvancedLimits Advanced { get; init; } = new();

    public bool DebugLogs { get; init; }

    public int RetentionDays { get; init; }

    public int MostRetentionDays { get; init; }

    /// <summary>True when the server on show can't measure this at all.</summary>
    public bool NotRunningUnavailable { get; init; }

    public bool AllocationsUnavailable { get; init; }
}

/// <summary>Saves the parts that are given and leaves the rest as they are, so one admin doesn't put back what another changed.</summary>
public sealed record SettingsSaveRequest(string Server)
{
    public LagLimits? Lag { get; init; }

    public PlayerLimits? Players { get; init; }

    public AdvancedLimits? Advanced { get; init; }

    public bool? DebugLogs { get; init; }
}

/// <summary>Sets how long history is kept. Keeping it for less deletes history, which <paramref name="DeleteOlder"/> has to say yes to.</summary>
public sealed record RetentionRequest(string Server, int Days, bool DeleteOlder);

/// <summary>What to tell the admin, and the settings as they are now.</summary>
public sealed record SettingsSaved(IReadOnlyList<string> Notes, SettingsView Now);

/// <summary>What the Discord form shows. A saved webhook's address is a secret, so it's never in here.</summary>
public sealed record DiscordView
{
    public bool HasOwnWebhook { get; init; }

    public bool HasSharedWebhook { get; init; }

    public bool WatchingLag { get; init; }

    public DateTime? FailedAt { get; init; }

    /// <summary>What went wrong with the last post, and what to do about it.</summary>
    public string Failure { get; init; } = string.Empty;

    public string LinkAddress { get; init; } = string.Empty;
}

/// <summary>
/// Saves a webhook for one server, or for all without their own. Quasar's audit log blanks a value whose name says
/// it's a secret, and that is why <paramref name="WebhookSecret"/> is called that: anyone with the address can post.
/// </summary>
public sealed record WebhookSaveRequest(string Server, bool ForAll, string WebhookSecret);

/// <summary>The webhook to remove or test: this server's own, or the one for all servers.</summary>
public sealed record WebhookRequest(string Server, bool ForAll);

/// <summary>Quasar's address for links in alerts. Empty removes it.</summary>
public sealed record LinkSaveRequest(string Server, string Address);

/// <summary><paramref name="Done"/> is false when nothing was changed or sent, and <paramref name="Note"/> says why.</summary>
public sealed record DiscordSaved(bool Done, string Note, DiscordView Now);
