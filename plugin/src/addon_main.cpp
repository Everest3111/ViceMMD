// ViceMMD.asi - your own MMD dances with their music and cameras. A fork of VI Emotes 2.0.1 by skicarver522 (MIT), a Kerosene addon
// (Addon API 1.3, GTA VI 1.0.2.1).
//
// Exports kerosene_addon_manifest, kerosene_addon_info, kerosene_addon_init, kerosene_addon_shutdown.
// Needs ViceHook (no VISE required). With Kerosene it is one of its addons; without, it runs by itself (host.cpp).
// Safely detects if VISE's vi-emotes-pose.asi is already loaded in the same process to prevent double-hooking.

#include "../third_party/kerosene_addon.h"
#include "../third_party/vicehook/main.h"
#include "emote_runtime.hpp"
#include "host.hpp"
#include "menu_hud.hpp"
#include "pose_engine.hpp"
#include "wheel_hud.hpp"

#include <windows.h>

#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#define VI_ADDON_ID      "local.vicemmd"
#define VI_ADDON_NAME    "ViceMMD"
#define VI_ADDON_VERSION "0.5.0-rc1"

KEROSENE_ADDON_MANIFEST(VI_ADDON_ID, VI_ADDON_NAME, VI_ADDON_VERSION, 3);
KEROSENE_ADDON_REQUIRES("kerosene >= 0.13.5");

namespace {

const KeroseneApiV1* g_api = nullptr;
bool g_yielded_to_vise = false;
KeroHotkey g_hk_wheel = 0;
KeroHotkey g_hk_stop = 0;
KeroHotkey g_hk_party = 0;
int32_t g_sub_effects = 0;
int32_t g_sub_died = 0;

// ViceMMD: ViceHook's reload (Insert) unloads the plugins without Kerosene calling kerosene_addon_shutdown, so our hooks
// stayed in the game and the next copy refused to start ("prologue mismatch"). ViceHook runs this just before it unloads us.
// This copy stays mapped (pose_engine.cpp pins it), so from then on it tells Kerosene it is no addon: the new copy is the one.
bool g_retired = false;
bool g_alone = false; // running without Kerosene
void on_plugin_unload();
void watch_plugin_unload()
{
    static bool done = false;
    if (done) return;
    using RegisterFn = void (*)(HMODULE, void (*)());
    HMODULE vh = GetModuleHandleW(L"ViceHook.dll");
    auto reg = vh ? reinterpret_cast<RegisterFn>(GetProcAddress(vh, "unloadHandlerRegister")) : nullptr;
    HMODULE self = nullptr;
    if (!reg || !GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                                    reinterpret_cast<LPCWSTR>(&on_plugin_unload), &self))
        return;
    reg(self, &on_plugin_unload);
    done = true;
}

void pose_log_bridge(int level, const char* msg)
{
    if (!g_api || !g_api->log || !msg) return;
    g_api->log(g_api->context, level, msg);
}

std::wstring utf8_to_wide(const char* s)
{
    if (!s || !*s) return {};
    const int n = MultiByteToWideChar(CP_UTF8, 0, s, -1, nullptr, 0);
    if (n <= 1) return {};
    std::wstring w(static_cast<size_t>(n - 1), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s, -1, w.data(), n - 1);
    return w;
}

bool dir_exists_w(const std::wstring& p)
{
    const DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY);
}

vi_rt::AssetPaths resolve_asset_paths(const KeroseneApiV1* api)
{
    // The same folder with and without Kerosene (host.cpp).
    std::wstring dir = vi_host::data_dir(vi_host::mods_dir());
    if (!dir_exists_w(dir)) { // a folder we may not write in: Kerosene's own answer
        char kept[MAX_PATH * 2]{};
        if (KEROSENE_API_HAS(api, get_data_dir) && api->get_data_dir(api->context, kept, sizeof(kept)) == KEROSENE_OK) dir = utf8_to_wide(kept);
    }
    vi_rt::AssetPaths ap{};
    ap.data_dir = ap.asset_root = dir;
    ap.poses_dir = dir + L"poses\\";
    ap.rdr_dir = dir + L"rdr\\";
    ap.ui_dir = dir + L"ui\\";
    ap.ini_path = dir + L"vi-emotes-pose.ini";
    return ap;
}

// ---- Kerosene callbacks -------------------------------------------------------------------------

void KEROSENE_CALL on_tick(void*, double dt)
{
    if (g_yielded_to_vise) return;
    vi_menu::tick(dt);
    vi_wheel::tick(dt);
    vi_rt::tick(dt, vi_wheel::is_open());
}

void KEROSENE_CALL on_effects_off(void*, const KeroEventV1*)
{
    if (g_yielded_to_vise) return;
    vi_rt::set_party_mode(false);
    vi_rt::stop_emote(true);
}

void KEROSENE_CALL on_player_died(void*, const KeroEventV1*)
{
    if (g_yielded_to_vise) return;
    vi_rt::stop_emote(false);
}

void KEROSENE_CALL on_hk_wheel(void*, KeroHotkey, uint32_t ev)
{
    if (g_yielded_to_vise) return;
    if (ev == KEROSENE_HOTKEY_DOWN) vi_wheel::set_hotkey_open(true);
    else if (ev == KEROSENE_HOTKEY_UP) vi_wheel::set_hotkey_open(false);
}

void KEROSENE_CALL on_hk_stop(void*, KeroHotkey, uint32_t ev)
{
    if (!g_yielded_to_vise && ev == KEROSENE_HOTKEY_DOWN) vi_rt::stop_emote(true);
}

void KEROSENE_CALL on_hk_party(void*, KeroHotkey, uint32_t ev)
{
    if (!g_yielded_to_vise && ev == KEROSENE_HOTKEY_DOWN) vi_rt::toggle_party_mode();
}

} // namespace

extern "C" {

KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_info(KeroseneAddonInfoV1* out)
{
    if (!out) return KEROSENE_BAD_ARG;
    if (g_retired) return KEROSENE_ERROR; // ViceMMD: the copy from before a reload
    out->abi_major = KEROSENE_ADDON_ABI_MAJOR;
    out->abi_minor = 3u;
    out->flags = 0;
    std::snprintf(out->id, sizeof(out->id), "%s", VI_ADDON_ID);
    std::snprintf(out->name, sizeof(out->name), "%s", VI_ADDON_NAME);
    std::snprintf(out->version, sizeof(out->version), "%s", VI_ADDON_VERSION);
    return KEROSENE_OK;
}

KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_init(const KeroseneApiV1* api)
{
    if (g_api) return KEROSENE_ERROR; // it runs already
    if (!api || api->abi_major != KEROSENE_ADDON_ABI_MAJOR || api->abi_minor < 3u)
        return KEROSENE_UNSUPPORTED_ABI;
    g_api = api;
    g_yielded_to_vise = false;

    // Coexistence guard: if VISE's vi-emotes-pose.asi is already loaded in the same process,
    // yield cleanly instead of installing duplicate RVA hooks. ViceMMD: the original VIEmotes.asi too.
    if (GetModuleHandleW(L"vi-emotes-pose.asi") != nullptr || GetModuleHandleW(L"VIEmotes.asi") != nullptr) {
        g_yielded_to_vise = true;
        api->log(api->context, KEROSENE_LOG_INFO,
                 "ViceMMD stays off: VI Emotes is loaded too, and both change the same parts of the game.");
        return KEROSENE_OK;
    }

    watch_plugin_unload(); // changed in ViceMMD
    const auto ap = resolve_asset_paths(api);
    const uintptr_t game_base = reinterpret_cast<uintptr_t>(getGameBase());
    const std::vector<std::wstring> pose_dirs = {ap.poses_dir, ap.asset_root + L"fortnite\\poses\\"};
    if (!vi_pose::init(game_base, pose_dirs, ap.ini_path, &pose_log_bridge)) {
        api->log(api->context, KEROSENE_LOG_ERROR, "ViceMMD: failed to initialize pose engine on this game build.");
        g_api = nullptr;
        return KEROSENE_ERROR;
    }

    vi_rt::init(api, ap);
    vi_menu::load_settings();
    vi_rt::apply_mouth();
    vi_wheel::init(api);
    if (!vi_menu::init(api)) api->log(api->context, KEROSENE_LOG_WARNING, "ViceMMD: the menu could not be made");

    // Register rebindable Kerosene hotkeys (D-Pad Left hold is handled directly by wheel_hud via pad_state)
    if (KEROSENE_API_HAS(api, register_hotkey)) {
        KeroHotkeyDescV1 dw = {sizeof(dw)};
        dw.id = "open_wheel";
        dw.name = "Dance Wheel (Hold)";
        dw.description = "Hold to open the dance wheel (or hold D-Pad Left on a controller).";
        dw.key = 'B';
        dw.flags = KEROSENE_HOTKEY_RELEASE | KEROSENE_HOTKEY_KEEP_FROM_GAME;
#ifndef LOCAL_KEYBOARD_KEYS
        dw.flags |= KEROSENE_HOTKEY_OFF_BY_DEFAULT; // ViceMMD: no key by default
#endif
        dw.callback = &on_hk_wheel;
        g_hk_wheel = api->register_hotkey(api->context, &dw);

        KeroHotkeyDescV1 ds = {sizeof(ds)};
        ds.id = "stop_emote";
        ds.name = "Stop Dancing";
        ds.description = "Ends the dance.";
        ds.key = 'X';
        ds.mods = KEROSENE_MOD_CTRL;
        ds.flags = KEROSENE_HOTKEY_OFF_BY_DEFAULT;
        ds.callback = &on_hk_stop;
        g_hk_stop = api->register_hotkey(api->context, &ds);

        KeroHotkeyDescV1 dp = {sizeof(dp)};
        dp.id = "party_mode";
        dp.name = "People Dance Along";
        dp.description = "People near you do the dance with you.";
        dp.key = 'P';
        dp.flags = KEROSENE_HOTKEY_OFF_BY_DEFAULT;
        dp.callback = &on_hk_party;
        g_hk_party = api->register_hotkey(api->context, &dp);
    }

    api->register_tick(api->context, &on_tick, nullptr);
    if (KEROSENE_API_HAS(api, subscribe)) {
        g_sub_effects = api->subscribe(api->context, KEROSENE_EVENT_EFFECTS_OFF, &on_effects_off, nullptr);
        g_sub_died = api->subscribe(api->context, KEROSENE_EVENT_PLAYER_DIED, &on_player_died, nullptr);
    }
    api->log(api->context, KEROSENE_LOG_INFO, "ViceMMD " VI_ADDON_VERSION " ready");
    return KEROSENE_OK;
}

KEROSENE_EXPORT void KEROSENE_CALL kerosene_addon_shutdown(void)
{
    if (g_api && !g_yielded_to_vise) {
        if (g_sub_effects) { g_api->unsubscribe(g_api->context, g_sub_effects); g_sub_effects = 0; }
        if (g_sub_died) { g_api->unsubscribe(g_api->context, g_sub_died); g_sub_died = 0; }
        g_api->register_tick(g_api->context, nullptr, nullptr);
        vi_menu::shutdown();
        vi_wheel::shutdown();
        vi_rt::shutdown();
        vi_pose::shutdown();
    }
    g_hk_wheel = g_hk_stop = g_hk_party = 0;
    g_yielded_to_vise = false;
    g_api = nullptr;
    if (g_alone) vi_host::stop();
    g_alone = false;
}

} // extern "C"

namespace {
void on_plugin_unload()
{
    g_retired = true;
    vi_pose::begin_unload();
    kerosene_addon_shutdown();
}

// ---- Without Kerosene -------------------------------------------------------------------------------------------

// ViceHook runs this as our script. All plugins are loaded by then, so whether Kerosene is there is settled: if it is, it
// starts us itself, and the player's switch for the addon counts.
void script_main()
{
    scriptWait(500);
    if (GetModuleHandleW(L"Kerosene.asi")) {
        for (int i = 0; i < 60 && !g_api; ++i) scriptWait(1000);
        if (!g_api) logLine("ViceMMD: Kerosene is here but did not start ViceMMD. Look under Addons in its menu; it needs Kerosene 0.13.5 or newer.");
        for (;;) scriptWait(10000);
    }
    const KeroseneApiV1* api = vi_host::api();
    if (!api) logLine("ViceMMD: this ViceHook is too old, it needs 0.12.0 or newer.");
    else {
        g_alone = true;
        logLine("ViceMMD: no Kerosene, running on ViceHook alone");
        if (kerosene_addon_init(api) != KEROSENE_OK) { // it has said why
            vi_host::stop();
            g_alone = false;
        }
    }
    for (;;) {
        scriptWait(g_alone ? 0 : 10000);
        if (!g_alone) continue;
        vi_host::frame_begin();
        vi_host::frame_tick();
    }
}
} // namespace

BOOL WINAPI DllMain(HINSTANCE module, DWORD why, LPVOID)
{
    if (why == DLL_PROCESS_ATTACH) scriptRegister(module, &script_main);
    else if (why == DLL_PROCESS_DETACH) scriptUnregister(module);
    return TRUE;
}
