using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DropMic {
    internal sealed class MainWindow : Form {
        static readonly Color Ink = Color.FromArgb(25,32,40), Muted = Color.FromArgb(76,91,103);
        static readonly Color Mint = Color.FromArgb(0,106,91), Paper = Color.FromArgb(247,249,250);
        readonly Queue<string> queue = new Queue<string>();
        readonly Label file = new Label(), status = new Label(), time = new Label(), queueTitle = new Label();
        readonly Button drop = new Button(), pause = new Button(), stop = new Button(), retry = new Button();
        readonly ComboBox routePicker = new ComboBox();
        readonly Button setup = new Button();
        MicrophoneRoute route;
        string inputName;
        bool configuring;
        readonly ListBox waiting = new ListBox();
        readonly ProgressBar meter = new ProgressBar(), progress = new ProgressBar();
        readonly TrackBar gain = new TrackBar();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval=100 };
        readonly Label volumeLabel = new Label();
        CancellationTokenSource cancellation;
        Player player;
        string current;
        bool blocked, closing;
        int volume = 100;
        internal MainWindow() {
            Text = "DropMic"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); BackColor = Paper; ForeColor = Ink; Font = new Font("Segoe UI",10);
            AutoScaleMode = AutoScaleMode.Dpi; MinimumSize = new Size(570,560); ClientSize = new Size(640,560);
            StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;
            var root = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(22), RowCount=10, ColumnCount=1 };
            foreach (int size in new[]{40,38,78,36,16,40,39,24,0,35})
                root.RowStyles.Add(size==0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,size));
            Controls.Add(root);
            var header = new Label { Text="DropMic", Font=new Font(Font.FontFamily,21,FontStyle.Bold), Dock=DockStyle.Fill };
            root.Controls.Add(header,0,0);
            SetText(status, "Opening audio devices…", Muted); root.Controls.Add(status,0,1);
            StyleButton(drop, "Drop audio or video here  ·  Browse…"); drop.BackColor=Color.FromArgb(222,242,236);
            drop.ForeColor=Mint; drop.FlatAppearance.BorderColor=Color.FromArgb(116,178,162); drop.Font=new Font(Font.FontFamily,13,FontStyle.Bold);
            drop.Dock=DockStyle.Fill; drop.Margin=new Padding(0,0,0,8); root.Controls.Add(drop,0,2);
            drop.Click += (s,e) => Browse();
            SetText(file, "Ready for a file", Ink); file.AutoEllipsis=true; file.Font=new Font(Font.FontFamily,12,FontStyle.Bold);
            root.Controls.Add(file,0,3);
            progress.Dock=DockStyle.Fill; progress.Maximum=1000; progress.Margin=new Padding(0,2,0,7); root.Controls.Add(progress,0,4);
            var controls = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=1, Margin=Padding.Empty };
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,92)); controls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); root.Controls.Add(controls,0,5);
            StyleButton(pause,"Pause"); StyleButton(stop,"Stop"); controls.Controls.Add(pause,0,0); controls.Controls.Add(stop,1,0);
            SetText(time,"",Muted); time.TextAlign=ContentAlignment.MiddleRight; controls.Controls.Add(time,2,0);
            pause.Click+=(s,e)=> { if (player!=null) { try { player.TogglePause(); } catch(Exception ex) { status.Text=ex.Message; } } };
            stop.Click+=(s,e)=>StopAll();
            var levels = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=1, Margin=Padding.Empty };
            levels.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110)); levels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,63)); levels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,37));
            root.Controls.Add(levels,0,6); SetText(volumeLabel,"Volume  100%",Ink); levels.Controls.Add(volumeLabel,0,0);
            gain.Minimum=0; gain.Maximum=100; gain.Value=100; gain.TickStyle=TickStyle.None; gain.Dock=DockStyle.Fill; gain.AccessibleName="Microphone volume";
            gain.ValueChanged+=(s,e)=>{ Volatile.Write(ref volume,gain.Value); volumeLabel.Text="Volume  " + gain.Value + "%"; };
            levels.Controls.Add(gain,1,0); meter.Maximum=100; meter.Dock=DockStyle.Fill; meter.Margin=new Padding(12,11,0,12); meter.AccessibleName="Outgoing audio level"; levels.Controls.Add(meter,2,0);
            SetText(queueTitle,"Up next",Muted); root.Controls.Add(queueTitle,0,7);
            waiting.Dock=DockStyle.Fill; waiting.IntegralHeight=false; waiting.BorderStyle=BorderStyle.FixedSingle; waiting.HorizontalScrollbar=true; waiting.AccessibleName="Playback queue";
            root.Controls.Add(waiting,0,8);
            var footer = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=1, Margin=Padding.Empty };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,146));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,157));
            root.Controls.Add(footer,0,9);
            route=AudioRoute.Initial(); inputName=AudioRoute.InputName(route);
            routePicker.DropDownStyle=ComboBoxStyle.DropDownList; routePicker.Dock=DockStyle.Fill;
            routePicker.AccessibleName="Microphone driver";
            routePicker.Items.AddRange(new object[] { "Virtual Audio Cable", "DropMic driver" });
            routePicker.SelectedIndex=(int)route; footer.Controls.Add(routePicker,0,0);
            routePicker.SelectedIndexChanged+=(s,e)=> {
                route=(MicrophoneRoute)routePicker.SelectedIndex; inputName=AudioRoute.InputName(route);
                AudioRoute.Remember(route); CheckRoute();
            };
            StyleButton(setup,"Set up VAC Lite…"); footer.Controls.Add(setup,1,0); setup.Click+=(s,e)=>SetUpCable();
            StyleButton(retry,"Check microphone"); footer.Controls.Add(retry,2,0); retry.Click+=(s,e)=>CheckRoute();
            foreach (Control target in new Control[] { this, root, drop, waiting, file, status }) {
                target.AllowDrop = true;
                target.DragEnter += (s,e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop)
                    ? DragDropEffects.Copy : DragDropEffects.None;
                target.DragDrop += (s,e) => AddFiles((string[])e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>());
            }
            Shown+=(s,e)=>CheckRoute();
            timer.Tick+=(s,e)=>RefreshPlayback(); timer.Start(); RefreshQueue(); RefreshPlayback();
            FormClosing+=(s,e)=>{ closing=true; timer.Stop(); cancellation?.Cancel(); };
            FormClosed+=(s,e)=>timer.Dispose();
        }
        static void SetText(Label l,string text,Color c) {
            l.Text=text; l.Dock=DockStyle.Fill; l.ForeColor=c; l.TextAlign=ContentAlignment.MiddleLeft; l.Margin=Padding.Empty; l.AutoEllipsis=true;
        }
        static void StyleButton(Button b,string text) {
            b.Text=text; b.Dock=DockStyle.Fill; b.FlatStyle=FlatStyle.Flat; b.AutoSize=false; b.Height=29; b.ForeColor=Ink;
            b.BackColor=Color.White; b.FlatAppearance.BorderColor=Color.FromArgb(182,193,198); b.Cursor=Cursors.Hand;
        }
        void Browse() {
            using (var pick=new OpenFileDialog { Multiselect=true, Filter="Audio and video|*.*", Title="Choose audio or video files" })
                if (pick.ShowDialog(this)==DialogResult.OK) AddFiles(pick.FileNames);
        }
        internal void AddFiles(IEnumerable<string> paths) {
            var incoming=paths.ToList(); if (incoming.Count==0) return;
            int skipped=0;
            foreach(var path in incoming) { if (File.Exists(path)) queue.Enqueue(Path.GetFullPath(path)); else ++skipped; }
            if (skipped>0) status.Text="Drop individual audio or video files.";
            RefreshQueue(); if (blocked) CheckRoute(); else StartNext();
        }
        void CheckRoute() {
            if(player!=null || configuring) return;
            try {
                using(var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator())
                using(AudioRoute.Find(devices,NAudio.CoreAudioApi.DataFlow.Render,route))
                using(var mic=AudioRoute.Find(devices,NAudio.CoreAudioApi.DataFlow.Capture,route)) { inputName=mic.FriendlyName; }
                status.Text="Ready  ·  Select "+inputName+" as the input in your other app.";
                status.ForeColor=Mint; blocked=false; RefreshPlayback(); StartNext();
            } catch(Exception ex) {
                blocked=true; status.ForeColor=Color.FromArgb(140,79,24);
                status.Text=route==MicrophoneRoute.VirtualCable ? "Microphone unavailable  ·  Choose Set up VAC Lite to get started." :
                    "DropMic driver unavailable  ·  Install it on a configured driver test PC.";
                errors.SetToolTip(status,ex.Message); RefreshPlayback();
            }
        }
        async void SetUpCable() {
            if (configuring || player!=null || route!=MicrophoneRoute.VirtualCable) return;
            if (!CableSetup.Included) {
                if(MessageBox.Show(this,"Open the official VAC Lite download page? After installing it, choose Check microphone.",
                    "Microphone setup",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                    Process.Start(new ProcessStartInfo(CableSetup.DownloadPage){UseShellExecute=true});
                return;
            }
            if (MessageBox.Show(this,"Open Eugene Muzychenko’s signed VAC Lite 4.71 installer? It creates Line 1 for your calls and recordings. " +
                    "VAC Lite is free for personal, noncommercial home use. For commercial use, select an appropriately licensed VAC installation.",
                    "Set up a microphone",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK) return;
            configuring=true; status.ForeColor=Muted; status.Text="Waiting for microphone setup…"; RefreshPlayback();
            string error=null;
            try { await Task.Run((Action)CableSetup.Install); }
            catch(System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode==1223) { error="Microphone setup was canceled."; }
            catch(Exception ex) { error=ex.Message; }
            finally { configuring=false; }
            if(closing) return;
            CheckRoute();
            if(error!=null && blocked) { status.Text=error; errors.SetToolTip(status,error); }
        }
        void RefreshQueue() {
            waiting.BeginUpdate(); waiting.Items.Clear();
            foreach(var q in queue) waiting.Items.Add(Path.GetFileName(q));
            waiting.EndUpdate(); queueTitle.Text="Up next  ·  "+queue.Count;
        }
        async void StartNext() {
            if(closing || configuring || blocked || cancellation!=null || queue.Count==0) return;
            var path=queue.Dequeue(); var job=new Player(); var tokenSource=new CancellationTokenSource();
            player=job; cancellation=tokenSource; current=path; file.Text=Path.GetFileName(path);
            status.ForeColor=Muted; status.Text="Opening file…"; RefreshQueue(); RefreshPlayback();
            try {
                var selectedRoute=route;
                await Task.Run(()=>job.Run(path,selectedRoute,()=>Volatile.Read(ref volume),tokenSource.Token));
                if (!closing && !tokenSource.IsCancellationRequested) { status.ForeColor=Mint; status.Text="Playback finished."; }
            } catch(OperationCanceledException) when(tokenSource.IsCancellationRequested) { }
            catch(Exception ex) {
                if(!closing && !tokenSource.IsCancellationRequested) {
                    status.ForeColor=Color.FromArgb(140,79,24); status.Text=ex.Message;
                    if(ex is RouteUnavailable || ex is System.Runtime.InteropServices.COMException) {
                        blocked=true;
                        var rest=queue.ToArray(); queue.Clear(); queue.Enqueue(path); foreach(var q in rest) queue.Enqueue(q);
                    } else { waiting.AccessibleDescription=ex.Message; errors.SetToolTip(status,Path.GetFileName(path)+" — "+ex.Message); }
                }
            } finally {
                tokenSource.Dispose(); cancellation=null; player=null; current=null;
                if(!closing) { RefreshQueue(); RefreshPlayback(); if(!blocked && queue.Count>0) BeginInvoke(new Action(StartNext)); }
            }
        }
        readonly ToolTip errors = new ToolTip();
        void StopAll() {
            queue.Clear(); RefreshQueue(); cancellation?.Cancel();
            status.ForeColor=Muted; status.Text="Stopped."; file.Text="Ready for a file"; RefreshPlayback();
        }
        static string Clock(double seconds) {
            if(seconds<0 || seconds>TimeSpan.MaxValue.TotalSeconds || double.IsNaN(seconds)) return "–";
            var t=TimeSpan.FromSeconds(seconds); return t.TotalHours>=1?t.ToString(@"h\:mm\:ss"):t.ToString(@"m\:ss");
        }
        void RefreshPlayback() {
            var job=player; var pcm=job?.Buffer; bool live=job!=null && cancellation!=null && !cancellation.IsCancellationRequested;
            pause.Enabled=live; stop.Enabled=live||queue.Count>0; retry.Enabled=job==null && !configuring;
            routePicker.Enabled=job==null && !configuring;
            setup.Visible=route==MicrophoneRoute.VirtualCable && blocked;
            setup.Enabled=job==null && !configuring;
            pause.Text=live && job.IsPaused ? "Resume" : "Pause";
            if (!live || pcm==null) { meter.Value=0; progress.Value=0; time.Text=""; return; }
            double sec=pcm.Seconds, end=job.Duration;
            if(current!=null && (status.Text=="Opening file…" || status.Text.StartsWith("Sending ") || status.Text=="Paused.")) {
                status.ForeColor=Mint; status.Text=job.IsPaused?"Paused.":"Sending to "+inputName;
            }
            time.Text=Clock(sec)+(end>0?"  /  "+Clock(end):"");
            progress.Value=end<=0?0:(int)Math.Min(1000,sec/end*1000);
            meter.Value=job.IsPaused?0:Math.Min(100,(int)(100*Math.Sqrt(pcm.TakePeak()/32768.0)));
        }
        protected override void Dispose(bool disposing) { if(disposing) errors.Dispose(); base.Dispose(disposing); }
    }
}
