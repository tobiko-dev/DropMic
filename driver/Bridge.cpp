#include "definitions.h"
#include "Bridge.h"

// The adapter enforces a single device instance. Both WaveRT pins share this
// nonpaged history, protected independently of their per-stream position locks.
static AudioTimeline timeline;
static KSPIN_LOCK bridgeLock;

void InitializeBridge() {
    KeInitializeSpinLock(&bridgeLock);
}

void TransferAudio(bool capture, bool protectedContent, AudioTimeline::Time firstFrame,
                   ULONGLONG dmaBytePosition, BYTE* dma, ULONG dmaBytes, ULONGLONG frames) {
    using Frame = AudioTimeline::Frame;
    const ULONG capacity = dmaBytes / sizeof(Frame);
    if (!dma || !capacity || !frames) return;

    // After a scheduler stall only the most recent DMA rotation still exists.
    // Bound work in a DPC even after a long suspend or debugger pause.
    const ULONG limit = min(capacity, AudioTimeline::Capacity);
    const ULONGLONG skipped = frames > limit ? frames - limit : 0;
    firstFrame += skipped;
    ULONG remaining = static_cast<ULONG>(frames - skipped);
    ULONG offset = static_cast<ULONG>((dmaBytePosition / sizeof(Frame) + skipped) % capacity);
    auto* buffer = reinterpret_cast<Frame*>(dma);
    while (remaining) {
        const ULONG run = min(remaining, min(capacity - offset, 256UL));
        KIRQL oldIrql;
        KeAcquireSpinLock(&bridgeLock, &oldIrql);
        if (capture) timeline.Read(firstFrame, buffer + offset, run);
        else if (!protectedContent) timeline.Write(firstFrame, buffer + offset, run);
        KeReleaseSpinLock(&bridgeLock, oldIrql);
        remaining -= run;
        firstFrame += run;
        offset = (offset + run) % capacity;
    }
}
