namespace WebApplication1.Api.Contracts;

public class CultivoConfigurationRequest
{
    public string SensorId { get; set; } = "";

    public int? RelayChannelId { get; set; }

    public string EstrategiaRiego { get; set; } = "HUMEDAD";
}
