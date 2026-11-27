FIRMWARE MEGA 2560 + MINI ATMEGA328P

Archivos
- mega_gateway/mega_gateway.ino: pasarela USB serie <-> maestro Modbus RTU.
- nano_node/nano_node.ino: esclavo Modbus RTU, 6 sensores analogicos y 10
  canales de rele.
- platformio.ini: entornos Mega 2560, Nano 16 MHz y Mini 8 MHz.
- src/main.cpp: selecciona el firmware segun la placa de PlatformIO.
- ../CONEXIONES_PINES_MEGA_NANO.txt: propuesta de cableado y mapa Modbus.

Para compilar desde la carpeta firmware:

```powershell
platformio run -e mega_gateway
platformio run -e nano_16mhz
platformio run -e nano_8mhz
```

ENLACES Y LIMITES
- PC <-> Mega por USB serie: 115200 baudios, 8N1, JSON UTF-8 terminado en LF.
- Mega <-> Nano por RS-485: Modbus RTU, 9600 baudios, 8N1.
- El gateway escanea direcciones 1..247 y mantiene hasta 32 nodos activos.
- Canales por Nano: sensores 1..6; reles 1..10.
- Entrada de boya del pozo: entrada digital 1 en D13, con INPUT_PULLUP y
  antirrebote de 50 ms. El valor electrico se publica en el registro 37.
- ACTIVE_SENSOR_MASK usa un bit por sensor (bit 0 = canal 1). Por defecto solo
  el canal 1 esta activo; cambia a 0x3F solo si los seis sensores estan
  conectados. Los canales inactivos no se publican, evitando lecturas flotantes
  y trafico innecesario.
- Sensores: el Nano lee y filtra cada entrada cada 500 ms. El gateway publica
  una linea por sensor activo cada vez que consulta el nodo (10 segundos minimo
  por nodo). Las consultas se escalonan en ranuras de 250 ms para limitar el
  uso del bus y del enlace USB.
- Los estados de rele se publican al cambiar y como heartbeat cada 10 segundos.

PREPARAR CADA NANO
1. Verifica la tension logica de la placa Mini y que el transceptor RS-485 sea
   compatible con ella.
2. En nano_node.ino, define MODBUS_ADDRESS con una direccion unica 1..247 para
   ese nodo. La direccion predeterminada es 1.
3. Calibra cada canal editando SENSOR_DRY_RAW y SENSOR_WET_RAW. Mide los valores
   ADC del sensor v1.2 en suelo seco y humedo; no uses los valores de ejemplo
   como calibracion final. La formula admite que la lectura suba o baje al
   humedecerse.
4. El modulo del usuario tiene el jumper confirmado en HIGH. Por eso el
   firmware configura ENABLE_RELAY_OUTPUTS=1, RELAY_ACTIVE_LOW=0 y
   RELAY_POLARITY_CONFIRMED=1. Canal 1 controla D3; el estado OFF se establece
   como LOW durante el arranque.
5. Antes de probar, deja todos los cultivos en MANUAL y desconecta las cargas
   (valvulas/bombas) del modulo. Comprueba el encendido/apagado del rele sin
   carga. Si se cambia el jumper, actualiza RELAY_ACTIVE_LOW según la nueva
   polaridad antes de volver a cargar el firmware.
6. Desconecta RO/DI del transceptor al cargar el firmware, porque D0/D1 tambien
   pertenecen al UART del bootloader USB. Vuelve a conectarlos tras cargar.
7. Para la boya de nivel alto, conecta un contacto seco entre D13 y GND del
   Nano. Abierto lee HIGH y cerrado lee LOW. No apliques tension externa a D13.
   En /pozo.html configura cuál nivel significa “depósito lleno”. Si la boya
   tiene contacto NC, se recomienda usar COM/NC y elegir HIGH: así un cable
   roto se interpreta como nivel alto y el llenado se detiene.

PREPARAR EL MEGA
1. Carga mega_gateway.ino en el Arduino Mega 2560.
2. Conecta el transceptor RS-485 a Serial1 y al pin DE/RE del mapa de pines.
3. Conecta el Mega al host por USB. Cierra el Monitor Serie antes de iniciar
   serial-service, ya que ambos procesos no pueden abrir el mismo puerto a la
   vez.
4. El relé del pozo se controla desde D22, activo HIGH, con LOW como estado
   inactivo al arranque. Usa una fuente apropiada para la bobina y configura
   el horario, la entrada y el timeout en /pozo.html. El control está
   deshabilitado por defecto.

MAPA DE REGISTROS MODBUS
- 0..5: humedad del suelo en porcentaje x10 (0..1000).
- 6..11: lectura ADC bruta (0..1023).
- 12..21: estado de rele 1..10 (0=OFF, 1=ON).
- 22..31: apagado automatico de rele 1..10 en segundos.
- 32: version de protocolo (1); 33: sensores (6); 34: reles (10);
  35: salidas habilitadas (0/1); 36: mascara de sensores activos (bits 0..5);
  37: nivel electrico de entrada digital 1 / D13 (0=LOW, 1=HIGH).
- Funcion 0x03 lee holding registers; funcion 0x06 escribe un register.
- El gateway escribe el temporizador antes de activar el rele. El Nano mantiene
  el apagado local aunque se pierda la comunicacion. Los comandos sin duracion
  dejan el rele encendido hasta recibir un OFF.

DATOS Y PRUEBA DE COMUNICACIONES
- Sin sensor de temperatura, el Mega publica temperatura null y
  temperaturaDisponible=false; el backend conserva la humedad y muestra que no
  hay lectura de temperatura.
- El backend recibe lecturas en rs485/readings y estados/diagnosticos en
  rs485/status. Las ordenes llegan por rs485/commands.
- El Nano publica el nivel bruto de la boya y el Mega controla el relé del
  pozo en D22. La ventana diaria usa la hora local del host y puede cruzar
  medianoche. Sin datos recientes de la boya, el relé se apaga.
- El timeout máximo se envía al Mega como protección local y, si vence, el
  llenado queda bloqueado hasta la siguiente ventana horaria.
- Abre /comunicaciones.html para comprobar MQTT, el estado del puente serie y
  el flujo recibido. El boton de prueba comprueba el gateway y los nodos
  registrados sin cambiar estados de reles.
- Ejecuta el backend y serial-service directamente en el host. Configura
  SERIAL_PORT (por ejemplo /dev/ttyACM0 o COM4) y SERIAL_BAUDRATE=115200 antes
  de iniciar serial-service. En Linux, concede al usuario acceso al puerto
  serie (normalmente mediante el grupo dialout).

PRUEBA ANTES DE RIEGO REAL
- Usa una fuente apropiada y deja las valvulas/cargas desconectadas.
- Comprueba el ADC y calibra cada sensor.
- Verifica que todos los reles permanecen apagados durante arranque, reinicio,
  perdida de MQTT y perdida del bus, y que solo cambian ante una orden valida.
- La polaridad HIGH esta confirmada por el jumper del modulo; no cambies el
  valor de RELAY_ACTIVE_LOW sin cambiar y verificar tambien el jumper.
- Prueba primero un solo Nano, un sensor y una salida de rele sin carga.
