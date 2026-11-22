# Backend: arquitectura por dominios

El backend está organizado como un monolito modular orientado a DDD. Los proyectos siguen compilándose como un único ensamblado para conservar el despliegue actual de Docker; las carpetas y contratos separan las responsabilidades y permiten extraer proyectos por capa más adelante.

```text
Api/
  Contracts/       Modelos de entrada HTTP
  Endpoints/       Rutas y traducción de resultados HTTP
Application/
  Abstractions/    Puertos requeridos por los casos de uso
  Services/        Casos de uso de cultivos, lecturas y hardware
Domain/
  Entities/        Cultivo, etapa, lecturas y estados de dispositivos
  Services/        Políticas de dominio independientes de infraestructura
Infrastructure/
  Automation/      Hosted service que ejecuta el riego automático
  Messaging/       Adaptadores MQTT para recibir y publicar mensajes
  Persistence/     EF Core, SQLite y repositorio de riego
```

La regla de dependencias prevista es `Api -> Application -> Domain`; `Infrastructure` implementa las abstracciones de `Application` y puede depender del dominio. `Program.cs` es el punto de composición: registra adaptadores y casos de uso, inicializa la base de datos y monta las rutas.

Las rutas HTTP, el esquema SQLite, el intervalo de automatización y la ubicación del frontend se mantienen. El enlace físico Arduino-servidor ahora usa RS-485; MQTT se conserva como transporte interno entre el adaptador serie y el backend.

El adaptador usa líneas de texto UTF-8 terminadas en `\n`; las lecturas son JSON y los comandos de relé se envían como JSON por una línea. La velocidad predeterminada es 9600 baudios (8N1), configurable con `SERIAL_BAUDRATE`. RS-485 define la capa eléctrica, no el formato de mensajes; el firmware Arduino debe implementar este framing. No se usa Modbus RTU.

## Ejecución nativa en Windows y Linux

Requisitos: .NET 8 SDK, Python 3.11 y Mosquitto instalado. Abre tres terminales desde la raíz del repositorio.

1. Inicia un broker MQTT local. La configuración nativa solo escucha en `127.0.0.1`:

   ```powershell
   mosquitto -c .\mosquitto\mosquitto.native.conf
   ```

   En Linux, usa `mosquitto -c ./mosquitto/mosquitto.native.conf`.

2. Ejecuta el backend:

   ```powershell
   cd backend
   dotnet restore WebApplication1.csproj
   dotnet run --launch-profile http
   ```

   El sitio queda en `http://localhost:5000`. La base de datos se guarda en `data/readings.db` en la raíz del repositorio. El broker por defecto es `127.0.0.1:1883`; ambos valores se pueden cambiar con `Database__Path`, `Mqtt__Host` y `Mqtt__Port`.

3. Si tienes el Arduino conectado mediante un adaptador RS-485, instala y ejecuta el servicio serie:

   **Windows (PowerShell):**

   ```powershell
   cd serial-service
   py -3.11 -m venv .venv
   .\.venv\Scripts\Activate.ps1
   python -m pip install -r requirements.txt
   $env:SERIAL_PORT = "COM3"
   $env:SERIAL_BAUDRATE = "9600"
   $env:MQTT_BROKER = "127.0.0.1"
   python -u main.py
   ```

   Cambia `COM3` por el puerto COM de tu adaptador USB-RS-485.

   **Linux:**

   ```bash
   cd serial-service
   python3.11 -m venv .venv
   source .venv/bin/activate
   python -m pip install -r requirements.txt
   SERIAL_PORT=/dev/ttyUSB0 SERIAL_BAUDRATE=9600 MQTT_BROKER=127.0.0.1 python -u main.py
   ```

   Cambia `/dev/ttyUSB0` por el puerto asignado al adaptador RS-485 (por ejemplo, `/dev/serial/by-id/...`). El usuario necesita permisos para abrir ese dispositivo. Sin un adaptador conectado, puedes ejecutar el broker y el backend; no habrá lecturas nuevas ni riego automático.

Docker Compose conserva sus valores propios (`mqtt` y `/app/data/readings.db`). Para el servicio serie, configura `SERIAL_DEVICE` en el entorno o en un archivo `.env` con el dispositivo host, por ejemplo `/dev/ttyUSB0`; también puedes definir `SERIAL_BAUDRATE`.

## Validación

Para validar cambios en el backend:

```powershell
dotnet build backend\WebApplication1.csproj
```
