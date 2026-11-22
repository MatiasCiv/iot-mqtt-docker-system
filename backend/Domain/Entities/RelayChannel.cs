using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class RelayChannel
{
    public int Id { get; set; }

    public int NodeId { get; set; }

    public int Channel { get; set; }

    public string Name { get; set; } = "";

    [JsonIgnore]
    public ModbusNode? Node { get; set; }
}
