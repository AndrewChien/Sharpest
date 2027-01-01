#ifndef SHARPEST_NUMERIC_OUTPUTS_H
#define SHARPEST_NUMERIC_OUTPUTS_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

int64_t divide(int64_t dividend, int64_t divisor, int64_t *remainder);
int32_t bounds(const double *values, int32_t length, double *min, double *max);

#ifdef __cplusplus
}
#endif

#endif
