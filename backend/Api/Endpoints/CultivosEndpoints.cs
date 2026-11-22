using WebApplication1.Api.Contracts;
using WebApplication1.Application.Services;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Api.Endpoints;

public static class CultivosEndpoints
{
    public static IEndpointRouteBuilder MapCultivosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/cultivos", async (Cultivo cultivo, IrrigationApplicationService service) =>
            Results.Ok(await service.CreateCultivoAsync(cultivo)));

        app.MapPost("/cultivos/{id}/iniciar", async (int id, IrrigationApplicationService service) =>
        {
            var cultivo = await service.StartCultivoAsync(id);
            if (cultivo == null) return Results.NotFound();
            return Results.Ok(cultivo);
        });

        app.MapGet("/cultivos", async (IrrigationApplicationService service) =>
            Results.Ok(await service.GetCultivosAsync()));

        app.MapDelete("/cultivos/{id}", async (int id, IrrigationApplicationService service) =>
        {
            if (!await service.DeleteCultivoAsync(id)) return Results.NotFound();
            return Results.Ok();
        });

        app.MapGet("/cultivos/{id}/etapa-actual", async (int id, IrrigationApplicationService service) =>
        {
            var etapaActual = await service.GetCurrentStageAsync(id);
            if (etapaActual is null) return Results.NotFound();

            return Results.Ok(new
            {
                etapaActual = etapaActual.Name,
                diasTranscurridos = etapaActual.DaysElapsed
            });
        });

        app.MapPost("/modo", async (ModoRequest data, IrrigationApplicationService service) =>
        {
            if (!await service.SetModeAsync(data.CultivoId, data.Modo)) return Results.NotFound();
            return Results.Ok(new { mensaje = "Modo actualizado" });
        });

        return app;
    }
}
