namespace WebApplication1.Application.Abstractions;

public interface IRelayCommandPublisher
{
    Task PublishAsync(
        int? nodeAddress,
        int relayChannel,
        string action,
        string? deviceId = null,
        int? durationSeconds = null);
}
