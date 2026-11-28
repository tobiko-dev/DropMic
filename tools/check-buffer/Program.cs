using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DropMic {
    internal static class Program {
        private static void Require(bool condition, string message) {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void CheckRoundTrip(byte[] source) {
            var buffer = new ClipBuffer(() => 100);
            // Each group fits in the ring. Odd pieces straddle both sample and frame boundaries.
            var part = new byte[157];
            var block = new byte[400];
            var actual = new List<byte>();
            int sent = 0;
            while (sent < source.Length) {
                int end = Math.Min(source.Length, sent + ClipBuffer.BytesPerSecond / 10);
                while (sent < end) {
                    int count = Math.Min(part.Length, end - sent);
                    Array.Copy(source, sent, part, 0, count);
                    buffer.Append(part, count, CancellationToken.None);
                    sent += count;
                }
                if (actual.Count == 0) buffer.WaitForStart(CancellationToken.None);
                if (sent == source.Length) buffer.Finish();
                while (actual.Count < end) {
                    int count = Math.Min(block.Length, end - actual.Count);
                    Require(buffer.Read(block, 0, count) == count, "Unexpected short read");
                    actual.AddRange(block.Take(count));
                }
            }
            int tail;
            while ((tail = buffer.Read(block, 0, block.Length)) != 0) actual.AddRange(block.Take(tail));
            Require(actual.Take(source.Length).SequenceEqual(source), "PCM changed during the round trip");
            Require(actual.Count == source.Length + ClipBuffer.BytesPerSecond / 8 &&
                    actual.Skip(source.Length).All(b => b == 0), "Unexpected end-of-file silence");
        }

        private static void CheckCancellation(byte[] source) {
            var buffer = new ClipBuffer(() => 100);
            using (var stop = new CancellationTokenSource()) {
                var writer = Task.Run(() => {
                    try { buffer.Append(source, source.Length, stop.Token); }
                    catch (OperationCanceledException) { return true; }
                    return false;
                });
                buffer.WaitForStart(CancellationToken.None);
                stop.Cancel();
                Require(writer.Wait(5000) && writer.Result, "Full buffer did not release its canceled writer");
            }
        }

        private static void CheckGain(byte[] source) {
            var block = new byte[40];
            var muted = new ClipBuffer(() => 0);
            muted.Append(source, block.Length, CancellationToken.None);
            muted.Finish();
            Require(muted.Read(block, 0, block.Length) == block.Length && block.All(b => b == 0), "Mute failed");

            var half = new ClipBuffer(() => 50);
            half.Append(new byte[] { 0, 64, 0, 192 }, 4, CancellationToken.None);
            half.Finish();
            half.Read(block, 0, 4);
            Require(BitConverter.ToInt16(block, 0) == 8192 && BitConverter.ToInt16(block, 2) == -8192,
                    "Gain changed the sign or level of a stereo sample");
        }

        private static void ExpectInvalidAudio(Action check) {
            try { check(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("An empty audio stream was accepted");
        }

        private static void CheckMedia(string tools, string clips) {
            Media.ToolsDirectory = Path.GetFullPath(tools);
            var tracks = new Dictionary<string, int> {
                ["01 Voice sample.mp3"] = 0, ["02 Video sample.mp4"] = 1,
                ["03 Multitrack sample.mkv"] = 2, ["05 Renamed clip.bin"] = 0,
                ["06 Controls.flac"] = 0, ["07 눈꽃 & 夜の声.mp3"] = 0
            };
            foreach (var track in tracks) {
                var info = Media.Inspect(Path.Combine(clips, track.Key), CancellationToken.None);
                Require(info.Track == track.Value, "Unexpected audio track in " + track.Key);
            }
            ExpectInvalidAudio(() => Media.Inspect(Path.Combine(clips, "04 Silent video.mp4"), CancellationToken.None));
        }

        private static int Main(string[] args) {
            if (args.Length != 0 && args.Length != 2) {
                Console.Error.WriteLine("Usage: ClipTests [media-tools-directory fixture-directory]");
                return 2;
            }
            var source = new byte[ClipBuffer.BytesPerSecond * 3];
            new Random(1234).NextBytes(source);
            CheckRoundTrip(source);
            CheckCancellation(source);
            CheckGain(source);
            var empty = new ClipBuffer(() => 100);
            empty.Finish();
            ExpectInvalidAudio(() => empty.WaitForStart(CancellationToken.None));
            Console.WriteLine("PASS PCM identity, ring wrap, EOF silence, cancellation, gain and empty streams");
            if (args.Length == 2) {
                CheckMedia(args[0], args[1]);
                Console.WriteLine("PASS audio track selection, renamed and Unicode files, and video-only rejection");
            }
            return 0;
        }
    }
}
