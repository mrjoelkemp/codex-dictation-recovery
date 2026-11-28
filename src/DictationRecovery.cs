using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Preserves native dictation gestures and pastes a recovered transcript on an idle tap.
internal sealed class DictationRecovery : ApplicationContext
{
    const int RightControl = 0xA3;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly HookProc callback;
    IntPtr hook;
    bool down, chord, secondTap, stopTap, recordingGesture, pending;
    long downAt, releasedAt, requestAt;
    IntPtr requestWindow;
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly string History = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "dictation-history");
    static readonly string LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recovery.log");

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--self-test") return SelfTest();
        bool created;
        using (var mutex = new Mutex(true, "Local\\CodexDictationClipboardRecovery", out created))
        {
            if (!created) return 0;
            Application.EnableVisualStyles();
            Application.Run(new DictationRecovery());
        }
        return 0;
    }

    DictationRecovery(bool testing = false)
    {
        if (testing) return;
        tray.Icon = System.Drawing.SystemIcons.Information;
        tray.Text = "Codex dictation recovery";
        var menu = new ContextMenuStrip();
        menu.Items.Add("Copy last completed dictation", null, delegate { Recover(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), true); });
        menu.Items.Add("Exit", null, delegate { ExitThread(); });
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        callback = OnKey;
        using (var process = Process.GetCurrentProcess())
        using (var module = process.MainModule)
            hook = SetWindowsHookEx(13, callback, GetModuleHandle(module.ModuleName), 0);
        if (hook == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        timer.Interval = 50;
        timer.Tick += delegate
        {
            if (!pending || Clock.ElapsedMilliseconds - releasedAt < 650) return;
            pending = false;
            timer.Stop();
            Recover(requestAt, false);
        };
        Log("started");
    }

    IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var key = (KeyInfo)Marshal.PtrToStructure(data, typeof(KeyInfo));
            bool pressed = message.ToInt32() == 0x100 || message.ToInt32() == 0x104;
            bool released = message.ToInt32() == 0x101 || message.ToInt32() == 0x105;
            // Only physical Right Control gestures are relevant. No typed text is stored.
            if ((key.flags & 0x10) == 0)
                HandlePhysicalKey(key.vkCode, pressed, released, Clock.ElapsedMilliseconds, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), OtherModifierHeld());
        }
        return CallNextHookEx(hook, code, message, data);
    }

    void HandlePhysicalKey(int vk, bool pressed, bool released, long tick, long utc, bool modifierHeld)
    {
                if (vk == RightControl)
                {
                    if (pressed && !down)
                    {
                        down = true;
                        downAt = tick;
                        chord = modifierHeld;
                        secondTap = pending && downAt - releasedAt <= 650;
                        stopTap = recordingGesture && !secondTap;
                        if (stopTap) recordingGesture = false;
                        pending = false;
                        timer.Stop();
                    }
                    else if (released && down)
                    {
                        down = false;
                        if (!chord && tick - downAt < 180)
                        {
                            if (secondTap) recordingGesture = true;
                            else if (!stopTap)
                            {
                                pending = true;
                                releasedAt = tick;
                                requestAt = utc;
                                requestWindow = GetForegroundWindow();
                                timer.Start();
                            }
                        }
                    }
                }
                else if (pressed)
                {
                    if (down) chord = true;
                    pending = false;
                    timer.Stop();
                    if (vk == 0x1B) recordingGesture = false;
                }
    }

    static bool OtherModifierHeld()
    {
        foreach (int key in new[] { 0xA0, 0xA1, 0xA2, 0xA4, 0xA5, 0x5B, 0x5C })
            if ((GetAsyncKeyState(key) & 0x8000) != 0) return true;
        return false;
    }

    sealed class Saved
    {
        public string Id, Status, Text;
        public long Created, Modified;
    }

    static Saved Latest(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        Saved latest = null;
        var json = new JavaScriptSerializer();
        foreach (string folder in Directory.GetDirectories(directory))
        {
            string file = Path.Combine(folder, "metadata.json");
            try
            {
                var item = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                object surface;
                if (!item.TryGetValue("surface", out surface) || Convert.ToString(surface) != "global") continue;
                var row = new Saved {
                    Id = Convert.ToString(item["id"]),
                    Status = Convert.ToString(item["status"]),
                    Text = Convert.ToString(item["text"]),
                    Created = Convert.ToInt64(item["createdAtMs"]),
                    Modified = new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeMilliseconds()
                };
                if (latest == null || row.Created > latest.Created) latest = row;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (KeyNotFoundException) { }
        }
        return latest;
    }

    static bool Eligible(Saved item, long before, bool explicitRequest)
    {
        return item != null && item.Status == "completed" && !String.IsNullOrWhiteSpace(item.Text)
            && (explicitRequest || (item.Created < before - 800 && item.Modified < before));
    }

    void Recover(long before, bool explicitRequest)
    {
        try
        {
            var item = Latest(History);
            if (!Eligible(item, before, explicitRequest)) return;
            if (!explicitRequest && !CanPaste(requestWindow, GetForegroundWindow(), down || OtherModifierHeld())) return;
            Clipboard.SetText(item.Text);
            if (explicitRequest) { Log("copied completed transcript"); return; }
            // Recheck after clipboard access so the delayed tap cannot paste into a different window.
            if (!CanPaste(requestWindow, GetForegroundWindow(), down || OtherModifierHeld())) return;
            Input[] keys = PasteKeys();
            if (SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(Input))) != keys.Length)
                Log("paste input was blocked; transcript remains on clipboard");
            else Log("pasted completed transcript");
        }
        catch (Exception error) { Log("recovery skipped: " + error.GetType().Name); }
    }

    static bool CanPaste(IntPtr requested, IntPtr current, bool modifierHeld)
    {
        return requested != IntPtr.Zero && requested == current && !modifierHeld;
    }

    static Input[] PasteKeys()
    {
        return new[] { KeyInput(0xA2, false), KeyInput(0x56, false), KeyInput(0x56, true), KeyInput(0xA2, true) };
    }

    static Input KeyInput(ushort key, bool up)
    {
        return new Input { type = 1, data = new InputUnion { keyboard = new KeyboardInput { vk = key, flags = up ? 2u : 0u } } };
    }

    static void Log(string message)
    {
        // Deliberately exclude transcript contents and other keystrokes.
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " " + message + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void ExitThreadCore()
    {
        if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        timer.Dispose();
        tray.Dispose();
        base.ExitThreadCore();
    }

    static int SelfTest()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var good = new Saved { Id = "test", Status = "completed", Text = "test text", Created = now - 5000, Modified = now - 3000 };
        if (!Eligible(good, now, false)) return 1;
        good.Status = "recording";
        if (Eligible(good, now, false)) return 2;
        good.Status = "completed"; good.Text = "";
        if (Eligible(good, now, false)) return 3;
        good.Text = "test text"; good.Modified = now + 1;
        if (Eligible(good, now, false)) return 4;
        if (!Eligible(good, now, true)) return 5;
        if (Marshal.SizeOf(typeof(Input)) != 40) return 14;
        var paste = PasteKeys();
        if (paste.Length != 4 || paste[0].data.keyboard.vk != 0xA2 || paste[1].data.keyboard.vk != 0x56
            || paste[2].data.keyboard.flags != 2 || paste[3].data.keyboard.flags != 2) return 15;
        if (!CanPaste(new IntPtr(1), new IntPtr(1), false)
            || CanPaste(new IntPtr(1), new IntPtr(2), false)
            || CanPaste(IntPtr.Zero, IntPtr.Zero, false)
            || CanPaste(new IntPtr(1), new IntPtr(1), true)) return 16;
        string fixture = Path.Combine(Path.GetTempPath(), "dictation-recovery-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string folder = Path.Combine(fixture, "sample");
            Directory.CreateDirectory(folder);
            string metadata = Path.Combine(folder, "metadata.json");
            var json = new JavaScriptSerializer();
            File.WriteAllText(metadata, json.Serialize(new { id = "fixture", surface = "global", status = "completed", text = "fixture transcript", createdAtMs = now - 5000 }));
            var latest = Latest(fixture);
            if (latest == null || latest.Text != "fixture transcript") return 6;
            File.WriteAllText(metadata, json.Serialize(new { id = "fixture", surface = "composer", status = "completed", text = "not global", createdAtMs = now }));
            if (Latest(fixture) != null) return 17;
            File.WriteAllText(metadata, "{partial");
            if (Latest(fixture) != null) return 18;
        }
        finally { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); }
        using (var test = new DictationRecovery(true))
        {
            test.HandlePhysicalKey(RightControl, true, false, 0, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 80, now, false);
            if (!test.pending) return 7;
            test.HandlePhysicalKey(RightControl, true, false, 180, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 250, now, false);
            if (test.pending || !test.recordingGesture) return 8;
            test.HandlePhysicalKey(RightControl, true, false, 2000, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 2080, now, false);
            if (test.pending || test.recordingGesture) return 9;
            test.HandlePhysicalKey(RightControl, true, false, 3000, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 3080, now, false);
            if (!test.pending) return 10;
            test.HandlePhysicalKey(0x43, true, false, 3100, now, false);
            if (test.pending) return 11;
            test.HandlePhysicalKey(RightControl, true, false, 4000, now, false);
            test.HandlePhysicalKey(0x43, true, false, 4020, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 4080, now, false);
            if (test.pending) return 12;
            test.HandlePhysicalKey(RightControl, true, false, 5000, now, false);
            test.HandlePhysicalKey(RightControl, false, true, 5500, now, false);
            if (test.pending) return 13;
            test.timer.Dispose();
            test.tray.Dispose();
        }
        Log("self-test passed");
        return 0;
    }

    delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    struct KeyInfo { public int vkCode, scanCode, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint type; public InputUnion data; }
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    struct InputUnion { [FieldOffset(0)] public KeyboardInput keyboard; }
    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput { public ushort vk, scan; public uint flags, time; public UIntPtr extra; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int type, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
}
