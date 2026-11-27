using Microsoft.EntityFrameworkCore;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Infrastructure.Persistence;

public class DeviceRepository : IDeviceRepository
{
    private readonly AppDbContext _db;

    public DeviceRepository(AppDbContext db)
    {
        _db = db;
    }

    public Task<List<ModbusNode>> GetNodesAsync() =>
        _db.ModbusNodes
            .AsNoTracking()
            .AsSplitQuery()
            .Include(node => node.Sensors.OrderBy(sensor => sensor.Channel))
            .Include(node => node.Relays.OrderBy(relay => relay.Channel))
            .OrderBy(node => node.Address)
            .ToListAsync();

    public Task<ModbusNode?> GetNodeByIdAsync(int id) =>
        _db.ModbusNodes.FindAsync(id).AsTask();

    public Task<bool> NodeAddressExistsAsync(int address, int? exceptNodeId = null) =>
        _db.ModbusNodes.AnyAsync(node =>
            node.Address == address && (exceptNodeId == null || node.Id != exceptNodeId));

    public Task<bool> SensorChannelExistsAsync(int nodeId, int channel, int? exceptSensorId = null) =>
        _db.SensorChannels.AnyAsync(sensor =>
            sensor.NodeId == nodeId &&
            sensor.Channel == channel &&
            (exceptSensorId == null || sensor.Id != exceptSensorId));

    public Task<bool> RelayChannelExistsAsync(int nodeId, int channel, int? exceptRelayId = null) =>
        _db.RelayChannels.AnyAsync(relay =>
            relay.NodeId == nodeId &&
            relay.Channel == channel &&
            (exceptRelayId == null || relay.Id != exceptRelayId));

    public Task<SensorChannel?> GetSensorByIdAsync(int id) =>
        _db.SensorChannels.FindAsync(id).AsTask();

    public Task<SensorChannel?> GetSensorByDeviceIdAsync(string deviceId) =>
        _db.SensorChannels.SingleOrDefaultAsync(sensor => sensor.DeviceId == deviceId);

    public Task<Reading?> GetLatestRawReadingAsync(string deviceId) =>
        _db.Readings
            .Where(reading => reading.DeviceId == deviceId && reading.HumedadRaw != null)
            .OrderByDescending(reading => reading.Timestamp)
            .FirstOrDefaultAsync();

    public Task<RelayChannel?> GetRelayByIdAsync(int id) =>
        _db.RelayChannels.Include(relay => relay.Node).SingleOrDefaultAsync(relay => relay.Id == id);

    public Task<bool> IsSensorAssignedAsync(string deviceId) =>
        _db.Cultivos.AnyAsync(cultivo => cultivo.SensorId == deviceId);

    public Task<bool> IsRelayAssignedAsync(int relayId) =>
        _db.Cultivos.AnyAsync(cultivo => cultivo.RelayChannelId == relayId);

    public Task<bool> HasRelayStatusAsync(int nodeAddress, int channel) =>
        _db.RelayStatuses.AnyAsync(status =>
            status.NodeAddress == nodeAddress && status.Relay == channel);

    public Task<bool> HasRelayStatusesAtAddressAsync(int nodeAddress) =>
        _db.RelayStatuses.AnyAsync(status => status.NodeAddress == nodeAddress);

    public async Task UpdateCultivoRelayNumbersAsync(int relayId, int channel)
    {
        var cultivos = await _db.Cultivos
            .Where(cultivo => cultivo.RelayChannelId == relayId)
            .ToListAsync();

        foreach (var cultivo in cultivos)
        {
            cultivo.Relay = channel;
        }
    }

    public void AddNode(ModbusNode node) => _db.ModbusNodes.Add(node);

    public void AddSensorChannel(SensorChannel sensor) => _db.SensorChannels.Add(sensor);

    public void AddRelayChannel(RelayChannel relay) => _db.RelayChannels.Add(relay);

    public void RemoveSensorChannel(SensorChannel sensor) => _db.SensorChannels.Remove(sensor);

    public void RemoveRelayChannel(RelayChannel relay) => _db.RelayChannels.Remove(relay);

    public Task SaveChangesAsync() => _db.SaveChangesAsync();
}
