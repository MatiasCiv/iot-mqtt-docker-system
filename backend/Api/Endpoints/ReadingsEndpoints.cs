using WebApplication1.Application.Services;

namespace WebApplication1.Api.Endpoints;

public static class ReadingsEndpoints
{
    public static IEndpointRouteBuilder MapReadingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/readings", async (IrrigationApplicationService service) =>
            Results.Ok(await service.GetReadingsAsync(null, 50)));

        app.MapGet("/readings/{deviceId}", async (string deviceId, IrrigationApplicationService service) =>
            Results.Ok(await service.GetReadingsAsync(deviceId, 50)));

        return app;
    }
}
