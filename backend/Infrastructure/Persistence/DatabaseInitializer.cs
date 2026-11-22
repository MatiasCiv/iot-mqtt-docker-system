using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WebApplication1.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                await db.Database.EnsureCreatedAsync();
                await EnsureCultivoModoColumnAsync(db, logger);
                await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
                logger.LogInformation("SQLite database initialized successfully.");
                return;
            }
            catch (Exception exception)
            {
                if (attempt == 3)
                {
                    throw;
                }

                logger.LogWarning(exception, "Database initialization failed; retrying ({Attempt}/3).", attempt);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private static async Task EnsureCultivoModoColumnAsync(AppDbContext db, ILogger logger)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();

        bool columnExists;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info('Cultivos');";

            await using var reader = await command.ExecuteReaderAsync();
            columnExists = false;
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), "Modo", StringComparison.OrdinalIgnoreCase))
                {
                    columnExists = true;
                    break;
                }
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        if (columnExists)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"Cultivos\" ADD COLUMN \"Modo\" TEXT NOT NULL DEFAULT 'AUTO';");
        logger.LogInformation("Added missing Cultivos.Modo column with AUTO as the default mode.");
    }
}
