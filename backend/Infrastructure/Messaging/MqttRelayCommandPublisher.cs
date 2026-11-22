using System.Text.Json;
using System.Text.Json.Serialization;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Application.Abstractions;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttRelayCommandPublisher : IRelayCommandPublisher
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
}
