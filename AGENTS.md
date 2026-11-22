# AGENTS.md

## Project Overview

Host-native IoT irrigation system for Windows and Raspberry Pi Linux; Docker is not part of the deployment. Arduino Mega gateway <--USB serial JSON--> serial-service (Python) <--MQTT--> backend (.NET 8) <--SQLite--> readings.db. The Mega polls Arduino Nano Modbus RTU slaves over RS-485. The backend serves the static HTML frontend.

## Host Services

| Service | Tech | Port | Notes |
|---|---|---|---|
| MQTT broker | Eclipse Mosquitto | 1883 (TCP) | Runs on the same host; project config listens on loopback |
| serial-service | Python + paho-mqtt + pyserial | — | Runs on the host and opens the Mega USB serial port |
| backend | .NET 8 (C#) + EF Core SQLite | 5000 | Serves API + static HTML from `wwwroot/` |

## MQTT Topics

- `rs485/readings` — sensor readings reported by the Mega gateway
- `rs485/status` — relay states + serial connection status
- `rs485/commands` — relay commands addressed to a Modbus node/channel

## Run on Windows or Linux

Install .NET 8 SDK, Python 3, and Mosquitto on the host. See `README.md` and `backend/README.md` for OS-specific commands.

- Start Mosquitto with `mosquitto/mosquitto.native.conf`.
- Run the backend from `backend/` with `dotnet run --launch-profile http`.
- Run `serial-service/main.py` on the same host; configure `SERIAL_PORT` (`COMx` on Windows, `/dev/serial/by-id/...` or `/dev/ttyACM0` on Linux) and `SERIAL_BAUDRATE=115200`.
- On Linux, the account running the bridge needs permission to open the serial device (typically membership in `dialout`).
- Only one process can open the Mega's serial port at a time; close Arduino Serial Monitor before starting the bridge.

## Key Gotchas

- **SQLite WAL mode** is set explicitly at startup (`PRAGMA journal_mode=WAL`).
- **`AutomationService`** runs every 10s (`BackgroundService`), compares humidity to stage thresholds and sends relay commands via MQTT. Skips cultivos in `MANUAL` mode.
- **Mega serial framing** is newline-delimited UTF-8 JSON, 115200 baud, 8N1. The Mega polls Nano slaves over Modbus RTU at 9600 baud. The supported Nano map is six analog moisture sensors and ten relay channels, with up to 32 active nodes in the gateway. A reading identifies `nodeAddress` and `sensorChannel`; relay status identifies `nodeAddress` and `relay`. Commands identify `nodeAddress` and `relayChannel`; scheduled commands may include `durationSeconds` as an auto-off failsafe. Readings do not carry timestamps; the backend stamps them on receipt.
- **Irrigation configuration** separates operating `Modo` (`AUTO`/`MANUAL`) from `EstrategiaRiego` (`HUMEDAD`/`PROGRAMADO`). Each cultivation zone selects a sensor and relay channel. Scheduled stages use the host's local time and weekday.
- **Backend architecture**: the .NET backend is a DDD-oriented modular monolith under `backend/Api`, `backend/Application`, `backend/Domain`, and `backend/Infrastructure`. `Program.cs` is the composition root; route definitions live in `Api/Endpoints`.
- **MQTT broker host and port are configurable**: native defaults are `127.0.0.1:1883`.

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
  wwwroot/            — Static HTML frontend
serial-service/
  main.py             — Mega USB-serial bridge + MQTT bridge
mosquitto/
  mosquitto.native.conf — Loopback-only local broker config
data/
  readings.db         — SQLite database
```
