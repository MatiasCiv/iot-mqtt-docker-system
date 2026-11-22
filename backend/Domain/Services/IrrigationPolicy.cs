namespace WebApplication1.Domain.Services;

public enum RelayAction
{
    None,
    On,
    Off
}

public static class IrrigationPolicy
{
    public static RelayAction Decide(double humidity, double humidityMin, double humidityMax, string relayStatus)
    {
        if (humidity < humidityMin && relayStatus != "ON")
        {
            return RelayAction.On;
        }

        if (humidity > humidityMax && relayStatus != "OFF")
        {
            return RelayAction.Off;
        }

        return RelayAction.None;
    }
}
