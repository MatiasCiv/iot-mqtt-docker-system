using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using WebApplication1.Api.Contracts;
using WebApplication1.Application.Services;

namespace WebApplication1.Api.Endpoints;

public static class WellControlEndpoints
{
    public static IEndpointRouteBuilder MapWellControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/pozo", async Task<Ok<WellControlResponse>> (
            IWellControlService service,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetAsync(cancellationToken)))
            .WithName("GetWellControl")
            .WithSummary("Obtiene la configuración y el estado del control del pozo.")
            .WithDescription("Incluye el nodo de la boya, la ventana horaria local, el timeout y la telemetría reciente.");

        app.MapPut("/pozo", async Task<Results<Ok<WellControlResponse>, BadRequest<ProblemDetails>>> (
            WellControlRequest request,
            IWellControlService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return TypedResults.Ok(await service.UpdateAsync(request, cancellationToken));
            }
            catch (ArgumentException exception)
            {
                return TypedResults.BadRequest(new ProblemDetails
                {
                    Title = "Configuración del pozo no válida",
                    Detail = exception.Message,
                    Status = StatusCodes.Status400BadRequest
                });
            }
        })
            .WithName("UpdateWellControl")
            .WithSummary("Actualiza el horario, la boya y el timeout de llenado.")
            .WithDescription("La automatización permanece condicionada al estado reciente de la boya y a la ventana horaria configurada.")
            .Produces<WellControlResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest);

        app.MapPost("/pozo/stop", async Task<Ok<WellControlResponse>> (
            IWellControlService service,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.StopAsync(cancellationToken)))
            .WithName("StopWellControl")
            .WithSummary("Desactiva el llenado automático y envía OFF al relé del Mega.")
            .WithDescription("Deshabilita el control y publica una orden de apagado para la salida directa del Mega.");

        return app;
    }
}
