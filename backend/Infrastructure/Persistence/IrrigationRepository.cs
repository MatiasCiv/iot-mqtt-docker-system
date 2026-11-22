using Microsoft.EntityFrameworkCore;
using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Infrastructure.Persistence;

public class IrrigationRepository : IIrrigationRepository
{
    private readonly AppDbContext _db;

    public IrrigationRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Reading>> GetReadingsAsync(string? deviceId, int limit)
    {
        var query = _db.Readings.AsQueryable();
        if (deviceId is not null)
        {
            query = query.Where(reading => reading.DeviceId == deviceId);
        }

        var readings = await query
            .OrderByDescending(reading => reading.Timestamp)
            .Take(limit)
            .ToListAsync();

        foreach (var reading in readings)
        {
            reading.Timestamp = DateTime.SpecifyKind(reading.Timestamp, DateTimeKind.Utc);
        }

        return readings;
    }

    public Task<List<Cultivo>> GetCultivosAsync() => _db.Cultivos.ToListAsync();

    public Task<Cultivo?> GetCultivoByIdAsync(int id) => _db.Cultivos.FindAsync(id).AsTask();

    public void AddCultivo(Cultivo cultivo) => _db.Cultivos.Add(cultivo);

    public void RemoveCultivo(Cultivo cultivo) => _db.Cultivos.Remove(cultivo);

    public Task<List<Etapa>> GetEtapasAsync(int cultivoId) =>
        _db.Etapas.Where(etapa => etapa.CultivoId == cultivoId).ToListAsync();

    public Task<Etapa?> GetEtapaByIdAsync(int id) => _db.Etapas.FindAsync(id).AsTask();

    public Task<bool> IsRelayAssignedAsync(int relayChannelId, int? exceptCultivoId = null) =>
        _db.Cultivos.AnyAsync(cultivo =>
            cultivo.RelayChannelId == relayChannelId &&
            (exceptCultivoId == null || cultivo.Id != exceptCultivoId));

    public void AddEtapa(Etapa etapa) => _db.Etapas.Add(etapa);

    public void RemoveEtapa(Etapa etapa) => _db.Etapas.Remove(etapa);

    public Task<List<IrrigationSchedule>> GetSchedulesAsync(int etapaId) =>
        _db.IrrigationSchedules
            .Where(schedule => schedule.EtapaId == etapaId)
            .OrderBy(schedule => schedule.DayOfWeek)
            .ThenBy(schedule => schedule.StartTime)
            .ToListAsync();

    public Task<List<IrrigationSchedule>> GetSchedulesAsync(int etapaId, int dayOfWeek) =>
        _db.IrrigationSchedules
            .Where(schedule => schedule.EtapaId == etapaId && schedule.DayOfWeek == dayOfWeek)
            .ToListAsync();

    public Task<IrrigationSchedule?> GetScheduleByIdAsync(int id) =>
        _db.IrrigationSchedules.FindAsync(id).AsTask();

    public void AddSchedule(IrrigationSchedule schedule) => _db.IrrigationSchedules.Add(schedule);

    public void RemoveSchedule(IrrigationSchedule schedule) => _db.IrrigationSchedules.Remove(schedule);

    public Task<RelayChannel?> GetRelayChannelByIdAsync(int id) =>
        _db.RelayChannels.Include(relay => relay.Node).SingleOrDefaultAsync(relay => relay.Id == id);

    public async Task<List<RelayStatus>> GetLatestRelayStatusesAsync()
    {
        var statuses = await _db.RelayStatuses
            .GroupBy(relay => new { relay.NodeAddress, relay.Relay })
            .Select(group => group.OrderByDescending(relay => relay.Timestamp).First())
            .ToListAsync();

        foreach (var status in statuses)
        {
            status.Timestamp = DateTime.SpecifyKind(status.Timestamp, DateTimeKind.Utc);
        }

        return statuses;
    }

    public Task SaveChangesAsync() => _db.SaveChangesAsync();
}
