using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class Reading
{
    public int Id { get; set; }

    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = "";

    [JsonPropertyName("temperatura")]
    public double Temperatura { get; set; }

    [JsonPropertyName("temperaturaDisponible")]
    public bool TemperaturaDisponible { get; set; } = true;

    [JsonPropertyName("humedad")]
    public double Humedad { get; set; }

    [JsonPropertyName("humedadRaw")]
    public int? HumedadRaw { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
