#ifndef CampusHTTP_h
#define CampusHTTP_h

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

typedef struct {
    uint8_t *bytes;
    size_t length;
    char *redirect;
    long status;
} CampusHTTPResponse;

typedef bool (*CampusHTTPCancellation)(void *context);

bool campus_http_request(const char *url, const char *interface_name, bool scope_route,
                         const char *method, const uint8_t *body, size_t body_length,
                         long timeout_ms, CampusHTTPCancellation cancelled, void *context,
                         CampusHTTPResponse *response);
void campus_http_release(CampusHTTPResponse *response);

#endif
