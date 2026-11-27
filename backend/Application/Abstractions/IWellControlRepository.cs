using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Abstractions;

public interface IWellControlRepository
{
    Task<WellConfiguration> GetConfigurationAsync(CancellationToken cancellationToken);

    Task<bool> NodeAddressExistsAsync(int nodeAddress, CancellationToken cancellationToken);

    Task<List<ModbusNode>> GetNodesAsync(CancellationToken cancellationToken);

    Task<WellInputStatus?> GetInputStatusAsync(
        int nodeAddress,
        int inputChannel,
        CancellationToken cancellationToken);

    Task SaveConfigurationAsync(WellConfiguration configuration, CancellationToken cancellationToken);

    Task SaveInputStatusAsync(WellInputStatus inputStatus, CancellationToken cancellationToken);
}
