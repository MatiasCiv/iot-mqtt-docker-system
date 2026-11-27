using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Services;

public sealed record DeviceOperationResult<T>(T? Value, string? Error)
{
    public bool Succeeded => Error is null;
}

public class DeviceConfigurationService
{
    private const int MaximumNodes = 32;
    private const int MaximumSensorChannels = 6;
    private const int MaximumRelayChannels = 10;

    private readonly IDeviceRepository _repository;

    public DeviceConfigurationService(IDeviceRepository repository)
    {
        _repository = repository;
    }

    public Task<List<ModbusNode>> GetNodesAsync() => _repository.GetNodesAsync();

    public async Task<DeviceOperationResult<ModbusNode>> CreateNodeAsync(string name, int address)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, "El nombre del nodo es obligatorio y no puede superar 80 caracteres.");
        }

        if (address < 1 || address > 247)
        {
            return new(null, "La dirección Modbus debe estar entre 1 y 247.");
        }

        if ((await _repository.GetNodesAsync()).Count >= MaximumNodes)
        {
            return new(null, $"El gateway Mega admite como máximo {MaximumNodes} nodos activos.");
        }

        if (await _repository.NodeAddressExistsAsync(address))
        {
            return new(null, "Ya existe un nodo con esa dirección Modbus.");
        }

        var node = new ModbusNode { Name = name.Trim(), Address = address };
        _repository.AddNode(node);
        await _repository.SaveChangesAsync();
        return new(node, null);
    }

    public async Task<DeviceOperationResult<ModbusNode>> UpdateNodeAsync(int nodeId, string name, int address)
    {
        var node = await _repository.GetNodeByIdAsync(nodeId);
        if (node is null)
        {
            return new(null, "No existe el nodo indicado.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, "El nombre del nodo es obligatorio y no puede superar 80 caracteres.");
        }

        if (address < 1 || address > 247)
        {
            return new(null, "La dirección Modbus debe estar entre 1 y 247.");
        }

        if (await _repository.NodeAddressExistsAsync(address, nodeId))
        {
            return new(null, "Ya existe otro nodo con esa dirección Modbus.");
        }

        if (address != node.Address && await _repository.HasRelayStatusesAtAddressAsync(node.Address))
        {
            return new(null, "No se puede cambiar la dirección de un nodo con historial de relés; registra un nodo con la nueva dirección.");
        }

        node.Name = name.Trim();
        node.Address = address;
        await _repository.SaveChangesAsync();
        return new(node, null);
    }

    public async Task<DeviceOperationResult<SensorChannel>> AddSensorAsync(
        int nodeId,
        int channel,
        string name)
    {
        var node = await _repository.GetNodeByIdAsync(nodeId);
        if (node is null)
        {
            return new(null, "No existe el nodo indicado.");
        }

        if (channel < 1 || channel > MaximumSensorChannels ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, $"Indica un canal de sensor entre 1 y {MaximumSensorChannels} y un nombre.");
        }

        if (await _repository.SensorChannelExistsAsync(nodeId, channel))
        {
            return new(null, "Ese canal de sensor ya está registrado en el nodo.");
        }

        var sensor = new SensorChannel
        {
            NodeId = nodeId,
            Channel = channel,
            Name = name.Trim(),
            DeviceId = $"sensor-{Guid.NewGuid():N}"
        };
        _repository.AddSensorChannel(sensor);
        await _repository.SaveChangesAsync();
        return new(sensor, null);
    }

    public async Task<DeviceOperationResult<SensorChannel>> UpdateSensorAsync(
        int nodeId,
        int sensorId,
        int channel,
        string name)
    {
        var sensor = await _repository.GetSensorByIdAsync(sensorId);
        if (sensor is null || sensor.NodeId != nodeId)
        {
            return new(null, "No existe el sensor indicado en ese nodo.");
        }

        if (channel < 1 || channel > MaximumSensorChannels ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, $"Indica un canal de sensor entre 1 y {MaximumSensorChannels} y un nombre de hasta 80 caracteres.");
        }

        if (await _repository.SensorChannelExistsAsync(nodeId, channel, sensorId))
        {
            return new(null, "Ese canal de sensor ya está registrado en el nodo.");
        }

        sensor.Channel = channel;
        sensor.Name = name.Trim();
        await _repository.SaveChangesAsync();
        return new(sensor, null);
    }

    public async Task<DeviceOperationResult<bool>> DeleteSensorAsync(int nodeId, int sensorId)
    {
        var sensor = await _repository.GetSensorByIdAsync(sensorId);
        if (sensor is null || sensor.NodeId != nodeId)
        {
            return new(false, "No existe el sensor indicado en ese nodo.");
        }

        if (await _repository.IsSensorAssignedAsync(sensor.DeviceId))
        {
            return new(false, "Reasigna primero los cultivos que usan este sensor.");
        }

        _repository.RemoveSensorChannel(sensor);
        await _repository.SaveChangesAsync();
        return new(true, null);
    }

    public async Task<DeviceOperationResult<SensorChannel>> CaptureSensorCalibrationAsync(
        int nodeId,
        int sensorId,
        string point)
    {
        if (point is not ("dry" or "wet"))
        {
            return new(null, "El punto de calibración debe ser dry o wet.");
        }

        var sensor = await _repository.GetSensorByIdAsync(sensorId);
        if (sensor is null || sensor.NodeId != nodeId)
        {
            return new(null, "No existe el sensor indicado en ese nodo.");
        }

        var latestReading = await _repository.GetLatestRawReadingAsync(sensor.DeviceId);
        if (latestReading?.HumedadRaw is not int raw || raw is < 0 or > 1023)
        {
            return new(null, "El sensor todavía no ha enviado una lectura ADC válida.");
        }

        var readingTimestamp = DateTime.SpecifyKind(latestReading.Timestamp, DateTimeKind.Utc);
        if (DateTime.UtcNow - readingTimestamp > TimeSpan.FromSeconds(60))
        {
            return new(null, "La última lectura es antigua. Espera una lectura nueva antes de calibrar.");
        }

        var otherPoint = point == "dry" ? sensor.WetRaw : sensor.DryRaw;
        if (otherPoint == raw)
        {
            return new(null, "Los dos puntos de calibración no pueden tener el mismo valor ADC.");
        }

        if (point == "dry")
        {
            sensor.DryRaw = raw;
        }
        else
        {
            sensor.WetRaw = raw;
        }

        await _repository.SaveChangesAsync();
        return new(sensor, null);
    }

    public async Task<DeviceOperationResult<bool>> ClearSensorCalibrationAsync(int nodeId, int sensorId)
    {
        var sensor = await _repository.GetSensorByIdAsync(sensorId);
        if (sensor is null || sensor.NodeId != nodeId)
        {
            return new(false, "No existe el sensor indicado en ese nodo.");
        }

        sensor.DryRaw = null;
        sensor.WetRaw = null;
        await _repository.SaveChangesAsync();
        return new(true, null);
    }

    public async Task<DeviceOperationResult<RelayChannel>> AddRelayAsync(
        int nodeId,
        int channel,
        string name)
    {
        if (await _repository.GetNodeByIdAsync(nodeId) is null)
        {
            return new(null, "No existe el nodo indicado.");
        }

        if (channel < 1 || channel > MaximumRelayChannels ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, $"Indica un canal de relé entre 1 y {MaximumRelayChannels} y un nombre.");
        }

        if (await _repository.RelayChannelExistsAsync(nodeId, channel))
        {
            return new(null, "Ese canal de relé ya está registrado en el nodo.");
        }

        var relay = new RelayChannel { NodeId = nodeId, Channel = channel, Name = name.Trim() };
        _repository.AddRelayChannel(relay);
        await _repository.SaveChangesAsync();
        return new(relay, null);
    }

    public async Task<DeviceOperationResult<RelayChannel>> UpdateRelayAsync(
        int nodeId,
        int relayId,
        int channel,
        string name)
    {
        var relay = await _repository.GetRelayByIdAsync(relayId);
        if (relay is null || relay.NodeId != nodeId)
        {
            return new(null, "No existe el relé indicado en ese nodo.");
        }

        if (channel < 1 || channel > MaximumRelayChannels ||
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return new(null, $"Indica un canal de relé entre 1 y {MaximumRelayChannels} y un nombre de hasta 80 caracteres.");
        }

        if (await _repository.RelayChannelExistsAsync(nodeId, channel, relayId))
        {
            return new(null, "Ese canal de relé ya está registrado en el nodo.");
        }

        if (channel != relay.Channel &&
            relay.Node is not null &&
            await _repository.HasRelayStatusAsync(relay.Node.Address, relay.Channel))
        {
            return new(null, "No se puede cambiar el canal de un relé con historial de estados; registra otro canal.");
        }

        relay.Channel = channel;
        relay.Name = name.Trim();
        await _repository.UpdateCultivoRelayNumbersAsync(relayId, channel);
        await _repository.SaveChangesAsync();
        return new(relay, null);
    }

    public async Task<DeviceOperationResult<bool>> DeleteRelayAsync(int nodeId, int relayId)
    {
        var relay = await _repository.GetRelayByIdAsync(relayId);
        if (relay is null || relay.NodeId != nodeId)
        {
            return new(false, "No existe el relé indicado en ese nodo.");
        }

        if (await _repository.IsRelayAssignedAsync(relayId))
        {
            return new(false, "Reasigna primero los cultivos que usan este relé.");
        }

        if (relay.Node is not null && await _repository.HasRelayStatusAsync(relay.Node.Address, relay.Channel))
        {
            return new(false, "No se puede eliminar un relé con historial de estados; edita su canal si es necesario.");
        }

        _repository.RemoveRelayChannel(relay);
        await _repository.SaveChangesAsync();
        return new(true, null);
    }
}
