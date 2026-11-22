using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class RelayStatus
{
    public int Id { get; set; }

    [JsonPropertyName("relay")]
    public int Relay { get; set; }

    [JsonPropertyName("nodeAddress")]
    public int? NodeAddress { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    public DateTime Timestamp { get; set; }
}
