using WebApplication1.Application.Abstractions;

namespace WebApplication1.Application.Services;

public class HardwareApplicationService
{
    private readonly IRelayCommandPublisher _relayCommandPublisher;

    public HardwareApplicationService(IRelayCommandPublisher relayCommandPublisher)
    {
        _relayCommandPublisher = relayCommandPublisher;
    }

    public Task SendRelayCommandAsync(int relay, string action) =>
        _relayCommandPublisher.PublishAsync(relay, action);
}
