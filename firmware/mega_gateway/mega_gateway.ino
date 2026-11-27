#include <Arduino.h>
#include <ctype.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifndef WELL_RELAY_PIN
#define WELL_RELAY_PIN 22
#endif

#ifndef WELL_RELAY_ACTIVE_LOW
#define WELL_RELAY_ACTIVE_LOW 0
#endif

#if WELL_RELAY_PIN < 22 || WELL_RELAY_PIN > 53
#error "WELL_RELAY_PIN must use an available Mega 2560 digital pin from D22 to D53."
#endif

const uint32_t USB_BAUD_RATE = 115200;
const uint32_t MODBUS_BAUD_RATE = 9600;
const uint8_t RS485_DIRECTION_PIN = 2;
const uint8_t MAX_ACTIVE_NODES = 32;
const uint8_t MAX_MODBUS_ADDRESS = 247;
const uint8_t SENSOR_COUNT = 6;
const uint8_t RELAY_COUNT = 10;
const uint8_t REGISTER_COUNT = 38;
const uint8_t WELL_FLOAT_INPUT_LEVEL = 37;
const uint32_t NODE_POLL_INTERVAL_MS = 10000;
const uint32_t NODE_POLL_SLOT_MS = 250;
const uint32_t NODE_SCAN_INTERVAL_MS = 500;
const uint32_t STATUS_HEARTBEAT_MS = 10000;
const uint32_t MODBUS_FRAME_GAP_MS = 5;

enum RegisterAddress : uint8_t
{
    HUMIDITY_PERCENT_X10 = 0,
    RAW_MOISTURE_ADC = 6,
    RELAY_STATE = 12,
    RELAY_TIMEOUT_SECONDS = 22,
    PROTOCOL_VERSION = 32,
    SENSOR_CHANNEL_COUNT = 33,
    RELAY_CHANNEL_COUNT = 34,
    RELAY_OUTPUTS_ENABLED_REGISTER = 35,
    ACTIVE_SENSOR_MASK_REGISTER = 36
};

struct NodeState
{
    bool used;
    bool online;
    uint8_t address;
    uint16_t registers[REGISTER_COUNT];
    uint32_t lastPollAt;
    uint32_t lastStatusAt;
    bool statusKnown[RELAY_COUNT];
    uint8_t lastRelayState[RELAY_COUNT];
};

NodeState nodes[MAX_ACTIVE_NODES];
uint8_t activeNodeCount = 0;
uint8_t nextScanAddress = 1;
uint8_t nextPollIndex = 0;
uint32_t lastScanAt = 0;
uint32_t lastPollSlotAt = 0;
uint32_t lastGatewayStatusAt = 0;
bool nodeCapacityWarningSent = false;
bool wellRelayActive = false;
bool wellRelayDeadlineActive = false;
uint32_t wellRelayDeadline = 0;
bool readJsonInteger(const char *json, const char *key, long &value);
bool readJsonString(const char *json, const char *key, char *value, size_t valueSize);

char inputLine[256];
size_t inputLength = 0;
bool discardInputLine = false;

uint16_t calculateModbusCrc(const uint8_t *data, uint8_t length)
{
    uint16_t crc = 0xFFFF;
    for (uint8_t index = 0; index < length; index++)
    {
        crc ^= data[index];
        for (uint8_t bit = 0; bit < 8; bit++)
        {
            crc = (crc & 1) ? (crc >> 1) ^ 0xA001 : crc >> 1;
        }
    }
    return crc;
}

void setTransmitterEnabled(bool enabled)
{
    digitalWrite(RS485_DIRECTION_PIN, enabled ? HIGH : LOW);
}

void discardPendingModbusBytes()
{
    while (Serial1.available() > 0)
    {
        Serial1.read();
    }
}

bool readModbusResponse(
    uint8_t address,
    uint8_t functionCode,
    uint8_t expectedByteCount,
    uint8_t *response,
    size_t responseCapacity,
    uint32_t timeoutMs,
    size_t &responseLength)
{
    responseLength = 0;
    const uint32_t startedAt = millis();
    uint32_t lastByteAt = startedAt;

    while (static_cast<uint32_t>(millis() - startedAt) < timeoutMs)
    {
        while (Serial1.available() > 0)
        {
            const int incoming = Serial1.read();
            if (incoming < 0)
            {
                break;
            }
            if (responseLength >= responseCapacity)
            {
                return false;
            }
            response[responseLength++] = static_cast<uint8_t>(incoming);
            lastByteAt = millis();
        }

        if (responseLength > 0 &&
            static_cast<uint32_t>(millis() - lastByteAt) >= MODBUS_FRAME_GAP_MS)
        {
            break;
        }
    }

    if (responseLength < 5 || response[0] != address)
    {
        return false;
    }

    const uint16_t receivedCrc =
        static_cast<uint16_t>(response[responseLength - 2]) |
        (static_cast<uint16_t>(response[responseLength - 1]) << 8);
    if (calculateModbusCrc(response, static_cast<uint8_t>(responseLength - 2)) != receivedCrc)
    {
        return false;
    }

    if (response[1] == static_cast<uint8_t>(functionCode | 0x80))
    {
        return false;
    }

    return response[1] == functionCode &&
           response[2] == expectedByteCount &&
           responseLength == static_cast<size_t>(expectedByteCount + 5);
}

bool readHoldingRegisters(
    uint8_t address,
    uint16_t startAddress,
    uint8_t quantity,
    uint16_t *values,
    uint32_t timeoutMs)
{
    if (address == 0 || address > MAX_MODBUS_ADDRESS ||
        quantity == 0 || quantity > 29 ||
        startAddress + quantity > REGISTER_COUNT)
    {
        return false;
    }

    discardPendingModbusBytes();
    uint8_t request[8] = {
        address,
        0x03,
        static_cast<uint8_t>(startAddress >> 8),
        static_cast<uint8_t>(startAddress & 0xFF),
        0,
        quantity,
        0,
        0
    };
    const uint16_t crc = calculateModbusCrc(request, 6);
    request[6] = static_cast<uint8_t>(crc & 0xFF);
    request[7] = static_cast<uint8_t>(crc >> 8);

    setTransmitterEnabled(true);
    delayMicroseconds(50);
    Serial1.write(request, sizeof(request));
    Serial1.flush();
    delayMicroseconds(50);
    setTransmitterEnabled(false);

    uint8_t response[64];
    size_t responseLength = 0;
    if (!readModbusResponse(
            address,
            0x03,
            static_cast<uint8_t>(quantity * 2),
            response,
            sizeof(response),
            timeoutMs,
            responseLength))
    {
        return false;
    }

    for (uint8_t index = 0; index < quantity; index++)
    {
        values[index] =
            (static_cast<uint16_t>(response[3 + index * 2]) << 8) |
            response[4 + index * 2];
    }
    return true;
}

bool writeSingleRegister(uint8_t address, uint16_t registerAddress, uint16_t value)
{
    if (address == 0 || address > MAX_MODBUS_ADDRESS ||
        registerAddress >= REGISTER_COUNT)
    {
        return false;
    }

    discardPendingModbusBytes();
    uint8_t request[8] = {
        address,
        0x06,
        static_cast<uint8_t>(registerAddress >> 8),
        static_cast<uint8_t>(registerAddress & 0xFF),
        static_cast<uint8_t>(value >> 8),
        static_cast<uint8_t>(value & 0xFF),
        0,
        0
    };
    const uint16_t crc = calculateModbusCrc(request, 6);
    request[6] = static_cast<uint8_t>(crc & 0xFF);
    request[7] = static_cast<uint8_t>(crc >> 8);

    setTransmitterEnabled(true);
    delayMicroseconds(50);
    Serial1.write(request, sizeof(request));
    Serial1.flush();
    delayMicroseconds(50);
    setTransmitterEnabled(false);

    uint8_t response[16];
    size_t responseLength = 0;
    const uint32_t startedAt = millis();
    uint32_t lastByteAt = startedAt;
    while (static_cast<uint32_t>(millis() - startedAt) < 70)
    {
        while (Serial1.available() > 0)
        {
            const int incoming = Serial1.read();
            if (incoming < 0 || responseLength >= sizeof(response))
            {
                break;
            }
            response[responseLength++] = static_cast<uint8_t>(incoming);
            lastByteAt = millis();
        }
        if (responseLength > 0 &&
            static_cast<uint32_t>(millis() - lastByteAt) >= MODBUS_FRAME_GAP_MS)
        {
            break;
        }
    }

    if (responseLength != sizeof(request) ||
        memcmp(response, request, sizeof(request)) != 0)
    {
        return false;
    }
    return true;
}

bool readNodeSnapshot(uint8_t address, uint16_t *registers)
{
    return readHoldingRegisters(address, 0, 12, registers, 65) &&
           readHoldingRegisters(address, 12, 20, registers + 12, 80) &&
           readHoldingRegisters(address, 32, 5, registers + 32, 40) &&
           registers[PROTOCOL_VERSION] == 1 &&
           registers[SENSOR_CHANNEL_COUNT] == SENSOR_COUNT &&
           registers[RELAY_CHANNEL_COUNT] == RELAY_COUNT;
}

NodeState *findNode(uint8_t address)
{
    for (uint8_t index = 0; index < MAX_ACTIVE_NODES; index++)
    {
        if (nodes[index].used && nodes[index].address == address)
        {
            return &nodes[index];
        }
    }
    return nullptr;
}

NodeState *registerNode(uint8_t address)
{
    if (NodeState *existing = findNode(address))
    {
        return existing;
    }

    for (uint8_t index = 0; index < MAX_ACTIVE_NODES; index++)
    {
        if (!nodes[index].used)
        {
            NodeState &node = nodes[index];
            memset(&node, 0, sizeof(node));
            node.used = true;
            node.address = address;
            activeNodeCount++;
            return &node;
        }
    }

    if (!nodeCapacityWarningSent)
    {
        Serial.println(F("{\"type\":\"gatewayStatus\",\"error\":\"node_capacity_reached\",\"maxNodes\":32}"));
        nodeCapacityWarningSent = true;
    }
    return nullptr;
}

void emitNodeTestResult(uint8_t address, bool connected, const uint16_t *registers)
{
    Serial.print(F("{\"type\":\"nodeTestResult\",\"nodeAddress\":"));
    Serial.print(address);
    Serial.print(F(",\"connected\":"));
    Serial.print(connected ? F("true") : F("false"));
    if (connected)
    {
        Serial.print(F(",\"sensorCount\":"));
        Serial.print(registers[SENSOR_CHANNEL_COUNT]);
        Serial.print(F(",\"relayCount\":"));
        Serial.print(registers[RELAY_CHANNEL_COUNT]);
        Serial.print(F(",\"relayOutputsEnabled\":"));
        Serial.print(registers[RELAY_OUTPUTS_ENABLED_REGISTER] == 1 ? F("true") : F("false"));
        Serial.print(F(",\"activeSensorMask\":"));
        Serial.print(registers[ACTIVE_SENSOR_MASK_REGISTER]);
        uint16_t inputLevel = 0;
        const bool inputAvailable = readHoldingRegisters(
            address,
            WELL_FLOAT_INPUT_LEVEL,
            1,
            &inputLevel,
            40);
        Serial.print(F(",\"floatInputAvailable\":"));
        Serial.print(inputAvailable ? F("true") : F("false"));
        if (inputAvailable)
        {
            Serial.print(F(",\"floatInputLevel\":"));
            Serial.print(inputLevel);
        }
        registerNode(address);
    }
    Serial.println(F("}"));
}

void emitWellRelayStatus()
{
    Serial.print(F("{\"type\":\"wellRelayStatus\",\"active\":"));
    Serial.println(wellRelayActive ? F("true}") : F("false}"));
}

void setWellRelayOutput(bool active)
{
    const uint8_t activeLevel = WELL_RELAY_ACTIVE_LOW ? LOW : HIGH;
    const uint8_t inactiveLevel = WELL_RELAY_ACTIVE_LOW ? HIGH : LOW;
    digitalWrite(WELL_RELAY_PIN, active ? activeLevel : inactiveLevel);
    wellRelayActive = active;
}

void processWellRelayCommand(const char *json)
{
    char action[8];
    long durationSeconds = 0;
    const bool hasDuration = readJsonInteger(json, "durationSeconds", durationSeconds);
    if (!readJsonString(json, "action", action, sizeof(action)) ||
        (strcmp(action, "ON") != 0 && strcmp(action, "OFF") != 0) ||
        (strcmp(action, "ON") == 0 &&
         (!hasDuration || durationSeconds < 1 || durationSeconds > 65000)))
    {
        Serial.println(F("{\"type\":\"wellRelayResult\",\"success\":false,\"error\":\"invalid_command\"}"));
        return;
    }

    const bool turnOn = strcmp(action, "ON") == 0;
    if (!turnOn)
    {
        wellRelayDeadlineActive = false;
        setWellRelayOutput(false);
    }
    else if (!wellRelayActive)
    {
        setWellRelayOutput(true);
        wellRelayDeadline =
            millis() + static_cast<uint32_t>(durationSeconds) * 1000UL;
        wellRelayDeadlineActive = true;
    }

    Serial.print(F("{\"type\":\"wellRelayResult\",\"success\":true,\"action\":\""));
    Serial.print(action);
    Serial.println(F("\"}"));
    emitWellRelayStatus();
}

void processWellRelayTimeout()
{
    if (wellRelayDeadlineActive &&
        static_cast<int32_t>(millis() - wellRelayDeadline) >= 0)
    {
        wellRelayDeadlineActive = false;
        setWellRelayOutput(false);
        emitWellRelayStatus();
    }
}

bool readJsonInteger(const char *json, const char *key, long &value)
{
    char field[32];
    snprintf(field, sizeof(field), "\"%s\"", key);
    const char *keyPosition = strstr(json, field);
    if (keyPosition == nullptr)
    {
        return false;
    }

    const char *colon = strchr(keyPosition + strlen(field), ':');
    if (colon == nullptr)
    {
        return false;
    }

    const char *valueStart = colon + 1;
    while (*valueStart != '\0' && isspace(static_cast<unsigned char>(*valueStart)))
    {
        valueStart++;
    }

    char *valueEnd = nullptr;
    const long parsed = strtol(valueStart, &valueEnd, 10);
    if (valueEnd == valueStart)
    {
        return false;
    }
    value = parsed;
    return true;
}

bool readJsonString(const char *json, const char *key, char *value, size_t valueSize)
{
    char field[32];
    snprintf(field, sizeof(field), "\"%s\"", key);
    const char *keyPosition = strstr(json, field);
    if (keyPosition == nullptr)
    {
        return false;
    }

    const char *colon = strchr(keyPosition + strlen(field), ':');
    const char *valueStart = colon == nullptr ? nullptr : strchr(colon + 1, '"');
    if (valueStart == nullptr)
    {
        return false;
    }
    valueStart++;

    const char *valueEnd = strchr(valueStart, '"');
    if (valueEnd == nullptr)
    {
        return false;
    }

    const size_t length = static_cast<size_t>(valueEnd - valueStart);
    if (length >= valueSize)
    {
        return false;
    }
    memcpy(value, valueStart, length);
    value[length] = '\0';
    return true;
}

void processTestNode(uint8_t address)
{
    uint16_t registers[REGISTER_COUNT] = {};
    const bool connected = readNodeSnapshot(address, registers);
    emitNodeTestResult(address, connected, registers);
}

void processRelayCommand(const char *json)
{
    long address;
    long relayChannel;
    long durationSeconds = 0;
    char action[8];

    if (!readJsonInteger(json, "nodeAddress", address) ||
        address < 1 || address > MAX_MODBUS_ADDRESS ||
        (!readJsonInteger(json, "relayChannel", relayChannel) &&
         !readJsonInteger(json, "relay", relayChannel)) ||
        relayChannel < 1 || relayChannel > RELAY_COUNT ||
        !readJsonString(json, "action", action, sizeof(action)))
    {
        return;
    }

    const bool turnOn = strcmp(action, "ON") == 0;
    if (!turnOn && strcmp(action, "OFF") != 0)
    {
        return;
    }

    if (readJsonInteger(json, "durationSeconds", durationSeconds) &&
        (durationSeconds < 0 || durationSeconds > 65000))
    {
        return;
    }
    if (!turnOn)
    {
        durationSeconds = 0;
    }

    const uint16_t channelIndex = static_cast<uint16_t>(relayChannel - 1);
    const bool timeoutSet = writeSingleRegister(
        static_cast<uint8_t>(address),
        RELAY_TIMEOUT_SECONDS + channelIndex,
        static_cast<uint16_t>(durationSeconds));
    const bool relaySet = timeoutSet && writeSingleRegister(
        static_cast<uint8_t>(address),
        RELAY_STATE + channelIndex,
        turnOn ? 1 : 0);

    if (!relaySet)
    {
        Serial.print(F("{\"type\":\"commandResult\",\"nodeAddress\":"));
        Serial.print(address);
        Serial.print(F(",\"relayChannel\":"));
        Serial.print(relayChannel);
        Serial.println(F(",\"success\":false,\"error\":\"node_unavailable_or_relay_outputs_disabled\"}"));
        return;
    }

    uint16_t currentState = 0;
    const bool confirmed = readHoldingRegisters(
        static_cast<uint8_t>(address),
        RELAY_STATE + channelIndex,
        1,
        &currentState,
        35);
    if (confirmed)
    {
        Serial.print(F("{\"nodeAddress\":"));
        Serial.print(address);
        Serial.print(F(",\"relay\":"));
        Serial.print(relayChannel);
        Serial.print(F(",\"status\":\""));
        Serial.print(currentState == 1 ? F("ON") : F("OFF"));
        Serial.println(F("\"}"));
    }
    else
    {
        Serial.print(F("{\"type\":\"commandResult\",\"nodeAddress\":"));
        Serial.print(address);
        Serial.print(F(",\"relayChannel\":"));
        Serial.print(relayChannel);
        Serial.println(F(",\"success\":false,\"error\":\"state_readback_failed\"}"));
    }
}

void processSerialCommand(const char *json)
{
    char target[16];
    if (readJsonString(json, "target", target, sizeof(target)) &&
        strcmp(target, "well") == 0)
    {
        processWellRelayCommand(json);
        return;
    }

    char operation[24];
    if (!readJsonString(json, "operation", operation, sizeof(operation)))
    {
        processRelayCommand(json);
        return;
    }

    if (strcmp(operation, "gatewayPing") == 0)
    {
        Serial.print(F("{\"type\":\"gatewayStatus\",\"connected\":true,\"modbusBaud\":"));
        Serial.print(MODBUS_BAUD_RATE);
        Serial.print(F(",\"activeNodes\":"));
        Serial.println(activeNodeCount);
        return;
    }

    if (strcmp(operation, "testNode") == 0)
    {
        long address;
        if (readJsonInteger(json, "nodeAddress", address) &&
            address >= 1 && address <= MAX_MODBUS_ADDRESS)
        {
            processTestNode(static_cast<uint8_t>(address));
        }
    }
}

void readUsbCommands()
{
    while (Serial.available() > 0)
    {
        const char character = static_cast<char>(Serial.read());
        if (character == '\r')
        {
            continue;
        }
        if (character == '\n')
        {
            if (!discardInputLine && inputLength > 0)
            {
                inputLine[inputLength] = '\0';
                processSerialCommand(inputLine);
            }
            inputLength = 0;
            discardInputLine = false;
            continue;
        }

        if (!discardInputLine)
        {
            if (inputLength < sizeof(inputLine) - 1)
            {
                inputLine[inputLength++] = character;
            }
            else
            {
                inputLength = 0;
                discardInputLine = true;
                Serial.println(F("{\"type\":\"gatewayStatus\",\"error\":\"command_line_too_long\"}"));
            }
        }
    }
}

void scanForNodes()
{
    const uint32_t now = millis();
    if (now - lastScanAt < NODE_SCAN_INTERVAL_MS)
    {
        return;
    }
    lastScanAt = now;

    const uint8_t address = nextScanAddress;
    nextScanAddress = nextScanAddress >= MAX_MODBUS_ADDRESS
        ? 1
        : static_cast<uint8_t>(nextScanAddress + 1);

    if (findNode(address) != nullptr)
    {
        return;
    }

    uint16_t version = 0;
    if (readHoldingRegisters(address, PROTOCOL_VERSION, 1, &version, 30) &&
        version == 1)
    {
        NodeState *node = registerNode(address);
        if (node != nullptr)
        {
            node->online = true;
            Serial.print(F("{\"type\":\"nodeDiscovered\",\"nodeAddress\":"));
            Serial.println(address);
        }
    }
}

void emitSensorReading(uint8_t address, uint8_t channel, uint16_t percentX10, uint16_t rawValue)
{
    Serial.print(F("{\"nodeAddress\":"));
    Serial.print(address);
    Serial.print(F(",\"sensorChannel\":"));
    Serial.print(channel);
    Serial.print(F(",\"temperatura\":null,\"temperaturaDisponible\":false,\"humedad\":"));
    Serial.print(percentX10 / 10.0f, 1);
    Serial.print(F(",\"humedadRaw\":"));
    Serial.print(rawValue);
    Serial.println(F("}"));
}

void emitWellFloatInput(uint8_t address, uint16_t rawLevel)
{
    Serial.print(F("{\"type\":\"wellInput\",\"nodeAddress\":"));
    Serial.print(address);
    Serial.print(F(",\"inputChannel\":1,\"rawLevel\":"));
    Serial.print(rawLevel);
    Serial.println(F("}"));
}

void emitNodeConnection(uint8_t address, bool connected)
{
    Serial.print(F("{\"type\":\"nodeConnection\",\"nodeAddress\":"));
    Serial.print(address);
    Serial.print(F(",\"connected\":"));
    Serial.println(connected ? F("true}") : F("false}"));
}

void emitRelayStatus(uint8_t address, uint8_t channel, uint16_t value)
{
    Serial.print(F("{\"nodeAddress\":"));
    Serial.print(address);
    Serial.print(F(",\"relay\":"));
    Serial.print(channel);
    Serial.print(F(",\"status\":\""));
    Serial.print(value == 1 ? F("ON") : F("OFF"));
    Serial.println(F("\"}"));
}

void pollNode(NodeState &node)
{
    uint16_t registers[REGISTER_COUNT] = {};
    const bool success = readNodeSnapshot(node.address, registers);
    const uint32_t now = millis();

    if (!success)
    {
        if (node.online)
        {
            node.online = false;
            emitNodeConnection(node.address, false);
        }
        return;
    }

    if (!node.online)
    {
        node.online = true;
        emitNodeConnection(node.address, true);
    }
    memcpy(node.registers, registers, sizeof(registers));

    for (uint8_t channel = 0; channel < SENSOR_COUNT; channel++)
    {
        if ((registers[ACTIVE_SENSOR_MASK_REGISTER] & (1U << channel)) == 0)
        {
            continue;
        }
        emitSensorReading(
            node.address,
            channel + 1,
            registers[HUMIDITY_PERCENT_X10 + channel],
            registers[RAW_MOISTURE_ADC + channel]);
    }

    uint16_t floatInputLevel = 0;
    if (readHoldingRegisters(
            node.address,
            WELL_FLOAT_INPUT_LEVEL,
            1,
            &floatInputLevel,
            40))
    {
        emitWellFloatInput(node.address, floatInputLevel);
    }

    for (uint8_t channel = 0; channel < RELAY_COUNT; channel++)
    {
        const uint8_t currentState = registers[RELAY_STATE + channel] == 1 ? 1 : 0;
        if (!node.statusKnown[channel] ||
            node.lastRelayState[channel] != currentState ||
            now - node.lastStatusAt >= STATUS_HEARTBEAT_MS)
        {
            emitRelayStatus(node.address, channel + 1, currentState);
            node.statusKnown[channel] = true;
            node.lastRelayState[channel] = currentState;
        }
    }
    node.lastStatusAt = now;
}

void pollNextNode()
{
    const uint32_t now = millis();
    if (now - lastPollSlotAt < NODE_POLL_SLOT_MS)
    {
        return;
    }
    lastPollSlotAt = now;

    for (uint8_t offset = 0; offset < MAX_ACTIVE_NODES; offset++)
    {
        const uint8_t index = static_cast<uint8_t>(
            (nextPollIndex + offset) % MAX_ACTIVE_NODES);
        NodeState &node = nodes[index];
        if (node.used && now - node.lastPollAt >= NODE_POLL_INTERVAL_MS)
        {
            node.lastPollAt = now;
            nextPollIndex = static_cast<uint8_t>((index + 1) % MAX_ACTIVE_NODES);
            pollNode(node);
            return;
        }
    }
}

void setup()
{
    pinMode(RS485_DIRECTION_PIN, OUTPUT);
    setTransmitterEnabled(false);
    digitalWrite(
        WELL_RELAY_PIN,
        WELL_RELAY_ACTIVE_LOW ? HIGH : LOW);
    pinMode(WELL_RELAY_PIN, OUTPUT);
    Serial.begin(USB_BAUD_RATE);
    Serial1.begin(MODBUS_BAUD_RATE);
    memset(nodes, 0, sizeof(nodes));
    lastGatewayStatusAt = millis();
}

void loop()
{
    readUsbCommands();
    processWellRelayTimeout();
    scanForNodes();
    pollNextNode();

    if (millis() - lastGatewayStatusAt >= STATUS_HEARTBEAT_MS)
    {
        lastGatewayStatusAt = millis();
        Serial.print(F("{\"type\":\"gatewayStatus\",\"connected\":true,\"modbusBaud\":"));
        Serial.print(MODBUS_BAUD_RATE);
        Serial.print(F(",\"activeNodes\":"));
        Serial.println(activeNodeCount);
    }
}
