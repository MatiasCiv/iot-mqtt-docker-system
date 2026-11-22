using System.Text;
using System.Text.Json;
using WebApplication1.Domain.Entities;
using WebApplication1.Infrastructure.Persistence;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttMessageProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MqttMessageProcessor> _logger;

    public MqttMessageProcessor(IServiceScopeFactory scopeFactory, ILogger<MqttMessageProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task ProcessAsync(ReadOnlyMemory<byte> payloadBytes)
    {
        var payload = Encoding.UTF8.GetString(payloadBytes.Span);
        _logger.LogInformation("MQTT message received: {Payload}", payload);

        try
        {
            if (payload.Contains("temperatura") && payload.Contains("humedad"))
            {
                var reading = JsonSerializer.Deserialize<Reading>(payload);
                if (reading is null) return;

                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                reading.Timestamp = DateTime.UtcNow;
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
}
