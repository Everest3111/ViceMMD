#include "menu_hud.hpp"
#include "emote_runtime.hpp"
#include "host.hpp"
#include "vi_natives.hpp"
#include "wheel_hud.hpp"

#include <windows.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>
#include <string>
#include <vector>

namespace vi_menu {

namespace {

constexpr int kKeyDefault = VK_F6;
constexpr float kX = 48.0f, kY = 120.0f, kW = 460.0f, kHead = 62.0f, kTabH = 38.0f, kRowH = 46.0f, kFoot = 92.0f;
constexpr int kMaxRows = 13;
constexpr uint32_t kPanel = 0x11181DEBu, kLine = 0x1A595FFFu, kAccent = 0x12A5AEFFu, kPick = 0x128C94D8u, kText = 0xF2F7F8FFu, kDim = 0x9FB2B6FFu;

enum class Kind { Action, Toggle, Number, Dance };

struct Row {
    Kind kind = Kind::Action;
    std::string label, help;
    bool* flag = nullptr;
    float* real = nullptr;
    int* whole = nullptr;
    float lo = 0, hi = 0, step = 1, scale = 1; // shown = stored * scale
    const char* fmt = "%.0f";
    int dance = -1;
    void (*run)() = nullptr; // an action, or what to do after a change
};

constexpr const char* kTabs[] = {"Dances", "Camera", "Music", "Crowd", "Wheel", "More"};
constexpr int kTabCount = 6;

const KeroseneApiV1* g_api = nullptr;
KeroHud g_hud = 0;
bool g_open = false;
bool g_frees_mouse = false; // F6 is also the launcher's key that lets the mouse go
int g_key = kKeyDefault;
std::string g_wheel_key; // opens the wheel without Kerosene, as written in the settings; Kerosene has its own hotkeys
int g_tab = 0;
int g_pick[kTabCount]{};
int g_top[kTabCount]{};
double g_ignore_key = 0.0;
double g_hold_t = 0.0;
uint32_t g_hold = 0;
double g_save_in = -1.0;
float g_mouse_x = -1.0f, g_mouse_y = -1.0f;
bool g_pad_labels = false;
bool g_ps_pad = false;
int g_ask = -1; // the dance to remove when the button comes again
double g_ask_t = 0.0;
bool g_party = false; // shown by the crowd switch

// The controls behind L1 and R1, which change the tab while the menu is open.
constexpr uint32_t kShoulderControls[] = {0xAC4BD4F1u, 0x9469BE68u, 0xD0842EDFu, 0xF78D7337u, 0xDE794E3Eu, 0xCEE12B50u};
// And behind Square / X, which removes a dance: reload, jump, sprint, dive.
constexpr uint32_t kSquareControls[] = {0xE30CD707u, 0xD9D0E1C0u, 0x8FFC75D6u, 0x06052D11u};

void party_changed() { vi_rt::set_party_mode(g_party); }
void stop_dance() { vi_rt::stop_emote(true); }

std::vector<Row> rows_of(int tab)
{
    auto& s = vi_rt::settings();
    std::vector<Row> r;
    auto toggle = [&](const char* label, const char* help, bool* v, void (*run)() = nullptr) {
        Row x; x.kind = Kind::Toggle; x.label = label; x.help = help; x.flag = v; x.run = run; r.push_back(x);
    };
    auto real = [&](const char* label, const char* help, float* v, float lo, float hi, float step, const char* fmt, float scale = 1.0f, void (*run)() = nullptr) {
        Row x; x.kind = Kind::Number; x.label = label; x.help = help; x.real = v; x.lo = lo; x.hi = hi; x.step = step; x.fmt = fmt; x.scale = scale; x.run = run; r.push_back(x);
    };
    auto whole = [&](const char* label, const char* help, int* v, int lo, int hi, int step, const char* fmt) {
        Row x; x.kind = Kind::Number; x.label = label; x.help = help; x.whole = v; x.lo = float(lo); x.hi = float(hi); x.step = float(step); x.fmt = fmt; r.push_back(x);
    };
    auto action = [&](const char* label, const char* help, void (*run)()) {
        Row x; x.label = label; x.help = help; x.run = run; r.push_back(x);
    };
    switch (tab) {
    case 0: {
        action("Stop dancing", "Ends the dance and lets everyone go.", &stop_dance);
        const auto& cat = vi_rt::catalog();
        for (size_t i = 0; i < cat.size(); ++i) {
            Row x; x.kind = Kind::Dance; x.label = cat[i].label; x.help = "Plays this dance. Left and right skip ten."; x.dance = int(i);
            r.push_back(x);
        }
        break;
    }
    case 1:
        toggle("Dance camera", "Shows the dance through its own camera. Can be switched while dancing.", &s.dance_camera);
        real("Camera height", "Raises or lowers the dance camera.", &s.dance_camera_height, -50, 50, 5, "%+.0f cm", 100.0f);
        toggle("Body and camera in step", "Body and dance camera show the same moment in each frame.", &s.timing_fix);
        whole("Beat effect", "A screen effect pulses with the song's bass. 0 is off; 1 to 3 are three of the game's effects.", &s.screen_fx, 0, 3, 1, "%.0f");
        real("Beat effect strength", "How strong the pulse is.", &s.screen_fx_strength, 10, 100, 10, "%.0f%%", 100.0f);
        break;
    case 2:
        toggle("Music", "The song of the dance.", &s.music_enabled, &vi_rt::apply_music_volume);
        real("Music volume", "How loud the song is.", &s.music_volume, 5, 200, 5, "%.0f%%", 100.0f, &vi_rt::apply_music_volume);
        toggle("Singing mouth", "The mouth moves with the song. For dances sent with a face.", &s.sing, &vi_rt::apply_mouth);
        real("Mouth opens", "How wide the mouth opens.", &s.sing_wide, 20, 150, 10, "%.0f%%", 100.0f, &vi_rt::apply_mouth);
        toggle("Wheel sounds", "The sounds of the wheel and this menu.", &s.wheel_sfx);
        break;
    case 3:
        toggle("People dance along", "People near you do the dance with you.", &g_party, &party_changed);
        toggle("Join by themselves", "People near you join every dance you start.", &s.party_auto);
        whole("How far", "How near people must be to join.", &s.party_radius, 10, 500, 10, "%.0f m");
        whole("How many", "The most people who dance along.", &s.party_max, 5, 500, 5, "%.0f");
        break;
    case 4:
        toggle("Dance wheel", "Off: no wheel, and D-pad left is the game's alone (the radio, for one). Dance from this menu.", &s.wheel_on);
        toggle("D-pad left opens the wheel", "Hold D-pad left to open it.", &s.dpad_left);
        toggle("Quick tap repeats", "A short tap of D-pad left stops or repeats the last dance.", &s.quick_tap_emote);
        toggle("L1 and R1 turn pages", "Off: L2 and R2 turn the pages.", &s.bumpers_page);
        toggle("Slow motion", "Slows the game while the wheel is open.", &s.slow_wheel);
        toggle("Wheel inside shops", "Off: the wheel stays closed anywhere in a shop. On: only while a shop menu is open.", &s.wheel_in_shops);
        toggle("Wheel in vehicles", "The wheel can open in a vehicle.", &s.wheel_in_vehicle);
        toggle("Closed in cutscenes", "The wheel stays closed in cutscenes and scripted scenes.", &s.block_scripted_cam);
        toggle("Classic look", "The older wheel design.", &s.classic_wheel);
        real("Wheel size", "How big the wheel is.", &s.wheel_scale, 70, 140, 5, "%.0f%%", 100.0f);
        break;
    default:
        toggle("Walking stops the dance", "Off: the dance goes on when you touch the stick or WASD.", &s.cancel_on_move);
        toggle("Keep facing", "Turning the view does not turn the dancer.", &s.lock_rotation);
        toggle("Show the dance's name", "A small line at the bottom while dancing.", &s.show_hud);
        action("Bring back removed dances", "Puts every dance you removed in this menu back on the list.", [] { vi_rt::restore_dances(); });
        action("Unstick", "If the body stays in a strange pose: puts everything back.", &vi_rt::reset_unstuck);
        break;
    }
    return r;
}

float shown(const Row& r) { return r.whole ? float(*r.whole) : *r.real * r.scale; }

// ---- ViceMMD.ini -----------------------------------------------------------------------------------

std::wstring ini_path() { return vi_rt::paths().data_dir + L"ViceMMD.ini"; }

std::string key_of(const std::string& label)
{
    std::string k;
    for (char ch : label) {
        if (ch >= 'A' && ch <= 'Z') k += char(ch + 32);
        else if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) k += ch;
        else if (!k.empty() && k.back() != '_') k += '_';
    }
    return k;
}

// A letter, a digit or F1 to F12, else 0.
int key_named(const std::string& s)
{
    if (s.size() == 1 && ((s[0] >= '0' && s[0] <= '9') || (s[0] >= 'A' && s[0] <= 'Z'))) return s[0];
    if (s.size() == 1 && s[0] >= 'a' && s[0] <= 'z') return s[0] - 32;
    if (s.size() < 2 || (s[0] != 'F' && s[0] != 'f')) return 0;
    const int n = std::atoi(s.c_str() + 1);
    return n >= 1 && n <= 12 ? VK_F1 + n - 1 : 0;
}

void save_settings()
{
    g_save_in = -1.0;
    const std::wstring path = ini_path(), temp = path + L".new";
    FILE* f = nullptr;
    if (_wfopen_s(&f, temp.c_str(), L"wb") != 0 || !f) return;
    std::fprintf(f, "# ViceMMD settings, written by its menu. menu_key: F1 to F12.\r\nmenu_key=F%d\r\n"
                    "# wheel_key: held, it opens the wheel. A letter, a digit or F1 to F12. With Kerosene it is set in Kerosene's hotkeys.\r\nwheel_key=%s\r\n",
                 g_key - VK_F1 + 1, g_wheel_key.c_str());
    for (int t = 1; t < kTabCount; ++t)
        for (const Row& r : rows_of(t)) {
            if (r.flag == &g_party) continue; // starts off every time
            if (r.kind == Kind::Toggle) std::fprintf(f, "%s=%d\r\n", key_of(r.label).c_str(), *r.flag ? 1 : 0);
            else if (r.kind == Kind::Number) std::fprintf(f, "%s=%g\r\n", key_of(r.label).c_str(), shown(r));
        }
    const bool ok = std::ferror(f) == 0;
    std::fclose(f);
    if (ok) MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING);
}

// ---- Moving and changing -----------------------------------------------------------------------------

void store(const Row& r, float v)
{
    v = std::clamp(v, r.lo, r.hi);
    if (r.whole) *r.whole = int(std::lround(v));
    else *r.real = v / r.scale;
}

void changed(const Row& r)
{
    if (r.run) r.run();
    if (r.flag != &g_party) g_save_in = 0.8;
    vi_rt::play_ui_sfx("tick");
}

void change(const Row& r, int dir)
{
    if (r.kind == Kind::Toggle) {
        *r.flag = !*r.flag;
        changed(r);
    } else if (r.kind == Kind::Number) {
        const float now = shown(r), next = std::clamp(std::round(now / r.step + float(dir)) * r.step, r.lo, r.hi);
        if (next == now) return;
        store(r, next);
        changed(r);
    }
}

void choose(const Row& r)
{
    if (r.kind == Kind::Toggle) change(r, 1);
    else if (r.kind == Kind::Dance) { vi_rt::play_ui_sfx("select"); vi_rt::play_emote(r.dance); }
    else if (r.kind == Kind::Action && r.run) { vi_rt::play_ui_sfx("select"); r.run(); }
}

// The first press asks, the second within 3 seconds removes.
void ask_remove(const Row& r)
{
    if (r.kind != Kind::Dance) return;
    if (g_ask == r.dance) {
        g_ask = -1;
        vi_rt::play_ui_sfx("select");
        vi_rt::remove_dance(r.dance);
        return;
    }
    g_ask = r.dance;
    g_ask_t = 3.0;
    vi_rt::play_ui_sfx("tick");
}

void move_to(int row, int count)
{
    int& pick = g_pick[g_tab];
    int& top = g_top[g_tab];
    pick = std::clamp(row, 0, std::max(0, count - 1));
    top = std::clamp(top, std::max(0, pick - kMaxRows + 1), pick);
    top = std::clamp(top, 0, std::max(0, count - kMaxRows));
}

void turn_tab(int dir)
{
    g_tab = (g_tab + dir + kTabCount) % kTabCount;
    vi_rt::play_ui_sfx("page");
}

void set_open(bool on, bool by_key)
{
    if (on == g_open) return;
    g_open = on;
    g_hold = 0;
    g_ask = -1;
    g_mouse_x = -1.0f;
    vi_rt::play_ui_sfx(on ? "open" : "close");
    if (g_hud) g_api->hud_set_visible(g_api->context, g_hud, on ? 1 : 0);
    if (on) {
        g_party = vi_rt::is_party_on();
        g_frees_mouse = g_key == VK_F6;
        const int idx = vi_rt::current_emote_idx();
        if (g_tab == 0 && idx >= 0) move_to(idx + 1, int(vi_rt::catalog().size()) + 1);
        return;
    }
    g_ignore_key = 0.5;
    // Some setups let the mouse go on F6 and take it back on the next F6. Closed another way: send that second F6.
    if (g_frees_mouse && !by_key) {
        const HWND w = GetForegroundWindow();
        DWORD pid = 0;
        if (w) GetWindowThreadProcessId(w, &pid);
        if (pid == GetCurrentProcessId()) {
            PostMessageW(w, WM_KEYDOWN, VK_F6, 0x00400001);
            PostMessageW(w, WM_KEYUP, VK_F6, static_cast<LPARAM>(0xC0400001u));
        }
    }
    if (g_save_in >= 0.0) save_settings();
}

// ---- Drawing -------------------------------------------------------------------------------------------

float panel_height(int count) { return kHead + kTabH + float(std::clamp(count, 1, kMaxRows)) * kRowH + kFoot; }

void text(float x, float y, const char* s, float size, uint32_t color, uint32_t flags, float max_width = 0.0f, uint32_t lines = 0, KeroFont font = KEROSENE_FONT_DEFAULT)
{
    KeroTextStyleV1 t = KEROSENE_TEXT_STYLE(size, color);
    t.font = font;
    t.flags = flags;
    t.max_width = max_width;
    t.max_lines = lines;
    g_api->draw_text_ex(g_api->context, x, y, s, &t);
}

void box(float x, float y, float w, float h, uint32_t fill, float radius)
{
    KeroBoxStyleV1 b = {sizeof(b)};
    b.fill = fill;
    b.radius = radius;
    g_api->draw_box(g_api->context, x, y, w, h, &b);
}

void KEROSENE_CALL on_draw(void*, const KeroHudFrameV1* f)
{
    if (!g_api || !f || !g_open) return;
    void* c = g_api->context;
    const auto rows = rows_of(g_tab);
    const int count = int(rows.size()), pick = std::clamp(g_pick[g_tab], 0, std::max(0, count - 1)), top = g_top[g_tab];
    const float h = panel_height(count);

    KeroBoxStyleV1 panel = {sizeof(panel)};
    panel.fill = kPanel;
    panel.radius = 14.0f;
    panel.border = kLine;
    panel.border_width = 1.5f;
    panel.shadow = 0x00000080u;
    panel.shadow_size = 18.0f;
    g_api->draw_box(c, kX, kY, kW, h, &panel);

    text(kX + 22, kY + 33, "ViceMMD", 30, kText, KEROSENE_TEXT_LEFT | KEROSENE_TEXT_MIDDLE);
    const int now = vi_rt::current_emote_idx();
    const auto& cat = vi_rt::catalog();
    char buf[160];
    if (now >= 0 && now < int(cat.size())) std::snprintf(buf, sizeof(buf), "%s", cat[size_t(now)].label.c_str());
    else std::snprintf(buf, sizeof(buf), cat.size() == 1 ? "%zu dance" : "%zu dances", cat.size());
    text(kX + kW - 22, kY + 33, buf, 18, now >= 0 ? kAccent : kDim, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE | KEROSENE_TEXT_ELLIPSIS, 240);

    const float tab_w = (kW - 24.0f) / kTabCount;
    for (int t = 0; t < kTabCount; ++t) {
        const float x = kX + 12.0f + tab_w * float(t);
        if (t == g_tab) box(x + 2, kY + kHead, tab_w - 4, kTabH - 8, kPick, 8);
        text(x + tab_w * 0.5f, kY + kHead + (kTabH - 8) * 0.5f, kTabs[t], 17, t == g_tab ? kText : kDim, KEROSENE_TEXT_CENTER | KEROSENE_TEXT_MIDDLE);
    }

    const float y0 = kY + kHead + kTabH;
    const int last = std::min(count, top + kMaxRows);
    for (int i = top; i < last; ++i) {
        const Row& r = rows[size_t(i)];
        const float y = y0 + float(i - top) * kRowH, mid = y + kRowH * 0.5f;
        const bool sel = i == pick, playing = r.kind == Kind::Dance && r.dance == now;
        if (sel) box(kX + 10, y + 2, kW - 20, kRowH - 4, kPick, 9);
        float x = kX + 24;
        if (r.kind == Kind::Dance) {
            if (const KeroTexture tex = vi_wheel::icon_texture(r.dance)) g_api->draw_image(c, tex, x - 6, y + 3, kRowH - 6, kRowH - 6, 1.0f);
            x += kRowH - 4;
        }
        text(x, mid, r.label.c_str(), 21, playing && !sel ? kAccent : kText, KEROSENE_TEXT_LEFT | KEROSENE_TEXT_MIDDLE | KEROSENE_TEXT_ELLIPSIS, kW - (x - kX) - (r.kind == Kind::Action ? 24.0f : 130.0f));
        const float right = kX + kW - 24;
        if (r.kind == Kind::Toggle) {
            box(right - 46, mid - 12, 46, 24, *r.flag ? kAccent : 0x3A474CFFu, 12);
            g_api->draw_circle(c, *r.flag ? right - 12 : right - 34, mid, 9, 0, kText);
        } else if (r.kind == Kind::Number) {
            std::snprintf(buf, sizeof(buf), r.fmt, double(shown(r)));
            text(right - (sel ? 18.0f : 0.0f), mid, buf, 20, kText, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE);
            if (sel) {
                text(right, mid, ">", 20, shown(r) < r.hi ? kText : 0xFFFFFF40u, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE);
                text(right - 112, mid, "<", 20, shown(r) > r.lo ? kText : 0xFFFFFF40u, KEROSENE_TEXT_LEFT | KEROSENE_TEXT_MIDDLE);
            }
        } else if (r.kind == Kind::Dance && r.dance == g_ask) {
            text(right, mid, "again: remove", 16, 0xFFB14AFFu, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE);
        } else if (r.kind == Kind::Dance && !playing && !cat[size_t(r.dance)].group.empty()) {
            std::snprintf(buf, sizeof(buf), "%zu dancers", cat[size_t(r.dance)].group.size() + 1);
            text(right, mid, buf, 16, sel ? kText : kDim, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE);
        } else if (playing) {
            text(right, mid, "playing", 16, sel ? kText : kAccent, KEROSENE_TEXT_RIGHT | KEROSENE_TEXT_MIDDLE);
        }
    }
    if (count > kMaxRows) {
        const float track = float(kMaxRows) * kRowH - 8, size = std::max(24.0f, track * float(kMaxRows) / float(count));
        box(kX + kW - 7, y0 + 4 + (track - size) * float(top) / float(count - kMaxRows), 3, size, kAccent, 1.5f);
    }

    const float fy = kY + h - kFoot;
    g_api->draw_rect(c, kX + 16, fy + 4, kW - 32, 1.0f, kLine);
    if (count > 0) text(kX + 22, fy + 12, rows[size_t(pick)].help.c_str(), 16, kDim, KEROSENE_TEXT_LEFT | KEROSENE_TEXT_TOP | KEROSENE_TEXT_WRAP, kW - 44, 2);
    std::snprintf(buf, sizeof(buf), !g_pad_labels ? (g_tab == 0 ? "Enter  play      Delete  remove      Q E  tabs      F%d  close" : "Arrows  move      Enter  choose      Q E  tabs      F%d  close")
                                    : g_ps_pad ? (g_tab == 0 ? "Cross  play      Square  remove      L1 R1  tabs      Circle  close" : "D-pad  move      Cross  choose      L1 R1  tabs      Circle  close")
                                               : (g_tab == 0 ? "A  play      X  remove      LB RB  tabs      B  close" : "D-pad  move      A  choose      LB RB  tabs      B  close"), g_key - VK_F1 + 1);
    text(kX + kW * 0.5f, fy + kFoot - 17, buf, 14, kDim, KEROSENE_TEXT_CENTER | KEROSENE_TEXT_MIDDLE);
}

// ---- Input ---------------------------------------------------------------------------------------------

// The row under the pointer, -1 none; tab gets the tab under it.
int row_at(float x, float y, int count, int* tab)
{
    *tab = -1;
    if (x < kX || x > kX + kW) return -1;
    if (y >= kY + kHead && y < kY + kHead + kTabH) {
        *tab = std::clamp(int((x - kX - 12.0f) / ((kW - 24.0f) / kTabCount)), 0, kTabCount - 1);
        return -1;
    }
    const float r = (y - kY - kHead - kTabH) / kRowH;
    if (r < 0 || r >= float(std::min(count, kMaxRows))) return -1;
    return g_top[g_tab] + int(r);
}

void handle_mouse()
{
    KeroMouseStateV1 m = {sizeof(m)};
    if (g_api->mouse_state(g_api->context, &m) != KEROSENE_OK || !m.inside) return;
    HWND w = GetForegroundWindow();
    RECT rc{};
    if (!w || !GetClientRect(w, &rc) || rc.bottom <= 0) return;
    const float x = m.x * 1080.0f * float(rc.right) / float(rc.bottom), y = m.y * 1080.0f;
    const auto rows = rows_of(g_tab);
    const int count = int(rows.size());
    if (x < kX || x > kX + kW || y < kY || y > kY + panel_height(count)) { g_mouse_x = x; g_mouse_y = y; return; }
    g_api->input_capture(g_api->context, KEROSENE_CAPTURE_MOUSE);
    int tab = -1;
    const int row = row_at(x, y, count, &tab);
    const bool moved = g_mouse_x >= 0.0f && (std::fabs(x - g_mouse_x) > 1.0f || std::fabs(y - g_mouse_y) > 1.0f);
    g_mouse_x = x;
    g_mouse_y = y;
    if (moved && row >= 0) g_pick[g_tab] = row;
    if (std::fabs(m.wheel) > 0.1f && count > kMaxRows) {
        g_top[g_tab] = std::clamp(g_top[g_tab] + (m.wheel < 0 ? 3 : -3), 0, count - kMaxRows);
        g_pick[g_tab] = std::clamp(g_pick[g_tab], g_top[g_tab], g_top[g_tab] + kMaxRows - 1);
    }
    if ((m.pressed & KEROSENE_MOUSE_RIGHT) && row >= 0) { g_pick[g_tab] = row; ask_remove(rows[size_t(row)]); return; }
    if (!(m.pressed & KEROSENE_MOUSE_LEFT)) return;
    if (tab >= 0 && tab != g_tab) { turn_tab(tab - g_tab); return; }
    if (row < 0) return;
    g_pick[g_tab] = row;
    const Row& r = rows[size_t(row)];
    if (r.kind == Kind::Number) change(r, x < kX + kW - 80 ? -1 : 1);
    else choose(r);
}

} // namespace

bool is_open() { return g_open; }

void load_settings()
{
    FILE* f = nullptr;
    if (_wfopen_s(&f, ini_path().c_str(), L"rb") != 0 || !f) return;
    std::map<std::string, std::string> kept;
    char line[256];
    while (std::fgets(line, sizeof(line), f)) {
        std::string s = line;
        while (!s.empty() && (s.back() == '\n' || s.back() == '\r' || s.back() == ' ')) s.pop_back();
        const size_t eq = s.find('=');
        if (s.empty() || s[0] == '#' || eq == std::string::npos) continue;
        kept[s.substr(0, eq)] = s.substr(eq + 1);
    }
    std::fclose(f);
    if (const auto k = kept.find("menu_key"); k != kept.end() && k->second.size() > 1 && (k->second[0] == 'F' || k->second[0] == 'f')) {
        const int n = std::atoi(k->second.c_str() + 1);
        if (n >= 1 && n <= 12) g_key = VK_F1 + n - 1;
    }
    if (const auto k = kept.find("wheel_key"); k != kept.end()) {
        const int vk = key_named(k->second);
        g_wheel_key = vk && vk != g_key ? k->second : "";
        vi_host::bind_wheel_key(g_wheel_key.empty() ? 0 : vk);
    }
    for (int t = 1; t < kTabCount; ++t)
        for (const Row& r : rows_of(t)) {
            const auto v = kept.find(key_of(r.label));
            if (v == kept.end() || r.flag == &g_party) continue;
            if (r.kind == Kind::Toggle) *r.flag = std::atoi(v->second.c_str()) != 0;
            else if (r.kind == Kind::Number) {
                char* end = nullptr;
                const float x = std::strtof(v->second.c_str(), &end);
                if (end != v->second.c_str() && std::isfinite(x)) store(r, x);
            }
        }
}

bool init(const KeroseneApiV1* api)
{
    g_api = api;
    g_open = false;
    if (!KEROSENE_API_HAS(api, hud_create) || !KEROSENE_API_HAS(api, input_capture)) return false;
    KeroHudDescV1 d = {sizeof(d)};
    d.id = "menu";
    d.name = "ViceMMD Menu";
    d.description = "ViceMMD's own menu.";
    d.width = 1920.0f;
    d.height = 1080.0f;
    d.flags = KEROSENE_HUD_FULLSCREEN | KEROSENE_HUD_HIDE_IN_MENU;
    d.draw = &on_draw;
    g_hud = api->hud_create(api->context, &d);
    if (g_hud) api->hud_set_visible(api->context, g_hud, 0);
    return g_hud != 0;
}

void shutdown()
{
    if (g_save_in >= 0.0) save_settings();
    if (g_api && g_hud) g_api->hud_remove(g_api->context, g_hud);
    g_hud = 0;
    g_open = false;
    g_api = nullptr;
}

void tick(double dt)
{
    if (!g_api || !g_hud) return;
    void* c = g_api->context;
    if (g_save_in >= 0.0 && (g_save_in -= dt) < 0.0) save_settings();
    if (g_ignore_key > 0.0) g_ignore_key -= dt;

    const bool blocked = (g_api->get_state(c) & KEROSENE_STATE_MENU_OPEN) != 0 || vi_wheel::is_open() || vi_rt::is_in_pause_grace();
    const bool key = g_ignore_key <= 0.0 && (g_api->key_state(c, uint32_t(g_key)) & KEROSENE_INPUT_PRESSED) != 0;
    if (blocked) { set_open(false, false); return; }
    if (key) { set_open(!g_open, true); return; }
    if (!g_open) return;

    auto hit = [&](int vk) { return (g_api->key_state(c, uint32_t(vk)) & (KEROSENE_INPUT_PRESSED | KEROSENE_INPUT_REPEATED)) != 0; };
    auto down = [&](int vk) { return (g_api->key_state(c, uint32_t(vk)) & KEROSENE_INPUT_PRESSED) != 0; };
    for (int vk : {VK_UP, VK_DOWN, VK_LEFT, VK_RIGHT, VK_RETURN, VK_BACK, VK_DELETE, int('Q'), int('E')}) g_api->block_key(c, uint32_t(vk));

    KeroPadStateV1 p = {sizeof(p)};
    uint32_t press = 0;
    if (g_api->pad_state(c, &p) == KEROSENE_OK && p.connected) {
        g_api->input_capture(c, KEROSENE_CAPTURE_PAD_NAV);
        for (uint32_t ctrl : kShoulderControls) vi_nat::disable_control(ctrl);
        if (g_tab == 0)
            for (uint32_t ctrl : kSquareControls) vi_nat::disable_control(ctrl);
        g_pad_labels = p.in_use != 0;
        g_ps_pad = p.kind == KEROSENE_PAD_KIND_PLAYSTATION;
        press = p.pressed;
        constexpr uint32_t kDirs = KEROSENE_PAD_UP | KEROSENE_PAD_DOWN | KEROSENE_PAD_LEFT | KEROSENE_PAD_RIGHT;
        const uint32_t held = p.buttons & kDirs;
        if (held != g_hold || !held) { g_hold = held; g_hold_t = 0.40; }
        else if ((g_hold_t -= dt) <= 0.0) { g_hold_t = 0.07; press |= held; }
    } else {
        g_pad_labels = false;
    }

    if (down(VK_BACK) || (press & KEROSENE_PAD_B)) { set_open(false, false); return; }
    if (down('Q') || (press & KEROSENE_PAD_LB)) turn_tab(-1);
    if (down('E') || (press & KEROSENE_PAD_RB)) turn_tab(1);

    if (!vi_rt::is_party_on()) g_party = false;
    const auto rows = rows_of(g_tab);
    const int count = int(rows.size());
    move_to(g_pick[g_tab], count);
    const int up = (hit(VK_DOWN) || (press & KEROSENE_PAD_DOWN) ? 1 : 0) - (hit(VK_UP) || (press & KEROSENE_PAD_UP) ? 1 : 0);
    if (up != 0) {
        int next = g_pick[g_tab] + up;
        if (next < 0) next = count - 1;
        else if (next >= count) next = 0;
        move_to(next, count);
        vi_rt::play_ui_sfx("tick");
    }
    const Row& r = rows[size_t(g_pick[g_tab])];
    const int side = (hit(VK_RIGHT) || (press & KEROSENE_PAD_RIGHT) ? 1 : 0) - (hit(VK_LEFT) || (press & KEROSENE_PAD_LEFT) ? 1 : 0);
    if (side != 0) {
        if (g_tab == 0) move_to(g_pick[0] + side * 10, count);
        else change(r, side);
    }
    if (g_ask >= 0 && ((g_ask_t -= dt) <= 0.0 || g_tab != 0 || rows[size_t(g_pick[g_tab])].dance != g_ask)) g_ask = -1;
    if (down(VK_RETURN) || (press & KEROSENE_PAD_A)) choose(r);
    else if (down(VK_DELETE) || (press & KEROSENE_PAD_X)) ask_remove(r);
    handle_mouse();
}

} // namespace vi_menu
