using WebApplication1.Api.Contracts;

namespace WebApplication1.Application.Services;

public interface IWellControlService
{
    Task<WellControlResponse> GetAsync(CancellationToken cancellationToken);

    Task<WellControlResponse> UpdateAsync(
        WellControlRequest request,
        CancellationToken cancellationToken);

    Task<WellControlResponse> StopAsync(CancellationToken cancellationToken);

    Task RecordInputAsync(
        int nodeAddress,
        int inputChannel,
        int rawLevel,
        CancellationToken cancellationToken);

    Task RecordRelayStatusAsync(bool isOn, CancellationToken cancellationToken);

    Task EvaluateAsync(CancellationToken cancellationToken);
}
