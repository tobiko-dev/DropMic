#pragma once

// The device has one stereo PCM16 render pin and one matching capture pin.
// Each slot is addressed by absolute 48 kHz frame time. Capture never consumes
// a slot, and a reused slot cannot replay audio from an earlier rotation.
class AudioTimeline {
public:
    using Frame = unsigned int;
    using Time = unsigned long long;
    static constexpr unsigned Rate = 48000;
    static constexpr unsigned Capacity = 8192;
    static constexpr unsigned Delay = 1920; // 40 ms between independent port callbacks
    static_assert(sizeof(Frame) == 4, "stereo 16-bit frame");

    static Time FrameAt(Time ticks, Time frequency) {
        return (ticks / frequency) * Rate + (ticks % frequency) * Rate / frequency;
    }

    void Write(Time when, const Frame* input, unsigned count) {
        for (unsigned i = 0; i < count; ++i) {
            Time position = when + Delay + i;
            Slot& slot = slots[position % Capacity];
            slot.value = input[i];
            slot.stamp = position + 1;
        }
    }

    void Read(Time when, Frame* output, unsigned count) const {
        for (unsigned i = 0; i < count; ++i) {
            Time position = when + i;
            const Slot& slot = slots[position % Capacity];
            output[i] = (slot.stamp == position + 1) ? slot.value : 0;
        }
    }

private:
    struct Slot { Time stamp; Frame value; };
    Slot slots[Capacity]; // Zero-initialized by the driver loader before any stream opens.
};
