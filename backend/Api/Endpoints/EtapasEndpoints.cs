using WebApplication1.Application.Services;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Api.Endpoints;

public static class EtapasEndpoints
{
    public static IEndpointRouteBuilder MapEtapasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/etapas", async (Etapa etapa, IrrigationApplicationService service) =>
            Results.Ok(await service.CreateEtapaAsync(etapa)));

        app.MapGet("/etapas/{cultivoId}", async (int cultivoId, IrrigationApplicationService service) =>
            Results.Ok(await service.GetEtapasAsync(cultivoId)));

        app.MapDelete("/etapas/{id}", async (int id, IrrigationApplicationService service) =>
        {
            if (!await service.DeleteEtapaAsync(id)) return Results.NotFound();
            return Results.Ok();
        });

        return app;
    }
}
