namespace WebApplication1.Api.Contracts;

/// <summary>Current well-control configuration and live status.</summary>
public sealed record WellControlResponse(
    bool Enabled,
    int NodeAddress,
    int InputChannel,
    string FloatActiveLevel,
    int MaxRunMinutes,
    string WindowStart,
    string WindowEnd,
    bool InputFresh,
    bool? HighLevelReached,
    DateTimeOffset? InputReceivedAt,
    bool RelayIsOn,
    bool RelayStatusKnown,
    DateTimeOffset? RunStartedAt,
    string State,
    IReadOnlyList<WellNodeOption> AvailableNodes);

/// <summary>A registered Modbus node available for the well float input.</summary>
public sealed record WellNodeOption(int Address, string Name);
