using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class SensorChannel
{
    public int Id { get; set; }

    public int NodeId { get; set; }

    public int Channel { get; set; }

    public string Name { get; set; } = "";

    public string DeviceId { get; set; } = "";

    [JsonIgnore]
    public ModbusNode? Node { get; set; }
}
