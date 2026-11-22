using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Exceptions;
using System.Net.Sockets;

namespace WebApplication1.Infrastructure.Messaging;

public class MqttConnectionService : BackgroundService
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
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
            await _mqttClient.SubscribeAsync("rs485/readings", cancellationToken: stoppingToken);
            await _mqttClient.SubscribeAsync("rs485/status", cancellationToken: stoppingToken);
            _logger.LogInformation("Subscribed to MQTT topics.");
        };

        _mqttClient.ApplicationMessageReceivedAsync += message =>
            _messageProcessor.ProcessAsync(message.ApplicationMessage.PayloadSegment);

        _mqttClient.DisconnectedAsync += args =>
        {
            if (args.Exception is not null)
            {
                _logger.LogWarning(args.Exception, "Disconnected from MQTT broker.");
            }
            return Task.CompletedTask;
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            if (!_mqttClient.IsConnected)
            {
                try
                {
                    await _mqttClient.ConnectAsync(options, stoppingToken);
                }
                catch (MqttCommunicationException exception)
                {
                    _logger.LogWarning(
                        exception,
                        "Could not connect to MQTT broker at {Host}:{Port}; retrying.",
                        host,
                        port);
                }
                catch (SocketException exception)
                {
                    _logger.LogWarning(
                        exception,
                        "Could not connect to MQTT broker at {Host}:{Port}; retrying.",
                        host,
                        port);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_mqttClient.IsConnected)
        {
            await _mqttClient.DisconnectAsync(cancellationToken: cancellationToken);
        }
    }
}
