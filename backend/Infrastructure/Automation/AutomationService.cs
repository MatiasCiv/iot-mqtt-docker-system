using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Domain.Services;
using WebApplication1.Infrastructure.Persistence;

namespace WebApplication1.Infrastructure.Automation;

public class AutomationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMqttClient _mqttClient;
    private readonly ILogger<AutomationService> _logger;

    public AutomationService(
        IServiceScopeFactory scopeFactory,
        IMqttClient mqttClient,
        ILogger<AutomationService> logger)
    {
        _scopeFactory = scopeFactory;
        _mqttClient = mqttClient;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await EjecutarLogica();
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }

    private async Task EjecutarLogica()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cultivos = await db.Cultivos.ToListAsync();

        foreach (var cultivo in cultivos)
        {
            _logger.LogInformation("Processing crop {CropName}.", cultivo.Nombre);

            if (cultivo.Modo == "MANUAL")
            {
                _logger.LogInformation("Crop {CropName} is in MANUAL mode; automation skipped.", cultivo.Nombre);
                continue;
            }

            var lectura = await db.Readings
                .Where(reading => reading.DeviceId == cultivo.SensorId)
                .OrderByDescending(reading => reading.Timestamp)
                .FirstOrDefaultAsync();

            if (lectura == null)
            {
                return;
            }

            var etapas = await db.Etapas
                .Where(etapa => etapa.CultivoId == cultivo.Id)
                .OrderBy(etapa => etapa.Id)
                .ToListAsync();
            var etapaActual = cultivo.ObtenerEtapaActual(etapas, DateTime.UtcNow);

            _logger.LogInformation(
                "Current humidity: {Humidity}; stage minimum: {MinimumHumidity}.",
                lectura.Humedad,
                etapaActual?.HumedadMin);

            if (etapaActual is null)
            {
                continue;
            }

            var estadoReal = await db.RelayStatuses
                .Where(relay => relay.Relay == cultivo.Relay)
                .OrderByDescending(relay => relay.Timestamp)
                .FirstOrDefaultAsync();
            var estadoActual = estadoReal?.Status ?? "UNKNOWN";
            var accion = IrrigationPolicy.Decide(
                lectura.Humedad,
                etapaActual.HumedadMin,
                etapaActual.HumedadMax,
                estadoActual);

            if (accion == RelayAction.None)
            {
                _logger.LogInformation("Humidity is in range; no relay change.");
                continue;
            }

            _logger.LogInformation(
                "{Action} irrigation for relay {Relay}.",
                accion == RelayAction.On ? "Starting" : "Stopping",
                cultivo.Relay);
            await EnviarComandoRelay(cultivo.SensorId, cultivo.Relay, accion.ToString().ToUpperInvariant());
        }
    }

    private async Task EnviarComandoRelay(string deviceId, int relay, string action)
    {
        var comando = new
        {
            deviceId,
            relay,
            action
        };
        var payload = System.Text.Json.JsonSerializer.Serialize(comando);
        _logger.LogInformation("Publishing MQTT command: {Payload}", payload);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic("rs485/commands")
            .WithPayload(payload)
            .Build();

        await _mqttClient.PublishAsync(message);
    }
}
