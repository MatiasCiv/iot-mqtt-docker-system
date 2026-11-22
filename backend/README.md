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

El Mega 2560 actúa como maestro Modbus RTU y se comunica por RS-485 con los Nano esclavos. El servicio Python se conecta al puerto USB serie del Mega y MQTT enlaza ese servicio con el backend. El backend gestiona las recetas, modos y decisiones de riego; los Nano no reciben horas ni ejecutan horarios.

El enlace USB serie entre el Mega y el servicio Python usa líneas JSON UTF-8 terminadas en `\n`, a 115200 baudios 8N1. El bus Modbus RTU entre Mega y Nano usa 9600 baudios 8N1. Ejemplos:

```json
{"nodeAddress":1,"sensorChannel":1,"temperatura":null,"temperaturaDisponible":false,"humedad":61.2,"humedadRaw":512}
{"nodeAddress":1,"relay":2,"status":"ON"}
{"nodeAddress":1,"relayChannel":2,"relay":2,"action":"ON","durationSeconds":300}
```

Los mensajes de lectura no incluyen hora: el backend asigna `Timestamp` al recibirlos. Si un Nano no mide temperatura, esta se marca como no disponible y la pantalla no presenta un valor ficticio. Los comandos de horario pueden llevar `durationSeconds`; el Nano apaga el relé aunque se pierda la comunicacion. El mapa Modbus se documenta en `firmware/README.txt`.

La configuración de la aplicación distingue el modo operativo (`AUTO`/`MANUAL`) de la estrategia (`HUMEDAD`/`PROGRAMADO`). En `/dispositivos.html` se registran nodos Modbus y sus canales de sensores/relés; en `recetas.html` se asignan canales a cada cultivo y se definen sus etapas. Los horarios semanales se guardan por etapa y usan la hora local del equipo que ejecuta el backend.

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

3. Si tienes el Arduino Mega conectado por USB, instala y ejecuta el servicio serie:

   **Windows (PowerShell):**

   ```powershell
   cd serial-service
   py -3.11 -m venv .venv
   .\.venv\Scripts\Activate.ps1
   python -m pip install -r requirements.txt
   $env:SERIAL_PORT = "COM3"
   $env:SERIAL_BAUDRATE = "115200"
   $env:MQTT_BROKER = "127.0.0.1"
   python -u main.py
   ```

   Cambia `COM3` por el puerto COM del Mega.

   **Linux:**

   ```bash
   cd serial-service
   python3.11 -m venv .venv
   source .venv/bin/activate
   python -m pip install -r requirements.txt
   SERIAL_PORT=/dev/ttyACM0 SERIAL_BAUDRATE=115200 MQTT_BROKER=127.0.0.1 python -u main.py
   ```

   Cambia `/dev/ttyACM0` por el puerto USB serie asignado al Mega (puede ser `/dev/ttyUSB0`, según el adaptador USB-serie). El usuario necesita permisos para abrir ese dispositivo. Sin el Mega conectado, puedes ejecutar el broker y el backend; no habrá lecturas nuevas ni riego automático.

### Simular lecturas sin Arduino

Con el broker y el backend ejecutándose, configura primero el nodo y el canal de sensor en `dispositivos.html`. El simulador solo publica lecturas; no manda comandos ni estados de relés. Antes de ejecutarlo, pon todos los cultivos en modo MANUAL: el programa aborta si detecta alguno en AUTO. Si el broker puede comunicarse con un Mega conectado a relés reales, desconéctalo durante la prueba.

Desde la raíz del repositorio, instala las dependencias del servicio serie si aún no están instaladas y publica 20 lecturas aleatorias:

```powershell
python -m pip install -r serial-service\requirements.txt
python serial-service\simulate_readings.py --node-address 1 --sensor-channel 1
```

En Linux, usa `python3` en lugar de `python`. Cambia la dirección y el canal por los configurados en la aplicación. Puedes ajustar la cantidad, frecuencia y rangos con `--count`, `--interval`, `--temperature-min`, `--temperature-max`, `--humidity-min` y `--humidity-max`. La API se consulta en `http://127.0.0.1:5000` por defecto; usa `--api-url` si el backend escucha en otra dirección.

### Simular el ciclo AUTO con Mega 2560

El sketch temporal [`MEGA2560_AUTO_SIMULATOR_NODE1.txt`](../MEGA2560_AUTO_SIMULATOR_NODE1.txt) emula por USB serie el nodo 1, sensor 1 y relé 1. Copia el contenido a un sketch nuevo de Arduino IDE y súbelo al Mega. No controla pines ni relés físicos y no implementa Modbus RTU.

Para comprobar el ciclo con ese simulador, configura `SERIAL_BAUDRATE=9600` porque el sketch temporal usa esa velocidad. Cierra el Monitor Serie de Arduino IDE antes de ejecutar el servicio.

### Firmware Mega/Nano y diagnostico

Los sketches definitivos están en `firmware/mega_gateway/mega_gateway.ino` y `firmware/nano_node/nano_node.ino`. El Mega conecta USB serie a 115200 y RS-485 a 9600. Cada Nano publica seis canales analogicos de humedad y administra diez canales de rele; el escaneo Modbus admite hasta 32 nodos activos. La salida de reles está deshabilitada por defecto hasta verificar la polaridad del modulo.

La pantalla `http://localhost:5000/comunicaciones.html` muestra el estado del broker, el ultimo puerto serie comunicado por `serial-service` y los eventos recientes. Su boton de prueba comprueba el gateway y los Nanos registrados sin cambiar estados de reles. En Raspberry Pi, configura el dispositivo accesible por el contenedor en `.env`, por ejemplo `SERIAL_DEVICE=/dev/ttyACM0`, y recrea el servicio serie después de cambiarlo:

```bash
docker compose up -d --force-recreate serial-service
```

Docker mapea el dispositivo configurado al iniciar el contenedor; la pantalla informa su estado pero no puede cambiar en caliente el mapeo de dispositivos del host.

Docker Compose conserva sus valores propios (`mqtt` y `/app/data/readings.db`). Para el servicio serie, configura `SERIAL_DEVICE` en el entorno o en un archivo `.env`; `SERIAL_BAUDRATE` predeterminado para el firmware definitivo es 115200.

## Validación

Para validar cambios en el backend:

```powershell
dotnet build backend\WebApplication1.csproj
```
