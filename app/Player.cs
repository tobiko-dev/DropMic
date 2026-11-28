using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DropMic {
    internal sealed class RouteUnavailable : Exception {
        internal RouteUnavailable(string message) : base(message) { }
    }

    internal sealed class Player {
        private readonly object gate = new object();
        private WasapiOut output;
        private bool paused;
        internal ClipBuffer Buffer { get; private set; }
        internal double Duration { get; private set; }
        internal bool IsPaused { get { lock (gate) return paused; } }
        internal void TogglePause() {
            lock (gate) {
                paused = !paused;
                if (output != null) { if (paused) output.Pause(); else output.Play(); }
            }
        }
        internal void Run(string path, MicrophoneRoute route, Func<int> volume, CancellationToken token) {
            using (var deviceList = new MMDeviceEnumerator())
            using (var send = AudioRoute.Find(deviceList, DataFlow.Render, route))
            using (var mic = AudioRoute.Find(deviceList, DataFlow.Capture, route)) {
                var media = Media.Inspect(path, token);
                Duration = media.Duration;
                var buffer = new ClipBuffer(volume);
                Buffer = buffer;
                using (var decodeCancel = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var speaker = new WasapiOut(send, AudioClientShareMode.Shared, true, 40))
                using (var child = Media.Start("ffmpeg", Media.DecodeArguments(path, media.Track)))
                using (decodeCancel.Token.Register(() => Media.End(child)))
                using (var ended = new ManualResetEventSlim()) {
                    Exception playbackError = null;
                    var stderr = Media.ReadErrorAsync(child.StandardError);
                    var producer = Task.Run(() => {
                        try {
                            var bytes = new byte[16384]; int n;
                            while ((n = child.StandardOutput.BaseStream.Read(bytes, 0, bytes.Length)) > 0)
                                buffer.Append(bytes, n, decodeCancel.Token);
                            child.WaitForExit();
                            decodeCancel.Token.ThrowIfCancellationRequested();
                            if (child.ExitCode != 0) throw new InvalidDataException("Audio decoding failed. " + Media.LastLine(stderr.GetAwaiter().GetResult()));
                        } finally { buffer.Finish(); }
                    });
                    try {
                        try { buffer.WaitForStart(token); }
                        catch (InvalidDataException) { producer.GetAwaiter().GetResult(); throw; }
                        speaker.PlaybackStopped += (s,e) => { playbackError = e.Exception; ended.Set(); };
                        speaker.Init(buffer);
                        lock (gate) {
                            token.ThrowIfCancellationRequested();
                            output = speaker;
                            // Priming while paused is allowed. Play() starts the audio thread.
                            if (!paused) speaker.Play();
                        }
                        ended.Wait(token);
                        if (playbackError != null) throw new RouteUnavailable("Microphone playback stopped. " + playbackError.Message);
                        producer.GetAwaiter().GetResult();
                    } finally {
                        decodeCancel.Cancel();
                        lock (gate) { output = null; speaker.Stop(); }
                        try { producer.GetAwaiter().GetResult(); } catch (Exception) { /* Preserve the primary playback or cancellation result. */ }
                    }
                }
            }
        }
    }
}
