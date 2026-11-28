using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace DropMic {
    // Explorer may start several copies while the first window is still opening. Accept file
    // lists off the UI thread and acknowledge them as soon as they enter the playback inbox.
    internal sealed class InstanceInbox : IDisposable {
        const int MaximumPacket = 256 * 1024;
        readonly NamedPipeServerStream server;
        readonly Queue<string[]> pending = new Queue<string[]>();
        readonly HashSet<Guid> received = new HashSet<Guid>();
        readonly Queue<Guid> recent = new Queue<Guid>();
        readonly object gate = new object();
        volatile bool closing;
        MainWindow window;

        internal InstanceInbox(string name, SecurityIdentifier owner, string[] first) {
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
            server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 8192, 8192, security);
            pending.Enqueue(first);
            new Thread(Listen) { IsBackground=true, Name="DropMic file inbox" }.Start();
        }

        internal static byte[] Pack(string[] files) {
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data)) {
                writer.Write(Guid.NewGuid().ToByteArray());
                foreach (string path in files) writer.Write(path);
                writer.Flush();
                return data.ToArray();
            }
        }
        internal static bool TrySend(string name, byte[] packet) {
            try {
                using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Identification)) {
                    pipe.Connect(500);
                    var length = BitConverter.GetBytes(packet.Length);
                    pipe.Write(length, 0, length.Length);
                    pipe.Write(packet, 0, packet.Length);
                    var reply = new byte[1];
                    var read = pipe.ReadAsync(reply, 0, 1);
                    return read.Wait(3000) && read.GetAwaiter().GetResult()==1 && reply[0]==1;
                }
            } catch (TimeoutException) { return false; }
              catch (IOException) { return false; }
              catch (AggregateException ex) when (ex.GetBaseException() is IOException) { return false; }
        }

        void Listen() {
            while (!closing) {
                try {
                    server.WaitForConnection();
                    using (var reader = new BinaryReader(server, System.Text.Encoding.UTF8, true)) {
                        int length = reader.ReadInt32();
                        if (length < 16 || length > MaximumPacket) continue;
                        byte[] packet = reader.ReadBytes(length);
                        if (packet.Length != length) continue;
                        using (var message = new BinaryReader(new MemoryStream(packet, false))) {
                            var id = new Guid(message.ReadBytes(16));
                            var files = new List<string>();
                            while (message.BaseStream.Position < length) files.Add(message.ReadString());
                            Accept(id, files.ToArray());
                        }
                        server.WriteByte(1);
                        server.Flush();
                        server.WaitForPipeDrain();
                    }
                } catch (ObjectDisposedException) { return; }
                  catch (IOException) { }
                  catch (FormatException) { }
                  catch (InvalidOperationException) when (closing) { return; }
                finally {
                    if (!closing) {
                        try { server.Disconnect(); } catch (InvalidOperationException) { } catch (IOException) { }
                    }
                }
            }
        }
        void Accept(Guid id, string[] files) {
            MainWindow target;
            lock (gate) {
                if (closing) throw new IOException("The file inbox is closing.");
                if (!received.Add(id)) return;
                recent.Enqueue(id);
                if (recent.Count > 512) received.Remove(recent.Dequeue());
                pending.Enqueue(files);
                target = window;
            }
            if (target != null) {
                try { target.BeginInvoke(new Action(Drain)); } catch (InvalidOperationException) { }
            }
        }
        internal void Attach(MainWindow target) {
            lock (gate) window = target;
            Drain();
        }
        void Drain() {
            while (!closing) {
                string[] files;
                lock (gate) {
                    if (pending.Count == 0) return;
                    files = pending.Dequeue();
                }
                window.AddFiles(files);
                if (window.WindowState==FormWindowState.Minimized) window.WindowState=FormWindowState.Normal;
                window.Activate();
            }
        }
        public void Dispose() {
            lock (gate) {
                if (closing) return;
                closing=true;
                window=null;
            }
            server.Dispose();
        }
    }
}
