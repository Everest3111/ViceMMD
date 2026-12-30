// ViceMMD: how hard the song's bass hits right now, for the screen effect. Reads the samples already in memory.
#pragma once
#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace vi_beat {

// Level (0..1) of what is below about 150 Hz in the 40 ms before `at`; -1 when there is no song there. 16-bit samples.
inline float bass_level(const int16_t* pcm, size_t frames, int channels, int rate, size_t at)
{
    if (!pcm || channels < 1 || rate < 1000 || at > frames) return -1.0f;
    const size_t window = static_cast<size_t>(rate) / 25, from = at > window ? at - window : 0;
    const float k = 1.0f - std::exp(-6.2831853f * 150.0f / static_cast<float>(rate));
    float a = 0.0f, b = 0.0f;
    double sum = 0.0;
    // the first quarter of the window only settles the filter
    const size_t warm = from + (at - from) / 4;
    for (size_t i = from; i < at; ++i) {
        const float s = pcm[i * channels] / 32768.0f;
        a += k * (s - a);
        b += k * (a - b);
        if (i >= warm) sum += static_cast<double>(b) * b;
    }
    return at > warm ? static_cast<float>(std::sqrt(sum / (at - warm))) : 0.0f;
}

// Turns levels into a 0..1 pulse: measured against the song's own loud and quiet, so quiet songs pulse too.
struct Pulse {
    float peak = 0.0f, floor = 0.0f, out = 0.0f;

    float update(float level, double dt)
    {
        const float t = static_cast<float>(std::min(std::max(dt, 0.0), 0.1));
        float want = 0.0f;
        if (level >= 0.0f) {
            peak = std::max(level, peak * std::exp(-t / 4.0f));
            floor = level < floor ? level : floor + (level - floor) * (1.0f - std::exp(-t / 2.0f));
            if (peak > 0.02f && peak - floor > 0.01f)
                want = std::min(std::max((level - floor) / (peak - floor) * 1.25f - 0.25f, 0.0f), 1.0f);
        }
        out = want > out ? want : std::max(want, out * std::exp(-t / 0.09f));
        if (out < 0.005f) out = 0.0f;
        return out;
    }
};

} // namespace vi_beat
