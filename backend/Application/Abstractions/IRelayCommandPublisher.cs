namespace WebApplication1.Application.Abstractions;

public interface IRelayCommandPublisher
{
    Task PublishAsync(int relay, string action);
}
