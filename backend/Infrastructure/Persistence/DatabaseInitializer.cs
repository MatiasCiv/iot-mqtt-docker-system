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
                await CreateCompatibilityTablesAsync(db);
                await EnsureColumnAsync(db, "Cultivos", "Modo");
                await EnsureColumnAsync(db, "Cultivos", "EstrategiaRiego");
                await EnsureColumnAsync(db, "Cultivos", "RelayChannelId");
                await EnsureColumnAsync(db, "Readings", "TemperaturaDisponible");
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Cultivos_RelayChannelId\" ON \"Cultivos\" (\"RelayChannelId\");");
                await EnsureColumnAsync(db, "RelayStatuses", "NodeAddress");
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

    private static async Task CreateCompatibilityTablesAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "ModbusNodes" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ModbusNodes" PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL,
                "Address" INTEGER NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ModbusNodes_Address" ON "ModbusNodes" ("Address");

            CREATE TABLE IF NOT EXISTS "SensorChannels" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SensorChannels" PRIMARY KEY AUTOINCREMENT,
                "NodeId" INTEGER NOT NULL,
                "Channel" INTEGER NOT NULL,
                "Name" TEXT NOT NULL,
                "DeviceId" TEXT NOT NULL,
                CONSTRAINT "FK_SensorChannels_ModbusNodes_NodeId"
                    FOREIGN KEY ("NodeId") REFERENCES "ModbusNodes" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SensorChannels_NodeId_Channel"
                ON "SensorChannels" ("NodeId", "Channel");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SensorChannels_DeviceId" ON "SensorChannels" ("DeviceId");

            CREATE TABLE IF NOT EXISTS "RelayChannels" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_RelayChannels" PRIMARY KEY AUTOINCREMENT,
                "NodeId" INTEGER NOT NULL,
                "Channel" INTEGER NOT NULL,
                "Name" TEXT NOT NULL,
                CONSTRAINT "FK_RelayChannels_ModbusNodes_NodeId"
                    FOREIGN KEY ("NodeId") REFERENCES "ModbusNodes" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_RelayChannels_NodeId_Channel"
                ON "RelayChannels" ("NodeId", "Channel");

            CREATE TABLE IF NOT EXISTS "IrrigationSchedules" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_IrrigationSchedules" PRIMARY KEY AUTOINCREMENT,
                "EtapaId" INTEGER NOT NULL,
                "DayOfWeek" INTEGER NOT NULL,
                "StartTime" TEXT NOT NULL,
                "DurationMinutes" INTEGER NOT NULL,
                CONSTRAINT "FK_IrrigationSchedules_Etapas_EtapaId"
                    FOREIGN KEY ("EtapaId") REFERENCES "Etapas" ("Id") ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_IrrigationSchedules_EtapaId_DayOfWeek_StartTime"
                ON "IrrigationSchedules" ("EtapaId", "DayOfWeek", "StartTime");
            """);
    }

    private static async Task EnsureColumnAsync(AppDbContext db, string tableName, string columnName)
    {
        var columnDefinition = (tableName, columnName) switch
        {
            ("Cultivos", "Modo") => "TEXT NOT NULL DEFAULT 'AUTO'",
            ("Cultivos", "EstrategiaRiego") => "TEXT NOT NULL DEFAULT 'HUMEDAD'",
            ("Cultivos", "RelayChannelId") => "INTEGER NULL REFERENCES RelayChannels(Id) ON DELETE SET NULL",
            ("Readings", "TemperaturaDisponible") => "INTEGER NOT NULL DEFAULT 1",
            ("RelayStatuses", "NodeAddress") => "INTEGER NULL",
            _ => throw new InvalidOperationException($"No SQLite compatibility migration is defined for {tableName}.{columnName}.")
        };
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();

        var columnExists = false;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info(\"{tableName}\");";

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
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

        if (!columnExists)
        {
            try
            {
                await db.Database.OpenConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {columnDefinition};";
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
