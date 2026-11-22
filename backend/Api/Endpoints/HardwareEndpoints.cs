using WebApplication1.Application.Services;
using WebApplication1.Api.Contracts;

namespace WebApplication1.Api.Endpoints;

public static class HardwareEndpoints
{
    public static IEndpointRouteBuilder MapHardwareEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/relay-status", async (IrrigationApplicationService service) =>
            Results.Ok(await service.GetLatestRelayStatusesAsync()));

        app.MapPost("/relay-control", async (HardwareApplicationService service, RelayRequest data) =>
        {
            await service.SendRelayCommandAsync(data.Relay, data.Action);
            return Results.Ok(new { mensaje = "Comando enviado" });
        });

        return app;
    }
}
