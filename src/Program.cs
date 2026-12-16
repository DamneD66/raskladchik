// Раскладчик — автоматический переключатель раскладки RU/EN для Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Raskladchik
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mtx = new Mutex(true, "Raskladchik_SingleInstance_v1", out created))
            {
                if (!created)
                {
                    MessageBox.Show("Раскладчик уже работает.\nЕго значок (RU / EN) находится справа внизу, возле часов.",
                        "Раскладчик", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                Application.Run(new TrayApp());
            }
        }
    }

    // ---------------------------------------------------------------- WinAPI
    static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        public const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;
        public const int WM_INPUTLANGCHANGEREQUEST = 0x50;
        public const uint LLKHF_INJECTED = 0x10;
        public const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_UNICODE = 4;

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion U; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint threadId);
        [DllImport("user32.dll")] public static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] list);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO { public int cbSize, flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
        [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);

        public static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    }

    // ---------------------------------------------------------------- Раскладки
    static class Layout
    {
        public static Lang? LangOf(IntPtr hkl)
        {
            int primary = (int)((long)hkl & 0x3FF);
            if (primary == 0x19) return Lang.Ru;
            if (primary == 0x09) return Lang.En;
            return null;
        }
        public static IntPtr ForegroundHkl(out IntPtr hwnd)
        {
            hwnd = Native.GetForegroundWindow();
            uint pid;
            uint tid = Native.GetWindowThreadProcessId(hwnd, out pid);
            return Native.GetKeyboardLayout(tid);
        }
        public static Lang? Current() { IntPtr h; return LangOf(ForegroundHkl(out h)); }

        public static IntPtr FindHkl(Lang lang)
        {
            var arr = new IntPtr[32];
            int n = Native.GetKeyboardLayoutList(arr.Length, arr);
            for (int i = 0; i < n; i++) if (LangOf(arr[i]) == lang) return arr[i];
            return IntPtr.Zero;
        }
        public static bool Switch(Lang lang)
        {
            IntPtr hkl = FindHkl(lang);
            if (hkl == IntPtr.Zero) return false;
            IntPtr hwnd = Native.GetForegroundWindow();
            uint pid; uint tid = Native.GetWindowThreadProcessId(hwnd, out pid);
            var gi = new Native.GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(gi);
            IntPtr target = hwnd;
            if (Native.GetGUIThreadInfo(tid, ref gi) && gi.hwndFocus != IntPtr.Zero) target = gi.hwndFocus;
            Native.PostMessage(target, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
            if (target != hwnd) Native.PostMessage(hwnd, Native.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
            return true;
        }
    }

    // Одно нажатие клавиши, из которых состоит слово.
    struct KeyPress
    {
        public int Vk; public bool Shift, Caps;
        public char CharIn(Lang lang)
        {
            int idx = KeyTable.IndexOfVk(Vk);
            if (Vk == 0xBD) return Shift ? '_' : '-';
            if (idx < 0) return '?';
            bool isLetterEn = Vk >= 0x41 && Vk <= 0x5A;
            bool upper;
            if (lang == Lang.Ru) upper = Shift ^ Caps;           // в русской все эти клавиши — буквы
            else upper = isLetterEn ? (Shift ^ Caps) : Shift;    // в английской Caps не влияет на знаки
            if (lang == Lang.Ru) return upper ? KeyMap.RuUpper[idx] : KeyMap.RuLower[idx];
            return upper ? KeyMap.EnUpper[idx] : KeyMap.EnLower[idx];
        }
    }

    static class KeyTable
    {
        // Виртуальные коды в том же порядке, что строки KeyMap.EnLower / RuLower.
        static readonly int[] order;
        static KeyTable()
        {
            string en = KeyMap.EnLower;
            order = new int[en.Length];
            for (int i = 0; i < en.Length; i++)
            {
                char c = en[i];
                if (c >= 'a' && c <= 'z') order[i] = c - 'a' + 0x41;
                else switch (c)
                    {
                        case '[': order[i] = 0xDB; break;
                        case ']': order[i] = 0xDD; break;
                        case ';': order[i] = 0xBA; break;
                        case '\'': order[i] = 0xDE; break;
                        case ',': order[i] = 0xBC; break;
                        case '.': order[i] = 0xBE; break;
                        case '`': order[i] = 0xC0; break;
                    }
            }
        }
        public static int IndexOfVk(int vk) { return Array.IndexOf(order, vk); }
        public static bool IsWordKey(int vk) { return IndexOfVk(vk) >= 0; }
    }

    // ---------------------------------------------------------------- Настройки
    class Settings
    {
        public readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Raskladchik");
        public string IniPath { get { return Path.Combine(Dir, "settings.ini"); } }
        public string WordsPath { get { return Path.Combine(Dir, "слова-исключения.txt"); } }
        public string AppsPath { get { return Path.Combine(Dir, "программы-исключения.txt"); } }

        public bool Enabled = true, DoubleShift = true, FirstRun = true;
        public HashSet<string> Words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime wordsTime, appsTime;

        public void Load()
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(IniPath))
            {
                FirstRun = false;
                foreach (var line in File.ReadAllLines(IniPath))
                {
                    var p = line.Split('=');
                    if (p.Length != 2) continue;
                    bool v = p[1].Trim() == "1";
                    switch (p[0].Trim()) { case "enabled": Enabled = v; break; case "doubleshift": DoubleShift = v; break; }
                }
            }
            if (!File.Exists(WordsPath))
                File.WriteAllText(WordsPath,
                    "# Слова, которые Раскладчик никогда не будет исправлять сам.\r\n" +
                    "# Пишите по одному слову в строке — так, как вы его набираете (например: gtk или пео).\r\n" +
                    "# Строки, начинающиеся с #, — это пояснения, они не учитываются.\r\n" +
                    "# Сохраните файл (Ctrl+S) — изменения подхватятся сами через пару секунд.\r\n\r\n" +
                    "exe\r\ngtk\r\n", Encoding.UTF8);
            if (!File.Exists(AppsPath))
                File.WriteAllText(AppsPath,
                    "# Программы, в которых Раскладчик не работает (например, игры).\r\n" +
                    "# Пишите имя файла программы по одному в строке, например: notepad.exe\r\n" +
                    "# Проще всего добавить программу через меню значка: «Не работать в …».\r\n\r\n", Encoding.UTF8);
            ReloadLists(true);
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(IniPath, "enabled=" + (Enabled ? 1 : 0) + "\r\ndoubleshift=" + (DoubleShift ? 1 : 0) + "\r\n");
            }
            catch { }
        }
        static HashSet<string> ReadList(string path)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var s = raw.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                set.Add(s.ToLowerInvariant());
            }
            return set;
        }
        public void ReloadLists(bool force)
        {
            try
            {
                var wt = File.GetLastWriteTimeUtc(WordsPath);
                if (force || wt != wordsTime) { Words = ReadList(WordsPath); wordsTime = wt; }
                var at = File.GetLastWriteTimeUtc(AppsPath);
                if (force || at != appsTime) { Apps = ReadList(AppsPath); appsTime = at; }
            }
            catch { }
        }
        public void AddWord(string w)
        {
            w = w.ToLowerInvariant();
            if (Words.Contains(w)) return;
            try { File.AppendAllText(WordsPath, w + "\r\n", Encoding.UTF8); } catch { }
            Words.Add(w);
            wordsTime = File.GetLastWriteTimeUtc(WordsPath);
        }
        public void ToggleApp(string exe)
        {
            exe = exe.ToLowerInvariant();
            try
            {
                if (Apps.Contains(exe))
                {
                    var lines = new List<string>(File.ReadAllLines(AppsPath, Encoding.UTF8));
                    lines.RemoveAll(l => l.Trim().Equals(exe, StringComparison.OrdinalIgnoreCase));
                    File.WriteAllLines(AppsPath, lines.ToArray(), Encoding.UTF8);
                    Apps.Remove(exe);
                }
                else
                {
                    File.AppendAllText(AppsPath, exe + "\r\n", Encoding.UTF8);
                    Apps.Add(exe);
                }
                appsTime = File.GetLastWriteTimeUtc(AppsPath);
            }
            catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Autostart
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("Raskladchik") != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("Raskladchik", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("Raskladchik", false);
                }
            }
        }
    }

    // ---------------------------------------------------------------- Ядро: следим за набором
    class Engine
    {
        readonly Settings settings;
        public Detector Detector; // появляется после загрузки словарей
        readonly SynchronizationContext ui;
        public event Action<string> Corrected;

        // Текущее слово
        readonly List<KeyPress> word = new List<KeyPress>();
        Lang wordLang;           // в какой раскладке слово сейчас видно на экране
        bool skipping;           // слово «испорчено» (цифры и т.п.) — не трогаем до пробела
        // Предыдущее слово (для ручного исправления после пробела)
        List<KeyPress> lastWord; Lang lastLang;
        readonly List<KeyPress> lastDelims = new List<KeyPress>();
        bool lastWasAuto; Lang autoFrom;
        IntPtr lastHwnd;
        // Двойной Shift
        bool shiftClean; int lastShiftUp;

        public Engine(Settings s) { settings = s; ui = SynchronizationContext.Current; }

        void ResetAll() { word.Clear(); skipping = false; lastWord = null; lastDelims.Clear(); lastWasAuto = false; }

        public void OnMouseDown() { ResetAll(); shiftClean = false; }

        public bool AppExcluded()
        {
            string exe = TrayApp.ForegroundExe();
            return exe != null && (settings.Apps.Contains(exe) || exe == TrayApp.OwnExe);
        }

        /// <returns>true — нажатие «съедено» (мы сами его перепечатаем)</returns>
        public bool OnKey(int vk, bool down)
        {
            bool isShift = vk == 0x10 || vk == 0xA0 || vk == 0xA1;
            if (!down)
            {
                if (isShift && shiftClean)
                {
                    int now = Environment.TickCount;
                    if (settings.DoubleShift && lastShiftUp != 0 && now - lastShiftUp < 400)
                    {
                        lastShiftUp = 0;
                        ui.Post(_ => ManualConvert(false), null);
                    }
                    else lastShiftUp = now;
                }
                return false;
            }

            if (isShift) { shiftClean = !Native.Down(0x11) && !Native.Down(0x12) && !Native.Down(0x5B) && !Native.Down(0x5C); return false; }
            shiftClean = false; lastShiftUp = 0;

            if (vk == 0x13) // Pause/Break
            {
                bool sel = Native.Down(0x10);
                ui.Post(_ => ManualConvert(sel), null);
                return true;
            }
            if (vk == 0x14 || vk == 0x90 || vk == 0x91) return false; // Caps/Num/Scroll Lock
            if (vk == 0x11 || vk == 0x12 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5 || vk == 0x5B || vk == 0x5C) return false;

            // Сочетания с Ctrl / Alt / Win меняют текст непредсказуемо — забываем всё.
            if (Native.Down(0x11) || Native.Down(0x12) || Native.Down(0x5B) || Native.Down(0x5C)) { ResetAll(); return false; }

            IntPtr hwnd;
            IntPtr hkl = Layout.ForegroundHkl(out hwnd);
            if (hwnd != lastHwnd) { ResetAll(); lastHwnd = hwnd; }
            Lang? cur = Layout.LangOf(hkl);
            bool shift = Native.Down(0x10);
            bool caps = (Native.GetKeyState(0x14) & 1) != 0;

            if (vk == 0x08) // Backspace
            {
                lastWasAuto = false;
                if (word.Count > 0) word.RemoveAt(word.Count - 1);
                else if (lastDelims.Count > 0) { lastDelims.RemoveAt(lastDelims.Count - 1); if (lastDelims.Count == 0 && lastWord != null) { word.AddRange(lastWord); wordLang = lastLang; lastWord = null; } }
                else ResetAll();
                return false;
            }

            var kp = new KeyPress { Vk = vk, Shift = shift, Caps = caps };

            bool wordKey = KeyTable.IsWordKey(vk) || (vk == 0xBD && word.Count > 0 && !shift);
            if (wordKey)
            {
                if (cur == null) { ResetAll(); return false; }
                if (skipping) return false;
                if (word.Count == 0) { lastWord = null; lastDelims.Clear(); lastWasAuto = false; wordLang = cur.Value; }
                else if (wordLang != cur.Value) { skipping = true; word.Clear(); return false; }
                word.Add(kp);
                return false;
            }

            bool isSpace = vk == 0x20, isEnter = vk == 0x0D, isTab = vk == 0x09;
            bool punct = vk == 0xBF || (shift && vk >= 0x30 && vk <= 0x39); // / ? . , ! и т.п.
            if (!isSpace && !isEnter && !isTab && !punct)
            {
                // Цифры, =, \ и т.п. — слово «испорчено», ждём пробела.
                if ((vk >= 0x30 && vk <= 0x39) || vk == 0xBB || vk == 0xDC || vk == 0xBD || (vk >= 0x60 && vk <= 0x6F)) { skipping = true; word.Clear(); lastWord = null; lastDelims.Clear(); return false; }
                ResetAll(); // стрелки, Home, Delete, F-клавиши...
                return false;
            }

            // ---- Граница слова
            bool swallowed = false;
            if (word.Count > 0 && !skipping && cur != null && cur.Value == wordLang)
            {
                Lang alt = Other(wordLang);
                string shown = Text(word, wordLang), other = Text(word, alt);
                // На Enter и Tab сами не исправляем: так набирают пароли, их трогать нельзя.
                if (settings.Enabled && Detector != null && word.Count >= 2 && !isEnter && !isTab
                    && !IsPasswordField() && !AppExcluded()
                    && Layout.FindHkl(alt) != IntPtr.Zero
                    && Detector.ShouldConvert(shown, wordLang, other, settings.Words))
                {
                    var inputs = new List<Native.INPUT>();
                    AddBackspaces(inputs, word.Count);
                    AddText(inputs, other);
                    Layout.Switch(alt);
                    AddBoundary(inputs, kp, alt);
                    Send(inputs);
                    swallowed = true;
                    autoFrom = wordLang;
                    lastWord = new List<KeyPress>(word); lastLang = alt; lastWasAuto = true;
                    lastDelims.Clear(); lastDelims.Add(kp);
                    word.Clear();
                    var h = Corrected; if (h != null) { string o = shown, n = other; ui.Post(_ => h(o + " → " + n), null); }
                    if (isEnter || isTab) ResetAll();
                    return swallowed;
                }
                lastWord = new List<KeyPress>(word); lastLang = wordLang; lastWasAuto = false;
                lastDelims.Clear();
            }
            word.Clear(); skipping = false;
            if (isEnter || isTab) { ResetAll(); return false; }
            if (lastWord != null) { lastDelims.Add(kp); if (lastDelims.Count > 3) ResetAll(); }
            return false;
        }

        static bool IsPasswordField()
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            uint pid; uint tid = Native.GetWindowThreadProcessId(hwnd, out pid);
            var gi = new Native.GUITHREADINFO(); gi.cbSize = Marshal.SizeOf(gi);
            if (!Native.GetGUIThreadInfo(tid, ref gi) || gi.hwndFocus == IntPtr.Zero) return false;
            const int GWL_STYLE = -16, ES_PASSWORD = 0x20;
            var cls = new StringBuilder(64);
            Native.GetClassName(gi.hwndFocus, cls, cls.Capacity);
            string c = cls.ToString();
            if (c.IndexOf("edit", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return (Native.GetWindowLong(gi.hwndFocus, GWL_STYLE) & ES_PASSWORD) != 0;
        }

        static Lang Other(Lang l) { return l == Lang.En ? Lang.Ru : Lang.En; }
        static string Text(List<KeyPress> keys, Lang l)
        {
            var sb = new StringBuilder();
            foreach (var k in keys) sb.Append(k.CharIn(l));
            return sb.ToString();
        }

        static char BoundaryChar(KeyPress k, Lang l)
        {
            if (k.Vk == 0x20) return ' ';
            if (k.Vk == 0xBF) return l == Lang.En ? (k.Shift ? '?' : '/') : (k.Shift ? ',' : '.');
            if (k.Vk >= 0x30 && k.Vk <= 0x39)
            {
                int d = k.Vk - 0x30;
                string en = ")!@#$%^&*(", ru = ")!\"№;%:?*(";
                return (l == Lang.En ? en : ru)[d];
            }
            return '\0';
        }

        // ---- Ввод от имени пользователя
        static Native.INPUT Key(ushort vk, ushort scan, uint flags)
        {
            var i = new Native.INPUT { type = Native.INPUT_KEYBOARD };
            i.U.ki = new Native.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags };
            return i;
        }
        static void AddVk(List<Native.INPUT> l, ushort vk) { l.Add(Key(vk, 0, 0)); l.Add(Key(vk, 0, Native.KEYEVENTF_KEYUP)); }
        static void AddBackspaces(List<Native.INPUT> l, int n) { for (int i = 0; i < n; i++) AddVk(l, 0x08); }
        static void AddText(List<Native.INPUT> l, string s)
        {
            foreach (char c in s)
            {
                l.Add(Key(0, c, Native.KEYEVENTF_UNICODE));
                l.Add(Key(0, c, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP));
            }
        }
        static void AddBoundary(List<Native.INPUT> l, KeyPress k, Lang lang)
        {
            if (k.Vk == 0x0D || k.Vk == 0x09) { AddVk(l, (ushort)k.Vk); return; }
            char c = BoundaryChar(k, lang);
            if (c != '\0') AddText(l, c.ToString());
        }
        static void Send(List<Native.INPUT> l)
        {
            if (l.Count == 0) return;
            Native.SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(Native.INPUT)));
        }

        // ---- Ручное исправление (Pause или двойной Shift)
        public void ManualConvert(bool selectionOnly)
        {
            if (selectionOnly || (word.Count == 0 && lastWord == null)) { ConvertSelection(); return; }
            var inputs = new List<Native.INPUT>();
            if (word.Count > 0)
            {
                Lang to = Other(wordLang);
                AddBackspaces(inputs, word.Count);
                AddText(inputs, Text(word, to));
                Send(inputs);
                Layout.Switch(to);
                wordLang = to;
                return;
            }
            // Исправляем предыдущее слово (и знаки после него)
            Lang target = Other(lastLang);
            if (lastWasAuto)
            {
                // Отмена автоисправления: запоминаем слово, чтобы больше его не трогать.
                settings.AddWord(Text(lastWord, autoFrom));
                lastWasAuto = false;
            }
            AddBackspaces(inputs, lastWord.Count + lastDelims.Count);
            AddText(inputs, Text(lastWord, target));
            foreach (var d in lastDelims)
            {
                char c = BoundaryChar(d, target);
                if (c != '\0') AddText(inputs, c.ToString());
            }
            Send(inputs);
            Layout.Switch(target);
            lastLang = target;
        }

        void ConvertSelection()
        {
            string saved = null;
            try { if (Clipboard.ContainsText()) saved = Clipboard.GetText(); Clipboard.Clear(); } catch { }
            var inputs = new List<Native.INPUT>();
            // Отпускаем Shift, если он зажат, иначе получится Ctrl+Shift+C.
            if (Native.Down(0xA0)) inputs.Add(Key(0xA0, 0, Native.KEYEVENTF_KEYUP));
            if (Native.Down(0xA1)) inputs.Add(Key(0xA1, 0, Native.KEYEVENTF_KEYUP));
            inputs.Add(Key(0x11, 0, 0)); inputs.Add(Key(0x43, 0, 0));
            inputs.Add(Key(0x43, 0, Native.KEYEVENTF_KEYUP)); inputs.Add(Key(0x11, 0, Native.KEYEVENTF_KEYUP));
            Send(inputs);
            int tries = 0;
            var t = new System.Windows.Forms.Timer { Interval = 40 };
            t.Tick += (s, e) =>
            {
                string sel = null;
                try { if (Clipboard.ContainsText()) sel = Clipboard.GetText(); } catch { }
                if (sel == null && ++tries < 10) return;
                t.Stop(); t.Dispose();
                try { if (saved != null) Clipboard.SetText(saved); else Clipboard.Clear(); } catch { }
                if (string.IsNullOrEmpty(sel) || sel.Length > 2000) return;
                Lang from = KeyMap.Guess(sel);
                string conv = KeyMap.Convert(sel.Replace("\r\n", "\n"), from);
                var l = new List<Native.INPUT>();
                foreach (char c in conv)
                {
                    if (c == '\n') AddVk(l, 0x0D);
                    else AddText(l, c.ToString());
                }
                Send(l);
                Layout.Switch(Other(from));
                ResetAll();
            };
            t.Start();
        }
    }

    // ---------------------------------------------------------------- Значок в трее
    class TrayApp : ApplicationContext
    {
        readonly Settings settings = new Settings();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Engine engine;
        readonly Native.HookProc kbProc, msProc;
        IntPtr kbHook, msHook;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
        string iconState = "";
        IntPtr iconHandle = IntPtr.Zero;
        static string lastExternalExe;
        public static readonly string OwnExe = Path.GetFileName(Application.ExecutablePath).ToLowerInvariant();
        ToolStripMenuItem miEnabled, miApp, miDouble, miAuto;
        int tick;

        public TrayApp()
        {
            settings.Load();
            engine = new Engine(settings);
            engine.Corrected += s => tray.Text = Trim("Раскладчик: " + s);

            tray.Visible = true;
            tray.ContextMenuStrip = BuildMenu();
            tray.DoubleClick += (s, e) => ToggleEnabled();
            UpdateIcon(true);

            kbProc = KbHook; msProc = MsHook;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, mod, 0);

            timer.Tick += (s, e) => { UpdateIcon(false); if (++tick % 8 == 0) settings.ReloadLists(false); };
            timer.Start();

            // Словари грузим в фоне, чтобы значок появился сразу.
            var ctx = SynchronizationContext.Current;
            var th = new Thread(() =>
            {
                try
                {
                    var asm = typeof(TrayApp).Assembly;
                    var en = new LangModel(Lang.En, asm.GetManifestResourceStream("en.dic.gz"));
                    var ru = new LangModel(Lang.Ru, asm.GetManifestResourceStream("ru.dic.gz"));
                    var d = new Detector(en, ru);
                    ctx.Post(_ => { engine.Detector = d; GC.Collect(); }, null);
                }
                catch (Exception ex)
                {
                    ctx.Post(_ => MessageBox.Show("Не удалось загрузить словари: " + ex.Message, "Раскладчик"), null);
                }
            });
            th.IsBackground = true; th.Start();

            if (settings.FirstRun)
            {
                settings.Save();
                try { Settings.Autostart = true; } catch { }
                miAuto.Checked = Settings.Autostart;
                tray.ShowBalloonTip(8000, "Раскладчик запущен",
                    "Значок RU/EN рядом с часами — это я. Если слово набрано не в той раскладке, исправлю его сам. " +
                    "Исправить вручную: клавиша Pause или дважды Shift. Меню — правой кнопкой по значку.", ToolTipIcon.Info);
            }
        }

        static string Trim(string s) { return s.Length > 63 ? s.Substring(0, 63) : s; }

        IntPtr KbHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    if ((k.flags & Native.LLKHF_INJECTED) == 0)
                    {
                        int msg = (int)wParam;
                        bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                        bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                        if ((down || up) && engine.OnKey((int)k.vkCode, down)) return (IntPtr)1;
                    }
                }
                catch { }
            }
            return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        IntPtr MsHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int m = (int)wParam;
                if (m == Native.WM_LBUTTONDOWN || m == Native.WM_RBUTTONDOWN || m == Native.WM_MBUTTONDOWN) engine.OnMouseDown();
            }
            return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        static IntPtr cachedHwnd; static string cachedExe;
        public static string ForegroundExe()
        {
            IntPtr h = Native.GetForegroundWindow();
            if (h == cachedHwnd) return cachedExe;
            cachedHwnd = h; cachedExe = null;
            try
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                using (var p = Process.GetProcessById((int)pid)) cachedExe = (p.ProcessName + ".exe").ToLowerInvariant();
            }
            catch { }
            if (cachedExe != null && cachedExe != OwnExe && cachedExe != "explorer.exe") lastExternalExe = cachedExe;
            return cachedExe;
        }

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            var title = new ToolStripMenuItem("Раскладчик") { Enabled = false };
            title.Font = new Font(title.Font, FontStyle.Bold);
            m.Items.Add(title);
            m.Items.Add(new ToolStripSeparator());

            miEnabled = new ToolStripMenuItem("Исправлять раскладку автоматически", null, (s, e) => ToggleEnabled()) { Checked = settings.Enabled };
            m.Items.Add(miEnabled);
            miDouble = new ToolStripMenuItem("Двойной Shift исправляет последнее слово", null, (s, e) =>
            { settings.DoubleShift = !settings.DoubleShift; miDouble.Checked = settings.DoubleShift; settings.Save(); }) { Checked = settings.DoubleShift };
            m.Items.Add(miDouble);
            m.Items.Add(new ToolStripSeparator());

            miApp = new ToolStripMenuItem("Не работать в …", null, (s, e) =>
            {
                if (lastExternalExe == null) return;
                settings.ToggleApp(lastExternalExe);
            });
            m.Items.Add(miApp);
            m.Items.Add(new ToolStripMenuItem("Слова-исключения…", null, (s, e) => OpenFile(settings.WordsPath)));
            m.Items.Add(new ToolStripMenuItem("Программы-исключения…", null, (s, e) => OpenFile(settings.AppsPath)));
            m.Items.Add(new ToolStripSeparator());
            miAuto = new ToolStripMenuItem("Запускать вместе с Windows", null, (s, e) =>
            {
                try { Settings.Autostart = !Settings.Autostart; } catch { }
                miAuto.Checked = Settings.Autostart;
            });
            try { miAuto.Checked = Settings.Autostart; } catch { }
            m.Items.Add(miAuto);
            m.Items.Add(new ToolStripMenuItem("Как пользоваться", null, (s, e) => ShowHelp()));
            m.Items.Add(new ToolStripMenuItem("Выход", null, (s, e) => ExitThread()));

            m.Opening += (s, e) =>
            {
                if (lastExternalExe == null) { miApp.Text = "Не работать в … (сначала поработайте в нужной программе)"; miApp.Enabled = false; }
                else
                {
                    miApp.Enabled = true;
                    miApp.Text = "Не работать в «" + lastExternalExe + "»";
                    miApp.Checked = settings.Apps.Contains(lastExternalExe);
                }
            };
            return m;
        }

        void ToggleEnabled()
        {
            settings.Enabled = !settings.Enabled;
            miEnabled.Checked = settings.Enabled;
            settings.Save();
            UpdateIcon(true);
            tray.ShowBalloonTip(2000, "Раскладчик", settings.Enabled ? "Автоисправление включено" : "Автоисправление выключено (ручное по Pause работает)", ToolTipIcon.None);
        }

        static void OpenFile(string path)
        {
            try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { }
        }

        static void ShowHelp()
        {
            MessageBox.Show(
                "Как это работает\n\n" +
                "• Печатайте как обычно. Если слово набрано не в той раскладке (например, «ghbdtn»), " +
                "после пробела или знака препинания оно само превратится в «привет», и язык переключится.\n\n" +
                "• После Enter и Tab слово само не исправляется — так пароли остаются нетронутыми. " +
                "Если нужно, нажмите Pause перед Enter.\n\n" +
                "• Исправить вручную — клавиша Pause (Break) или два быстрых нажатия Shift. " +
                "Работает и для слова, которое вы ещё печатаете, и для только что напечатанного.\n\n" +
                "• Если программа исправила слово зря — сразу нажмите Pause (или дважды Shift). " +
                "Слово вернётся как было, и Раскладчик запомнит его и больше не тронет.\n\n" +
                "• Выделите текст и нажмите Shift+Pause — весь выделенный текст переведётся в другую раскладку.\n\n" +
                "• Значок возле часов показывает текущий язык. Серый значок — автоисправление выключено. " +
                "Двойной щелчок по значку включает и выключает его.\n\n" +
                "• Правая кнопка по значку — меню: исключения, автозапуск, выход.",
                "Раскладчик — как пользоваться", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void UpdateIcon(bool force)
        {
            Lang? l = Layout.Current();
            string state = (settings.Enabled ? "on" : "off") + (l == Lang.Ru ? "RU" : l == Lang.En ? "EN" : "--");
            if (!force && state == iconState) return;
            iconState = state;
            if (l == null && !force && iconHandle != IntPtr.Zero) return; // фокус на нашем меню и т.п.

            int size = SystemInformation.SmallIconSize.Width;
            if (size < 16) size = 16;
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                Color bg = !settings.Enabled ? Color.FromArgb(120, 120, 120)
                    : l == Lang.Ru ? Color.FromArgb(214, 64, 69) : Color.FromArgb(37, 99, 235);
                float r = size * 0.22f;
                using (var path = RoundRect(new RectangleF(0, 0, size - 1, size - 1), r))
                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                string text = l == Lang.Ru ? "RU" : l == Lang.En ? "EN" : "··";
                using (var f = new Font("Segoe UI", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(text, f, Brushes.White, new RectangleF(-1, 0, size + 2, size), sf);
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (iconHandle != IntPtr.Zero) Native.DestroyIcon(iconHandle);
                iconHandle = h;
            }
            tray.Text = settings.Enabled ? "Раскладчик — работает" : "Раскладчик — автоисправление выключено";
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        protected override void ExitThreadCore()
        {
            if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
            if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook);
            tray.Visible = false; tray.Dispose();
            base.ExitThreadCore();
        }
    }
}
