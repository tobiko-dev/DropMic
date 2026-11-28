using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DropMic {
    [DataContract] internal sealed class ProbeResult {
        [DataMember(Name="streams")] public AudioTrack[] Streams { get; set; }
        [DataMember(Name="format")] public ContainerInfo Format { get; set; }
    }
    [DataContract] internal sealed class AudioTrack {
        [DataMember(Name="index")] public int Index { get; set; }
        [DataMember(Name="disposition")] public TrackFlags Flags { get; set; }
    }
    [DataContract] internal sealed class TrackFlags {
        [DataMember(Name="default")] public int Default { get; set; }
    }
    [DataContract] internal sealed class ContainerInfo {
        [DataMember(Name="duration")] public string Duration { get; set; }
    }
    internal sealed class MediaInfo {
        internal int Track;
        internal double Duration;
    }

    internal static class Media {
        internal static string ToolsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Media");
        internal static string Quote(string value) {
            // File paths cannot contain a double quote on Windows. Each input is
            // an existing file, so it cannot end in a directory separator.
            if (value.IndexOf('"') >= 0) throw new IOException("The file path contains an invalid character.");
            return "\"" + value + "\"";
        }
        internal static Process Start(string tool, string arguments) {
            var path = Path.Combine(ToolsDirectory, tool + ".exe");
            if (!File.Exists(path)) throw new FileNotFoundException("The media tools are missing. Extract the complete DropMic package.");
            var info = new ProcessStartInfo(path, arguments) {
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true,
                RedirectStandardError=true, StandardErrorEncoding=Encoding.UTF8
            };
            return Process.Start(info);
        }
        internal static async Task<string> ReadErrorAsync(StreamReader reader) {
            var tail = new StringBuilder();
            var block = new char[1024];
            int n;
            while ((n = await reader.ReadAsync(block, 0, block.Length).ConfigureAwait(false)) != 0) {
                tail.Append(block, 0, n);
                if (tail.Length > 2048) tail.Remove(0, tail.Length - 2048);
            }
            return tail.ToString();
        }
        internal static void End(Process child) {
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
        internal static MediaInfo Inspect(string path, CancellationToken cancel) {
            using (var child = Start("ffprobe", "-v error -protocol_whitelist file,pipe -select_streams a -show_entries stream=index:stream_disposition=default:format=duration -of json -i " + Quote(path)))
            using (var registration = cancel.Register(() => End(child))) {
                var json = child.StandardOutput.ReadToEndAsync();
                var error = ReadErrorAsync(child.StandardError);
                child.WaitForExit();
                Task.WaitAll(json, error);
                cancel.ThrowIfCancellationRequested();
                if (child.ExitCode != 0) throw new InvalidDataException("Couldn’t read this media file. " + LastLine(error.Result));
                var description = new DataContractJsonSerializer(typeof(ProbeResult));
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json.Result))) {
                    var probe = (ProbeResult)description.ReadObject(stream);
                    var tracks = probe.Streams ?? Array.Empty<AudioTrack>();
                    var track = tracks.FirstOrDefault(a => a.Flags?.Default == 1) ?? tracks.FirstOrDefault();
                    if (track == null) throw new InvalidDataException("This file has no audio track.");
                    double.TryParse(probe.Format?.Duration, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration);
                    return new MediaInfo { Track=track.Index, Duration=duration > 0 && !double.IsInfinity(duration) ? duration : 0 };
                }
            }
        }
        internal static string DecodeArguments(string path, int track) {
            return "-hide_banner -nostdin -v error -protocol_whitelist file,pipe -i " + Quote(path)
                + " -map 0:" + track.ToString(CultureInfo.InvariantCulture)
                + " -vn -sn -dn -ac 2 -ar 48000 -c:a pcm_s16le -f s16le pipe:1";
        }
        internal static string LastLine(string message) {
            var line = (message ?? "").Trim().Split('\n').LastOrDefault()?.Trim() ?? "";
            return line.Length <= 220 ? line : line.Substring(0, 220);
        }
    }
}
