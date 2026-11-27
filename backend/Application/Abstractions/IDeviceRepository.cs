using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Abstractions;

public interface IDeviceRepository
{
    Task<List<ModbusNode>> GetNodesAsync();
    Task<ModbusNode?> GetNodeByIdAsync(int id);
    Task<bool> NodeAddressExistsAsync(int address, int? exceptNodeId = null);
    Task<bool> SensorChannelExistsAsync(int nodeId, int channel, int? exceptSensorId = null);
    Task<bool> RelayChannelExistsAsync(int nodeId, int channel, int? exceptRelayId = null);
    Task<SensorChannel?> GetSensorByIdAsync(int id);
    Task<SensorChannel?> GetSensorByDeviceIdAsync(string deviceId);
    Task<Reading?> GetLatestRawReadingAsync(string deviceId);
    Task<RelayChannel?> GetRelayByIdAsync(int id);
    Task<bool> IsSensorAssignedAsync(string deviceId);
    Task<bool> IsRelayAssignedAsync(int relayId);
    Task<bool> HasRelayStatusAsync(int nodeAddress, int channel);
    Task<bool> HasRelayStatusesAtAddressAsync(int nodeAddress);
    Task UpdateCultivoRelayNumbersAsync(int relayId, int channel);
    void AddNode(ModbusNode node);
    void AddSensorChannel(SensorChannel sensor);
    void AddRelayChannel(RelayChannel relay);
    void RemoveSensorChannel(SensorChannel sensor);
    void RemoveRelayChannel(RelayChannel relay);
    Task SaveChangesAsync();
}
