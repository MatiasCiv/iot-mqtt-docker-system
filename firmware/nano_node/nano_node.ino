#include <Arduino.h>
#include <stdint.h>

#ifndef MODBUS_ADDRESS
#define MODBUS_ADDRESS 1
#endif

#ifndef ACTIVE_SENSOR_MASK
#define ACTIVE_SENSOR_MASK 0x01
#endif

#ifndef ENABLE_RELAY_OUTPUTS
#define ENABLE_RELAY_OUTPUTS 1
#endif

#ifndef RELAY_ACTIVE_LOW
#define RELAY_ACTIVE_LOW 0
#endif

#ifndef RELAY_POLARITY_CONFIRMED
#define RELAY_POLARITY_CONFIRMED 1
#endif

#if ACTIVE_SENSOR_MASK > 0x3F
#error "ACTIVE_SENSOR_MASK can only select sensor channels 1 through 6."
#endif

#if ENABLE_RELAY_OUTPUTS && !RELAY_POLARITY_CONFIRMED
#error "Confirm the relay module polarity before enabling relay outputs."
#endif

const uint8_t RS485_DIRECTION_PIN = 2;
const uint8_t SENSOR_COUNT = 6;
const uint8_t RELAY_COUNT = 10;
const uint8_t REGISTER_COUNT = 38;
const uint8_t WELL_FLOAT_INPUT_PIN = 13;
const uint8_t SENSOR_PINS[SENSOR_COUNT] = {A0, A1, A2, A3, A4, A5};
const uint8_t RELAY_PINS[RELAY_COUNT] = {3, 4, 5, 6, 7, 8, 9, 10, 11, 12};
const uint16_t SENSOR_DRY_RAW[SENSOR_COUNT] = {700, 700, 700, 700, 700, 700};
const uint16_t SENSOR_WET_RAW[SENSOR_COUNT] = {350, 350, 350, 350, 350, 350};
const uint32_t MODBUS_FRAME_GAP_US = 4000;
const uint32_t SENSOR_SAMPLE_INTERVAL_MS = 500;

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
    ACTIVE_SENSOR_MASK_REGISTER = 36,
    WELL_FLOAT_INPUT_LEVEL = 37
};

uint16_t holdingRegisters[REGISTER_COUNT];
uint16_t relayTimeouts[RELAY_COUNT] = {};
uint32_t relayDeadlines[RELAY_COUNT] = {};
bool relayDeadlineActive[RELAY_COUNT] = {};
uint8_t requestBuffer[8];
uint8_t requestLength = 0;
uint32_t lastRequestByteAt = 0;
uint32_t lastSensorSampleAt = 0;
uint8_t floatInputCandidate = HIGH;
uint8_t floatInputStable = HIGH;
uint32_t floatInputCandidateAt = 0;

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

void sendModbusFrame(const uint8_t *frame, uint8_t length)
{
    digitalWrite(RS485_DIRECTION_PIN, HIGH);
    delayMicroseconds(50);
    Serial.write(frame, length);
    Serial.flush();
    delayMicroseconds(50);
    digitalWrite(RS485_DIRECTION_PIN, LOW);
}

void sendException(uint8_t functionCode, uint8_t exceptionCode)
{
    uint8_t response[5] = {
        MODBUS_ADDRESS,
        static_cast<uint8_t>(functionCode | 0x80),
        exceptionCode,
        0,
        0
    };
    const uint16_t crc = calculateModbusCrc(response, 3);
    response[3] = static_cast<uint8_t>(crc & 0xFF);
    response[4] = static_cast<uint8_t>(crc >> 8);
    sendModbusFrame(response, sizeof(response));
}

uint16_t calibratedMoisture(uint8_t channel, uint16_t rawValue)
{
    const int32_t dry = SENSOR_DRY_RAW[channel];
    const int32_t wet = SENSOR_WET_RAW[channel];
    const int32_t range = wet - dry;
    if (range == 0)
    {
        return 0;
    }

    int32_t percentX10 = (static_cast<int32_t>(rawValue) - dry) * 1000L / range;
    if (percentX10 < 0)
    {
        percentX10 = 0;
    }
    else if (percentX10 > 1000)
    {
        percentX10 = 1000;
    }
    return static_cast<uint16_t>(percentX10);
}

void setRelayOutput(uint8_t channel, bool enabled)
{
    holdingRegisters[RELAY_STATE + channel] = enabled ? 1 : 0;
    relayDeadlineActive[channel] = false;

#if ENABLE_RELAY_OUTPUTS
    const uint8_t inactiveLevel = RELAY_ACTIVE_LOW ? HIGH : LOW;
    const uint8_t activeLevel = RELAY_ACTIVE_LOW ? LOW : HIGH;
    digitalWrite(RELAY_PINS[channel], enabled ? activeLevel : inactiveLevel);
#else
    (void)enabled;
#endif
}

void sampleSensors()
{
    for (uint8_t channel = 0; channel < SENSOR_COUNT; channel++)
    {
        if ((ACTIVE_SENSOR_MASK & (1U << channel)) == 0)
        {
            holdingRegisters[HUMIDITY_PERCENT_X10 + channel] = 0;
            holdingRegisters[RAW_MOISTURE_ADC + channel] = 0;
            continue;
        }

        uint32_t sum = 0;
        for (uint8_t sample = 0; sample < 4; sample++)
        {
            sum += analogRead(SENSOR_PINS[channel]);
        }

        const uint16_t rawValue = static_cast<uint16_t>((sum + 2) / 4);
        holdingRegisters[HUMIDITY_PERCENT_X10 + channel] =
            calibratedMoisture(channel, rawValue);
        holdingRegisters[RAW_MOISTURE_ADC + channel] = rawValue;
    }
}

void sampleWellFloatInput()
{
    const uint32_t now = millis();
    const uint8_t sampledLevel = digitalRead(WELL_FLOAT_INPUT_PIN);
    if (sampledLevel != floatInputCandidate)
    {
        floatInputCandidate = sampledLevel;
        floatInputCandidateAt = now;
    }

    if (static_cast<uint32_t>(now - floatInputCandidateAt) >= 50)
    {
        floatInputStable = floatInputCandidate;
    }

    holdingRegisters[WELL_FLOAT_INPUT_LEVEL] =
        floatInputStable == HIGH ? 1 : 0;
}

void initializeRegisters()
{
    for (uint8_t index = 0; index < REGISTER_COUNT; index++)
    {
        holdingRegisters[index] = 0;
    }

    holdingRegisters[PROTOCOL_VERSION] = 1;
    holdingRegisters[SENSOR_CHANNEL_COUNT] = SENSOR_COUNT;
    holdingRegisters[RELAY_CHANNEL_COUNT] = RELAY_COUNT;
    holdingRegisters[RELAY_OUTPUTS_ENABLED_REGISTER] = ENABLE_RELAY_OUTPUTS ? 1 : 0;
    holdingRegisters[ACTIVE_SENSOR_MASK_REGISTER] = ACTIVE_SENSOR_MASK;

    for (uint8_t channel = 0; channel < RELAY_COUNT; channel++)
    {
        holdingRegisters[RELAY_STATE + channel] = 0;
        holdingRegisters[RELAY_TIMEOUT_SECONDS + channel] = 0;
    }
}

void processReadHoldingRegisters(const uint8_t *request)
{
    const uint16_t startAddress =
        (static_cast<uint16_t>(request[2]) << 8) | request[3];
    const uint16_t quantity =
        (static_cast<uint16_t>(request[4]) << 8) | request[5];

    if (quantity == 0 || quantity > REGISTER_COUNT ||
        startAddress + quantity > REGISTER_COUNT)
    {
        sendException(request[1], 0x02);
        return;
    }

    const uint8_t byteCount = static_cast<uint8_t>(quantity * 2);
    uint8_t response[5 + 72];
    response[0] = MODBUS_ADDRESS;
    response[1] = 0x03;
    response[2] = byteCount;

    for (uint16_t index = 0; index < quantity; index++)
    {
        const uint16_t value = holdingRegisters[startAddress + index];
        response[3 + index * 2] = static_cast<uint8_t>(value >> 8);
        response[4 + index * 2] = static_cast<uint8_t>(value & 0xFF);
    }

    const uint8_t responseLength = static_cast<uint8_t>(3 + byteCount);
    const uint16_t crc = calculateModbusCrc(response, responseLength);
    response[responseLength] = static_cast<uint8_t>(crc & 0xFF);
    response[responseLength + 1] = static_cast<uint8_t>(crc >> 8);
    sendModbusFrame(response, responseLength + 2);
}

void processWriteSingleRegister(const uint8_t *request)
{
    const uint16_t address =
        (static_cast<uint16_t>(request[2]) << 8) | request[3];
    const uint16_t value =
        (static_cast<uint16_t>(request[4]) << 8) | request[5];

    if (address >= RELAY_STATE && address < RELAY_STATE + RELAY_COUNT)
    {
        if (value > 1)
        {
            sendException(request[1], 0x03);
            return;
        }
#if !ENABLE_RELAY_OUTPUTS
        sendException(request[1], 0x04);
        return;
#else
        const uint8_t channel = static_cast<uint8_t>(address - RELAY_STATE);
        setRelayOutput(channel, value == 1);
        if (value == 1 && relayTimeouts[channel] > 0)
        {
            relayDeadlines[channel] =
                millis() + static_cast<uint32_t>(relayTimeouts[channel]) * 1000UL;
            relayDeadlineActive[channel] = true;
        }
#endif
    }
    else if (address >= RELAY_TIMEOUT_SECONDS &&
             address < RELAY_TIMEOUT_SECONDS + RELAY_COUNT)
    {
        if (value > 65000)
        {
            sendException(request[1], 0x03);
            return;
        }
        const uint8_t channel =
            static_cast<uint8_t>(address - RELAY_TIMEOUT_SECONDS);
        relayTimeouts[channel] = value;
        holdingRegisters[address] = value;
    }
    else
    {
        sendException(request[1], 0x02);
        return;
    }

    sendModbusFrame(request, 8);
}

void processModbusRequest(const uint8_t *request, uint8_t length)
{
    if (length != 8 || request[0] != MODBUS_ADDRESS)
    {
        return;
    }

    const uint16_t receivedCrc =
        static_cast<uint16_t>(request[6]) |
        (static_cast<uint16_t>(request[7]) << 8);
    if (calculateModbusCrc(request, 6) != receivedCrc)
    {
        return;
    }

    if (request[1] == 0x03)
    {
        processReadHoldingRegisters(request);
    }
    else if (request[1] == 0x06)
    {
        processWriteSingleRegister(request);
    }
    else
    {
        sendException(request[1], 0x01);
    }
}

void readModbusRequest()
{
    while (Serial.available() > 0)
    {
        const int incoming = Serial.read();
        if (incoming < 0)
        {
            break;
        }

        if (requestLength < sizeof(requestBuffer))
        {
            requestBuffer[requestLength++] = static_cast<uint8_t>(incoming);
        }
        else
        {
            requestLength = 0;
        }
        lastRequestByteAt = micros();
    }

    if (requestLength > 0 &&
        static_cast<uint32_t>(micros() - lastRequestByteAt) >= MODBUS_FRAME_GAP_US)
    {
        processModbusRequest(requestBuffer, requestLength);
        requestLength = 0;
    }
}

void processRelayTimeouts()
{
#if ENABLE_RELAY_OUTPUTS
    const uint32_t now = millis();
    for (uint8_t channel = 0; channel < RELAY_COUNT; channel++)
    {
        if (relayDeadlineActive[channel] &&
            static_cast<int32_t>(now - relayDeadlines[channel]) >= 0)
        {
            setRelayOutput(channel, false);
        }
    }
#endif
}

void setup()
{
    pinMode(RS485_DIRECTION_PIN, OUTPUT);
    digitalWrite(RS485_DIRECTION_PIN, LOW);
    pinMode(WELL_FLOAT_INPUT_PIN, INPUT_PULLUP);
    floatInputCandidate = digitalRead(WELL_FLOAT_INPUT_PIN);
    floatInputStable = floatInputCandidate;
    floatInputCandidateAt = millis();

#if ENABLE_RELAY_OUTPUTS
    const uint8_t inactiveLevel = RELAY_ACTIVE_LOW ? HIGH : LOW;
    for (uint8_t channel = 0; channel < RELAY_COUNT; channel++)
    {
        digitalWrite(RELAY_PINS[channel], inactiveLevel);
        pinMode(RELAY_PINS[channel], OUTPUT);
    }
#else
    for (uint8_t channel = 0; channel < RELAY_COUNT; channel++)
    {
        pinMode(RELAY_PINS[channel], INPUT);
    }
#endif

    Serial.begin(9600);
    initializeRegisters();
    sampleSensors();
    sampleWellFloatInput();
    lastSensorSampleAt = millis();
}

void loop()
{
    readModbusRequest();
    processRelayTimeouts();
    sampleWellFloatInput();

    const uint32_t now = millis();
    if (now - lastSensorSampleAt >= SENSOR_SAMPLE_INTERVAL_MS)
    {
        lastSensorSampleAt = now;
        sampleSensors();
    }
}
