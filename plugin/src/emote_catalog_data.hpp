// The data types of an emote, from VI Emotes (its own list of emotes is not here: ViceMMD lists the dances you add).
#pragma once
#include <cstdint>
#include <string>
#include <unordered_map>
#include <vector>

namespace vi_cat {

struct GapPoint { float t, fwd, right; };

struct TouchDef {
    const char* bone_a;
    const char* bone_b;
    const char* one_sided; // "", "a", or "b"
    bool avg_delta = false;
    bool exact_gap = false;
    bool height_only = false;
    float t0 = 0.0f, t1 = 0.0f, t_probe = 0.0f;
    float lead = 0.35f, tail = 0.35f;
    float ez = 0.0f;
    std::vector<GapPoint> gap;
};

struct GroupRole {
    const char* clip;
    float x = 0.0f, y = 0.0f, yaw = 0.0f;
    std::vector<TouchDef> touch;
    std::vector<TouchDef> touch_j2l;
    std::vector<TouchDef> touch_l2j;
};

struct JlClipPair {
    const char* player = "";
    const char* partner = "";
};

struct EmoteDef {
    std::string id;
    std::string label;
    std::string category;     // "emotes", "hiphop", "techno", etc.
    std::string pose;         // non-empty for .vian custom emotes
    std::string solo;         // waiting pose for one-shot group emotes
    std::string scenario;     // non-empty for GTA VI scenario emotes
    uint32_t scenario_hash = 0;
    float intro_s = 0.0f;
    float loop_s = 0.0f;
    bool loops = true;
    bool walk = false;
    float move_speed = 0.0f;
    bool forward_only = true;
    bool intro_wav = false;
    bool loop_wav = false;
    bool is_new = false;
    bool is_experimental = false;
    bool party = true;
    bool has_jl_clips = false;
    JlClipPair jl_j2l{};
    JlClipPair jl_l2j{};
    std::vector<GroupRole> group;
};

struct ScenarioCategory {
    std::string id;
    std::string label;
    bool party = false;
    std::vector<EmoteDef> emotes;
};

struct JlSpot { float x, y; };

inline const std::unordered_map<std::string, JlSpot>& jl_fixed_spots() {
    static const std::unordered_map<std::string, JlSpot> kMap = {
        {"bearhug:1:J2L", {0.0400f, 1.1200f}},
        {"bearhug:1:L2J", {0.0400f, 1.1200f}},
        {"highfive:1:J2L", {0.8000f, 1.0800f}},
        {"highfive:1:L2J", {0.7700f, 1.0300f}},
        {"fusionhah:1:J2L", {-1.4200f, 0.0800f}},
        {"fusionhah:1:L2J", {-1.3900f, 0.0200f}},
        {"shakesplit:1:J2L", {-0.0800f, 1.2100f}},
        {"shakesplit:1:L2J", {-0.0900f, 1.1000f}},
        {"feelit:1:J2L", {0.0300f, 1.2300f}},
        {"feelit:1:L2J", {0.0000f, 1.1800f}},
        {"lastforever:1:J2L", {1.4700f, 0.0000f}},
        {"lastforever:1:L2J", {1.4700f, 0.0000f}},
        {"nevercantell:1:J2L", {0.0000f, 1.1300f}},
        {"nevercantell:1:L2J", {0.0000f, 1.1300f}},
    };
    return kMap;
}


} // namespace vi_cat
