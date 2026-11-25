#include <Arduino.h>

#include "sequence_manager.h"
#include "tick_system/transition_ease_in_out.h"
#include "led_controller.h"
#include "config.h"





namespace SequenceDanger{

    // danger uses a sharp fast blink rather than the slow breathe used
    // by the other states, so it can be told apart by rhythm and not by
    // colour alone (EIA requirement). 2 Hz stays under the 3 flashes per
    // second photosensitivity limit

    const float DANGER_FADE_S = 0.05f;   // near instant on/off edge
    const float DANGER_HALF_PERIOD_S = 0.25f; // 0.25 on + 0.25 off = 2 Hz


    void step_1(void* ctx){
        LEDController::transition_red_led(1, DANGER_FADE_S);
        LEDController::transition_green_led(0, DANGER_FADE_S);
        LEDController::transition_blue_led(0, DANGER_FADE_S);
    }


    void step_2(void* ctx){
        LEDController::transition_red_led(0, DANGER_FADE_S);
        LEDController::transition_green_led(0, DANGER_FADE_S);
        LEDController::transition_blue_led(0, DANGER_FADE_S);
    }






    void init(){

        SequenceManager::flush_steps(); // flush the steps before adding the new ones


        SequenceManager::sequence_steps[0].func = step_1;
        SequenceManager::sequence_steps[0].cooldown = DANGER_HALF_PERIOD_S;


        SequenceManager::sequence_steps[1].func = step_2;
        SequenceManager::sequence_steps[1].cooldown = DANGER_HALF_PERIOD_S;


        Config::broadcast_cooldown_duration_ms = BROADCAST_INTERVAL_DANGER;

    }
}