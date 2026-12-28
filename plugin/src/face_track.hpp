// The face of a dance: poses\\<clip>.vface, written by the MMD Viewer. "VFAC", version, fps, frames, channels, then a byte (0..255 = 0..1)
// per channel and frame: a, i, u, e, o, blink, wink left, wink right, smile, happy, angry, sad. Only the mouth is used so far.
#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <vector>

namespace vi_face {

struct Track {
    float fps = 30.0f;
    uint32_t frames = 0, channels = 0;
    std::vector<uint8_t> data;

    bool load(const wchar_t* path)
    {
        *this = {};
        FILE* f = nullptr;
        if (_wfopen_s(&f, path, L"rb") != 0 || !f) return false;
        char magic[4]{};
        uint32_t version = 0;
        bool ok = std::fread(magic, 1, 4, f) == 4 && magic[0] == 'V' && magic[1] == 'F' && magic[2] == 'A' && magic[3] == 'C' &&
                  std::fread(&version, 4, 1, f) == 1 && version == 1 && std::fread(&fps, 4, 1, f) == 1 && std::fread(&frames, 4, 1, f) == 1 &&
                  std::fread(&channels, 4, 1, f) == 1 && fps >= 1.0f && fps <= 240.0f && frames > 0 && frames < 200000 && channels >= 5 && channels <= 64;
        if (ok) {
            data.resize(static_cast<size_t>(frames) * channels);
            ok = std::fread(data.data(), 1, data.size(), f) == data.size();
        }
        std::fclose(f);
        if (!ok) *this = {};
        return ok;
    }

    float at(double t, uint32_t channel) const
    {
        if (frames == 0 || channel >= channels) return 0.0f;
        const double x = std::clamp(t * fps, 0.0, static_cast<double>(frames - 1));
        const uint32_t i = static_cast<uint32_t>(x), j = std::min(i + 1, frames - 1);
        const float k = static_cast<float>(x - i);
        return (data[static_cast<size_t>(i) * channels + channel] * (1.0f - k) + data[static_cast<size_t>(j) * channels + channel] * k) / 255.0f;
    }

    // How far the mouth is open, 0..1: the avatars and people in the game have a jaw, but no lips for each vowel.
    float mouth(double t) const
    {
        constexpr float kOpen[5] = {1.0f, 0.2f, 0.25f, 0.5f, 0.6f}; // a i u e o
        float open = 0.0f;
        for (uint32_t c = 0; c < 5; ++c) open = std::max(open, at(t, c) * kOpen[c]);
        return open;
    }
};

} // namespace vi_face
