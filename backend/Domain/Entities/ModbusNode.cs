namespace WebApplication1.Domain.Entities;

public class ModbusNode
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public int Address { get; set; }

    public List<SensorChannel> Sensors { get; set; } = new();

    public List<RelayChannel> Relays { get; set; } = new();
}
