import argparse
import json
import math
import os
import random
import sys
import threading
import time
from datetime import datetime
from urllib.error import URLError
from urllib.request import urlopen

import paho.mqtt.client as mqtt


TOPIC_READINGS = "rs485/readings"


def get_json(api_url, path):
    try:
        with urlopen(f"{api_url.rstrip('/')}{path}", timeout=5) as response:
            return json.load(response)
    except (OSError, URLError, TimeoutError) as exception:
        raise RuntimeError(f"No se pudo consultar la API en {api_url}: {exception}") from exception
    except json.JSONDecodeError as exception:
        raise RuntimeError(f"La API devolvió JSON no válido en {path}.") from exception


def find_sensor(api_url, node_address, sensor_channel):
    nodes = get_json(api_url, "/nodos")
    for node in nodes:
        if node["address"] != node_address:
            continue
        for sensor in node["sensors"]:
            if sensor["channel"] == sensor_channel:
                return sensor

    raise RuntimeError(
        f"No existe el sensor del canal {sensor_channel} en el nodo Modbus {node_address}."
    )


def ensure_automation_is_manual(api_url):
    crops = get_json(api_url, "/cultivos")
    automatic_crops = [
        crop["nombre"]
        for crop in crops
        if crop.get("modo") != "MANUAL"
    ]

    if automatic_crops:
        names = ", ".join(automatic_crops)
        raise RuntimeError(
            "Para evitar cualquier activación automática durante la prueba, cambia a MANUAL "
            f"estos cultivos: {names}."
        )


def parse_arguments():
    parser = argparse.ArgumentParser(
        description="Publica lecturas RS-485 simuladas en MQTT; no envía órdenes ni estados de relés."
    )
    parser.add_argument("--node-address", type=int, required=True, help="Dirección Modbus del nodo (1–247).")
    parser.add_argument("--sensor-channel", type=int, required=True, help="Canal del sensor (1–255).")
    parser.add_argument("--count", type=int, default=20, help="Número de lecturas (por defecto: 20).")
    parser.add_argument("--interval", type=float, default=2.0, help="Segundos entre lecturas (por defecto: 2).")
    parser.add_argument("--temperature-min", type=float, default=18.0)
    parser.add_argument("--temperature-max", type=float, default=30.0)
    parser.add_argument("--humidity-min", type=float, default=35.0)
    parser.add_argument("--humidity-max", type=float, default=75.0)
    parser.add_argument("--broker", default=os.environ.get("MQTT_BROKER", "127.0.0.1"))
    parser.add_argument("--port", type=int, default=int(os.environ.get("MQTT_PORT", "1883")))
    parser.add_argument("--api-url", default="http://127.0.0.1:5000")
    args = parser.parse_args()

    if not 1 <= args.node_address <= 247:
        parser.error("--node-address debe estar entre 1 y 247.")
    if not 1 <= args.sensor_channel <= 255:
        parser.error("--sensor-channel debe estar entre 1 y 255.")
    if args.count < 1:
        parser.error("--count debe ser al menos 1.")
    if not math.isfinite(args.interval) or args.interval <= 0:
        parser.error("--interval debe ser mayor que 0.")
    if args.port < 1 or args.port > 65535:
        parser.error("--port debe estar entre 1 y 65535.")
    numeric_ranges = (
        args.temperature_min,
        args.temperature_max,
        args.humidity_min,
        args.humidity_max,
    )
    if not all(math.isfinite(value) for value in numeric_ranges):
        parser.error("Los rangos de temperatura y humedad deben ser valores finitos.")
    if args.temperature_min > args.temperature_max:
        parser.error("--temperature-min no puede superar --temperature-max.")
    if args.humidity_min < 0 or args.humidity_max > 100:
        parser.error("El rango de humedad debe estar entre 0 y 100.")
    if args.humidity_min > args.humidity_max:
        parser.error("--humidity-min no puede superar --humidity-max.")
    return args


def main():
    args = parse_arguments()

    try:
        sensor = find_sensor(args.api_url, args.node_address, args.sensor_channel)
        ensure_automation_is_manual(args.api_url)
    except RuntimeError as exception:
        print(f"Error: {exception}", file=sys.stderr)
        return 1

    connected = threading.Event()
    connection_result = []

    def on_connect(client, userdata, flags, result_code, *extra):
        if result_code == 0:
            connected.set()
        else:
            connection_result.append(result_code)

    callback_api = getattr(mqtt, "CallbackAPIVersion", None)
    if callback_api is None:
        client = mqtt.Client(
            client_id=f"sensor-simulator-{args.node_address}-{args.sensor_channel}"
        )
    else:
        client = mqtt.Client(
            callback_api.VERSION2,
            client_id=f"sensor-simulator-{args.node_address}-{args.sensor_channel}",
        )
    client.on_connect = on_connect
    loop_started = False

    try:
        client.connect(args.broker, args.port, keepalive=30)
        client.loop_start()
        loop_started = True
        if not connected.wait(timeout=10):
            detail = f" Código MQTT: {connection_result[0]}." if connection_result else ""
            raise RuntimeError(f"No se recibió confirmación de conexión del broker.{detail}")

        print(
            f"Simulando {sensor['name']} en nodo {args.node_address}, "
            f"canal {args.sensor_channel}; publicando en {TOPIC_READINGS}."
        )
        for index in range(args.count):
            payload = {
                "nodeAddress": args.node_address,
                "sensorChannel": args.sensor_channel,
                "temperatura": round(
                    random.uniform(args.temperature_min, args.temperature_max), 1
                ),
                "humedad": round(random.uniform(args.humidity_min, args.humidity_max), 1),
            }
            info = client.publish(
                TOPIC_READINGS,
                json.dumps(payload, separators=(",", ":")),
                qos=1,
            )
            info.wait_for_publish(timeout=10)
            if not info.is_published():
                raise RuntimeError("El broker no confirmó la publicación de la lectura.")

            print(
                f"[{index + 1}/{args.count}] "
                f"{datetime.now().astimezone().isoformat(timespec='seconds')} "
                f"temperatura={payload['temperatura']} °C "
                f"humedad={payload['humedad']} %"
            )
            if index + 1 < args.count:
                time.sleep(args.interval)
    except (OSError, RuntimeError, ValueError) as exception:
        print(f"Error MQTT: {exception}", file=sys.stderr)
        return 1
    finally:
        if loop_started:
            client.disconnect()
            client.loop_stop()

    return 0


if __name__ == "__main__":
    sys.exit(main())
