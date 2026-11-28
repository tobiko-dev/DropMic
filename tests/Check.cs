using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Specialized;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NAudio.CoreAudioApi;
using Microsoft.Win32;
using NAudio.Wave;

namespace DropMic {
    internal static class Check {
        static readonly double[] Tones={440,733,1199,270,1750,993,1541};
        static readonly object Gate=new object();
        static readonly List<float> Samples=new List<float>();
        static readonly List<int> Classified=new List<int>();
        static int classifiedSamples;
        static string Root=AppDomain.CurrentDomain.BaseDirectory;
        static int SampleRate;
        static bool CheckCable;
        static Process RunningApp;
        delegate bool EnumProc(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,EnumProc proc,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageTimeoutW")]
        static extern IntPtr ReadWindowText(IntPtr window,int message,UIntPtr capacity,StringBuilder text,
                                             int options,uint timeout,out UIntPtr result);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr w,IntPtr l);
        static string Caption(IntPtr window) {
            var text=new StringBuilder(512);
            ReadWindowText(window,0x000D,(UIntPtr)text.Capacity,text,2,1200,out _);
            return text.ToString();
        }
        static string Clip(string prefix) { return Directory.GetFiles(Path.Combine(Root,"Clips"),prefix+"*").Single(); }
        static void Require(bool test,string message) { if(!test) throw new Exception(message); }
        static void InspectFiles() {
            foreach(var prefix in new[]{"01","02","03","05","07"}) {
                var path=Clip(prefix); var media=Media.Inspect(path,CancellationToken.None);
                Require(media.Track==(prefix=="02"?1:prefix=="03"?2:0),"Unexpected selected stream for "+prefix);
                using(var child=Media.Start("ffmpeg",Media.DecodeArguments(path,media.Track))) {
                    var error=child.StandardError.ReadToEndAsync();
                    using(var pcm=new MemoryStream()) {
                        child.StandardOutput.BaseStream.CopyTo(pcm); child.WaitForExit();
                        Require(child.ExitCode==0 && pcm.Length>160000 && pcm.Length<191000,"Bad PCM "+error.Result);
                        var bytes=pcm.ToArray(); var sample=new float[bytes.Length/4];
                        for(int i=0;i<sample.Length;i++)sample[i]=BitConverter.ToInt16(bytes,i*4)/32768f;
                        int id=Classify(sample,12000,1920,48000);
                        Require(id==(prefix=="02"?1:prefix=="03"?2:0),"Wrong sound in "+prefix);
                        Console.WriteLine("Decoded "+Path.GetFileName(path)+" | stream "+media.Track+" | "+sample.Length+" stereo frames");
                    }
                }
            }
            try { Media.Inspect(Clip("04"),CancellationToken.None); throw new Exception("Video-only input accepted"); }
            catch(InvalidDataException e) { Console.WriteLine("Video-only file: "+e.Message); }
        }
        static int Classify(float[] data,int start,int count,int rate) {
            double energy=0;
            for(int sample=0;sample<count;sample++) energy+=data[start+sample]*data[start+sample];
            if(energy/count<0.0001) return -1;
            double best=0;int result=-1;
            for(int i=0;i<Tones.Length;++i) {
                double prior=0, older=0, coefficient=2*Math.Cos(2*Math.PI*Tones[i]/rate);
                for(int j=0;j<count;j++) {
                    double next=data[start+j]+coefficient*prior-older;
                    older=prior; prior=next;
                }
                double amplitude=2*Math.Sqrt(Math.Max(0,prior*prior+older*older-coefficient*prior*older))/count;
                if(amplitude>0.012 && amplitude>best) { best=amplitude;result=i; }
            }
            // Reject system sounds, speech and noise. A test tone accounts for most of the energy in a window.
            return best*best*count >= 1.25*energy ? result : -1;
        }
        static MMDevice Find(MMDeviceEnumerator e,DataFlow flow) {
            var role=new PropertyKey(new Guid("e820bea6-e29d-447e-a333-af0cd182bd1c"),2);
            foreach(var d in e.EnumerateAudioEndPoints(flow,DeviceState.Active)) {
                Console.WriteLine("Device "+flow+" | "+d.FriendlyName+" | "+d.DeviceFriendlyName);
                var p=d.Properties;
                if(CheckCable && d.DeviceFriendlyName.Equals("Virtual Audio Cable",StringComparison.OrdinalIgnoreCase) &&
                      d.FriendlyName.Equals("Line 1 (Virtual Audio Cable)",StringComparison.OrdinalIgnoreCase)) return d;
                if(!CheckCable && ((p.Contains(role) && Equals(p[role].Value,flow==DataFlow.Capture?"DropMic.Capture.v1":"DropMic.Send.v1"))
                        || d.DeviceFriendlyName.Equals("DropMic Audio",StringComparison.OrdinalIgnoreCase))) return d;
                d.Dispose();
            }
            throw new Exception("Missing "+flow+" endpoint");
        }
        static Process Launch(params string[] paths) {
            var result=Process.Start(new ProcessStartInfo(Path.Combine(Root,"DropMic.exe"),String.Join(" ",paths.Select(Media.Quote))) {UseShellExecute=false});
            return result;
        }
        static void Forward(params string[] paths) {
            using(var call=Launch(paths)) {
                Require(call.WaitForExit(55000),"The shortcut launch did not acknowledge the file queue.");
                Require(call.ExitCode==0,"The shortcut launch failed with code "+call.ExitCode);
            }
        }
        static List<int> Analyze() {
            int block=SampleRate/50; float[] fresh;
            lock(Gate) {
                int count=(Samples.Count-classifiedSamples)/block*block;
                fresh=new float[count]; Samples.CopyTo(classifiedSamples,fresh,0,count);
                classifiedSamples+=count;
            }
            for(int offset=0;offset<fresh.Length;offset+=block) Classified.Add(Classify(fresh,offset,block,SampleRate));
            return new List<int>(Classified);
        }
        static void WaitForTone(int id,int minWindows=8) {
            var timer=Stopwatch.StartNew();
            do { Thread.Sleep(250); if(Analyze().Count(x=>x==id)>=minWindows)return; } while(timer.Elapsed.TotalSeconds<90);
            if (RunningApp!=null && !RunningApp.HasExited) {
                RunningApp.Refresh(); EnumChildWindows(RunningApp.MainWindowHandle,(handle,data)=>{
                    var msg=Caption(handle);
                    if(msg.Length>0) Console.WriteLine("Player control | "+msg);return true;},IntPtr.Zero);
            } else if(RunningApp!=null) Console.WriteLine("Player exited with code "+RunningApp.ExitCode);
            var observed=Analyze(); float peak=0;
            lock(Gate) foreach(var sample in Samples) peak=Math.Max(peak,Math.Abs(sample));
            Console.WriteLine("Peak captured level "+peak+"; tone window counts "+string.Join("/",Enumerable.Range(0,Tones.Length).Select(t=>observed.Count(x=>x==t))));
            throw new Exception("Timeout waiting for "+Tones[id]+" Hz. Windows captured "+observed.Count+" windows");
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Bounds bounds);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
        static IntPtr WaitForDropTarget(Process app) {
            var timer=Stopwatch.StartNew();
            while(timer.Elapsed.TotalMinutes<3) {
                if(app.HasExited) throw new Exception("Player exited before opening a window, code "+app.ExitCode);
                app.Refresh(); IntPtr window=app.MainWindowHandle, target=IntPtr.Zero;
                bool ready=false;
                if(window!=IntPtr.Zero) EnumChildWindows(window,(control,unused)=>{
                    var value=Caption(control);
                    if(value.StartsWith("Ready  ",StringComparison.Ordinal)) ready=true;
                    if(value.StartsWith("Drop audio or video",StringComparison.Ordinal)) target=control;
                    return true;
                },IntPtr.Zero);
                if(ready && target!=IntPtr.Zero) return target;
                Thread.Sleep(500);
            }
            throw new Exception("The player did not report a ready recording device.");
        }
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flag);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr order,int x,int y,int w,int h,uint flags);
        static void DropFile(IntPtr target,string path) {
            IntPtr window=GetAncestor(target,2);
            // Explorer can only deliver the drop to the window that is actually visible at the cursor.
            // Keep this test's player above the test console, which may acquire focus during startup.
            Require(SetWindowPos(window,(IntPtr)(-1),0,0,0,0,0x53),"Cannot show the player above the test console.");
            try { DropOnVisiblePlayer(target,window,path); }
            finally { SetWindowPos(window,(IntPtr)(-2),0,0,0,0,0x13); }
            var timer=Stopwatch.StartNew(); bool received=false;
            while(!received && timer.Elapsed.TotalSeconds<15) {
                EnumChildWindows(window,(control,unused)=>{
                    if(Caption(control)==Path.GetFileName(path)) received=true;
                    return !received;
                },IntPtr.Zero);
                if(!received) Thread.Sleep(150);
            }
            Require(received,"The visible player did not acknowledge the dropped filename.");
            Console.WriteLine("Windows delivered the MP3 file drop to the visible player.");
        }
        static void DropOnVisiblePlayer(IntPtr target,IntPtr window,string path) {
            Require(GetWindowRect(target,out var rect),"Cannot locate the file drop area.");
            var destination=new Point((rect.Left+rect.Right)/2,(rect.Top+rect.Bottom)/2);
            var data=new DataObject(); data.SetFileDropList(new StringCollection { path });
            // Emulate an Explorer OLE drag from a small source window outside the destination.
            using(var source=new Form { FormBorderStyle=FormBorderStyle.None, StartPosition=FormStartPosition.Manual,
                  Bounds=new Rectangle(2,2,48,48), ShowInTaskbar=false, TopMost=true }) {
                Application.OleRequired();
                source.Show(); source.Activate(); Application.DoEvents();
                Require(GetAncestor(WindowFromPoint(destination),2)==window,"Another window covers the file drop area.");
                SetCursorPos(18,18); Thread.Sleep(150);
                mouse_event(2,0,0,0,UIntPtr.Zero);
                var press=Stopwatch.StartNew();
                while((GetAsyncKeyState(1)&0x8000)==0 && press.ElapsedMilliseconds<3000) {
                    Application.DoEvents(); Thread.Sleep(30);
                }
                Application.DoEvents();
                using(var entered=new ManualResetEventSlim())
                using(var accepted=new ManualResetEventSlim()) {
                    source.QueryContinueDrag+=(s,e)=>entered.Set();
                    source.GiveFeedback+=(s,e)=>{
                        entered.Set(); if((e.Effect&DragDropEffects.Copy)!=0)accepted.Set();
                    };
                    var mover=new Thread(()=>{
                        entered.Wait(12000);
                        var movement=Stopwatch.StartNew();
                        int iteration=0;
                        while(movement.Elapsed.TotalSeconds<22) {
                            SetCursorPos(destination.X+(iteration++%2),destination.Y);
                            if(accepted.Wait(200)) break;
                        }
                        Thread.Sleep(250);
                        mouse_event(4,0,0,0,UIntPtr.Zero);
                    }) { IsBackground=true };
                    mover.Start(); DragDropEffects effect;
                    try { effect=source.DoDragDrop(data,DragDropEffects.Copy); }
                    finally { mover.Join(); mouse_event(4,0,0,0,UIntPtr.Zero); }
                    if(effect!=DragDropEffects.Copy) {
                        Console.WriteLine("OLE result "+effect+" | entered "+entered.IsSet+" | saw Copy "+accepted.IsSet+
                            " | destination "+destination+" | window there: "+Caption(WindowFromPoint(destination)));
                        throw new Exception("Windows did not deliver the OLE file drop to DropMic.");
                    }
                }
            }
        }
        static bool Click(Process app,string text) {
            app.Refresh();var h=app.MainWindowHandle;IntPtr found=IntPtr.Zero;
            EnumChildWindows(h,(w,p)=>{var title=Caption(w);
                if(title==text && IsWindowEnabled(w)){found=w;return false;} return true;},IntPtr.Zero);
            if(found==IntPtr.Zero)return false;
            SendMessage(found,0xF5,IntPtr.Zero,IntPtr.Zero);return true;
        }
        static void Capture(object sender,WaveInEventArgs e) {
            var format=((WasapiCapture)sender).WaveFormat;
            bool isFloat=format.Encoding==WaveFormatEncoding.IeeeFloat ||
                (format is WaveFormatExtensible ext && ext.SubFormat==new Guid("00000003-0000-0010-8000-00aa00389b71"));
            int size=format.BitsPerSample/8;
            lock(Gate) for(int i=0;i<e.BytesRecorded;i+=format.BlockAlign) {
                float v;
                if(isFloat) v=BitConverter.ToSingle(e.Buffer,i);
                else if(size==2)v=BitConverter.ToInt16(e.Buffer,i)/32768f;
                else if(size==4)v=BitConverter.ToInt32(e.Buffer,i)/2147483648f;
                else throw new Exception("Unexpected capture sample format "+format);
                Samples.Add(v);
            }
        }
        static void TestMic() {
            using(var devices=new MMDeviceEnumerator())
            using(var mic=Find(devices,DataFlow.Capture))
            using(var route=Find(devices,DataFlow.Render))
            using(var recorder=new WasapiCapture(mic)) {
                Console.WriteLine("Independent WASAPI recording "+recorder.WaveFormat);
                SampleRate=recorder.WaveFormat.SampleRate;
                recorder.DataAvailable+=Capture;
                recorder.RecordingStopped+=(s,e)=>{if(e.Exception!=null)Console.WriteLine("Capture stopped "+e.Exception);};
                using(var app=Launch()) {
                    try {
                        RunningApp=app;
                        IntPtr target=WaitForDropTarget(app);
                        Console.WriteLine("Player ready on the selected microphone.");
                        recorder.StartRecording(); Thread.Sleep(700);
                        DropFile(target,Clip("01"));
                        WaitForTone(0);Thread.Sleep(1350);
                        Forward(Clip("02"),Clip("03"));
                        WaitForTone(1); WaitForTone(2); Thread.Sleep(1000);
                        var windows=Analyze();
                        var first=windows.FindIndex(x=>x==0);var middle=windows.FindIndex(x=>x==1);var last=windows.FindIndex(x=>x==2);
                        Console.WriteLine("Capture windows at 440/733/1199 Hz: "+string.Join("/",new[]{0,1,2}.Select(id=>windows.Count(x=>x==id))));
                        Require(first>=0 && middle>first && last>middle,"Queue order failed");
                        Require(windows.Take(first).Count(x=>x==5)>=2 && windows.Skip(first).Take(middle-first).Count(x=>x==6)>=2,
                            "Missing beginning or end marker in the MP3 recording");
                        Require(windows.Count(x=>x==0)>=21 && windows.Count(x=>x==1)>=32 && windows.Count(x=>x==2)>=32,
                            "Captured audio was materially shorter than its source");
                        Require(windows.Skip(first).Take(middle-first).Count(x=>x<0)>=10,"Missing silence between separate drops");
                        int endOfMkv=windows.FindLastIndex(x=>x==2);
                        int wrongTrack=windows.Skip(last).Take(endOfMkv-last+1).Count(x=>x==3);
                        Console.WriteLine("270 Hz windows during MKV playback: "+wrongTrack);
                        Require(wrongTrack==0,"Wrong MKV audio track");
                        Require(windows.Skip(Math.Max(0,windows.Count-12)).All(x=>x<0),"Idle microphone repeated old audio");
                        // Exercise Stop against a continuously sounding file and a pending second clip.
                        Forward(Clip("06"),Clip("01"));
                        WaitForTone(4);
                        Require(Click(app,"Pause"),"Pause control unavailable");Thread.Sleep(500);
                        var paused=Analyze();Require(paused.Skip(Math.Max(0,paused.Count-6)).All(x=>x<0),"Pause failed to silence the mic");
                        int before=paused.Count(x=>x==4);
                        Require(Click(app,"Resume"),"Resume control unavailable"); WaitForTone(4,before+3);
                        Require(Click(app,"Stop"),"Stop control unavailable");Thread.Sleep(800);
                        var stopped=Analyze();Require(stopped.Skip(Math.Max(0,stopped.Count-12)).All(x=>x<0),"Stop did not silence the microphone and clear queue");
                        Console.WriteLine("PASS real endpoint, Explorer-style OLE file drop, .exe arguments, queue, default MKV track, silence, Pause/Resume/Stop");
                    } finally {if(!app.HasExited){app.CloseMainWindow();if(!app.WaitForExit(1500))app.Kill();}}
                }
                recorder.StopRecording();
            }
        }
        [STAThread] static int Main(string[] args) {
            try {
                if(!args.Contains("--capture-only")) InspectFiles();
                if(args.Contains("--media-only")) return 0;
                CheckCable=args.Contains("--vac");
                using(var settings=Registry.CurrentUser.CreateSubKey(@"Software\DropMic")) {
                    object saved=settings.GetValue("Microphone");
                    try { settings.SetValue("Microphone",CheckCable?"VirtualCable":"Native"); TestMic(); }
                    finally { if(saved==null) settings.DeleteValue("Microphone",false); else settings.SetValue("Microphone",saved); }
                }
                return 0;
            }
            catch(Exception e) {Console.WriteLine("FAIL "+e);return 1;}
        }
    }
}
