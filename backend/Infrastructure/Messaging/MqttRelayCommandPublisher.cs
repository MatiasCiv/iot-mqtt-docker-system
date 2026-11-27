using System.Text.Json;
using System.Text.Json.Serialization;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Application.Abstractions;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttRelayCommandPublisher : IRelayCommandPublisher, IWellRelayCommandPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IMqttClient _mqttClient;

    public MqttRelayCommandPublisher(IMqttClient mqttClient)
    {
        _mqttClient = mqttClient;
    }

    public Task PublishAsync(
        int? nodeAddress,
        int relayChannel,
        string action,
        string? deviceId = null,
        int? durationSeconds = null)
    {
        var payload = JsonSerializer.Serialize(new
        {
            nodeAddress,
            relayChannel,
            relay = relayChannel,
            action,
            deviceId,
            durationSeconds
        }, JsonOptions);
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("rs485/commands")
            .WithPayload(payload)
            .Build();

        return _mqttClient.PublishAsync(message);
    }

    public Task PublishWellRelayCommandAsync(string action, int? durationSeconds = null)
    {
        if (action is not ("ON" or "OFF"))
        {
            throw new ArgumentException("La acción del relé del pozo debe ser ON u OFF.", nameof(action));
        }

        if (durationSeconds is < 1 or > 65000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationSeconds),
                "La duración debe estar entre 1 y 65000 segundos.");
        }

        var payload = JsonSerializer.Serialize(new
        {
            target = "well",
            action,
            durationSeconds
        }, JsonOptions);
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("rs485/commands")
            .WithPayload(payload)
            .Build();

        return _mqttClient.PublishAsync(message);
    }
}
