using System.Globalization;
using WebApplication1.Api.Contracts;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Services;

public sealed class WellControlService(
    IWellControlRepository repository,
    IWellRelayCommandPublisher relayCommandPublisher,
    ILogger<WellControlService> logger) : IWellControlService
{
    private static readonly TimeSpan InputFreshness = TimeSpan.FromSeconds(30);

    public async Task<WellControlResponse> GetAsync(CancellationToken cancellationToken)
    {
        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        var input = await repository.GetInputStatusAsync(
            configuration.NodeAddress,
            configuration.InputChannel,
            cancellationToken);
        var nodes = await repository.GetNodesAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var inputFresh = IsInputFresh(input, now);
        bool? highLevelReached = inputFresh && input is not null
            ? input.RawLevel == (configuration.FloatActiveLevel == "HIGH" ? 1 : 0)
            : null;
        var localNow = DateTimeOffset.Now;
        var window = GetWindow(localNow, configuration.WindowStart, configuration.WindowEnd);
        var state = GetState(configuration, inputFresh, highLevelReached, window.IsActive);

        return new WellControlResponse(
            configuration.Enabled,
            configuration.NodeAddress,
            configuration.InputChannel,
            configuration.FloatActiveLevel,
            configuration.MaxRunMinutes,
            configuration.WindowStart,
            configuration.WindowEnd,
            inputFresh,
            highLevelReached,
            input?.ReceivedAt,
            configuration.RelayIsOn,
            configuration.RelayStatusKnown,
            configuration.RunStartedAt,
            state,
            nodes.Select(node => new WellNodeOption(node.Address, node.Name)).ToArray());
    }

    public async Task<WellControlResponse> UpdateAsync(
        WellControlRequest request,
        CancellationToken cancellationToken)
    {
        ValidateRequest(request);
        if (!await repository.NodeAddressExistsAsync(request.NodeAddress, cancellationToken))
        {
            throw new ArgumentException("El nodo Modbus indicado no está registrado.");
        }

        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        configuration.Enabled = request.Enabled;
        configuration.NodeAddress = request.NodeAddress;
        configuration.InputChannel = request.InputChannel;
        configuration.FloatActiveLevel = request.FloatActiveLevel;
        configuration.MaxRunMinutes = request.MaxRunMinutes;
        configuration.WindowStart = request.WindowStart;
        configuration.WindowEnd = request.WindowEnd;
        configuration.TimeoutWindowKey = null;
        await repository.SaveConfigurationAsync(configuration, cancellationToken);

        if (!configuration.Enabled)
        {
            await relayCommandPublisher.PublishWellRelayCommandAsync("OFF");
        }

        return await GetAsync(cancellationToken);
    }

    public async Task<WellControlResponse> StopAsync(CancellationToken cancellationToken)
    {
        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        configuration.Enabled = false;
        configuration.TimeoutWindowKey = null;
        await repository.SaveConfigurationAsync(configuration, cancellationToken);
        await relayCommandPublisher.PublishWellRelayCommandAsync("OFF");
        return await GetAsync(cancellationToken);
    }

    public async Task RecordInputAsync(
        int nodeAddress,
        int inputChannel,
        int rawLevel,
        CancellationToken cancellationToken)
    {
        if (nodeAddress is < 1 or > 247 || inputChannel != 1 || rawLevel is < 0 or > 1)
        {
            logger.LogWarning(
                "Ignoring invalid well input report from node {NodeAddress}, channel {InputChannel}, level {RawLevel}.",
                nodeAddress,
                inputChannel,
                rawLevel);
            return;
        }

        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        if (configuration.NodeAddress != nodeAddress || configuration.InputChannel != inputChannel)
        {
            return;
        }

        await repository.SaveInputStatusAsync(new WellInputStatus
        {
            NodeAddress = nodeAddress,
            InputChannel = inputChannel,
            RawLevel = rawLevel,
            ReceivedAt = DateTimeOffset.UtcNow
        }, cancellationToken);
    }

    public async Task RecordRelayStatusAsync(bool isOn, CancellationToken cancellationToken)
    {
        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        configuration.RelayIsOn = isOn;
        configuration.RelayStatusKnown = true;
        configuration.RelayStatusUpdatedAt = DateTimeOffset.UtcNow;

        if (isOn)
        {
            configuration.RunStartedAt ??= DateTimeOffset.UtcNow;
            configuration.RunWindowKey ??= GetWindow(
                DateTimeOffset.Now,
                configuration.WindowStart,
                configuration.WindowEnd).WindowKey;
        }
        else if (configuration.RunStartedAt is DateTimeOffset runStartedAt &&
                 DateTimeOffset.UtcNow - runStartedAt >= TimeSpan.FromMinutes(configuration.MaxRunMinutes))
        {
            configuration.TimeoutWindowKey = configuration.RunWindowKey;
        }
        else if (configuration.TimeoutWindowKey != configuration.RunWindowKey)
        {
            configuration.RunStartedAt = null;
            configuration.RunWindowKey = null;
        }

        await repository.SaveConfigurationAsync(configuration, cancellationToken);
    }

    public async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        var configuration = await repository.GetConfigurationAsync(cancellationToken);
        if (!configuration.RelayStatusKnown)
        {
            await relayCommandPublisher.PublishWellRelayCommandAsync("OFF");
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var window = GetWindow(DateTimeOffset.Now, configuration.WindowStart, configuration.WindowEnd);
        if (!configuration.RelayIsOn &&
            window.WindowKey is not null &&
            configuration.TimeoutWindowKey is not null &&
            configuration.TimeoutWindowKey != window.WindowKey)
        {
            configuration.TimeoutWindowKey = null;
            configuration.RunStartedAt = null;
            configuration.RunWindowKey = null;
            await repository.SaveConfigurationAsync(configuration, cancellationToken);
        }

        var input = await repository.GetInputStatusAsync(
            configuration.NodeAddress,
            configuration.InputChannel,
            cancellationToken);
        var inputFresh = IsInputFresh(input, now);
        var highLevelReached = inputFresh &&
                               input is not null &&
                               input.RawLevel == (configuration.FloatActiveLevel == "HIGH" ? 1 : 0);

        if (configuration.RunStartedAt is DateTimeOffset runStartedAt &&
            now - runStartedAt >= TimeSpan.FromMinutes(configuration.MaxRunMinutes))
        {
            configuration.TimeoutWindowKey = configuration.RunWindowKey ?? window.WindowKey;
            await repository.SaveConfigurationAsync(configuration, cancellationToken);
            logger.LogWarning(
                "Well filling reached its {MaxRunMinutes}-minute safety timeout; stopping and locking out this schedule window.",
                configuration.MaxRunMinutes);
            if (configuration.RelayIsOn)
            {
                await relayCommandPublisher.PublishWellRelayCommandAsync("OFF");
            }
            return;
        }

        var isLockedOut = window.WindowKey is not null &&
                          configuration.TimeoutWindowKey == window.WindowKey;
        var shouldFill = configuration.Enabled &&
                         window.IsActive &&
                         inputFresh &&
                         !highLevelReached &&
                         !isLockedOut;

        if (shouldFill)
        {
            if (!configuration.RelayIsOn)
            {
                if (configuration.RunStartedAt is null)
                {
                    configuration.RunStartedAt = now;
                    configuration.RunWindowKey = window.WindowKey;
                    await repository.SaveConfigurationAsync(configuration, cancellationToken);
                }

                var durationSeconds = checked(configuration.MaxRunMinutes * 60);
                await relayCommandPublisher.PublishWellRelayCommandAsync("ON", durationSeconds);
            }

            return;
        }

        if (configuration.RelayIsOn)
        {
            await relayCommandPublisher.PublishWellRelayCommandAsync("OFF");
        }
    }

    private static bool IsInputFresh(WellInputStatus? input, DateTimeOffset now) =>
        input is not null &&
        input.ReceivedAt <= now.AddSeconds(5) &&
        now - input.ReceivedAt <= InputFreshness;

    private static string GetState(
        WellConfiguration configuration,
        bool inputFresh,
        bool? highLevelReached,
        bool windowActive)
    {
        if (configuration.RelayIsOn)
        {
            return "Llenando";
        }

        if (!configuration.Enabled)
        {
            return "Control automático desactivado";
        }

        if (!inputFresh)
        {
            return "Sin datos recientes de la boya";
        }

        if (highLevelReached == true)
        {
            return "Nivel alto alcanzado";
        }

        if (!windowActive)
        {
            return "Fuera del horario solar";
        }

        if (GetWindow(DateTimeOffset.Now, configuration.WindowStart, configuration.WindowEnd).WindowKey is { } key &&
            configuration.TimeoutWindowKey == key)
        {
            return "Timeout alcanzado; bloqueado hasta la próxima ventana";
        }

        return configuration.RelayStatusKnown
            ? "Esperando orden de llenado"
            : "Esperando estado del relé del Mega";
    }

    private static (bool IsActive, string? WindowKey) GetWindow(
        DateTimeOffset localNow,
        string startText,
        string endText)
    {
        if (!TimeOnly.TryParseExact(startText, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(endText, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        {
            return (false, null);
        }

        var current = TimeOnly.FromDateTime(localNow.DateTime);
        var crossesMidnight = start > end;
        var active = crossesMidnight
            ? current >= start || current < end
            : current >= start && current < end;

        if (!active)
        {
            return (false, null);
        }

        var windowDate = localNow.Date;
        if (crossesMidnight && current < end)
        {
            windowDate = windowDate.AddDays(-1);
        }

        return (true, $"{windowDate:yyyy-MM-dd} {startText}");
    }

    private static void ValidateRequest(WellControlRequest request)
    {
        if (request.NodeAddress is < 1 or > 247)
        {
            throw new ArgumentException("La dirección del nodo debe estar entre 1 y 247.");
        }

        if (request.InputChannel != 1)
        {
            throw new ArgumentException("El firmware actual ofrece la boya del pozo en la entrada digital 1 (D13).");
        }

        if (request.FloatActiveLevel is not ("HIGH" or "LOW"))
        {
            throw new ArgumentException("El nivel activo de la boya debe ser HIGH o LOW.");
        }

        if (request.MaxRunMinutes is < 1 or > 1083)
        {
            throw new ArgumentException("El timeout debe estar entre 1 y 1083 minutos.");
        }

        if (!TimeOnly.TryParseExact(request.WindowStart, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(request.WindowEnd, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        {
            throw new ArgumentException("El horario debe usar el formato HH:mm.");
        }

        if (start == end)
        {
            throw new ArgumentException("La hora de inicio y fin no pueden ser iguales.");
        }
    }
}
