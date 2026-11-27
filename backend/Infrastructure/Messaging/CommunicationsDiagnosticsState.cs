using System.Text.Json;

namespace WebApplication1.Infrastructure.Messaging;

public sealed record BridgeDiagnostics(
    bool Connected,
    string? Port,
    int? BaudRate,
    string? Error,
    DateTimeOffset LastUpdate);

public sealed record CommunicationEvent(
    DateTimeOffset Timestamp,
    string Category,
    string Summary,
    string Payload);

public sealed record CommunicationsSnapshot(
    bool BrokerConnected,
    BridgeDiagnostics? SerialBridge,
    IReadOnlyList<CommunicationEvent> RecentEvents);

public sealed class CommunicationsDiagnosticsState
{
    private const int MaxRecentEvents = 50;
    private readonly object _lock = new();
    private readonly Queue<CommunicationEvent> _recentEvents = new();
    private BridgeDiagnostics? _serialBridge;

    public void RecordBridgeStatus(
        bool connected,
        string? port,
        int? baudRate,
        string? error,
        DateTimeOffset? timestamp = null)
    {
        var updatedAt = timestamp ?? DateTimeOffset.UtcNow;
        lock (_lock)
        {
            _serialBridge = new BridgeDiagnostics(connected, port, baudRate, error, updatedAt);
            AddEvent(
                "Puente serie",
                connected
                    ? $"Conectado a {port ?? "puerto desconocido"} ({baudRate?.ToString() ?? "?"} baudios)"
                    : $"Desconectado de {port ?? "puerto desconocido"}{(string.IsNullOrWhiteSpace(error) ? "" : $": {error}")}",
                "");
        }
    }

    public void RecordEvent(string category, string summary, string payload)
    {
        lock (_lock)
        {
            AddEvent(category, summary, payload);
        }
    }

    public CommunicationsSnapshot GetSnapshot(bool brokerConnected)
    {
        lock (_lock)
        {
            return new CommunicationsSnapshot(
                brokerConnected,
                _serialBridge,
                _recentEvents.Reverse().ToArray());
        }
    }

    public bool TryRecordDiagnosticPayload(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var type = typeElement.GetString();
            if (string.Equals(type, "bridgeStatus", StringComparison.Ordinal))
            {
                var connected = root.TryGetProperty("connected", out var connectedElement) &&
                                connectedElement.ValueKind == JsonValueKind.True;
                var port = root.TryGetProperty("port", out var portElement) &&
                           portElement.ValueKind == JsonValueKind.String
                    ? portElement.GetString()
                    : null;
                var baudRate = root.TryGetProperty("baudRate", out var baudRateElement) &&
                               baudRateElement.TryGetInt32(out var parsedBaudRate)
                    ? (int?)parsedBaudRate
                    : null;
                var error = root.TryGetProperty("error", out var errorElement) &&
                            errorElement.ValueKind == JsonValueKind.String
                    ? errorElement.GetString()
                    : null;
                var timestamp = root.TryGetProperty("timestamp", out var timestampElement) &&
                                timestampElement.TryGetDateTimeOffset(out var parsedTimestamp)
                    ? parsedTimestamp
                    : (DateTimeOffset?)null;

                RecordBridgeStatus(connected, port, baudRate, error, timestamp);
                return true;
            }

            var address = root.TryGetProperty("nodeAddress", out var addressElement) &&
                          addressElement.TryGetInt32(out var parsedAddress)
                ? parsedAddress.ToString()
                : "?";
            var category = type switch
            {
                "nodeTestResult" => "Prueba Modbus",
                "nodeDiscovered" => "Nodo Modbus",
                "nodeConnection" => "Nodo Modbus",
                "gatewayStatus" => "Gateway",
                "commandResult" => "Orden de riego",
                "wellRelayResult" => "Pozo",
                _ => null
            };
            if (category is null)
            {
                return false;
            }

            var summary = type == "nodeTestResult"
                ? GetNodeTestSummary(root, address)
                : $"Evento {type} (nodo {address})";
            RecordEvent(category, summary, payload);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string GetNodeTestSummary(JsonElement root, string address)
    {
        var connected = root.TryGetProperty("connected", out var connectedElement) &&
                        connectedElement.ValueKind == JsonValueKind.True;
        if (!connected)
        {
            return $"Nodo {address} no responde a Modbus.";
        }

        if (!root.TryGetProperty("relayOutputsEnabled", out var enabledElement) ||
            enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return $"Nodo {address} responde; el firmware no informa el estado de las salidas de relé.";
        }

        var relayOutputsEnabled = enabledElement.ValueKind == JsonValueKind.True;
        return relayOutputsEnabled
            ? $"Nodo {address} responde; salidas de relé habilitadas en firmware."
            : $"Nodo {address} responde, pero las salidas de relé están deshabilitadas en firmware.";
    }

    private void AddEvent(string category, string summary, string payload)
    {
        _recentEvents.Enqueue(new CommunicationEvent(
            DateTimeOffset.UtcNow,
            category,
            summary,
            payload));
        while (_recentEvents.Count > MaxRecentEvents)
        {
            _recentEvents.Dequeue();
        }
    }
}
