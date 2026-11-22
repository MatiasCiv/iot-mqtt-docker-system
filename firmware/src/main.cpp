#if defined(__AVR_ATmega2560__)
#include "../mega_gateway/mega_gateway.ino"
#elif defined(__AVR_ATmega328P__)
#include "../nano_node/nano_node.ino"
#else
#error "Select an Arduino Mega 2560 or ATmega328P Mini/Nano board."
#endif
