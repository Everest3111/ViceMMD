// See host.hpp. The rounded boxes and the way text is laid out follow Kerosene's src/hud.cpp (MIT, ACDevkit and the Kerosene
// contributors), so the wheel and the menu look the same with and without it.
#include "host.hpp"
#include "../third_party/vicehook/main.h"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <map>
#include <tuple>
#include <vector>

namespace vi_host {
namespace {

// ---- ViceHook ------------------------------------------------------------------------------------------

struct Vh {
    decltype(&::drawTextFont) text = nullptr;
    decltype(&::drawPoly) poly = nullptr;
    decltype(&::drawImageAdd) glow = nullptr;
    decltype(&::releaseTexture) release = nullptr;
    decltype(&::getTextWidth) width = nullptr;
    decltype(&::getTextWidthFont) width_font = nullptr; // newer than 0.14.2
    decltype(&::getMouseState) mouse = nullptr;
    decltype(&::getPadState) pad = nullptr;
    decltype(&::getPadKind) pad_kind = nullptr;
    decltype(&::blockGameKey) block_key = nullptr;
    decltype(&::eventSubscribe) subscribe = nullptr;
    decltype(&::eventUnsubscribe) unsubscribe = nullptr;
} g_vh;

bool find_calls()
{
    HMODULE m = GetModuleHandleW(L"ViceHook.dll");
    if (!m) return false;
    auto get = [m](const char* name, auto& out) { out = reinterpret_cast<std::remove_reference_t<decltype(out)>>(reinterpret_cast<void*>(GetProcAddress(m, name))); };
    get("drawTextFont", g_vh.text);
    get("drawPoly", g_vh.poly);
    get("drawImageAdd", g_vh.glow);
    get("releaseTexture", g_vh.release);
    get("getTextWidth", g_vh.width);
    get("getTextWidthFont", g_vh.width_font);
    get("getMouseState", g_vh.mouse);
    get("getPadState", g_vh.pad);
    get("getPadKind", g_vh.pad_kind);
    get("blockGameKey", g_vh.block_key);
    get("eventSubscribe", g_vh.subscribe);
    get("eventUnsubscribe", g_vh.unsubscribe);
    return g_vh.text && g_vh.poly && g_vh.glow && g_vh.release && g_vh.width && g_vh.mouse && g_vh.pad && g_vh.pad_kind && g_vh.block_key && g_vh.subscribe && g_vh.unsubscribe;
}

HMODULE self()
{
    HMODULE m = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, reinterpret_cast<LPCWSTR>(&self), &m);
    return m;
}

double now_seconds()
{
    static const double per = [] { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return 1.0 / double(f.QuadPart); }();
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return double(t.QuadPart) * per;
}

// ---- The window --------------------------------------------------------------------------------------------

float g_win_w = 1920.0f, g_win_h = 1080.0f, g_k = 1.0f; // g_k: pixels in one unit, 1080 units are the window's height
HWND g_window = nullptr;

void look_at_window()
{
    const HWND front = GetForegroundWindow();
    DWORD pid = 0;
    if (front) GetWindowThreadProcessId(front, &pid);
    if (pid == GetCurrentProcessId()) g_window = front;
    RECT rc{};
    if (g_window && GetClientRect(g_window, &rc) && rc.right > 0 && rc.bottom > 0) {
        g_win_w = float(rc.right);
        g_win_h = float(rc.bottom);
    }
    g_k = g_win_h / 1080.0f;
}

float fx(float x) { return x * g_k / g_win_w; }
float fy(float y) { return y * g_k / g_win_h; }

// ---- Shapes ------------------------------------------------------------------------------------------------

constexpr float kPi = 3.14159265f;

uint32_t with_alpha(uint32_t c, float mul) { return (c & 0xFFFFFF00u) | uint32_t(std::clamp(float(c & 0xFF) * mul + 0.5f, 0.0f, 255.0f)); }

void rect(float x, float y, float w, float h, uint32_t color)
{
    if (!(color & 0xFF) || !(w > 0) || !(h > 0)) return;
    // Whole pixels: crisp edges, and a thin line is always there.
    const float x0 = std::round(x * g_k), y0 = std::round(y * g_k);
    const float x1 = std::max(x0 + 1.0f, std::round((x + w) * g_k)), y1 = std::max(y0 + 1.0f, std::round((y + h) * g_k));
    drawRect(x0 / g_win_w, y0 / g_win_h, (x1 - x0) / g_win_w, (y1 - y0) / g_win_h, color);
}

void poly(const std::vector<float>& units, uint32_t color)
{
    const size_t n = units.size() / 2;
    if (n < 3 || n > 64 || !(color & 0xFF)) return;
    float xy[128];
    for (size_t i = 0; i < n; ++i) { xy[i * 2] = fx(units[i * 2]); xy[i * 2 + 1] = fy(units[i * 2 + 1]); }
    g_vh.poly(xy, int(n), color);
}

// Enough sides that a curve of this radius looks round.
int sides_for(float r, float turn)
{
    const float px = std::max(1.0f, r * g_k), step = 2.0f * std::acos(std::max(0.0f, 1.0f - 0.35f / px));
    return std::clamp(int(std::ceil(2.0f * kPi * turn / std::max(step, 0.01f))), 8, 512);
}

// A point on a circle, clockwise from the top.
void at(float cx, float cy, float r, float a, std::vector<float>& out)
{
    out.push_back(cx + r * std::sin(a));
    out.push_back(cy - r * std::cos(a));
}

std::vector<float> round_rect(float x, float y, float w, float h, float r)
{
    r = std::clamp(r, 0.0f, std::min(w, h) * 0.5f);
    if (r * g_k < 0.5f) return {x, y, x + w, y, x + w, y + h, x, y + h};
    std::vector<float> p;
    const int n = std::clamp(sides_for(r, 0.25f), 2, 14);
    const float cx[4] = {x + w - r, x + w - r, x + r, x + r}, cy[4] = {y + r, y + h - r, y + h - r, y + r};
    for (int c = 0; c < 4; ++c)
        for (int i = 0; i <= n; ++i) at(cx[c], cy[c], r, kPi * 0.5f * (float(c) + float(i) / float(n)), p);
    return p;
}

void KEROSENE_CALL draw_rect(void*, float x, float y, float w, float h, uint32_t color) { rect(x, y, w, h, color); }

void KEROSENE_CALL draw_box(void*, float x, float y, float w, float h, const KeroBoxStyleV1* s)
{
    if (!s || !(w > 0) || !(h > 0)) return;
    const float r = std::clamp(s->radius, 0.0f, std::min(w, h) * 0.5f);
    if (s->shadow & 0xFF) {
        const float spread = s->shadow_size > 0 ? s->shadow_size : 8.0f;
        const int layers = std::clamp(int(spread * g_k / 2.0f), 2, 6);
        for (int i = layers; i >= 1; --i) {
            const float e = spread * float(i) / float(layers);
            poly(round_rect(x + s->shadow_x - e, y + s->shadow_y - e, w + 2 * e, h + 2 * e, r + e), with_alpha(s->shadow, 1.0f / float(layers)));
        }
    }
    if (s->fill & 0xFF) {
        const auto shape = round_rect(x, y, w, h, r);
        if (shape.size() == 8) rect(x, y, w, h, s->fill);
        else poly(shape, s->fill);
    }
    if (!(s->border & 0xFF)) return;
    const float bw = std::min(s->border_width > 0 ? s->border_width : 1.0f, std::min(w, h) * 0.5f);
    if (r * g_k < 0.5f) {
        rect(x, y, w, bw, s->border);
        rect(x, y + h - bw, w, bw, s->border);
        rect(x, y + bw, bw, h - 2 * bw, s->border);
        rect(x + w - bw, y + bw, bw, h - 2 * bw, s->border);
        return;
    }
    // The upper and the lower half of the band between the outer and the inner outline.
    const float ri = std::max(0.0f, r - bw), mid = y + h * 0.5f, over = 0.4f / g_k;
    const int n = std::clamp(sides_for(r, 0.25f), 2, 14);
    auto corner = [&](float cx, float cy, float rr, float a0, float a1, std::vector<float>& out) {
        for (int i = 0; i <= n; ++i) at(cx, cy, rr, (a0 + (a1 - a0) * float(i) / float(n)) * kPi, out);
    };
    const float ox0 = x + r, ox1 = x + w - r, oy0 = y + r, oy1 = y + h - r;
    const float ix0 = x + bw + ri, ix1 = x + w - bw - ri, iy0 = y + bw + ri, iy1 = y + h - bw - ri;
    std::vector<float> top{x, mid + over}, bottom{x + w, mid - over};
    corner(ox0, oy0, r, -0.5f, 0.0f, top);
    corner(ox1, oy0, r, 0.0f, 0.5f, top);
    top.insert(top.end(), {x + w, mid + over, x + w - bw, mid + over});
    corner(ix1, iy0, ri, 0.5f, 0.0f, top);
    corner(ix0, iy0, ri, 0.0f, -0.5f, top);
    top.insert(top.end(), {x + bw, mid + over});
    corner(ox1, oy1, r, 0.5f, 1.0f, bottom);
    corner(ox0, oy1, r, 1.0f, 1.5f, bottom);
    bottom.insert(bottom.end(), {x, mid - over, x + bw, mid - over});
    corner(ix0, iy1, ri, 1.5f, 1.0f, bottom);
    corner(ix1, iy1, ri, 1.0f, 0.5f, bottom);
    bottom.insert(bottom.end(), {x + w - bw, mid - over});
    poly(top, s->border);
    poly(bottom, s->border);
}

// Filled only; ViceMMD draws no rings.
void KEROSENE_CALL draw_circle(void*, float cx, float cy, float radius, float, uint32_t color)
{
    if (!(radius > 0) || !(color & 0xFF)) return;
    std::vector<float> xy;
    const int n = std::min(sides_for(radius, 1.0f), 64); // the most points ViceHook takes: under a pixel off, even in 4K
    for (int i = 0; i < n; ++i) at(cx, cy, radius, 2 * kPi * float(i) / float(n), xy);
    poly(xy, color);
}

// ---- Text ------------------------------------------------------------------------------------------------------

// ViceHook's fonts 0 to 5: width against font 0, then where the baseline and the capitals are, and a line's height, in ems.
struct Font { float width, ascent, cap, line; };
constexpr Font kFonts[6] = {{1.00f, 1.079f, 0.700f, 1.330f}, {0.86f, 1.009f, 0.790f, 1.220f}, {0.78f, 1.000f, 0.700f, 1.200f},
                            {0.88f, 1.000f, 0.700f, 1.200f}, {0.95f, 1.000f, 0.700f, 1.200f}, {1.06f, 0.917f, 0.693f, 1.136f}};

int font_of(const KeroTextStyleV1& s) { return s.font < 6 ? int(s.font) : 0; }

float width_of(const std::string& text, const KeroTextStyleV1& s)
{
    if (text.empty()) return 0.0f;
    static std::map<std::tuple<std::string, int, float>, float> kept;
    static float for_w = 0, for_h = 0;
    if (for_w != g_win_w || for_h != g_win_h || kept.size() > 600) { kept.clear(); for_w = g_win_w; for_h = g_win_h; }
    const int font = font_of(s);
    const auto key = std::make_tuple(text, font, s.font_size);
    if (const auto it = kept.find(key); it != kept.end()) return it->second;
    const float size = fy(s.font_size);
    const float part = g_vh.width_font ? g_vh.width_font(text.c_str(), size, font) : g_vh.width(text.c_str(), size) * kFonts[font].width;
    if (!(part > 0)) return float(text.size()) * s.font_size * 0.5f; // ViceHook has no window yet: a guess, not kept
    return kept[key] = part * g_win_w / g_k;
}

size_t letter_bytes(unsigned char c) { return c < 0x80 ? 1 : (c & 0xE0) == 0xC0 ? 2 : (c & 0xF0) == 0xE0 ? 3 : 4; }

std::string shorten(const std::string& text, const KeroTextStyleV1& s, bool always = false)
{
    if (!always && width_of(text, s) <= s.max_width) return text;
    std::string out;
    for (size_t i = 0; i < text.size();) {
        const size_t n = std::min(letter_bytes(static_cast<unsigned char>(text[i])), text.size() - i);
        if (width_of(out + text.substr(i, n) + "...", s) > s.max_width) break;
        out += text.substr(i, n);
        i += n;
    }
    while (!out.empty() && out.back() == ' ') out.pop_back();
    return out + "...";
}

std::vector<std::string> lines_of(const std::string& text, const KeroTextStyleV1& s)
{
    if (!(s.max_width > 0)) return {text};
    if (!(s.flags & KEROSENE_TEXT_WRAP)) return {s.flags & KEROSENE_TEXT_ELLIPSIS ? shorten(text, s) : text};
    std::vector<std::string> out;
    std::string line;
    for (size_t i = 0; i < text.size();) {
        while (i < text.size() && text[i] == ' ') ++i;
        const size_t end = std::min(text.find(' ', i), text.size());
        std::string word = text.substr(i, end - i);
        i = end;
        if (word.empty()) continue;
        if (!line.empty() && width_of(line + " " + word, s) <= s.max_width) { line += " " + word; continue; }
        if (!line.empty()) out.push_back(line);
        // A word wider than the line, or a name without spaces, is broken between letters.
        line.clear();
        for (size_t k = 0; k < word.size();) {
            const size_t n = std::min(letter_bytes(static_cast<unsigned char>(word[k])), word.size() - k);
            if (!line.empty() && width_of(line + word.substr(k, n), s) > s.max_width) { out.push_back(line); line.clear(); }
            line += word.substr(k, n);
            k += n;
        }
    }
    if (!line.empty()) out.push_back(line);
    if (s.max_lines && out.size() > s.max_lines) {
        out.resize(s.max_lines);
        out.back() = shorten(out.back(), s, true);
    }
    return out;
}

float line_step(const KeroTextStyleV1& s)
{
    return s.font_size * (s.line_height > 0 ? s.line_height : s.flags & KEROSENE_TEXT_WRAP ? 1.25f : kFonts[font_of(s)].line);
}

void KEROSENE_CALL draw_text_ex(void*, float x, float y, const char* utf8, const KeroTextStyleV1* s)
{
    if (!utf8 || !*utf8 || !s || !(s->color & 0xFF) || !(s->font_size > 0)) return;
    const auto lines = lines_of(utf8, *s);
    const int font = font_of(*s), align = int(s->flags & 3);
    const Font& f = kFonts[font];
    const float step = line_step(*s), last = step * float(lines.size() - 1);
    float top = y;
    switch (s->flags & 12) {
    case KEROSENE_TEXT_MIDDLE: top = y - last * 0.5f - s->font_size * (f.ascent - f.cap * 0.5f); break;
    case KEROSENE_TEXT_BASELINE: top = y - s->font_size * f.ascent; break;
    case KEROSENE_TEXT_BOTTOM: top = y - last - s->font_size * f.line; break;
    default: break;
    }
    for (size_t i = 0; i < lines.size(); ++i) {
        const float ly = top + step * float(i), size = fy(s->font_size);
        if (s->flags & KEROSENE_TEXT_SHADOW) {
            const float e = s->effect_size > 0 ? s->effect_size : std::max(1.0f / g_k, s->font_size / 14.0f);
            const uint32_t c = s->effect_color & 0xFF ? s->effect_color : with_alpha(0x000000FFu, float(s->color & 0xFF) / 255.0f * 0.85f);
            g_vh.text(lines[i].c_str(), fx(x + e), fy(ly + e), size, c, align, font);
        }
        g_vh.text(lines[i].c_str(), fx(x), fy(ly), size, s->color, align, font);
    }
}

float KEROSENE_CALL measure_text(void*, const char* utf8, const KeroTextStyleV1* s, float* out_height)
{
    if (!utf8 || !s) return 0.0f;
    const auto lines = lines_of(utf8, *s);
    float w = 0;
    for (const auto& l : lines) w = std::max(w, width_of(l, *s));
    if (out_height) *out_height = lines.empty() ? 0.0f : line_step(*s) * float(lines.size() - 1) + s->font_size * kFonts[font_of(*s)].line;
    return w;
}

// ---- Pictures ----------------------------------------------------------------------------------------------------

std::wstring wide(const char* s)
{
    const int n = MultiByteToWideChar(CP_UTF8, 0, s, -1, nullptr, 0);
    std::wstring w(size_t(std::max(1, n)), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s, -1, w.data(), n);
    w.pop_back();
    return w;
}

// Ours are ViceHook's ids plus one, because its first is 0.
KeroTexture KEROSENE_CALL texture_load(void*, const char* path)
{
    if (!path || GetFileAttributesW(wide(path).c_str()) == INVALID_FILE_ATTRIBUTES) return 0;
    const int id = createTexture(path);
    return id >= 0 ? KeroTexture(id + 1) : 0;
}

int32_t KEROSENE_CALL texture_release(void*, KeroTexture t)
{
    if (!t) return KEROSENE_BAD_ARG;
    g_vh.release(int(t) - 1);
    return KEROSENE_OK;
}

void KEROSENE_CALL draw_image(void*, KeroTexture t, float x, float y, float w, float h, float opacity)
{
    if (t && w > 0 && h > 0 && opacity > 0) drawImage(int(t) - 1, fx(x), fy(y), fx(w), fy(h), std::min(opacity, 1.0f));
}

void KEROSENE_CALL draw_image_glow(void*, KeroTexture t, float x, float y, float w, float h, uint32_t color)
{
    if (t && w > 0 && h > 0 && (color & 0xFF)) g_vh.glow(int(t) - 1, fx(x), fy(y), fx(w), fy(h), color);
}

// ---- Widgets: the wheel and the menu, both over the whole window -------------------------------------------------------

struct Hud { KeroHudDrawFn draw; void* user; bool visible, used; double last; };
std::vector<Hud> g_huds;

KeroHud KEROSENE_CALL hud_create(void*, const KeroHudDescV1* d)
{
    if (!d || !d->draw) return 0;
    g_huds.push_back({d->draw, d->user, true, true, 0.0});
    return KeroHud(g_huds.size());
}

int32_t KEROSENE_CALL hud_remove(void*, KeroHud h)
{
    if (!h || h > g_huds.size()) return KEROSENE_BAD_ARG;
    g_huds[h - 1].used = false;
    return KEROSENE_OK;
}

int32_t KEROSENE_CALL hud_set_visible(void*, KeroHud h, int32_t visible)
{
    if (!h || h > g_huds.size()) return KEROSENE_BAD_ARG;
    g_huds[h - 1].visible = visible != 0;
    return KEROSENE_OK;
}

// ---- Keys, pad and mouse ---------------------------------------------------------------------------------------------

struct Key { bool down = false; uint32_t now = 0, next = 0; double repeat_at = 0.0; };
Key g_keys[256];
double g_time = 0.0;
KeroPadStateV1 g_pad{};
KeroMouseStateV1 g_mouse{};
int32_t g_wheel_total = 0;
bool g_mouse_known = false, g_pad_last = false;

// ViceHook reads the keys before it keeps them from anyone, so a key held while the wheel blocks the keyboard still counts as held.
void on_key(DWORD vk, WORD, BYTE, BOOL, BOOL, BOOL, BOOL up)
{
    if (vk == 0 || vk >= 256) return;
    Key& k = g_keys[vk];
    if (!up && !k.down) { k.next |= KEROSENE_INPUT_PRESSED; k.repeat_at = now_seconds() + 0.45; }
    if (up && k.down) k.next |= KEROSENE_INPUT_RELEASED;
    k.down = !up;
    if (!up && !(vk >= VK_GAMEPAD_A && vk <= VK_GAMEPAD_RIGHT_THUMBSTICK_LEFT)) g_pad_last = false;
}

float stick(SHORT v)
{
    const float f = std::clamp(float(v) / 32767.0f, -1.0f, 1.0f);
    return std::fabs(f) < 0.2f ? 0.0f : f;
}

void read_input()
{
    for (Key& k : g_keys) {
        k.now = k.next | (k.down ? KEROSENE_INPUT_DOWN : 0);
        k.next = 0;
        if (k.down && g_time >= k.repeat_at && !(k.now & KEROSENE_INPUT_PRESSED)) {
            k.now |= KEROSENE_INPUT_REPEATED;
            k.repeat_at = g_time + 0.05;
        }
    }
    const uint32_t before = g_pad.buttons;
    g_pad = {};
    g_pad.size = sizeof(g_pad);
    VhPad p{};
    if (g_vh.pad(&p)) {
        g_pad.connected = 1;
        g_pad.buttons = p.buttons & 0xF3FFu; // XInput's bits are Kerosene's, but for the triggers
        if (p.leftTrigger > 115) g_pad.buttons |= KEROSENE_PAD_LT;
        if (p.rightTrigger > 115) g_pad.buttons |= KEROSENE_PAD_RT;
        const int kind = g_vh.pad_kind();
        g_pad.kind = kind == VH_PAD_PLAYSTATION ? KEROSENE_PAD_KIND_PLAYSTATION : KEROSENE_PAD_KIND_XBOX;
        g_pad.left_x = stick(p.thumbLX); g_pad.left_y = stick(p.thumbLY);
        g_pad.right_x = stick(p.thumbRX); g_pad.right_y = stick(p.thumbRY);
        g_pad.left_trigger = float(p.leftTrigger) / 255.0f; g_pad.right_trigger = float(p.rightTrigger) / 255.0f;
    }
    g_pad.pressed = g_pad.buttons & ~before;
    g_pad.released = before & ~g_pad.buttons;
    if (g_pad.pressed) g_pad_last = true;
    g_pad.in_use = g_pad_last && g_pad.connected ? 1u : 0u;

    const KeroMouseStateV1 old = g_mouse;
    g_mouse = {};
    g_mouse.size = sizeof(g_mouse);
    VhMouse m{};
    m.size = sizeof(m);
    if (g_vh.mouse(&m)) {
        g_mouse.inside = m.inside ? 1u : 0u;
        g_mouse.x = m.x;
        g_mouse.y = m.y;
        g_mouse.buttons = m.buttons & 7u;
        if (g_mouse_known) {
            g_mouse.dx = (m.x - old.x) * g_win_w;
            g_mouse.dy = (m.y - old.y) * g_win_h;
            g_mouse.pressed = g_mouse.buttons & ~old.buttons;
            g_mouse.released = old.buttons & ~g_mouse.buttons;
            g_mouse.wheel = float(m.wheel - g_wheel_total) / 120.0f;
        }
        g_wheel_total = m.wheel;
        g_mouse_known = true;
    } else {
        g_mouse_known = false; // another window is in front: what happens there is no click here
    }
}

uint32_t KEROSENE_CALL key_state(void*, uint32_t vk)
{
    if (vk == 0 || vk >= 256) return 0;
    return g_keys[vk].now;
}

int32_t KEROSENE_CALL pad_state(void*, KeroPadStateV1* out)
{
    if (!out) return KEROSENE_BAD_ARG;
    *out = g_pad;
    return g_pad.connected ? KEROSENE_OK : KEROSENE_ERROR;
}

int32_t KEROSENE_CALL mouse_state(void*, KeroMouseStateV1* out)
{
    if (!out) return KEROSENE_BAD_ARG;
    *out = g_mouse;
    return g_mouse_known ? KEROSENE_OK : KEROSENE_ERROR;
}

// ViceHook keeps the d-pad, A and B from the game. The other buttons and the sticks are held by the wheel itself, through the
// game's own controls and its reading of the pad.
uint32_t KEROSENE_CALL input_capture(void*, uint32_t what)
{
    uint32_t block = 0;
    if (what & KEROSENE_CAPTURE_KEYBOARD) block |= VH_BLOCK_KEYBOARD;
    if (what & (KEROSENE_CAPTURE_PAD | KEROSENE_CAPTURE_PAD_NAV)) block |= VH_BLOCK_PAD_NAV;
    if (what & KEROSENE_CAPTURE_MOUSE) block |= VH_BLOCK_MOUSE;
    if (block) blockGameInput(block);
    return what;
}

int32_t KEROSENE_CALL block_key(void*, uint32_t vk)
{
    if (vk == 0 || vk >= 256) return KEROSENE_BAD_ARG;
    g_vh.block_key(int(vk));
    return KEROSENE_OK;
}

// ---- The wheel's key ---------------------------------------------------------------------------------------------------

KeroHotkeyDescV1 g_wheel_hotkey{};
int g_wheel_key = 0;

// Only the wheel can have a key here (wheel_key in ViceMMD.ini). The other two are in the menu.
KeroHotkey KEROSENE_CALL register_hotkey(void*, const KeroHotkeyDescV1* d)
{
    if (!d || !d->id || !d->callback || std::strcmp(d->id, "open_wheel") != 0) return 0;
    g_wheel_hotkey = *d;
    return 1;
}

void run_hotkey()
{
    if (!g_wheel_key || !g_wheel_hotkey.callback) return;
    const uint32_t k = g_keys[g_wheel_key].now;
    if (k & (KEROSENE_INPUT_DOWN | KEROSENE_INPUT_PRESSED)) g_vh.block_key(g_wheel_key);
    if (k & KEROSENE_INPUT_PRESSED) g_wheel_hotkey.callback(g_wheel_hotkey.user, 1, KEROSENE_HOTKEY_DOWN);
    if (k & KEROSENE_INPUT_RELEASED) g_wheel_hotkey.callback(g_wheel_hotkey.user, 1, KEROSENE_HOTKEY_UP);
}

// ---- Events and the rest -------------------------------------------------------------------------------------------------

KeroTickFn g_tick = nullptr;
void* g_tick_user = nullptr;
KeroEventFn g_died = nullptr;
void* g_died_user = nullptr;
int g_events[3]{};
bool g_other_menu = false; // a menu that tells ViceHook when it opens

void on_event(const char* name, const char*, void*)
{
    if (std::strcmp(name, "menu_opened") == 0) g_other_menu = true;
    else if (std::strcmp(name, "menu_closed") == 0) g_other_menu = false;
    else if (g_died) g_died(g_died_user, nullptr);
}

int32_t KEROSENE_CALL subscribe(void*, uint32_t event, KeroEventFn fn, void* user)
{
    if (event != KEROSENE_EVENT_PLAYER_DIED) return 0;
    g_died = fn;
    g_died_user = user;
    return 1;
}

int32_t KEROSENE_CALL unsubscribe(void*, int32_t) { g_died = nullptr; return KEROSENE_OK; }
int32_t KEROSENE_CALL register_tick(void*, KeroTickFn fn, void* user) { g_tick = fn; g_tick_user = user; return KEROSENE_OK; }
uint32_t KEROSENE_CALL get_state(void*) { return g_other_menu ? KEROSENE_STATE_MENU_OPEN : 0u; }

void KEROSENE_CALL log_line(void*, int32_t level, const char* text)
{
    if (text) logLine((std::string(level == KEROSENE_LOG_ERROR ? "ERROR " : level == KEROSENE_LOG_WARNING ? "warning " : "") + text).c_str());
}

int32_t KEROSENE_CALL get_data_dir(void*, char* out, uint32_t cap)
{
    const std::wstring d = data_dir(mods_dir());
    return out && WideCharToMultiByte(CP_UTF8, 0, d.c_str(), -1, out, int(cap), nullptr, nullptr) > 0 ? KEROSENE_OK : KEROSENE_ERROR;
}

// The chair of one of VI Emotes' own emotes; no dance here uses it.
int32_t KEROSENE_CALL post_job(void*, const char*, KeroJobFn, void*) { return KEROSENE_ERROR; }

bool is_dir(const std::wstring& p)
{
    const DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY);
}
bool is_file(const std::wstring& p)
{
    const DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}

} // namespace

std::wstring mods_dir()
{
    wchar_t path[1024]{};
    HMODULE m = GetModuleHandleW(L"ViceHook.dll"); // our own module can be a copy somewhere else
    const DWORD n = GetModuleFileNameW(m ? m : self(), path, 1024);
    std::wstring p(path, n < 1024 ? n : 0);
    const size_t cut = p.find_last_of(L"\\/");
    return cut == std::wstring::npos ? std::wstring() : p.substr(0, cut + 1);
}

std::wstring data_dir(const std::wstring& mods)
{
    const std::wstring own = mods + L"ViceMMD\\", kerosene = mods + L"Kerosene\\addons\\local.vicemmd\\";
    if (is_dir(own)) return own;
    // Kerosene makes an empty folder for every addon, so only one with our files counts.
    if (is_file(kerosene + L"own_emotes.txt") || is_file(kerosene + L"ViceMMD.ini") || is_dir(kerosene + L"poses")) return kerosene;
    CreateDirectoryW(own.c_str(), nullptr);
    return own;
}

const KeroseneApiV1* api()
{
    static KeroseneApiV1 a{};
    if (a.size) return &a;
    if (!find_calls()) return nullptr;
    a.abi_major = KEROSENE_ADDON_ABI_MAJOR;
    a.abi_minor = 3u;
    a.log = &log_line;
    a.get_data_dir = &get_data_dir;
    a.get_state = &get_state;
    a.register_tick = &register_tick;
    a.register_hotkey = &register_hotkey;
    a.subscribe = &subscribe;
    a.unsubscribe = &unsubscribe;
    a.post_job = &post_job;
    a.hud_create = &hud_create;
    a.hud_remove = &hud_remove;
    a.hud_set_visible = &hud_set_visible;
    a.draw_rect = &draw_rect;
    a.draw_box = &draw_box;
    a.draw_circle = &draw_circle;
    a.draw_text_ex = &draw_text_ex;
    a.measure_text = &measure_text;
    a.draw_image = &draw_image;
    a.draw_image_glow = &draw_image_glow;
    a.texture_load = &texture_load;
    a.texture_release = &texture_release;
    a.key_state = &key_state;
    a.pad_state = &pad_state;
    a.mouse_state = &mouse_state;
    a.input_capture = &input_capture;
    a.block_key = &block_key;
    a.size = sizeof(a);
    keyboardHandlerRegister(&on_key);
    const char* const names[3] = {"player_died", "menu_opened", "menu_closed"};
    for (int i = 0; i < 3; ++i) g_events[i] = g_vh.subscribe(self(), names[i], &on_event, nullptr);
    return &a;
}

bool running() { return g_vh.text != nullptr; }
void bind_wheel_key(int vk) { g_wheel_key = vk > 0 && vk < 256 ? vk : 0; }

void frame_begin()
{
    g_time = now_seconds();
    look_at_window();
    read_input();
}

double frame_tick()
{
    static double last = 0.0;
    const double dt = last > 0.0 ? g_time - last : 1.0 / 60.0;
    last = g_time;
    run_hotkey();
    if (g_tick) g_tick(g_tick_user, dt);
    for (size_t i = 0; i < g_huds.size(); ++i) {
        Hud& h = g_huds[i];
        if (!h.used || !h.visible) continue;
        KeroHudFrameV1 f{};
        f.size = sizeof(f);
        f.hud = KeroHud(i + 1);
        f.width = g_win_w / g_k;
        f.height = 1080.0f;
        f.scale = g_k;
        f.window_width = g_win_w;
        f.window_height = g_win_h;
        f.time = g_time;
        f.dt = h.last > 0.0 ? g_time - h.last : 0.0;
        h.last = g_time;
        h.draw(h.user, &f);
    }
    return dt;
}

void stop()
{
    if (!g_vh.unsubscribe) return;
    keyboardHandlerUnregister(&on_key);
    for (int& e : g_events) { if (e) g_vh.unsubscribe(e); e = 0; }
    g_tick = nullptr;
    g_died = nullptr;
    g_wheel_hotkey = {};
    g_huds.clear();
}

} // namespace vi_host
