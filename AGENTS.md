# AGENTS.md

## Project Overview

IoT agricultural irrigation automation system deployed on Raspberry Pi. Three Docker services orchestrated via `docker-compose.yml`.

**Architecture:** Arduino Mega gateway <--USB serial JSON--> serial-service (Python) <--MQTT--> backend (.NET 8) <--SQLite--> readings.db. The Mega polls Arduino Nano Modbus RTU slaves over RS-485. Static HTML frontend is served by backend.

## Services

| Service | Tech | Port | Notes |
|---|---|---|---|
| `mqtt` | Eclipse Mosquitto 2.0 | 1883 (TCP) | Anonymous access enabled on the local broker |
| `serial-service` | Python 3.11 + paho-mqtt + pyserial | — | USB serial link to the Mega gateway |
| `backend` | .NET 8 (C#) + EF Core SQLite | 5000 | Serves API + static HTML from `wwwroot/` |

## MQTT Topics

- `rs485/readings` — sensor readings reported by the Mega gateway
- `rs485/status` — relay states + serial connection status
- `rs485/commands` — relay commands addressed to a Modbus node/channel

## Deploy (Production)

Development happens on PC, deployed to Raspberry Pi:

```bash
# On dev PC
git add . && git commit -m "description" && git push

# On Raspberry Pi
git pull
docker compose up --build -d
```

External access via Cloudflare tunnel: `cloudflared tunnel --url http://localhost:5000 &`

## Local Development

### Backend (.NET 8)
```bash
cd backend
dotnet restore WebApplication1.csproj
dotnet run
```
Runs on `http://localhost:5000`. SQLite DB auto-created at `../data/readings.db` (repository-level `data/`). MQTT defaults to `127.0.0.1:1883`; settings are configurable.

### Serial Service (Python)
Requires an MQTT broker and a USB serial connection to the Arduino Mega. Configure `SERIAL_PORT` (`COM3` on Windows, `/dev/ttyACM0` on Linux) and `SERIAL_BAUDRATE` (default 115200 for the gateway firmware).

```bash
cd serial-service
pip install -r requirements.txt
python -u main.py
```

## Key Gotchas

- **`serial-service` in Docker** maps only the configured Mega USB serial device through `SERIAL_DEVICE` (default `/dev/ttyACM0`); privileged mode is not required.
- **SQLite WAL mode** is set explicitly at startup (`PRAGMA journal_mode=WAL`).
- **`AutomationService`** runs every 10s (`BackgroundService`), compares humidity to stage thresholds and sends relay commands via MQTT. Skips cultivos in `MANUAL` mode.
- **Python CMD uses `["python", "-u", "main.py"]`** — the `-u` flag is critical for real-time Docker logs (unbuffered stdout).
- **Mega serial framing** is newline-delimited UTF-8 JSON, 115200 baud, 8N1. The Mega polls Nano slaves over Modbus RTU at 9600 baud. The supported Nano map is six analog moisture sensors and ten relay channels, with up to 32 active nodes in the gateway. A reading identifies `nodeAddress` and `sensorChannel`; relay status identifies `nodeAddress` and `relay`. Commands identify `nodeAddress` and `relayChannel`; scheduled commands may include `durationSeconds` as an auto-off failsafe. Readings do not carry timestamps; the backend stamps them on receipt.
- **Irrigation configuration** separates operating `Modo` (`AUTO`/`MANUAL`) from `EstrategiaRiego` (`HUMEDAD`/`PROGRAMADO`). Each cultivation zone selects a sensor and relay channel. Scheduled stages use the host's local time and weekday.
- **Backend architecture**: The .NET backend is a DDD-oriented modular monolith under `backend/Api`, `backend/Application`, `backend/Domain`, and `backend/Infrastructure`. `Program.cs` is the composition root; route definitions live in `Api/Endpoints`.
- **MQTT broker host and port are configurable**: native defaults are `127.0.0.1:1883`; Docker Compose overrides the host to `mqtt`.

## DB Schema (EF Core — Code-First)

Defined in `backend/Infrastructure/Persistence/AppDbContext.cs`. Tables include `Readings`, `Cultivos`, `Etapas`, `RelayStatuses`, `ModbusNodes`, `SensorChannels`, `RelayChannels`, and `IrrigationSchedules`. Startup applies additive SQLite compatibility updates; existing readings and crop data are retained.

## File Structure

```
backend/
  Program.cs          — Composition root and dependency registration
  Api/                — HTTP endpoints and request contracts
  Application/        — Use cases and infrastructure abstractions
  Domain/             — Entities and irrigation rules
  Infrastructure/     — EF Core, MQTT adapters, and hosted automation
  wwwroot/            — Static HTML frontend (index, estado, pozo, recetas, dispositivos)
serial-service/
  main.py             — Mega USB-serial bridge + MQTT bridge
mosquitto/
  mosquitto.conf      — Docker broker config (anonymous TCP listener)
  mosquitto.native.conf — Local-only broker config for native development
data/
  readings.db         — SQLite database (git-tracked, lives on Pi)
```
