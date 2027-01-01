#ifndef SHARPEST_NUMERIC_EXPORTS_H
#define SHARPEST_NUMERIC_EXPORTS_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

double scale(int64_t value, float gain, double offset);
uint64_t combine(uint64_t high, uint32_t low);
uint16_t echo_code_unit(uint16_t value);

#ifdef __cplusplus
}
#endif

#endif
