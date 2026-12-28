// ViceMMD: the original camera work of our own dances (poses\<id>.vcam), shown through a script camera like Kerosene's freecam.
// The math is apart from the game calls so it can be tested offline.
#pragma once

#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

namespace vi_dcam {

constexpr float kDeg = 0.01745329252f;

struct Frame {
    float right, fwd, up;    // metres from the ground under the dancer, for 0.86 m legs
    float pitch, roll, yaw;  // degrees; yaw 0 looks the way the dancer faces, positive turns left
    float fov;
    float cut;               // 1: the picture jumps here
};

struct Track {
    float fps = 30.0f;
    std::vector<Frame> frames;

    bool load(const std::wstring& path)
    {
        frames.clear();
        FILE* f = nullptr;
        if (_wfopen_s(&f, path.c_str(), L"rb") != 0 || !f) return false;
        char magic[4]{};
        uint32_t version = 0, n = 0;
        bool ok = std::fread(magic, 1, 4, f) == 4 && std::memcmp(magic, "VCAM", 4) == 0 && std::fread(&version, 4, 1, f) == 1 &&
                  version == 1 && std::fread(&fps, 4, 1, f) == 1 && fps > 1.0f && fps < 240.0f && std::fread(&n, 4, 1, f) == 1 &&
                  n > 0 && n < 100000;
        if (ok) {
            frames.resize(n);
            ok = std::fread(frames.data(), sizeof(Frame), n, f) == n;
        }
        std::fclose(f);
        for (const Frame& x : frames)
            for (float v : {x.right, x.fwd, x.up, x.pitch, x.roll, x.yaw, x.fov})
                if (!std::isfinite(v)) ok = false;
        if (!ok) frames.clear();
        return ok;
    }

    Frame at(double t) const
    {
        const double p = std::fmax(0.0, t * fps);
        const size_t i = static_cast<size_t>(p);
        if (i + 1 >= frames.size()) return frames.back();
        const Frame &a = frames[i], &b = frames[i + 1];
        if (b.cut > 0.5f) return a;
        const float k = static_cast<float>(p - static_cast<double>(i));
        auto mix = [k](float x, float y) { return x + (y - x) * k; };
        auto turn = [k](float x, float y) { return x + std::remainder(y - x, 360.0f) * k; };
        return {mix(a.right, b.right), mix(a.fwd, b.fwd), mix(a.up, b.up), mix(a.pitch, b.pitch), turn(a.roll, b.roll),
                turn(a.yaw, b.yaw), mix(a.fov, b.fov), 0.0f};
    }
};

struct Stage {
    float x = 0, y = 0, ground = 0;
    float fx = 0, fy = 1;  // where the dancer faces
    float size = 1;        // leg length / 0.86 m
    float still = 0;       // seconds the dancer has not walked
    bool turning = false;
};

// Goes along when the dancer walks. The side it films from only comes round once the dancer stands again:
// walking is steered by the camera, so a camera that turns while walking would send the dancer in circles.
inline void follow(Stage& s, float x, float y, float ground, float fx, float fy, float dt)
{
    const float dx = x - s.x, dy = y - s.y, dz = ground - s.ground;
    const float l = std::sqrt(fx * fx + fy * fy);
    if (dx * dx + dy * dy + dz * dz > 25.0f) { // put somewhere else
        s.x = x; s.y = y; s.ground = ground;
        if (l > 0.1f) { s.fx = fx / l; s.fy = fy / l; }
        s.still = 0; s.turning = false;
        return;
    }
    const float k = 1.0f - std::exp(-dt / 0.08f), kz = 1.0f - std::exp(-dt / 0.15f); // slower up and down, for stairs
    s.x += dx * k; s.y += dy * k; s.ground += dz * kz;
    s.still = dx * dx + dy * dy < 0.008f * 0.008f ? s.still + dt : 0.0f;
    if (l < 0.1f || s.still < 0.3f) { s.turning = false; return; }
    const float now = std::atan2(-s.fx, s.fy);
    const float left = std::remainder(std::atan2(-fx, fy) - now, 6.283185307f);
    if (std::fabs(left) > 8.0f * kDeg) s.turning = true;
    if (std::fabs(left) < 0.2f * kDeg) s.turning = false;
    if (!s.turning) return;
    const float to = now + left * (1.0f - std::exp(-dt / 0.25f));
    s.fx = -std::sin(to); s.fy = std::cos(to);
}

struct View {
    float x, y, z, pitch, roll, yaw, fov;  // world, degrees
};

inline View place(const Frame& f, const Stage& s, float height)
{
    const float rx = s.fy, ry = -s.fx;  // right of the dancer
    View v{};
    v.x = s.x + (rx * f.right + s.fx * f.fwd) * s.size;
    v.y = s.y + (ry * f.right + s.fy * f.fwd) * s.size;
    v.z = s.ground + f.up * s.size + height;
    v.pitch = f.pitch;
    v.roll = f.roll;
    v.yaw = std::remainder(f.yaw + std::atan2(-s.fx, s.fy) / kDeg, 360.0f);
    v.fov = std::fmin(120.0f, std::fmax(5.0f, f.fov));
    return v;
}

} // namespace vi_dcam
