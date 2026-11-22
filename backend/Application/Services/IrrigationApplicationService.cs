using WebApplication1.Application.Abstractions;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Application.Services;

public sealed record CurrentStage(string Name, int DaysElapsed);

public class IrrigationApplicationService
{
    private readonly IIrrigationRepository _repository;

    public IrrigationApplicationService(IIrrigationRepository repository)
    {
        _repository = repository;
    }

    public Task<List<Reading>> GetReadingsAsync(string? deviceId, int limit) =>
        _repository.GetReadingsAsync(deviceId, limit);

    public Task<List<Cultivo>> GetCultivosAsync() => _repository.GetCultivosAsync();

    public async Task<Cultivo> CreateCultivoAsync(Cultivo cultivo)
    {
        _repository.AddCultivo(cultivo);
        await _repository.SaveChangesAsync();
        return cultivo;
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
        var cultivo = await _repository.GetCultivoByIdAsync(cultivoId);
        if (cultivo is null) return false;

        cultivo.Modo = mode;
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
