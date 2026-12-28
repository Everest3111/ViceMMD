// ViceMMD's own menu (F6): the dances, the dance camera, music, crowd and wheel settings. Every change works at once and is kept
// in ViceMMD.ini in the addon's folder.
#pragma once

#include "../third_party/kerosene_addon.h"

namespace vi_menu {

void load_settings(); // after vi_rt::init, before the first tick
bool init(const KeroseneApiV1* api);
void shutdown();
void tick(double dt);
bool is_open();

} // namespace vi_menu
