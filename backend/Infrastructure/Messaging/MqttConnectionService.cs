using MQTTnet;
using MQTTnet.Client;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttConnectionService : IHostedService
{
    private readonly IMqttClient _mqttClient;
    private readonly MqttMessageProcessor _messageProcessor;
    private readonly ILogger<MqttConnectionService> _logger;
    private readonly IConfiguration _configuration;

    public MqttConnectionService(
        IMqttClient mqttClient,
        MqttMessageProcessor messageProcessor,
        ILogger<MqttConnectionService> logger,
        IConfiguration configuration)
    {
        _mqttClient = mqttClient;
        _messageProcessor = messageProcessor;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var host = _configuration["Mqtt:Host"] ?? "localhost";
        var port = _configuration.GetValue("Mqtt:Port", 1883);
        var options = new MqttClientOptionsBuilder()
            .WithClientId("backend-client")
            .WithTcpServer(host, port)
            .Build();

        _mqttClient.ConnectedAsync += async _ =>
        {
            _logger.LogInformation("Connected to MQTT broker.");
            await _mqttClient.SubscribeAsync("rs485/readings");
            await _mqttClient.SubscribeAsync("rs485/status");
            _logger.LogInformation("Subscribed to MQTT topics.");
        };

        _mqttClient.ApplicationMessageReceivedAsync += message =>
            _messageProcessor.ProcessAsync(message.ApplicationMessage.PayloadSegment);

        try
        {
            await _mqttClient.ConnectAsync(options, cancellationToken);
            _logger.LogInformation("Initial MQTT connection requested.");
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not connect to MQTT broker at {Host}:{Port} during startup.", host, port);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
