using System.Globalization;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Services;

public sealed record CurrentStage(string Name, int DaysElapsed);

public class IrrigationApplicationService
{
    private readonly IIrrigationRepository _repository;
    private readonly IDeviceRepository _deviceRepository;

    public IrrigationApplicationService(IIrrigationRepository repository, IDeviceRepository deviceRepository)
    {
        _repository = repository;
        _deviceRepository = deviceRepository;
    }

    public Task<List<Reading>> GetReadingsAsync(string? deviceId, int limit) =>
        _repository.GetReadingsAsync(deviceId, limit);

    public Task<List<Cultivo>> GetCultivosAsync() => _repository.GetCultivosAsync();

    public async Task<Cultivo> CreateCultivoAsync(Cultivo cultivo)
    {
        if (cultivo.Modo is not ("AUTO" or "MANUAL"))
        {
            throw new ArgumentException("El modo debe ser AUTO o MANUAL.");
        }

        ValidateStrategy(cultivo.EstrategiaRiego);
        await ValidateSensorAsync(cultivo.SensorId, cultivo.EstrategiaRiego);

        if (cultivo.RelayChannelId is int relayChannelId)
        {
            var relay = await _repository.GetRelayChannelByIdAsync(relayChannelId);
            if (relay is null)
            {
                throw new ArgumentException("El relé seleccionado no está registrado.");
            }

            if (await _repository.IsRelayAssignedAsync(relayChannelId))
            {
                throw new ArgumentException("Ese relé ya está asignado a otro cultivo.");
            }

            cultivo.Relay = relay.Channel;
        }

        _repository.AddCultivo(cultivo);
        await _repository.SaveChangesAsync();
        return cultivo;
    }

    public async Task<bool> UpdateCultivoConfigurationAsync(
        int cultivoId,
        string sensorId,
        int? relayChannelId,
        string strategy)
    {
        ValidateStrategy(strategy);
        await ValidateSensorAsync(sensorId, strategy);

        if (relayChannelId is null)
        {
            throw new ArgumentException("Selecciona un relé registrado.");
        }

        var cultivo = await _repository.GetCultivoByIdAsync(cultivoId);
        if (cultivo is null) return false;

        var relay = await _repository.GetRelayChannelByIdAsync(relayChannelId.Value);
        if (relay is null)
        {
            throw new ArgumentException("El relé seleccionado no está registrado.");
        }

        if (await _repository.IsRelayAssignedAsync(relayChannelId.Value, cultivoId))
        {
            throw new ArgumentException("Ese relé ya está asignado a otro cultivo.");
        }

        cultivo.SensorId = sensorId;
        cultivo.RelayChannelId = relayChannelId;
        cultivo.Relay = relay.Channel;
        cultivo.EstrategiaRiego = strategy;
        await _repository.SaveChangesAsync();
        return true;
    }

    private static void ValidateStrategy(string strategy)
    {
        if (strategy is not ("HUMEDAD" or "PROGRAMADO"))
        {
            throw new ArgumentException("La estrategia debe ser HUMEDAD o PROGRAMADO.");
        }
    }

    private async Task ValidateSensorAsync(string sensorId, string strategy)
    {
        if (strategy == "HUMEDAD" && string.IsNullOrWhiteSpace(sensorId))
        {
            throw new ArgumentException("El riego por humedad requiere un sensor registrado.");
        }

        if (!string.IsNullOrWhiteSpace(sensorId) &&
            await _deviceRepository.GetSensorByDeviceIdAsync(sensorId) is null)
        {
            throw new ArgumentException("El sensor seleccionado no está registrado.");
        }
    }

    public async Task<Cultivo?> StartCultivoAsync(int id)
    {
        var cultivo = await _repository.GetCultivoByIdAsync(id);
        if (cultivo is null) return null;

        cultivo.FechaInicio = DateTime.UtcNow;
        await _repository.SaveChangesAsync();
        return cultivo;
    }

    public async Task<bool> DeleteCultivoAsync(int id)
    {
        var cultivo = await _repository.GetCultivoByIdAsync(id);
        if (cultivo is null) return false;

        _repository.RemoveCultivo(cultivo);
        await _repository.SaveChangesAsync();
        return true;
    }

    public async Task<CurrentStage?> GetCurrentStageAsync(int id)
    {
        var cultivo = await _repository.GetCultivoByIdAsync(id);
        if (cultivo is null) return null;

        var now = DateTime.UtcNow;
        var daysElapsed = (now - cultivo.FechaInicio).Days;
        var stage = cultivo.ObtenerEtapaActual(await _repository.GetEtapasAsync(id), now);
        return new CurrentStage(stage?.Nombre ?? "Finalizado", daysElapsed);
    }

    public async Task<bool> SetModeAsync(int cultivoId, string mode)
    {
        if (mode is not ("AUTO" or "MANUAL"))
        {
            throw new ArgumentException("El modo debe ser AUTO o MANUAL.");
        }

        var cultivo = await _repository.GetCultivoByIdAsync(cultivoId);
        if (cultivo is null) return false;

        cultivo.Modo = mode;
        await _repository.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetIrrigationStrategyAsync(int cultivoId, string strategy)
    {
        ValidateStrategy(strategy);

        var cultivo = await _repository.GetCultivoByIdAsync(cultivoId);
        if (cultivo is null) return false;

        if (strategy == "HUMEDAD" && string.IsNullOrWhiteSpace(cultivo.SensorId))
        {
            throw new ArgumentException("El riego por humedad requiere un sensor registrado.");
        }

        cultivo.EstrategiaRiego = strategy;
        await _repository.SaveChangesAsync();
        return true;
    }

    public async Task<Etapa> CreateEtapaAsync(Etapa etapa)
    {
        _repository.AddEtapa(etapa);
        await _repository.SaveChangesAsync();
        return etapa;
    }

    public Task<List<Etapa>> GetEtapasAsync(int cultivoId) =>
        _repository.GetEtapasAsync(cultivoId);

    public Task<List<IrrigationSchedule>> GetSchedulesAsync(int etapaId) =>
        _repository.GetSchedulesAsync(etapaId);

    public async Task<IrrigationSchedule> CreateScheduleAsync(
        int etapaId,
        int dayOfWeek,
        string startTime,
        int durationMinutes)
    {
        if (dayOfWeek is < 0 or > 6)
        {
            throw new ArgumentException("El día de la semana debe estar entre 0 y 6.");
        }

        if (!TimeOnly.TryParseExact(
            startTime,
            "HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedStartTime))
        {
            throw new ArgumentException("La hora debe tener el formato HH:mm.");
        }

        if (durationMinutes is < 1 or > 180)
        {
            throw new ArgumentException("La duración debe estar entre 1 y 180 minutos.");
        }

        if (parsedStartTime.ToTimeSpan() + TimeSpan.FromMinutes(durationMinutes) > TimeSpan.FromDays(1))
        {
            throw new ArgumentException("El riego programado debe finalizar antes de medianoche.");
        }

        var etapa = await _repository.GetEtapaByIdAsync(etapaId);
        if (etapa is null)
        {
            throw new ArgumentException("No existe la etapa indicada.");
        }

        var cultivo = await _repository.GetCultivoByIdAsync(etapa.CultivoId);
        if (cultivo?.EstrategiaRiego != "PROGRAMADO")
        {
            throw new ArgumentException("La receta del cultivo debe usar la estrategia PROGRAMADO.");
        }

        var existingSchedules = await _repository.GetSchedulesAsync(etapaId, dayOfWeek);
        var requestedStart = parsedStartTime.ToTimeSpan();
        var requestedEnd = requestedStart + TimeSpan.FromMinutes(durationMinutes);
        foreach (var existingSchedule in existingSchedules)
        {
            if (!TimeOnly.TryParseExact(
                existingSchedule.StartTime,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var existingStart))
            {
                continue;
            }

            var existingEnd = existingStart.ToTimeSpan() + TimeSpan.FromMinutes(existingSchedule.DurationMinutes);
            if (requestedStart < existingEnd && existingStart.ToTimeSpan() < requestedEnd)
            {
                throw new ArgumentException("Los horarios de riego de una etapa no pueden solaparse.");
            }
        }

        var schedule = new IrrigationSchedule
        {
            EtapaId = etapaId,
            DayOfWeek = dayOfWeek,
            StartTime = startTime,
            DurationMinutes = durationMinutes
        };
        _repository.AddSchedule(schedule);
        await _repository.SaveChangesAsync();
        return schedule;
    }

    public async Task<bool> DeleteScheduleAsync(int id)
    {
        var schedule = await _repository.GetScheduleByIdAsync(id);
        if (schedule is null) return false;

        _repository.RemoveSchedule(schedule);
        await _repository.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteEtapaAsync(int id)
    {
        var etapa = await _repository.GetEtapaByIdAsync(id);
        if (etapa is null) return false;

        _repository.RemoveEtapa(etapa);
        await _repository.SaveChangesAsync();
        return true;
    }

    public Task<List<RelayStatus>> GetLatestRelayStatusesAsync() =>
        _repository.GetLatestRelayStatusesAsync();
}
