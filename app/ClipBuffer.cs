using System;
using System.Threading;
using NAudio.Wave;

namespace DropMic {
    // One decoder produces PCM. The WASAPI thread never waits for disk or a child process.
    internal sealed class ClipBuffer : IWaveProvider {
        internal const int BytesPerSecond = 48000 * 2 * 2;
        private readonly byte[] ring = new byte[BytesPerSecond / 2];
        private readonly object gate = new object();
        private int read, used, tailSilence = BytesPerSecond / 8;
        private bool finished;
        private long played;
        private int peak;
        private readonly Func<int> volume;
        internal ClipBuffer(Func<int> getVolume) { volume = getVolume; }
        public WaveFormat WaveFormat { get; } = new WaveFormat(48000, 16, 2);
        internal double Seconds { get { return Interlocked.Read(ref played) / (double)BytesPerSecond; } }
        internal int TakePeak() { return Interlocked.Exchange(ref peak, 0); }
        internal void WaitForStart(CancellationToken token) {
            lock (gate) {
                while (used < BytesPerSecond / 12 && !finished) { token.ThrowIfCancellationRequested(); Monitor.Wait(gate, 25); }
                token.ThrowIfCancellationRequested();
                if (used == 0) throw new System.IO.InvalidDataException("The selected audio track contains no playable samples.");
            }
        }
        internal void Append(byte[] data, int count, CancellationToken token) {
            int at = 0;
            lock (gate) {
                while (at < count) {
                    token.ThrowIfCancellationRequested();
                    if (used == ring.Length) { Monitor.Wait(gate, 25); continue; }
                    int write = (read + used) % ring.Length;
                    int n = Math.Min(count - at, Math.Min(ring.Length - used, ring.Length - write));
                    Buffer.BlockCopy(data, at, ring, write, n);
                    used += n; at += n;
                    Monitor.PulseAll(gate);
                }
            }
        }
        internal void Finish() { lock (gate) { finished = true; Monitor.PulseAll(gate); } }
        public int Read(byte[] buffer, int offset, int count) {
            int copied, delivered;
            lock (gate) {
                copied = Math.Min(count, used) & ~3;
                int first = Math.Min(copied, ring.Length - read);
                Buffer.BlockCopy(ring, read, buffer, offset, first);
                Buffer.BlockCopy(ring, 0, buffer, offset + first, copied - first);
                read = (read + copied) % ring.Length; used -= copied;
                // A short silent tail lets the final real sample pass through the device
                // even if the receiving application opened the mic before playback.
                int gap = count - copied;
                if (finished) { gap = Math.Min(gap, tailSilence); tailSilence -= gap; }
                delivered = copied + gap;
                if (gap > 0) Array.Clear(buffer, offset + copied, gap);
                Monitor.PulseAll(gate);
            }
            int max = 0, level = Math.Max(0, Math.Min(100, volume()));
            for (int i = offset; i < offset + copied; i += 2) {
                int sample = unchecked((short)(buffer[i] | buffer[i + 1] << 8)) * level / 100;
                buffer[i] = (byte)sample; buffer[i + 1] = (byte)(sample >> 8);
                max = Math.Max(max, Math.Abs(sample));
            }
            if (max != 0) {
                int seen;
                do { seen = Volatile.Read(ref peak); if (max <= seen) break; }
                while (Interlocked.CompareExchange(ref peak, max, seen) != seen);
            }
            Interlocked.Add(ref played, copied);
            return delivered;
        }
    }
}
