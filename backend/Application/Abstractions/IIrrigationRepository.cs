using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Abstractions;

public interface IIrrigationRepository
{
    Task<List<Reading>> GetReadingsAsync(string? deviceId, int limit);
    Task<List<Cultivo>> GetCultivosAsync();
    Task<Cultivo?> GetCultivoByIdAsync(int id);
    void AddCultivo(Cultivo cultivo);
    void RemoveCultivo(Cultivo cultivo);
    Task<List<Etapa>> GetEtapasAsync(int cultivoId);
    Task<Etapa?> GetEtapaByIdAsync(int id);
    void AddEtapa(Etapa etapa);
    void RemoveEtapa(Etapa etapa);
    Task<List<RelayStatus>> GetLatestRelayStatusesAsync();
    Task SaveChangesAsync();
}
