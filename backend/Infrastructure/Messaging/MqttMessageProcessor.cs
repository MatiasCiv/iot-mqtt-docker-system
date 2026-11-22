using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebApplication1.Domain.Entities;
using WebApplication1.Infrastructure.Persistence;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttMessageProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MqttMessageProcessor> _logger;
    private readonly CommunicationsDiagnosticsState _communicationsState;

    public MqttMessageProcessor(
        IServiceScopeFactory scopeFactory,
        ILogger<MqttMessageProcessor> logger,
        CommunicationsDiagnosticsState communicationsState)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _communicationsState = communicationsState;
    }

    public async Task ProcessAsync(ReadOnlyMemory<byte> payloadBytes)
    {
        var payload = Encoding.UTF8.GetString(payloadBytes.Span);
        _logger.LogInformation("MQTT message received: {Payload}", payload);

        if (payload.StartsWith("STATUS:", StringComparison.Ordinal))
        {
            var connected = string.Equals(payload, "STATUS:CONNECTED", StringComparison.Ordinal);
            _communicationsState.RecordBridgeStatus(connected, null, null, null);
            return;
        }

        if (_communicationsState.TryRecordDiagnosticPayload(payload))
        {
            return;
        }

        try
        {
            if (payload.Contains("temperatura") && payload.Contains("humedad"))
            {
                var message = JsonSerializer.Deserialize<SensorReadingMessage>(payload);
                if (message is null) return;

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deviceId = message.DeviceId;
                if (message.NodeAddress is int nodeAddress && message.SensorChannel is int sensorChannel)
                {
                    var sensor = await db.SensorChannels
                        .Include(item => item.Node)
                        .SingleOrDefaultAsync(item =>
                            item.Node != null && item.Node.Address == nodeAddress && item.Channel == sensorChannel);
                    if (sensor is null)
                    {
                        _logger.LogWarning(
                            "Ignoring reading from unregistered sensor channel {SensorChannel} on Modbus node {NodeAddress}.",
                            sensorChannel,
                            nodeAddress);
                        return;
                    }

                    deviceId = sensor.DeviceId;
                }

                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    _logger.LogWarning("Ignoring sensor reading without a registered deviceId or node/channel.");
                    return;
                }

                var reading = new Reading
                {
                    DeviceId = deviceId,
                    Temperatura = message.Temperatura ?? 0,
                    TemperaturaDisponible = message.TemperaturaDisponible ?? message.Temperatura.HasValue,
                    Humedad = message.Humedad,
                    Timestamp = DateTime.UtcNow
                };
                var location = message.NodeAddress is int readingNodeAddress &&
                               message.SensorChannel is int readingSensorChannel
                    ? $"Nodo {readingNodeAddress}, sensor {readingSensorChannel}"
                    : $"Sensor {deviceId}";
                _communicationsState.RecordEvent(
                    "Lectura",
                    $"{location}: {message.Humedad:0.0} %",
                    payload);
                db.Readings.Add(reading);
                await db.SaveChangesAsync();
                _logger.LogInformation("Sensor reading saved.");
            }
            else if (payload.Contains("relay") && payload.Contains("status"))
            {
                var relayStatus = JsonSerializer.Deserialize<RelayStatus>(payload);
                if (relayStatus is null) return;

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                relayStatus.Timestamp = DateTime.UtcNow;
                _communicationsState.RecordEvent(
                    "Estado de relé",
                    $"Nodo {relayStatus.NodeAddress?.ToString() ?? "?"}, relé {relayStatus.Relay}: {relayStatus.Status}",
                    payload);
                db.RelayStatuses.Add(relayStatus);
                await db.SaveChangesAsync();
                _logger.LogInformation("Relay status saved.");
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Error persisting MQTT message.");
        }
    }

    private sealed class SensorReadingMessage
    {
        [JsonPropertyName("deviceId")]
        public string? DeviceId { get; set; }

        [JsonPropertyName("nodeAddress")]
        public int? NodeAddress { get; set; }

        [JsonPropertyName("sensorChannel")]
        public int? SensorChannel { get; set; }

        [JsonPropertyName("temperatura")]
        public double? Temperatura { get; set; }

        [JsonPropertyName("temperaturaDisponible")]
        public bool? TemperaturaDisponible { get; set; }

        [JsonPropertyName("humedad")]
        public double Humedad { get; set; }
    }
}
