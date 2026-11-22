using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class IrrigationSchedule
{
    public int Id { get; set; }

    public int EtapaId { get; set; }

    public int DayOfWeek { get; set; }

    public string StartTime { get; set; } = "06:00";

    public int DurationMinutes { get; set; }

    [JsonIgnore]
    public Etapa? Etapa { get; set; }
}
