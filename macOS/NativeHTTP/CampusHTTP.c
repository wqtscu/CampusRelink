#include "CampusHTTP.h"
#include <curl/curl.h>
#include <net/if.h>
#include <netinet/in.h>
#include <pthread.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

static const size_t max_response_bytes = 524288;

typedef struct {
    CampusHTTPResponse *response;
    size_t capacity;
} BodyBuffer;

typedef struct {
    CampusHTTPCancellation is_cancelled;
    void *context;
} Cancellation;

static pthread_once_t curl_once = PTHREAD_ONCE_INIT;
static CURLcode curl_startup;

static void init_curl(void) {
    curl_startup = curl_global_init(CURL_GLOBAL_DEFAULT);
}

static size_t append_body(char *bytes, size_t size, size_t count, void *context) {
    BodyBuffer *buffer = context;
    size_t added = size * count;
    if (added == 0) return 0;
    if (added > max_response_bytes - buffer->response->length) return 0;
    size_t required = buffer->response->length + added;
    if (required > buffer->capacity) {
        size_t capacity = buffer->capacity ? buffer->capacity * 2 : 4096;
        if (capacity < required) capacity = required;
        if (capacity > max_response_bytes) capacity = max_response_bytes;
        uint8_t *expanded = realloc(buffer->response->bytes, capacity);
        if (!expanded) return 0;
        buffer->response->bytes = expanded;
        buffer->capacity = capacity;
    }
    memcpy(buffer->response->bytes + buffer->response->length, bytes, added);
    buffer->response->length = required;
    return added;
}

static int check_cancelled(void *context, curl_off_t download_total, curl_off_t downloaded,
                           curl_off_t upload_total, curl_off_t uploaded) {
    (void)download_total;
    (void)downloaded;
    (void)upload_total;
    (void)uploaded;
    Cancellation *cancellation = context;
    return cancellation->is_cancelled && cancellation->is_cancelled(cancellation->context);
}

static curl_socket_t open_wifi_socket(void *context, curlsocktype purpose, struct curl_sockaddr *address) {
    if (purpose != CURLSOCKTYPE_IPCXN) return CURL_SOCKET_BAD;

    // Bind the Darwin routing interface, not just the source IP. A VPN can own
    // the unscoped route even when getsockname() already reports the Wi-Fi IP.
    unsigned int interface_index = *(unsigned int *)context;
    int level, option;
    if (address->family == AF_INET) {
        level = IPPROTO_IP;
        option = IP_BOUND_IF;
    } else if (address->family == AF_INET6) {
        level = IPPROTO_IPV6;
        option = IPV6_BOUND_IF;
    } else {
        return CURL_SOCKET_BAD;
    }

    curl_socket_t fd = socket(address->family, address->socktype, address->protocol);
    if (fd == CURL_SOCKET_BAD) return fd;
    if (setsockopt(fd, level, option, &interface_index, sizeof(interface_index)) != 0) {
        close(fd);
        return CURL_SOCKET_BAD;
    }
    return fd;
}

bool campus_http_request(const char *url, const char *interface_name, bool scope_route,
                         const char *method, const uint8_t *body, size_t body_length,
                         long timeout_ms, CampusHTTPCancellation cancelled, void *context,
                         CampusHTTPResponse *response) {
    *response = (CampusHTTPResponse){0};
    unsigned int interface_index = if_nametoindex(interface_name);
    if (!interface_index || (cancelled && cancelled(context))) return false;
    pthread_once(&curl_once, init_curl);
    if (curl_startup != CURLE_OK) return false;

    CURL *curl = curl_easy_init();
    if (!curl) return false;
    bool success = false;
    Cancellation cancellation = { cancelled, context };
    BodyBuffer buffer = { response, 0 };
    struct curl_slist *headers = curl_slist_append(NULL, "Cache-Control: no-cache, no-store");
    if (!headers) goto cleanup;

#define SET_OPTION(option, value) if (curl_easy_setopt(curl, option, value) != CURLE_OK) goto cleanup
    SET_OPTION(CURLOPT_URL, url);
    SET_OPTION(CURLOPT_PROXY, "");
    SET_OPTION(CURLOPT_FOLLOWLOCATION, 0L);
    SET_OPTION(CURLOPT_NOSIGNAL, 1L);
    SET_OPTION(CURLOPT_TIMEOUT_MS, timeout_ms);
    SET_OPTION(CURLOPT_CONNECTTIMEOUT_MS, timeout_ms < 2000 ? timeout_ms : 2000L);
    SET_OPTION(CURLOPT_MAXFILESIZE_LARGE, (curl_off_t)max_response_bytes);
    SET_OPTION(CURLOPT_HTTPHEADER, headers);
    SET_OPTION(CURLOPT_WRITEFUNCTION, append_body);
    SET_OPTION(CURLOPT_WRITEDATA, &buffer);
    SET_OPTION(CURLOPT_NOPROGRESS, 0L);
    SET_OPTION(CURLOPT_XFERINFOFUNCTION, check_cancelled);
    SET_OPTION(CURLOPT_XFERINFODATA, &cancellation);
    if (scope_route) {
        SET_OPTION(CURLOPT_OPENSOCKETFUNCTION, open_wifi_socket);
        SET_OPTION(CURLOPT_OPENSOCKETDATA, &interface_index);
    } else {
        // Keep the previous source binding for public quality checks while
        // leaving their route selection to the OS and VPN.
        SET_OPTION(CURLOPT_INTERFACE, interface_name);
    }
    if (strcmp(method, "HEAD") == 0) {
        SET_OPTION(CURLOPT_NOBODY, 1L);
    } else if (strcmp(method, "POST") == 0) {
        SET_OPTION(CURLOPT_POSTFIELDSIZE_LARGE, (curl_off_t)body_length);
        SET_OPTION(CURLOPT_POSTFIELDS, body_length ? (const char *)body : "");
    } else if (strcmp(method, "GET") != 0) {
        goto cleanup;
    }
#undef SET_OPTION

    if (curl_easy_perform(curl) != CURLE_OK) goto cleanup;
    if (curl_easy_getinfo(curl, CURLINFO_RESPONSE_CODE, &response->status) != CURLE_OK) goto cleanup;
    char *redirect = NULL;
    if (curl_easy_getinfo(curl, CURLINFO_REDIRECT_URL, &redirect) == CURLE_OK && redirect) {
        response->redirect = strdup(redirect);
    }
    success = true;

cleanup:
    curl_slist_free_all(headers);
    curl_easy_cleanup(curl);
    if (!success) campus_http_release(response);
    return success;
}

void campus_http_release(CampusHTTPResponse *response) {
    free(response->bytes);
    free(response->redirect);
    *response = (CampusHTTPResponse){0};
}
