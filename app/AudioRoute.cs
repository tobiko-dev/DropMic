using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace DropMic {
    internal enum MicrophoneRoute { VirtualCable, Native }

    internal static class AudioRoute {
        private const string Preferences = @"HKEY_CURRENT_USER\Software\DropMic";
        private static readonly PropertyKey Role = new PropertyKey(new Guid("e820bea6-e29d-447e-a333-af0cd182bd1c"), 2);
        private static readonly PropertyKey Description = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
        internal const string CableInput = "Line 1 (Virtual Audio Cable)";
        internal const string NativeInput = "DropMic Microphone";
        internal static string InputName(MicrophoneRoute route) => route == MicrophoneRoute.Native ? NativeInput : CableInput;
        internal static MicrophoneRoute Initial() {
            try {
                var stored = Registry.GetValue(Preferences, "Microphone", null) as string;
                if (stored == "Native") return MicrophoneRoute.Native;
                if (stored == "VirtualCable") return MicrophoneRoute.VirtualCable;
                using (var devices = new MMDeviceEnumerator())
                using (Find(devices, DataFlow.Render, MicrophoneRoute.Native))
                using (Find(devices, DataFlow.Capture, MicrophoneRoute.Native)) return MicrophoneRoute.Native;
            } catch (Exception) { return MicrophoneRoute.VirtualCable; }
        }
        internal static void Remember(MicrophoneRoute route) {
            try { Registry.SetValue(Preferences, "Microphone", route.ToString()); }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
        }
        internal static MMDevice Find(MMDeviceEnumerator enumerator, DataFlow flow, MicrophoneRoute route) {
            string role = flow == DataFlow.Render ? "DropMic.Send.v1" : "DropMic.Capture.v1";
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)) {
                try {
                    var props = device.Properties;
                    if (route == MicrophoneRoute.Native) {
                        if (props.Contains(Role) && Equals(props[Role].Value, role)) return device;
                        if (String.Equals(device.DeviceFriendlyName, "DropMic Audio", StringComparison.OrdinalIgnoreCase)) return device;
                    } else if (IsCableOne(device.DeviceFriendlyName, device.FriendlyName,
                               props.Contains(Description) ? props[Description].Value as string : null)) return device;
                } catch (COMException) { }
                device.Dispose();
            }
            throw new RouteUnavailable(InputName(route) + " is unavailable.");
        }
        internal static bool IsCableOne(string adapter, string endpoint, string description) {
            return String.Equals(adapter, "Virtual Audio Cable", StringComparison.OrdinalIgnoreCase)
                && (String.Equals(endpoint, CableInput, StringComparison.OrdinalIgnoreCase)
                    || String.Equals(description, "Line 1", StringComparison.OrdinalIgnoreCase));
        }
    }

    internal static class CableSetup {
        private const string ArchiveHash = "1ed42a7e763bf6237438fb62191ae88b2922f014b37658b29d7801d72c9d5357";
        internal const string DownloadPage = "https://vac.muzychenko.net/en/download.htm";
        internal static bool Included => File.Exists(Archive);
        private static string Archive => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Microphone", "vac471lite.zip");
        internal static void Install() {
            using (var hash = SHA256.Create())
            using (var input = File.OpenRead(Archive)) {
                var digest = BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
                if (!digest.Equals(ArchiveHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The microphone package failed its integrity check. Extract a fresh copy of DropMic.");
                input.Position = 0;
                string temp = Path.Combine(Path.GetTempPath(), "DropMic-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                try {
                    using (var archive = new ZipArchive(input, ZipArchiveMode.Read, true)) archive.ExtractToDirectory(temp);
                    using (var setup = Process.Start(new ProcessStartInfo(Path.Combine(temp, "setup64.exe")) {
                           WorkingDirectory = temp, UseShellExecute = true, Verb = "runas" })) {
                        if (setup == null) throw new IOException("Windows could not launch microphone setup.");
                        setup.WaitForExit();
                        if (setup.ExitCode != 0) throw new IOException("Microphone setup exited with code " + setup.ExitCode + ".");
                    }
                } finally {
                    try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
