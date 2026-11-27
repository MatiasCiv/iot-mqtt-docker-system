namespace WebApplication1.Domain.Entities;

public class WellInputStatus
{
    public int NodeAddress { get; set; }

    public int InputChannel { get; set; }

    public int RawLevel { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}
