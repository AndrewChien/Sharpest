#ifndef SHARPEST_NUMERIC_BUFFERS_H
#define SHARPEST_NUMERIC_BUFFERS_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

double scale(const float *source, int32_t source_length,
    double *destination, int32_t destination_length,
    double gain, float offset, int32_t *written);

#ifdef __cplusplus
}
#endif

#endif
