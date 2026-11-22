using WebApplication1.Application.Abstractions;
using WebApplication1.Api.Contracts;

namespace WebApplication1.Application.Services;

public class HardwareApplicationService
{
    private readonly IRelayCommandPublisher _relayCommandPublisher;
    private readonly IDeviceRepository _deviceRepository;

    public HardwareApplicationService(
        IRelayCommandPublisher relayCommandPublisher,
        IDeviceRepository deviceRepository)
    {
        _relayCommandPublisher = relayCommandPublisher;
        _deviceRepository = deviceRepository;
    }

    public async Task SendRelayCommandAsync(RelayRequest request)
    {
        if (request.Action is not ("ON" or "OFF"))
        {
            throw new ArgumentException("La acción debe ser ON u OFF.");
        }

        if (request.RelayChannelId is int relayChannelId)
        {
            var relay = await _deviceRepository.GetRelayByIdAsync(relayChannelId);
            if (relay?.Node is null)
            {
                throw new ArgumentException("El relé indicado no está registrado.");
            }

            await _relayCommandPublisher.PublishAsync(relay.Node.Address, relay.Channel, request.Action);
            return;
        }

        if (request.Relay is int legacyRelay)
        {
            await _relayCommandPublisher.PublishAsync(null, legacyRelay, request.Action);
            return;
        }

        throw new ArgumentException("Indica un relé registrado.");
    }
}
