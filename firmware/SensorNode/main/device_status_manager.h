#ifndef DEVICE_STATUS_MANAGER_H
#define DEVICE_STATUS_MANAGER_H

#include <Arduino.h>
#include "protocol.h"

namespace DeviceStatusManager {


    extern int current_state;

    // once set, no further status changes are accepted so the
    // reboot sequence cannot be flushed before ESP.restart() runs
    extern bool is_rebooting;

    void set_status(int status);

    void init();
    void loop();
}

#endif