#pragma once
#include <wdm.h>
#include "../shared/AudioTimeline.h"

void InitializeBridge();
void TransferAudio(bool capture, bool protectedContent, AudioTimeline::Time firstFrame,
                   ULONGLONG dmaBytePosition, BYTE* dma, ULONG dmaBytes, ULONGLONG frames);
