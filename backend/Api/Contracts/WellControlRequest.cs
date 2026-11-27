using System.ComponentModel.DataAnnotations;

namespace WebApplication1.Api.Contracts;

/// <summary>Configuration for the automatic well-filling control.</summary>
public sealed record WellControlRequest
{
    /// <summary>Enables automatic filling when all safety conditions are met.</summary>
    public required bool Enabled { get; init; }

    /// <summary>Modbus address of the Nano that reports the high-level float.</summary>
    [Range(1, 247)]
    public required int NodeAddress { get; init; }

    /// <summary>Digital input channel on the selected Nano. The current firmware provides channel 1 on D13.</summary>
    [Range(1, 1)]
    public required int InputChannel { get; init; }

    /// <summary>Electrical input level that means the tank has reached its high level: HIGH or LOW.</summary>
    [RegularExpression("^(HIGH|LOW)$")]
    public required string FloatActiveLevel { get; init; }

    /// <summary>Maximum continuous pump run, in minutes. The Mega also enforces this timeout.</summary>
    [Range(1, 1083)]
    public required int MaxRunMinutes { get; init; }

    /// <summary>Daily local-time window start in HH:mm format.</summary>
    [RegularExpression("^(?:[01][0-9]|2[0-3]):[0-5][0-9]$")]
    public required string WindowStart { get; init; }

    /// <summary>Daily local-time window end in HH:mm format. The window may cross midnight.</summary>
    [RegularExpression("^(?:[01][0-9]|2[0-3]):[0-5][0-9]$")]
    public required string WindowEnd { get; init; }
}
