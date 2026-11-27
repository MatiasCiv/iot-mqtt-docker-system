namespace WebApplication1.Domain.Entities;

public class WellConfiguration
{
    public int Id { get; set; } = 1;

    public bool Enabled { get; set; }

    public int NodeAddress { get; set; } = 1;

    public int InputChannel { get; set; } = 1;

    public string FloatActiveLevel { get; set; } = "";

    public int MaxRunMinutes { get; set; } = 30;

    public string WindowStart { get; set; } = "09:00";

    public string WindowEnd { get; set; } = "16:00";

    public bool RelayIsOn { get; set; }

    public bool RelayStatusKnown { get; set; }

    public DateTimeOffset? RelayStatusUpdatedAt { get; set; }

    public DateTimeOffset? RunStartedAt { get; set; }

    public string? RunWindowKey { get; set; }

    public string? TimeoutWindowKey { get; set; }
}
