using System.Text.Json;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Application.Abstractions;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttRelayCommandPublisher : IRelayCommandPublisher
{
    private readonly IMqttClient _mqttClient;

    public MqttRelayCommandPublisher(IMqttClient mqttClient)
    {
        _mqttClient = mqttClient;
    }

    public Task PublishAsync(int relay, string action)
    {
        var payload = JsonSerializer.Serialize(new { relay, action });
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("rs485/commands")
            .WithPayload(payload)
            .Build();

        return _mqttClient.PublishAsync(message);
    }
}
