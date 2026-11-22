namespace WebApplication1.Api.Contracts;

public class RelayRequest
{
    public int? RelayChannelId { get; set; }
    public int? Relay { get; set; }
    public string Action { get; set; } = "";
}
