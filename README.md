# Sistema IoT de riego

Aplicacion host-native para Windows y Raspberry Pi Linux. No usa Docker:

- Backend .NET 8, API y frontend estatico.
- Mosquitto MQTT local.
- Puente serie Python para Arduino Mega.
- SQLite para lecturas y configuracion.

## Requisitos

- .NET 8 SDK.
- Python 3 y pip.
- Mosquitto instalado en el host.
- Para el hardware, el Arduino Mega conectado por USB.

## Arranque

El broker puede quedar instalado como servicio del sistema. Si ya está activo
en `127.0.0.1:1883`, no necesitas lanzar otro proceso; abre dos terminales para
el backend y el puente serie. Solo si no hay broker activo, inicia uno:

1. Broker MQTT:

   ```powershell
   Get-Service mosquitto
   ```

   Si el servicio está detenido, puedes iniciar la configuración del proyecto
   desde la raíz. La ruta habitual del ejecutable en Windows es:

   ```powershell
   & "C:\Program Files\Mosquitto\mosquitto.exe" -c .\mosquitto\mosquitto.native.conf
   ```

   En Linux, si `systemctl is-active mosquitto` no devuelve `active`, inicia:

   ```bash
   mosquitto -c ./mosquitto/mosquitto.native.conf
   ```

2. Backend y sitio web:

   ```powershell
   cd backend
   dotnet run --launch-profile http
   ```

   Abre `http://localhost:5000`.

3. Puente serie (si el Mega esta conectado):

   **Windows (PowerShell):**

   ```powershell
   py -3 -m venv .\serial-service\.venv
   & .\serial-service\.venv\Scripts\python.exe -m pip install -r .\serial-service\requirements.txt
   $env:SERIAL_PORT = "COM4"
   $env:SERIAL_BAUDRATE = "115200"
   $env:MQTT_BROKER = "127.0.0.1"
   & .\serial-service\.venv\Scripts\python.exe -u .\serial-service\main.py
   ```

   Sustituye `COM4` por el puerto que Windows asignó al Mega.

   **Linux (Raspberry Pi):**

   ```bash
   cd serial-service
   python3 -m venv .venv
   source .venv/bin/activate
   python -m pip install -r requirements.txt
   SERIAL_PORT=/dev/serial/by-id/PORT_DEL_MEGA SERIAL_BAUDRATE=115200 \
     MQTT_BROKER=127.0.0.1 python -u main.py
   ```

   Si no existe un enlace `/dev/serial/by-id/`, usa `/dev/ttyACM0` o
   `/dev/ttyUSB0`. El usuario que ejecuta el puente necesita permiso sobre el
   puerto; normalmente se añade al grupo `dialout` y se vuelve a iniciar sesión.

El puerto se configura en el proceso `serial-service`, no desde el navegador.
No abras el Monitor Serie de Arduino IDE a la vez: solo un proceso puede usar
el puerto. La pagina `/comunicaciones.html` muestra el estado y permite probar
el gateway y los nodos sin accionar reles.

En `/dispositivos.html`, cada sensor permite capturar valores ADC en suelo seco
y húmedo para calibrar desde la app. El canal 1 del Nano usa D3; el firmware
está configurado para el módulo confirmado en HIGH. Prueba los relés con los
cultivos en MANUAL y sin válvulas/bombas conectadas.

Para instrucciones de simulacion, configuracion de firmware y diagnósticos,
consulta [backend/README.md](./backend/README.md) y
[firmware/README.txt](./firmware/README.txt).

La base de datos se crea en `data/readings.db`. Para acceder desde fuera de la
red local, configura un túnel seguro hacia el puerto 5000; no expongas el
broker MQTT directamente a Internet.
