using System.Globalization;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;
using WebApplication1.Domain.Services;
using WebApplication1.Infrastructure.Persistence;

namespace WebApplication1.Infrastructure.Automation;

public class AutomationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IRelayCommandPublisher _relayCommandPublisher;
    private readonly ILogger<AutomationService> _logger;

    public AutomationService(
        IServiceScopeFactory scopeFactory,
        IRelayCommandPublisher relayCommandPublisher,
        ILogger<AutomationService> logger)
    {
        _scopeFactory = scopeFactory;
        _relayCommandPublisher = relayCommandPublisher;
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
        var localNow = DateTime.Now;

        foreach (var cultivo in cultivos)
        {
            if (cultivo.Modo == "MANUAL")
            {
                continue;
            }

            var etapas = await db.Etapas
                .Where(etapa => etapa.CultivoId == cultivo.Id)
                .OrderBy(etapa => etapa.Id)
                .ToListAsync();
            var etapaActual = cultivo.ObtenerEtapaActual(etapas, DateTime.UtcNow);

            var relayChannel = cultivo.Relay;
            int? nodeAddress = null;
            if (cultivo.RelayChannelId is int relayChannelId)
            {
                var registeredRelay = await db.RelayChannels
                    .Include(relay => relay.Node)
                    .SingleOrDefaultAsync(relay => relay.Id == relayChannelId);
                if (registeredRelay?.Node is null)
                {
                    _logger.LogError(
                        "Crop {CropName} references missing relay channel {RelayChannelId}.",
                        cultivo.Nombre,
                        relayChannelId);
                    continue;
                }

                relayChannel = registeredRelay.Channel;
                nodeAddress = registeredRelay.Node.Address;
            }

            var relayStatus = await db.RelayStatuses
                .Where(status => status.Relay == relayChannel && status.NodeAddress == nodeAddress)
                .OrderByDescending(status => status.Timestamp)
                .Select(status => status.Status)
                .FirstOrDefaultAsync() ?? "UNKNOWN";

            if (etapaActual is null)
            {
                if (cultivo.EstrategiaRiego == "PROGRAMADO" && relayStatus == "ON")
                {
                    await PublishRelayCommandAsync(nodeAddress, null, relayChannel, "OFF");
                }

                continue;
            }

            if (cultivo.EstrategiaRiego == "PROGRAMADO")
            {
                await ProcessScheduledIrrigationAsync(
                    db,
                    cultivo.Nombre,
                    etapaActual,
                    nodeAddress,
                    relayChannel,
                    relayStatus,
                    localNow);
                continue;
            }

            if (cultivo.EstrategiaRiego != "HUMEDAD")
            {
                _logger.LogError(
                    "Crop {CropName} has unsupported irrigation strategy {Strategy}.",
                    cultivo.Nombre,
                    cultivo.EstrategiaRiego);
                continue;
            }

            var reading = await db.Readings
                .Where(item => item.DeviceId == cultivo.SensorId)
                .OrderByDescending(item => item.Timestamp)
                .FirstOrDefaultAsync();
            if (reading is null)
            {
                _logger.LogInformation("No sensor reading available for crop {CropName}.", cultivo.Nombre);
                continue;
            }

            var action = IrrigationPolicy.Decide(
                reading.Humedad,
                etapaActual.HumedadMin,
                etapaActual.HumedadMax,
                relayStatus);
            if (action == RelayAction.None)
            {
                continue;
            }

            await PublishRelayCommandAsync(
                nodeAddress,
                cultivo.SensorId,
                relayChannel,
                action.ToString().ToUpperInvariant());
        }
    }

    private async Task ProcessScheduledIrrigationAsync(
        AppDbContext db,
        string cropName,
        Etapa stage,
        int? nodeAddress,
        int relayChannel,
        string relayStatus,
        DateTime localNow)
    {
        IrrigationSchedule? activeSchedule = null;
        DateTime scheduledEnd = default;

        if (stage.RiegoActivo)
        {
            var schedules = await db.IrrigationSchedules
                .Where(schedule => schedule.EtapaId == stage.Id && schedule.DayOfWeek == (int)localNow.DayOfWeek)
                .ToListAsync();

            foreach (var schedule in schedules)
            {
                if (!TimeOnly.TryParseExact(
                    schedule.StartTime,
                    "HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var startTime))
                {
                    _logger.LogError(
                        "Schedule {ScheduleId} has invalid time {StartTime}.",
                        schedule.Id,
                        schedule.StartTime);
                    continue;
                }

                var start = localNow.Date.Add(startTime.ToTimeSpan());
                var end = start.AddMinutes(schedule.DurationMinutes);
                if (localNow >= start && localNow < end)
                {
                    activeSchedule = schedule;
                    scheduledEnd = end;
                    break;
                }
            }
        }

        if (activeSchedule is not null && relayStatus != "ON")
        {
            var remainingSeconds = (int)Math.Ceiling((scheduledEnd - localNow).TotalSeconds);
            _logger.LogInformation(
                "Starting scheduled irrigation for crop {CropName}, node {NodeAddress}, relay {Relay}, for {DurationSeconds} seconds.",
                cropName,
                nodeAddress,
                relayChannel,
                remainingSeconds);
            await PublishRelayCommandAsync(
                nodeAddress,
                null,
                relayChannel,
                "ON",
                remainingSeconds);
        }
        else if (activeSchedule is null && relayStatus == "ON")
        {
            _logger.LogInformation(
                "Stopping scheduled irrigation for crop {CropName}, node {NodeAddress}, relay {Relay}.",
                cropName,
                nodeAddress,
                relayChannel);
            await PublishRelayCommandAsync(nodeAddress, null, relayChannel, "OFF");
        }
    }

    private Task PublishRelayCommandAsync(
        int? nodeAddress,
        string? deviceId,
        int relayChannel,
        string action,
        int? durationSeconds = null)
    {
        _logger.LogInformation(
            "Publishing relay command for node {NodeAddress}, relay {Relay}: {Action}.",
            nodeAddress,
            relayChannel,
            action);
        return _relayCommandPublisher.PublishAsync(
            nodeAddress,
            relayChannel,
            action,
            deviceId,
            durationSeconds);
    }
}
