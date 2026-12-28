// Fortnite & Classic RDR2 radial Emote Wheel rendered through Kerosene Addon API 1.3 HUD widgets,
// with lazy/LRU texture cache and full controller/keyboard/mouse input handling.
#pragma once

#include "../third_party/kerosene_addon.h"

namespace vi_wheel {

bool init(const KeroseneApiV1* api);
void shutdown();

bool is_open();
void dances_changed(); // ViceMMD: the list was read again
KeroTexture icon_texture(int emote_idx); // ViceMMD: for our menu
void set_hotkey_open(bool down); // called by Kerosene hotkey callback (e.g. B key)
void tick(double dt);

// Live movement inputs (W / A / S / D / Space + Left Stick) for emote cancel & traversal walk
void get_move_input(bool& out_fwd, bool& out_other);
int kerosene_freecam(); // ViceMMD: 0 off, 1 flying, 2 walking your character (only with a Kerosene that tells; else always 0)

} // namespace vi_wheel
