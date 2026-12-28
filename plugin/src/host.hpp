// Runs ViceMMD on ViceHook alone. The rest of the mod talks to Kerosene's addon API; without Kerosene this gives it a table
// of the same shape, made from ViceHook's own drawing, keys, pad and mouse. Kerosene is used instead when it is there.
#pragma once

#include "../third_party/kerosene_addon.h"

#include <string>

namespace vi_host {

// The folder with ViceHook.dll and the plugins, ending in a backslash.
std::wstring mods_dir();
// Where the dances and settings are: mods\ViceMMD, or Kerosene\addons\local.vicemmd when that one is in use.
std::wstring data_dir(const std::wstring& mods);

const KeroseneApiV1* api(); // nullptr when this ViceHook is too old (0.12.0 is needed)
void frame_begin();         // reads the input of this frame
double frame_tick();        // runs the tick and draws; returns the seconds since the last one
void stop();                // before the plugin goes: no more keys or events
bool running();             // true once api() was used
void bind_wheel_key(int vk); // the key that opens the wheel, 0 for none

} // namespace vi_host
