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

    public Task<List<Reading>> GetReadingsAsync(string? deviceId, int limit)
    {
        var query = _db.Readings.AsQueryable();
        if (deviceId is not null)
        {
            query = query.Where(reading => reading.DeviceId == deviceId);
        }

        return query
            .OrderByDescending(reading => reading.Timestamp)
            .Take(limit)
            .ToListAsync();
    }

    public Task<List<Cultivo>> GetCultivosAsync() => _db.Cultivos.ToListAsync();

    public Task<Cultivo?> GetCultivoByIdAsync(int id) => _db.Cultivos.FindAsync(id).AsTask();

    public void AddCultivo(Cultivo cultivo) => _db.Cultivos.Add(cultivo);

    public void RemoveCultivo(Cultivo cultivo) => _db.Cultivos.Remove(cultivo);

    public Task<List<Etapa>> GetEtapasAsync(int cultivoId) =>
        _db.Etapas.Where(etapa => etapa.CultivoId == cultivoId).ToListAsync();

    public Task<Etapa?> GetEtapaByIdAsync(int id) => _db.Etapas.FindAsync(id).AsTask();

    public void AddEtapa(Etapa etapa) => _db.Etapas.Add(etapa);

    public void RemoveEtapa(Etapa etapa) => _db.Etapas.Remove(etapa);

    public Task<List<RelayStatus>> GetLatestRelayStatusesAsync() =>
        _db.RelayStatuses
            .GroupBy(relay => relay.Relay)
            .Select(group => group.OrderByDescending(relay => relay.Timestamp).First())
            .ToListAsync();

    public Task SaveChangesAsync() => _db.SaveChangesAsync();
}
