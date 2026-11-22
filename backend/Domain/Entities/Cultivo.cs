namespace WebApplication1.Domain.Entities;

public class Cultivo
{
    public int Id { get; set; }

    public string Nombre { get; set; } = "";

    public string SensorId { get; set; } = "";

    public int Relay { get; set; }

    public DateTime FechaInicio { get; set; } = DateTime.UtcNow;

    public bool Activo { get; set; } = true;

    public List<Etapa> Etapas { get; set; } = new();

    public string Modo { get; set; } = "AUTO";

    public string EstrategiaRiego { get; set; } = "HUMEDAD";

    public int? RelayChannelId { get; set; }

    public Etapa? ObtenerEtapaActual(IEnumerable<Etapa> etapas, DateTime fechaActualUtc)
    {
        var diasTranscurridos = (fechaActualUtc - FechaInicio).Days;
        var diasAcumulados = 0;

        foreach (var etapa in etapas.OrderBy(etapa => etapa.Id))
        {
            diasAcumulados += etapa.DuracionDias;
            if (diasTranscurridos <= diasAcumulados)
            {
                return etapa;
            }
        }

        return null;
    }
}
