using System.Text.Json.Serialization;

namespace WebApplication1.Domain.Entities;

public class SensorChannel
{
    public int Id { get; set; }

    public int NodeId { get; set; }

    public int Channel { get; set; }

    public string Name { get; set; } = "";

    public string DeviceId { get; set; } = "";

    public int? DryRaw { get; set; }

    public int? WetRaw { get; set; }

    [JsonIgnore]
    public ModbusNode? Node { get; set; }

    public double? CalibrateHumidity(int raw)
    {
        if (DryRaw is not int dryRaw || WetRaw is not int wetRaw || dryRaw == wetRaw)
        {
            return null;
        }

        return Math.Clamp((raw - dryRaw) * 100.0 / (wetRaw - dryRaw), 0, 100);
    }
}
