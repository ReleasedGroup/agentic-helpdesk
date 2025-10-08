namespace Helpdesk.Server.AI;

public sealed class AiTriageOptions
{
    // Feature flag – disabled by default
    public bool Enabled { get; set; } = false;

    // How often the background worker wakes up
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(60);

    // Cap the number of tickets processed per iteration to avoid bursts
    public int MaxTicketsPerRun { get; set; } = 5;
}

