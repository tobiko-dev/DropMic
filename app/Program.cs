using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace DropMic {
    internal static class Program {
        [STAThread] private static int Main(string[] args) {
            try {
                var files = args.Select(p => {
                    try { return Path.GetFullPath(p); } catch (ArgumentException) { return p; }
                }).ToArray();
                SecurityIdentifier owner;
                using (var identity = WindowsIdentity.GetCurrent()) owner = identity.User;
                int session;
                using (var process = Process.GetCurrentProcess()) session = process.SessionId;
                string name = "DropMic.Files." + session + "." + owner.Value;
                byte[] request = InstanceInbox.Pack(files);
                using (var primary = new Mutex(false, @"Local\" + name)) {
                    var timer = Stopwatch.StartNew();
                    do {
                        bool owns;
                        try { owns=primary.WaitOne(0); } catch (AbandonedMutexException) { owns=true; }
                        if (owns) {
                            try {
                                using (var inbox = new InstanceInbox(name, owner, files)) {
                                    Application.EnableVisualStyles();
                                    Application.SetCompatibleTextRenderingDefault(false);
                                    using (var window = new MainWindow()) {
                                        window.Shown += (s,e) => inbox.Attach(window);
                                        window.FormClosed += (s,e) => inbox.Dispose();
                                        Application.Run(window);
                                    }
                                }
                            } finally { primary.ReleaseMutex(); }
                            return 0;
                        }
                        if (InstanceInbox.TrySend(name, request)) return 0;
                        Thread.Sleep(80);
                    } while (timer.Elapsed.TotalSeconds < 30);
                }
                throw new IOException("The open DropMic window could not receive the files. Drop them directly onto its file area.");
            } catch (Exception ex) {
                MessageBox.Show(ex.Message, "DropMic", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
