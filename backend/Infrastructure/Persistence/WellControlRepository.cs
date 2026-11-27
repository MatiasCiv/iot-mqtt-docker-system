using Microsoft.EntityFrameworkCore;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Infrastructure.Persistence;

public sealed class WellControlRepository(AppDbContext db) : IWellControlRepository
{
    public Task<WellConfiguration> GetConfigurationAsync(CancellationToken cancellationToken) =>
        db.WellConfigurations.SingleAsync(item => item.Id == 1, cancellationToken);

    public Task<bool> NodeAddressExistsAsync(int nodeAddress, CancellationToken cancellationToken) =>
        db.ModbusNodes.AnyAsync(node => node.Address == nodeAddress, cancellationToken);

    public Task<List<ModbusNode>> GetNodesAsync(CancellationToken cancellationToken) =>
        db.ModbusNodes.AsNoTracking().OrderBy(node => node.Address).ToListAsync(cancellationToken);

    public Task<WellInputStatus?> GetInputStatusAsync(
        int nodeAddress,
        int inputChannel,
        CancellationToken cancellationToken) =>
        db.WellInputStatuses.AsNoTracking().SingleOrDefaultAsync(
            item => item.NodeAddress == nodeAddress && item.InputChannel == inputChannel,
            cancellationToken);

    public async Task SaveConfigurationAsync(
        WellConfiguration configuration,
        CancellationToken cancellationToken)
    {
        db.WellConfigurations.Update(configuration);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveInputStatusAsync(
        WellInputStatus inputStatus,
        CancellationToken cancellationToken)
    {
        var existing = await db.WellInputStatuses.FindAsync(
            [inputStatus.NodeAddress, inputStatus.InputChannel],
            cancellationToken);
        if (existing is null)
        {
            db.WellInputStatuses.Add(inputStatus);
        }
        else
        {
            existing.RawLevel = inputStatus.RawLevel;
            existing.ReceivedAt = inputStatus.ReceivedAt;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
