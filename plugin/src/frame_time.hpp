// ViceMMD: one moment per game frame, so the body and the dance camera are sampled at the same time.
#pragma once
#include <atomic>

namespace vi_frame {

inline std::atomic<double> g_at{-1.0}; // the dance clock at the last script tick; -1: each sample takes its own time

// The time a sample taken at `now` should show: the frame's, unless the tick stopped coming.
inline double shown(double now)
{
    const double at = g_at.load(std::memory_order_relaxed);
    return at >= 0.0 && now >= at && now - at < 0.25 ? at : now;
}

} // namespace vi_frame
