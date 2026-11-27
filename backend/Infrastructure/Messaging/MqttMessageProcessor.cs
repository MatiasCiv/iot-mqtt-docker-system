using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebApplication1.Domain.Entities;
using WebApplication1.Application.Services;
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
            var messageType = GetMessageType(payload);
            if (string.Equals(messageType, "wellInput", StringComparison.Ordinal))
            {
                var inputMessage = JsonSerializer.Deserialize<WellInputMessage>(payload);
                if (inputMessage is null)
                {
                    return;
                }

                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IWellControlService>();
                await service.RecordInputAsync(
                    inputMessage.NodeAddress,
                    inputMessage.InputChannel,
                    inputMessage.RawLevel,
                    CancellationToken.None);
                _communicationsState.RecordEvent(
                    "Pozo",
                    $"Boya del nodo {inputMessage.NodeAddress}, entrada {inputMessage.InputChannel}: nivel eléctrico {inputMessage.RawLevel}",
                    payload);
                return;
            }

            if (string.Equals(messageType, "wellRelayStatus", StringComparison.Ordinal))
            {
                var relayMessage = JsonSerializer.Deserialize<WellRelayStatusMessage>(payload);
                if (relayMessage is null)
                {
                    return;
                }

                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IWellControlService>();
                await service.RecordRelayStatusAsync(relayMessage.Active, CancellationToken.None);
                _communicationsState.RecordEvent(
                    "Pozo",
                    relayMessage.Active ? "Relé de llenado del Mega: ON" : "Relé de llenado del Mega: OFF",
                    payload);
                return;
            }

            if (payload.Contains("temperatura") && payload.Contains("humedad"))
            {
                var message = JsonSerializer.Deserialize<SensorReadingMessage>(payload);
                if (message is null) return;

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deviceId = message.DeviceId;
                SensorChannel? sensorChannelConfiguration = null;
                if (message.NodeAddress is int nodeAddress && message.SensorChannel is int sensorChannel)
                {
                    sensorChannelConfiguration = await db.SensorChannels
                        .Include(item => item.Node)
                        .SingleOrDefaultAsync(item =>
                            item.Node != null && item.Node.Address == nodeAddress && item.Channel == sensorChannel);
                    if (sensorChannelConfiguration is null)
                    {
                        _logger.LogWarning(
                            "Ignoring reading from unregistered sensor channel {SensorChannel} on Modbus node {NodeAddress}.",
                            sensorChannel,
                            nodeAddress);
                        return;
                    }

                    deviceId = sensorChannelConfiguration.DeviceId;
                }

                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    _logger.LogWarning("Ignoring sensor reading without a registered deviceId or node/channel.");
                    return;
                }

                var rawMoisture = message.HumedadRaw;
                if (rawMoisture is < 0 or > 1023)
                {
                    _logger.LogWarning("Ignoring invalid raw moisture value {RawMoisture}.", rawMoisture);
                    rawMoisture = null;
                }

                var calibratedHumidity = rawMoisture is int raw
                    ? sensorChannelConfiguration?.CalibrateHumidity(raw)
                    : null;
                var humidity = calibratedHumidity ?? message.Humedad;
                var reading = new Reading
                {
                    DeviceId = deviceId,
                    Temperatura = message.Temperatura ?? 0,
                    TemperaturaDisponible = message.TemperaturaDisponible ?? message.Temperatura.HasValue,
                    Humedad = humidity,
                    HumedadRaw = rawMoisture,
                    Timestamp = DateTime.UtcNow
                };
                var location = message.NodeAddress is int readingNodeAddress &&
                               message.SensorChannel is int readingSensorChannel
                    ? $"Nodo {readingNodeAddress}, sensor {readingSensorChannel}"
                    : $"Sensor {deviceId}";
                _communicationsState.RecordEvent(
                    "Lectura",
                    $"{location}: {humidity:0.0} %",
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

    private static string? GetMessageType(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.ValueKind == JsonValueKind.Object &&
               document.RootElement.TryGetProperty("type", out var typeElement) &&
               typeElement.ValueKind == JsonValueKind.String
            ? typeElement.GetString()
            : null;
    }

    private sealed class WellInputMessage
    {
        [JsonPropertyName("nodeAddress")]
        public int NodeAddress { get; set; }

        [JsonPropertyName("inputChannel")]
        public int InputChannel { get; set; }

        [JsonPropertyName("rawLevel")]
        public int RawLevel { get; set; }
    }

    private sealed class WellRelayStatusMessage
    {
        [JsonPropertyName("active")]
        public bool Active { get; set; }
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

        [JsonPropertyName("humedadRaw")]
        public int? HumedadRaw { get; set; }
    }
}
