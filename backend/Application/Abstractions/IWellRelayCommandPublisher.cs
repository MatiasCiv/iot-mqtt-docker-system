namespace WebApplication1.Application.Abstractions;

public interface IWellRelayCommandPublisher
{
    Task PublishWellRelayCommandAsync(string action, int? durationSeconds = null);
}
