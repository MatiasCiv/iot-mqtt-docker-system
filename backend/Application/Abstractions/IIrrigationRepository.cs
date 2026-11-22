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
    Task<bool> IsRelayAssignedAsync(int relayChannelId, int? exceptCultivoId = null);
    void AddEtapa(Etapa etapa);
    void RemoveEtapa(Etapa etapa);
    Task<List<IrrigationSchedule>> GetSchedulesAsync(int etapaId);
    Task<List<IrrigationSchedule>> GetSchedulesAsync(int etapaId, int dayOfWeek);
    Task<IrrigationSchedule?> GetScheduleByIdAsync(int id);
    void AddSchedule(IrrigationSchedule schedule);
    void RemoveSchedule(IrrigationSchedule schedule);
    Task<RelayChannel?> GetRelayChannelByIdAsync(int id);
    Task<List<RelayStatus>> GetLatestRelayStatusesAsync();
    Task SaveChangesAsync();
}
