import json
import os
import signal
import sys
import threading
import time
from datetime import datetime, timezone

import paho.mqtt.client as mqtt
import serial

MQTT_BROKER = os.environ.get("MQTT_BROKER", "127.0.0.1")
MQTT_PORT = int(os.environ.get("MQTT_PORT", "1883"))
SERIAL_PORT = os.environ.get(
    "SERIAL_PORT",
    "COM3" if os.name == "nt" else "/dev/ttyACM0"
)
SERIAL_BAUDRATE = int(os.environ.get("SERIAL_BAUDRATE", "115200"))
TOPIC_COMMANDS = "rs485/commands"
TOPIC_READINGS = "rs485/readings"
TOPIC_STATUS = "rs485/status"

running = True
serial_connected = False
serial_port = None
last_serial_error = None
serial_lock = threading.Lock()
client = None


def stop_service(signum, frame):
    global running
    print("\nStopping serial service and closing connections.")
    running = False
    close_serial_port()
    if client is not None and client.is_connected():
        status_info = publish_bridge_status(client, False, "serial_service_stopped")
        status_info.wait_for_publish(timeout=2)
        if not status_info.is_published():
            print("Could not publish the serial-service shutdown status.")


signal.signal(signal.SIGTERM, stop_service)
signal.signal(signal.SIGINT, stop_service)


def close_serial_port():
    global serial_connected
    try:
        if serial_port and serial_port.is_open:
            serial_port.close()
    except (serial.SerialException, OSError) as exception:
        print(f"Error closing serial port: {exception}")
    finally:
        serial_connected = False


def publish_bridge_status(client_mqtt, connected, error=None):
    payload = json.dumps({
        "type": "bridgeStatus",
        "connected": connected,
        "port": SERIAL_PORT,
        "baudRate": SERIAL_BAUDRATE,
        "error": error,
        "timestamp": datetime.now(timezone.utc).isoformat()
    })
    return client_mqtt.publish(TOPIC_STATUS, payload, qos=1, retain=True)


def connect_serial_port():
    global serial_port, serial_connected, last_serial_error

    if not serial_lock.acquire(timeout=1.0):
        return False

    try:
        if serial_port is None:
            serial_port = serial.Serial()
            serial_port.port = SERIAL_PORT
            serial_port.baudrate = SERIAL_BAUDRATE
            serial_port.timeout = 1
            serial_port.write_timeout = 1

        if not serial_port.is_open:
            serial_port.open()
            serial_port.reset_input_buffer()
            serial_port.reset_output_buffer()
            serial_port.write(b"\n")
            serial_port.flush()
            serial_connected = True
            last_serial_error = None
            print(f"Serial connection established on {SERIAL_PORT} at {SERIAL_BAUDRATE} baud.")
            return True
    except (serial.SerialException, OSError) as exception:
        if serial_connected:
            print(f"Serial connection lost: {exception}")
        last_serial_error = str(exception)
        close_serial_port()
        return False
    finally:
        serial_lock.release()

    return False


def send_serial_command(message):
    global serial_connected
    if not serial_connected:
        print("Ignoring command: the RS-485 serial port is not connected.")
        return

    with serial_lock:
        try:
            print(f"Sending command over RS-485: {message}")
            serial_port.write((message + "\n").encode("utf-8"))
            serial_port.flush()
        except (serial.SerialException, OSError) as exception:
            print(f"Failed to send command over RS-485: {exception}")
            close_serial_port()


def on_connect(client_obj, userdata, flags, rc):
    if rc == 0:
        print("Connected to MQTT broker.")
        client_obj.subscribe(TOPIC_COMMANDS)
    else:
        print(f"MQTT connection failed with return code {rc}.")


def on_message(client_obj, userdata, message):
    try:
        payload = message.payload.decode("utf-8")
        print(f"MQTT command received: {payload}")
        send_serial_command(payload)
    except UnicodeDecodeError as exception:
        print(f"Could not decode MQTT command: {exception}")


def publish_serial_line(client_mqtt, line):
    topic = TOPIC_STATUS
    if "temperatura" in line and "humedad" in line:
        topic = TOPIC_READINGS
    client_mqtt.publish(topic, line, qos=1)


def serial_reader(client_mqtt):
    global serial_connected, running, last_serial_error
    print("Serial reader thread started.")
    last_reported_status = None

    while running:
        if not serial_connected:
            connect_serial_port()

        current_status = (serial_connected, last_serial_error)
        if current_status != last_reported_status:
            publish_bridge_status(
                client_mqtt,
                serial_connected,
                last_serial_error)
            last_reported_status = current_status

        if not serial_connected:
            time.sleep(5)
            continue

        if serial_lock.acquire(timeout=1.0):
            try:
                if serial_port and serial_port.is_open:
                    line = serial_port.readline().decode("utf-8", errors="ignore").strip()
                    if line:
                        print(f"Data received from controller: {line}")
                        publish_serial_line(client_mqtt, line)
            except (serial.SerialException, OSError) as exception:
                print(f"Serial read failed: {exception}")
                last_serial_error = str(exception)
                close_serial_port()
            finally:
                serial_lock.release()

        time.sleep(0.2)


def main():
    global client
    print("Starting RS-485 serial service.")

    client = mqtt.Client(client_id="serial-service-client")
    client.will_set(
        TOPIC_STATUS,
        json.dumps({
            "type": "bridgeStatus",
            "connected": False,
            "port": SERIAL_PORT,
            "baudRate": SERIAL_BAUDRATE,
            "error": "serial_service_lost",
            "timestamp": datetime.now(timezone.utc).isoformat()
        }),
        qos=1,
        retain=True)
    client.on_connect = on_connect
    client.on_message = on_message

    while running:
        try:
            client.connect(MQTT_BROKER, MQTT_PORT, keepalive=30)
            break
        except OSError as exception:
            print(f"Waiting for MQTT broker at {MQTT_BROKER}:{MQTT_PORT}: {exception}")
            time.sleep(2)

    if not running:
        return

    client.loop_start()
    worker_serial = threading.Thread(target=serial_reader, args=(client,), daemon=True)
    worker_serial.start()

    while running:
        time.sleep(1)

    client.loop_stop()
    client.disconnect()


if __name__ == "__main__":
    try:
        main()
    except Exception as exception:
        print(f"Unhandled serial service error: {exception}")
        sys.exit(1)
