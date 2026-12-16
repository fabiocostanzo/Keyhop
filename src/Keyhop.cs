// Keyhop - keyboard-driven pointer for Windows.
// Tap CapsLock for the grid: two letters jump to a cell, one more refines, Space/Enter/Tab/. click.
// Hold CapsLock for the command layer: j/k scroll, Space click (repeat = double click),
// v grab/drop, y copy, digits click saved marks.
// Written in C# 5 so it compiles with the csc.exe bundled in Windows.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Keyhop")]
[assembly: System.Reflection.AssemblyProduct("Keyhop")]
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]

namespace Keyhop
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Keyhop.SingleInstance", out created))
            {
                if (!created) return;
                Native.EnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new KeyhopApp());
                GC.KeepAlive(mutex);
            }
        }

        public static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }

        public static void Log(string msg)
        {
            try
            {
                File.AppendAllText(Path.Combine(BaseDir, "keyhop.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ config

    class Config
    {
        public string GridKeys = "abcdefghijklmnopqrstuvwxyz";
        public int Columns = 0;            // 0 = one column per grid key
        public int Rows = 0;               // 0 = one row per grid key
        public string SubKeys = "qwertasdfgzxcvb";
        public int SubColumns = 5;
        public int Nudge = 4;
        public int NudgeBig = 40;
        public int ScrollSpeed = 1500;     // wheel units per second (120 = one notch)
        public int ScrollFast = 4;         // multiplier for d/u
        public string HintKeys = "asdfghjklqwertyuiopzxcvbnm";
        public Color HintBack = ParseColor("#FFD84D");
        public Color HintText = ParseColor("#1E1E1E");
        public float FontSize = 12f;     // pixels at 100% scaling
        public double Opacity = 1.0;
        public Color LineColor = ParseColor("#CCA0A0A0");
        public Color LabelBack = ParseColor("#8C141414");
        public Color LabelText = ParseColor("#CCA0A0A0");
        public Color Highlight = ParseColor("#FF8C00");

        public const string DefaultText =
@"# Keyhop - configurazione
# Modifica e salva: viene riletta automaticamente alla prossima apertura della griglia.

# Tasti delle etichette della griglia (prima lettera = colonna, seconda = riga).
# Solo lettere a-z e cifre 0-9, senza ripetizioni.
grid_keys = abcdefghijklmnopqrstuvwxyz
# Numero di colonne (0 = una per ogni tasto di grid_keys)
columns = 0
# Numero di righe (0 = una per ogni tasto di grid_keys, quindi da AA a ZZ)
rows = 0

# Sotto-griglia di precisione dentro la cella scelta
sub_keys = qwertasdfgzxcvb
sub_columns = 5

# Spostamento fine del cursore in pixel (frecce, oppure h/j/k/l nella sotto-griglia).
# Tenendo premuto Shift si usa il passo grande.
nudge = 4
nudge_big = 40

# Scroll (tasto ò con la griglia aperta). Velocita' in unita' rotella al secondo (120 = 1 scatto);
# scroll_fast moltiplica la velocita' dei tasti d/u.
scroll_speed = 1500
scroll_fast = 4

# Aspetto. font_size in pixel al 100% di scala; opacity (0.2-1) vale per tutta la griglia.
# Colori nel formato #RRGGBB oppure #AARRGGBB, dove AA e' l'opacita' (FF = pieno, 00 = invisibile).
font_size = 12
opacity = 1
line_color = #CCA0A0A0
label_text = #CCA0A0A0
# Sfondo dietro le lettere (00 davanti per toglierlo)
label_back = #8C141414
highlight = #FF8C00

# Etichette sulle icone (CapsLock+f): tasti usati, colore di sfondo e del testo
hint_keys = asdfghjklqwertyuiopzxcvbnm
hint_back = #FFD84D
hint_text = #1E1E1E
";

        public static string FilePath { get { return Path.Combine(Program.BaseDir, "keyhop.ini"); } }

        public static Config Load(out string error)
        {
            var c = new Config();
            error = null;
            string path = FilePath;
            if (!File.Exists(path))
            {
                try { File.WriteAllText(path, DefaultText, new UTF8Encoding(false)); }
                catch (Exception ex) { error = "impossibile creare keyhop.ini: " + ex.Message; }
                return c;
            }

            var errors = new List<string>();
            int ln = 0;
            foreach (string raw in File.ReadAllLines(path))
            {
                ln++;
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq < 0) { errors.Add("riga " + ln + ": manca '='"); continue; }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                int hash = val.IndexOf(" #");
                if (hash >= 0) val = val.Substring(0, hash).Trim();
                try { c.Set(key, val); }
                catch (Exception ex) { errors.Add("riga " + ln + " (" + key + "): " + ex.Message); }
            }
            c.Validate(errors);
            if (errors.Count > 0) error = string.Join("\n", errors.ToArray());
            return c;
        }

        void Set(string key, string val)
        {
            switch (key)
            {
                case "grid_keys": GridKeys = val.ToLowerInvariant(); break;
                case "columns": Columns = ParseInt(val, 0, 100); break;
                case "rows": Rows = ParseInt(val, 0, 100); break;
                case "sub_keys": SubKeys = val.ToLowerInvariant(); break;
                case "sub_columns": SubColumns = ParseInt(val, 1, 36); break;
                case "nudge": Nudge = ParseInt(val, 1, 500); break;
                case "nudge_big": NudgeBig = ParseInt(val, 1, 2000); break;
                case "scroll_speed": ScrollSpeed = ParseInt(val, 50, 20000); break;
                case "scroll_fast": ScrollFast = ParseInt(val, 1, 20); break;
                case "font_size": FontSize = (float)ParseDouble(val, 6, 48); break;
                case "opacity": Opacity = ParseDouble(val, 0.2, 1.0); break;
                case "line_color": LineColor = ParseColor(val); break;
                case "label_back": LabelBack = ParseColor(val); break;
                case "label_text": LabelText = ParseColor(val); break;
                case "highlight": Highlight = ParseColor(val); break;
                case "hint_keys": HintKeys = val.ToLowerInvariant(); break;
                case "hint_back": HintBack = ParseColor(val); break;
                case "hint_text": HintText = ParseColor(val); break;
                default: throw new Exception("chiave sconosciuta");
            }
        }

        void Validate(List<string> errors)
        {
            var def = new Config();
            string why = CheckKeys(GridKeys, 2);
            if (why != null) { errors.Add("grid_keys: " + why); GridKeys = def.GridKeys; }
            why = CheckKeys(SubKeys, 1);
            if (why != null) { errors.Add("sub_keys: " + why); SubKeys = def.SubKeys; }
            why = CheckKeys(HintKeys, 2);
            if (why != null) { errors.Add("hint_keys: " + why); HintKeys = def.HintKeys; }
        }

        static string CheckKeys(string keys, int min)
        {
            if (keys.Length < min) return "troppo pochi tasti";
            var seen = new HashSet<char>();
            foreach (char ch in keys)
            {
                if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))) return "carattere non ammesso '" + ch + "'";
                if (!seen.Add(ch)) return "tasto ripetuto '" + ch + "'";
            }
            return null;
        }

        static int ParseInt(string s, int min, int max)
        {
            int v = int.Parse(s, CultureInfo.InvariantCulture);
            if (v < min || v > max) throw new Exception("valore fuori intervallo " + min + "-" + max);
            return v;
        }

        static double ParseDouble(string s, double min, double max)
        {
            double v = double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (v < min || v > max) throw new Exception("valore fuori intervallo " + min + "-" + max);
            return v;
        }

        static Color ParseColor(string s)
        {
            if (!s.StartsWith("#") || (s.Length != 7 && s.Length != 9))
                throw new Exception("colore atteso nel formato #RRGGBB o #AARRGGBB");
            uint v = uint.Parse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (s.Length == 7) v |= 0xFF000000;
            return Color.FromArgb(unchecked((int)v));
        }
    }

    // ------------------------------------------------------------------ state

    enum Mode { Grid, Sub, Scroll, Hint }

    class GridState
    {
        public Config Cfg;
        public Rectangle Bounds;          // screen being covered, physical pixels
        public int Cols, Rows, SubCols, SubRows;
        public Mode Mode;
        public int TypedCol = -1;         // first letter typed (column), -1 = none
        public int SelCol, SelRow;        // chosen cell once Mode == Sub
        public int SelSub = -1;           // chosen sub cell, -1 = none
        public Mode ScrollFrom;           // mode to return to when leaving scroll mode with Backspace
        public bool GridOn;               // grid overlay open
        public bool Dragging;             // left button held down by Keyhop
        public string Toast;              // short message shown at the top of the screen, null = none
        public List<Rectangle> Hints;     // hint targets in screen coordinates, null while detecting
        public string[] HintLabels;
        public string HintTyped = "";
        public readonly Dictionary<int, Point> Marks = new Dictionary<int, Point>();  // digit -> screen point

        public static string MarksPath { get { return Path.Combine(Program.BaseDir, "keyhop.marks"); } }

        public void LoadMarks()
        {
            Marks.Clear();
            try
            {
                if (!File.Exists(MarksPath)) return;
                foreach (string line in File.ReadAllLines(MarksPath))
                {
                    // Format: digit=x,y
                    string[] kv = line.Split('=');
                    if (kv.Length != 2) continue;
                    string[] xy = kv[1].Split(',');
                    int d, x, y;
                    if (xy.Length == 2 && int.TryParse(kv[0].Trim(), out d) && d >= 0 && d <= 9
                        && int.TryParse(xy[0].Trim(), out x) && int.TryParse(xy[1].Trim(), out y))
                        Marks[d] = new Point(x, y);
                }
            }
            catch (Exception ex) { Program.Log("marks load: " + ex.Message); }
        }

        public void SaveMarks()
        {
            try
            {
                var sb = new StringBuilder();
                for (int d = 0; d <= 9; d++)
                {
                    Point p;
                    if (Marks.TryGetValue(d, out p)) sb.AppendLine(d + "=" + p.X + "," + p.Y);
                }
                File.WriteAllText(MarksPath, sb.ToString());
            }
            catch (Exception ex) { Program.Log("marks save: " + ex.Message); }
        }

        // Cell containing a screen point, clamped to the grid.
        public void CellAt(Point p, out int col, out int row)
        {
            col = Math.Max(0, Math.Min(Cols - 1, (p.X - Bounds.X) * Cols / Math.Max(1, Bounds.Width)));
            row = Math.Max(0, Math.Min(Rows - 1, (p.Y - Bounds.Y) * Rows / Math.Max(1, Bounds.Height)));
        }

        public void Reset(Config cfg, Rectangle bounds)
        {
            Cfg = cfg;
            Bounds = bounds;
            int n = cfg.GridKeys.Length;
            Cols = cfg.Columns > 0 ? Math.Min(cfg.Columns, n) : n;
            if (cfg.Rows > 0) Rows = Math.Min(cfg.Rows, n);
            else Rows = n;
            SubCols = Math.Min(cfg.SubColumns, cfg.SubKeys.Length);
            SubRows = (cfg.SubKeys.Length + SubCols - 1) / SubCols;
            Mode = Mode.Grid;
            TypedCol = -1;
            SelSub = -1;
        }

        // Rectangles are relative to Bounds (i.e. overlay client coordinates).
        public RectangleF Cell(int col, int row)
        {
            float w = Bounds.Width / (float)Cols, h = Bounds.Height / (float)Rows;
            return new RectangleF(col * w, row * h, w, h);
        }

        public RectangleF SubCell(int index)
        {
            RectangleF c = Cell(SelCol, SelRow);
            float w = c.Width / SubCols, h = c.Height / SubRows;
            return new RectangleF(c.X + (index % SubCols) * w, c.Y + (index / SubCols) * h, w, h);
        }

        public Point ToScreen(RectangleF r)
        {
            return new Point(Bounds.X + (int)(r.X + r.Width / 2), Bounds.Y + (int)(r.Y + r.Height / 2));
        }
    }

    // ------------------------------------------------------------------ app

    class KeyhopApp : ApplicationContext
    {
        const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_SHIFT = 0x10, VK_CONTROL = 0x11,
                  VK_MENU = 0x12, VK_CAPITAL = 0x14, VK_ESCAPE = 0x1B, VK_SPACE = 0x20,
                  VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28,
                  VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_NUMPAD0 = 0x60, VK_OEM_PERIOD = 0xBE;
        // Scroll mode key, by scan code so it does not depend on the layout: the key right of L ('ò' on Italian).
        const int SCAN_SCROLL = 0x27;
        const int MIN_WHEEL_CHUNK = 10;   // wheel units per event; legacy apps add them up to 120

        readonly Native.LowLevelKeyboardProc hookProc;   // kept alive for the hook's lifetime
        readonly IntPtr hook;
        readonly NotifyIcon tray;
        readonly Overlay overlay;
        readonly GridState st = new GridState();
        readonly HashSet<int> swallowed = new HashSet<int>();  // keys whose key-down we ate (also = held keys)
        readonly System.Windows.Forms.Timer scrollTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer glideTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer toastTimer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        double scrollStart, scrollLast, accV, accH;
        Point glideFrom, glideTarget;
        double glideStart;
        const double GLIDE_SECONDS = 0.12;
        Config cfg;
        DateTime cfgTime;

        // CapsLock is dual-role: tapped alone it opens the grid, held it is a command layer.
        bool capsHeld;      // CapsLock physically down (and owned by us)
        bool capsUsed;      // a layer key was pressed during this hold, so the release is not a tap

        public KeyhopApp()
        {
            LoadConfig(true);
            st.Reset(cfg, Screen.PrimaryScreen.Bounds);
            st.LoadMarks();
            scrollTimer.Interval = 15;
            scrollTimer.Tick += ScrollTick;
            glideTimer.Interval = 10;
            glideTimer.Tick += GlideTick;
            toastTimer.Interval = 900;
            toastTimer.Tick += delegate { toastTimer.Stop(); st.Toast = null; SyncOverlay(); };

            overlay = new Overlay(st);
            IntPtr forceHandle = overlay.Handle;   // create the window now so the first show is instant

            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "Keyhop - CapsLock: tocco = griglia, tenuto = comandi";
            var menu = new ContextMenuStrip();
            menu.Items.Add("Apri configurazione", null, delegate { OpenConfig(); });
            menu.Items.Add("Ricarica configurazione", null, delegate { LoadConfig(true); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Esci", null, delegate { ExitThread(); });
            tray.ContextMenuStrip = menu;
            tray.Visible = true;

            hookProc = HookCallback;
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, hookProc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
            {
                Program.Log("SetWindowsHookEx failed: " + Marshal.GetLastWin32Error());
                MessageBox.Show("Impossibile installare l'hook della tastiera.", "Keyhop");
                ExitThread();
            }
        }

        protected override void ExitThreadCore()
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            if (st.Dragging) Native.Button(Native.MOUSEEVENTF_LEFTUP);
            tray.Visible = false;
            tray.Dispose();
            overlay.Dispose();
            base.ExitThreadCore();
        }

        // -------------------------------------------------------- config

        void LoadConfig(bool notifyErrors)
        {
            string error;
            cfg = Config.Load(out error);
            try { cfgTime = File.GetLastWriteTimeUtc(Config.FilePath); } catch { }
            if (error != null)
            {
                Program.Log("config: " + error.Replace("\n", " | "));
                if (notifyErrors && tray != null)
                    tray.ShowBalloonTip(5000, "Keyhop - errore in keyhop.ini", error, ToolTipIcon.Warning);
            }
        }

        void ReloadConfigIfChanged()
        {
            try
            {
                if (File.GetLastWriteTimeUtc(Config.FilePath) != cfgTime) LoadConfig(true);
            }
            catch { }
        }

        void OpenConfig()
        {
            try { Process.Start("notepad.exe", "\"" + Config.FilePath + "\""); }
            catch (Exception ex) { Program.Log("open config: " + ex.Message); }
        }

        // -------------------------------------------------------- keyboard hook

        IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if ((k.flags & Native.LLKHF_INJECTED) == 0)
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    try
                    {
                        if (HandleKey((int)k.vkCode, (int)k.scanCode, down, up)) return (IntPtr)1;
                    }
                    catch (Exception ex) { Program.Log("hook: " + ex); }
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        // Returns true when the key must be hidden from the rest of the system.
        bool HandleKey(int vk, int scan, bool down, bool up)
        {
            if (vk == VK_CAPITAL) return HandleCaps(down, up);
            if (up) return swallowed.Remove(vk);
            if (!down) return false;

            bool repeat = swallowed.Contains(vk);

            // The grid can only be open together with a held CapsLock in hint mode (CapsLock+f):
            // then the letters belong to the hints, not to the layer.
            if (st.GridOn)
            {
                if (IsModifier(vk)) return false;
                swallowed.Add(vk);
                if (capsHeld) capsUsed = true;
                if (repeat && !IsRepeatable(vk)) return true;
                OnKey(vk, scan);
                return true;
            }

            if (capsHeld)
            {
                // Modifiers pass through, so CapsLock+Shift+Space is a real Shift+click.
                if (IsModifier(vk)) return false;
                swallowed.Add(vk);
                capsUsed = true;
                if (repeat && !(vk >= VK_LEFT && vk <= VK_DOWN)) return true;
                OnLayerKey(vk);
                return true;
            }

            // Esc while dragging: let the app see it (most cancel the drag), then let go of the button.
            if (st.Dragging && vk == VK_ESCAPE)
            {
                Post(EndDrag);
                return false;
            }
            return false;
        }

        bool HandleCaps(bool down, bool up)
        {
            if (up)
            {
                bool ours = swallowed.Remove(VK_CAPITAL);
                if (ours && capsHeld)
                {
                    capsHeld = false;
                    if (!capsUsed) OpenGrid();
                }
                return ours;
            }
            if (!down) return false;
            if (swallowed.Contains(VK_CAPITAL)) return true;   // auto-repeat while held
            // Shift/Ctrl/Alt + CapsLock keeps the normal caps lock toggle.
            if (IsDown(VK_SHIFT) || IsDown(VK_CONTROL) || IsDown(VK_MENU)) return false;

            swallowed.Add(VK_CAPITAL);
            capsHeld = true;
            capsUsed = false;
            if (st.GridOn)
            {
                // CapsLock closes the grid; its release must not reopen it.
                CloseGrid();
                capsUsed = true;
            }
            return true;
        }

        static bool IsDown(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        static bool IsModifier(int vk)
        {
            return vk == VK_SHIFT || vk == VK_CONTROL || vk == VK_MENU || vk == VK_LWIN || vk == VK_RWIN
                || (vk >= 0xA0 && vk <= 0xA5);
        }

        bool IsRepeatable(int vk)
        {
            if (vk >= VK_LEFT && vk <= VK_DOWN) return true;
            char ch = VkToChar(vk);
            return st.Mode == Mode.Sub && NudgeDir(ch) != Point.Empty && cfg.SubKeys.IndexOf(ch) < 0;
        }

        static char VkToChar(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return (char)('a' + vk - 0x41);
            if (vk >= 0x30 && vk <= 0x39) return (char)('0' + vk - 0x30);
            return '\0';
        }

        static int VkToDigit(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return vk - 0x30;
            if (vk >= VK_NUMPAD0 && vk <= VK_NUMPAD0 + 9) return vk - VK_NUMPAD0;
            return -1;
        }

        static Point NudgeDir(char ch)
        {
            switch (ch)
            {
                case 'h': return new Point(-1, 0);
                case 'j': return new Point(0, 1);
                case 'k': return new Point(0, -1);
                case 'l': return new Point(1, 0);
            }
            return Point.Empty;
        }

        // Runs an action after the hook callback has returned.
        void Post(Action a) { overlay.BeginInvoke(a); }

        void SyncOverlay()
        {
            Post(delegate
            {
                if (st.GridOn || st.Dragging || st.Toast != null) overlay.ShowOverlay();
                else overlay.Hide();
            });
        }

        void ShowToast(string text)
        {
            st.Toast = text;
            toastTimer.Stop();
            toastTimer.Start();
            SyncOverlay();
        }

        // -------------------------------------------------------- command layer (CapsLock held)

        void OnLayerKey(int vk)
        {
            switch (vk)
            {
                case VK_SPACE:
                    // Each press is a click: two quick presses are a real double click, three a triple click.
                    if (st.Dragging) Post(EndDrag);
                    else Post(delegate { Native.Click(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP, 1); });
                    return;
                case VK_RETURN:
                    if (!st.Dragging) Post(delegate { Native.Click(Native.MOUSEEVENTF_RIGHTDOWN, Native.MOUSEEVENTF_RIGHTUP, 1); });
                    return;
                case VK_ESCAPE:
                    if (st.Dragging) Post(EndDrag);
                    return;
                case 'V':
                    if (st.Dragging) Post(EndDrag); else StartDrag();
                    return;
                case 'F':
                    StartHints();
                    return;
                case 'Y':
                    Post(Native.Copy);
                    ShowToast("Copiato");
                    return;
                case VK_LEFT: Nudge(-1, 0); return;
                case VK_RIGHT: Nudge(1, 0); return;
                case VK_UP: Nudge(0, -1); return;
                case VK_DOWN: Nudge(0, 1); return;
            }

            if (IsScrollLetter(vk)) { StartScroll(); return; }

            int digit = VkToDigit(vk);
            if (digit >= 0)
            {
                if (IsDown(VK_CONTROL)) { SaveMark(digit); return; }
                Point p;
                if (!st.Marks.TryGetValue(digit, out p)) { ShowToast("Segnaposto " + digit + " vuoto"); return; }
                MoveTo(p);
                // While dragging a mark is a drop target, otherwise it is a click.
                if (!st.Dragging) Post(delegate { Native.Click(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP, 1); });
            }
        }

        // -------------------------------------------------------- grid (CapsLock tapped)

        void OpenGrid()
        {
            ReloadConfigIfChanged();
            Native.POINT p;
            Native.GetCursorPos(out p);
            st.Reset(cfg, Screen.FromPoint(new Point(p.X, p.Y)).Bounds);
            st.GridOn = true;
            SyncOverlay();
        }

        void CloseGrid()
        {
            st.GridOn = false;
            if (!capsHeld) scrollTimer.Stop();
            SyncOverlay();
        }

        // -------------------------------------------------------- hints (CapsLock+f)

        // Labels the icons of the foreground window, found from its pixels (works in any app,
        // SAP GUI included). Typing a label clicks it; while dragging it moves there instead.
        void StartHints()
        {
            ReloadConfigIfChanged();
            IntPtr fg = Native.GetForegroundWindow();
            Rectangle win = Native.GetWindowRectangle(fg);
            Native.POINT p;
            Native.GetCursorPos(out p);
            Rectangle mon = win.Width > 0 ? Screen.FromRectangle(win).Bounds : Screen.FromPoint(new Point(p.X, p.Y)).Bounds;
            Rectangle area = Rectangle.Intersect(win, mon);
            if (area.Width < 16 || area.Height < 16) area = mon;

            st.Reset(cfg, mon);
            st.Mode = Mode.Hint;
            st.Hints = null;
            st.HintLabels = null;
            st.HintTyped = "";
            st.GridOn = true;
            // Capture and detection (~20-40 ms) run after the hook callback has returned.
            Post(delegate { LoadHints(area); });
        }

        void LoadHints(Rectangle area)
        {
            List<Rectangle> found;
            try
            {
                using (var bmp = new Bitmap(area.Width, area.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                    found = IconDetector.Detect(bmp);
                }
            }
            catch (Exception ex) { Program.Log("hints: " + ex.Message); found = new List<Rectangle>(); }
            // Give the ~25 MB of screenshot and work buffers back right away instead of whenever .NET decides.
            GC.Collect();
            if (!st.GridOn || st.Mode != Mode.Hint) return;   // cancelled meanwhile

            if (found.Count == 0)
            {
                st.GridOn = false;
                ShowToast("Nessun elemento trovato: griglia");
                OpenGrid();
                return;
            }
            for (int i = 0; i < found.Count; i++) found[i] = new Rectangle(found[i].X + area.X, found[i].Y + area.Y, found[i].Width, found[i].Height);
            // Reading order: top to bottom, left to right (same row = centres within 6 px).
            found.Sort(delegate(Rectangle a, Rectangle b)
            {
                int ya = a.Y + a.Height / 2, yb = b.Y + b.Height / 2;
                if (Math.Abs(ya - yb) > 6) return ya.CompareTo(yb);
                return a.X.CompareTo(b.X);
            });
            st.Hints = found;
            st.HintLabels = MakeLabels(found.Count, cfg.HintKeys);
            SyncOverlay();
            CheckHint();   // letters typed while detecting
        }

        static string[] MakeLabels(int n, string keys)
        {
            int k = keys.Length;
            n = Math.Min(n, k * k);
            var labels = new string[n];
            for (int i = 0; i < n; i++)
                labels[i] = n <= k ? keys[i].ToString() : keys[i / k].ToString() + keys[i % k];
            return labels;
        }

        void OnHintKey(int vk)
        {
            switch (vk)
            {
                case VK_ESCAPE: CloseGrid(); return;
                case VK_BACK:
                    if (st.HintTyped.Length > 0) st.HintTyped = st.HintTyped.Substring(0, st.HintTyped.Length - 1);
                    overlay.RequestRender();
                    return;
            }
            char ch = VkToChar(vk);
            if (ch == '\0' || cfg.HintKeys.IndexOf(ch) < 0) return;
            st.HintTyped += ch;
            CheckHint();
        }

        void CheckHint()
        {
            if (st.HintLabels == null || st.HintTyped.Length == 0) return;
            int match = -1, count = 0;
            for (int i = 0; i < st.HintLabels.Length; i++)
                if (st.HintLabels[i].StartsWith(st.HintTyped)) { count++; match = i; }
            if (count == 0)
            {
                // No label starts like this: ignore the last letter.
                st.HintTyped = st.HintTyped.Substring(0, st.HintTyped.Length - 1);
                return;
            }
            if (count == 1 && st.HintLabels[match] == st.HintTyped)
            {
                Rectangle r = st.Hints[match];
                Point target = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                CloseGrid();
                MoveTo(target);
                if (!st.Dragging) Post(delegate { Native.Click(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP, 1); });
                return;
            }
            overlay.RequestRender();
        }

        void OnKey(int vk, int scan)
        {
            if (st.Mode == Mode.Hint) { OnHintKey(vk); return; }
            if (scan == SCAN_SCROLL)
            {
                if (st.Mode == Mode.Scroll) CloseGrid(); else EnterScroll();
                return;
            }
            if (st.Mode == Mode.Scroll)
            {
                if (IsScrollKey(vk)) { StartScroll(); return; }
                if (vk == VK_BACK) { scrollTimer.Stop(); st.Mode = st.ScrollFrom; overlay.RequestRender(); return; }
                // Only Esc and the click keys (handled below) do something here.
                if (vk != VK_ESCAPE && vk != VK_SPACE && vk != VK_TAB
                    && vk != VK_RETURN && vk != VK_OEM_PERIOD) return;
            }

            switch (vk)
            {
                case VK_ESCAPE: CloseGrid(); return;
                case VK_SPACE: ClickAndClose(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP, 1); return;
                case VK_TAB: ClickAndClose(Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_LEFTUP, 2); return;
                case VK_RETURN: ClickAndClose(Native.MOUSEEVENTF_RIGHTDOWN, Native.MOUSEEVENTF_RIGHTUP, 1); return;
                case VK_OEM_PERIOD: ClickAndClose(Native.MOUSEEVENTF_MIDDLEDOWN, Native.MOUSEEVENTF_MIDDLEUP, 1); return;
                case VK_BACK: Back(); return;
                case VK_LEFT: Nudge(-1, 0); return;
                case VK_RIGHT: Nudge(1, 0); return;
                case VK_UP: Nudge(0, -1); return;
                case VK_DOWN: Nudge(0, 1); return;
            }

            // Digits: Ctrl+N saves the cursor position as mark N, N moves to it.
            // A digit used in grid_keys/sub_keys keeps its grid meaning.
            int digit = VkToDigit(vk);
            if (digit >= 0)
            {
                string layoutKeys = st.Mode == Mode.Sub ? cfg.SubKeys : cfg.GridKeys;
                if (layoutKeys.IndexOf((char)('0' + digit)) < 0 || vk >= VK_NUMPAD0)
                {
                    if (IsDown(VK_CONTROL)) SaveMark(digit); else JumpToMark(digit);
                    return;
                }
            }

            char ch = VkToChar(vk);
            if (ch == '\0') return;

            if (st.Mode == Mode.Sub)
            {
                int i = cfg.SubKeys.IndexOf(ch);
                if (i >= 0)
                {
                    st.SelSub = i;
                    MoveTo(st.ToScreen(st.SubCell(i)));
                    overlay.RequestRender();
                    return;
                }
                Point d = NudgeDir(ch);
                if (d != Point.Empty) Nudge(d.X, d.Y);
                return;
            }

            int k = cfg.GridKeys.IndexOf(ch);
            if (k < 0) return;
            if (st.TypedCol < 0)
            {
                if (k < st.Cols) { st.TypedCol = k; overlay.RequestRender(); }
            }
            else if (k < st.Rows)
            {
                st.SelCol = st.TypedCol;
                st.SelRow = k;
                st.SelSub = -1;
                st.Mode = Mode.Sub;
                MoveTo(st.ToScreen(st.Cell(st.SelCol, st.SelRow)));
                overlay.RequestRender();
            }
        }

        void Back()
        {
            if (st.Mode == Mode.Sub) { st.Mode = Mode.Grid; st.TypedCol = st.SelCol; st.SelSub = -1; }
            else if (st.TypedCol >= 0) st.TypedCol = -1;
            overlay.RequestRender();
        }

        void Nudge(int dx, int dy)
        {
            int step = IsDown(VK_SHIFT) ? cfg.NudgeBig : cfg.Nudge;
            Native.POINT p;
            Native.GetCursorPos(out p);
            Rectangle b = Screen.FromPoint(new Point(p.X, p.Y)).Bounds;
            int x = Math.Max(b.Left, Math.Min(b.Right - 1, p.X + dx * step));
            int y = Math.Max(b.Top, Math.Min(b.Bottom - 1, p.Y + dy * step));
            MoveTo(new Point(x, y));
        }

        void ClickAndClose(uint downFlag, uint upFlag, int count)
        {
            CloseGrid();
            // While dragging, any click key drops at the current position.
            if (st.Dragging) { Post(EndDrag); return; }
            // Queued after the hide, so the click lands on the window below the overlay.
            Post(delegate { Native.Click(downFlag, upFlag, count); });
        }

        // -------------------------------------------------------- pointer movement and drag

        // Instant jump normally; while dragging the pointer glides there with real move events,
        // because many apps (Jira boards, HTML drag and drop) ignore a drag that teleports.
        void MoveTo(Point p)
        {
            if (!st.Dragging)
            {
                glideTimer.Stop();
                Native.SetCursorPos(p.X, p.Y);
                return;
            }
            Native.POINT c;
            Native.GetCursorPos(out c);
            glideFrom = new Point(c.X, c.Y);
            glideTarget = p;
            glideStart = clock.Elapsed.TotalSeconds;
            if (!glideTimer.Enabled) glideTimer.Start();
        }

        void GlideTick(object sender, EventArgs e)
        {
            double t = (clock.Elapsed.TotalSeconds - glideStart) / GLIDE_SECONDS;
            if (t >= 1) { glideTimer.Stop(); Native.MoveAbs(glideTarget.X, glideTarget.Y); return; }
            double ease = t * (2 - t);
            Native.MoveAbs((int)Math.Round(glideFrom.X + (glideTarget.X - glideFrom.X) * ease),
                           (int)Math.Round(glideFrom.Y + (glideTarget.Y - glideFrom.Y) * ease));
        }

        void FinishGlide()
        {
            if (!glideTimer.Enabled) return;
            glideTimer.Stop();
            Native.MoveAbs(glideTarget.X, glideTarget.Y);
        }

        void StartDrag()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            if (!st.GridOn) st.Bounds = Screen.FromPoint(new Point(p.X, p.Y)).Bounds;
            st.Dragging = true;
            Post(delegate { Native.Button(Native.MOUSEEVENTF_LEFTDOWN); });
            SyncOverlay();
        }

        void EndDrag()
        {
            if (!st.Dragging) return;
            FinishGlide();
            st.Dragging = false;
            Native.Button(Native.MOUSEEVENTF_LEFTUP);
            SyncOverlay();
        }

        // -------------------------------------------------------- marks

        void SaveMark(int digit)
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            st.Marks[digit] = new Point(p.X, p.Y);
            overlay.RequestRender();
            // File write happens after the hook has returned.
            Post(st.SaveMarks);
            ShowToast("Segnaposto " + digit + " salvato");
        }

        void JumpToMark(int digit)
        {
            Point p;
            if (!st.Marks.TryGetValue(digit, out p)) return;
            MoveTo(p);
            // Land in the sub-grid of that cell: Space clicks right away, or refine first.
            st.CellAt(p, out st.SelCol, out st.SelRow);
            st.TypedCol = -1;
            st.SelSub = -1;
            st.Mode = Mode.Sub;
            overlay.RequestRender();
        }

        // -------------------------------------------------------- scroll

        void EnterScroll()
        {
            st.ScrollFrom = st.Mode;
            st.Mode = Mode.Scroll;
            overlay.RequestRender();
        }

        static bool IsScrollKey(int vk)
        {
            return (vk >= VK_LEFT && vk <= VK_DOWN) || IsScrollLetter(vk);
        }

        static bool IsScrollLetter(int vk)
        {
            return vk == 'H' || vk == 'J' || vk == 'K' || vk == 'L' || vk == 'D' || vk == 'U';
        }

        bool Held(int vk) { return swallowed.Contains(vk); }

        void StartScroll()
        {
            if (scrollTimer.Enabled) return;
            scrollStart = scrollLast = clock.Elapsed.TotalSeconds;
            accV = accH = 0;
            scrollTimer.Start();
        }

        // Runs while a scroll key is held: sends small wheel steps for smooth, continuous scrolling.
        void ScrollTick(object sender, EventArgs e)
        {
            bool gridScroll = st.GridOn && st.Mode == Mode.Scroll;
            if (!gridScroll && !capsHeld) { scrollTimer.Stop(); return; }

            int v = 0, h = 0;
            bool fast = false;
            bool arrows = gridScroll;   // in the layer the arrows move the pointer instead
            if ((arrows && Held(VK_UP)) || Held('K')) v += 1;
            if ((arrows && Held(VK_DOWN)) || Held('J')) v -= 1;
            if (Held('U')) { v += 1; fast = true; }
            if (Held('D')) { v -= 1; fast = true; }
            if ((arrows && Held(VK_RIGHT)) || Held('L')) h += 1;
            if ((arrows && Held(VK_LEFT)) || Held('H')) h -= 1;
            if (v == 0 && h == 0) { scrollTimer.Stop(); return; }

            double now = clock.Elapsed.TotalSeconds;
            double dt = Math.Min(0.05, now - scrollLast);
            scrollLast = now;
            // Start gently and reach full speed after ~0.35 s, so a short tap moves just a little.
            double ramp = 0.35 + 0.65 * Math.Min(1.0, (now - scrollStart) / 0.35);
            double step = cfg.ScrollSpeed * (fast ? cfg.ScrollFast : 1) * ramp * dt;

            accV += v * step;
            accH += h * step;
            if (Math.Abs(accV) >= MIN_WHEEL_CHUNK) { int d = (int)accV; accV -= d; Native.Wheel(d, false); }
            if (Math.Abs(accH) >= MIN_WHEEL_CHUNK) { int d = (int)accH; accH -= d; Native.Wheel(d, true); }
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var back = new SolidBrush(Color.FromArgb(255, 30, 30, 30)))
                using (var fore = new SolidBrush(Color.FromArgb(255, 255, 216, 77)))
                using (var font = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fmt = new StringFormat())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.FillRectangle(back, 2, 2, 28, 28);
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    g.DrawString("K", font, fore, new RectangleF(0, 0, 32, 32), fmt);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }

    // ------------------------------------------------------------------ overlay

    class Overlay : Form
    {
        readonly GridState st;
        readonly StringFormat centered;
        bool renderQueued;

        public Overlay(GridState st)
        {
            this.st = st;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Keyhop";

            centered = new StringFormat(StringFormat.GenericTypographic);
            centered.Alignment = StringAlignment.Center;
            centered.LineAlignment = StringAlignment.Center;
            centered.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE
                            | Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED;
                return cp;
            }
        }

        public void ShowOverlay()
        {
            Bounds = st.Bounds;
            Render();
            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_SHOWWINDOW);
        }

        // Coalesces state changes coming from the keyboard hook into one redraw.
        public void RequestRender()
        {
            if (renderQueued) return;
            renderQueued = true;
            BeginInvoke(new Action(delegate
            {
                renderQueued = false;
                if (Visible) Render();
            }));
        }

        float DpiScale { get { return Native.GetDpi(Handle) / 96f; } }

        // Per-pixel alpha: the frame is drawn into an ARGB bitmap and pushed with UpdateLayeredWindow,
        // so lines and labels can be translucent while the rest stays fully transparent.
        void Render()
        {
            if (st.Cfg == null) return;
            Rectangle b = st.Bounds;
            using (var bmp = new Bitmap(b.Width, b.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.SmoothingMode = SmoothingMode.None;
                    try
                    {
                        if (st.GridOn)
                        {
                            if (st.Mode == Mode.Grid) PaintGrid(g, b.Width, b.Height);
                            else if (st.Mode == Mode.Sub) PaintSub(g);
                            else if (st.Mode == Mode.Hint) PaintHints(g);
                            else PaintScroll(g);
                            if (st.Mode == Mode.Grid || st.Mode == Mode.Sub) PaintMarks(g);
                        }
                        PaintBanner(g, b.Width);
                    }
                    catch (Exception ex) { Program.Log("paint: " + ex); }
                }
                Native.UpdateLayered(Handle, bmp, b.Location, (byte)Math.Round(st.Cfg.Opacity * 255));
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        void PaintGrid(Graphics g, int w, int h)
        {
            Config c = st.Cfg;
            float scale = DpiScale;
            using (var line = new Pen(c.LineColor))
            using (var hl = new Pen(c.Highlight, Math.Max(2f, 3f * scale)))
            using (var back = new SolidBrush(c.LabelBack))
            using (var fore = new SolidBrush(c.LabelText))
            using (var font = new Font("Segoe UI", c.FontSize * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                if (st.TypedCol < 0)
                {
                    for (int i = 1; i < st.Cols; i++) { int x = (int)st.Cell(i, 0).X; g.DrawLine(line, x, 0, x, h); }
                    for (int j = 1; j < st.Rows; j++) { int y = (int)st.Cell(0, j).Y; g.DrawLine(line, 0, y, w, y); }
                    for (int i = 0; i < st.Cols; i++)
                        for (int j = 0; j < st.Rows; j++)
                            DrawLabel(g, Label(i, j), st.Cell(i, j), font, back, fore, scale);
                }
                else
                {
                    // Only the chosen column remains, so the second letter is easy to find.
                    for (int j = 0; j < st.Rows; j++)
                    {
                        RectangleF r = st.Cell(st.TypedCol, j);
                        g.DrawRectangle(line, r.X, r.Y, r.Width, r.Height);
                        DrawLabel(g, Label(st.TypedCol, j), r, font, back, fore, scale);
                    }
                    RectangleF col = st.Cell(st.TypedCol, 0);
                    g.DrawRectangle(hl, col.X, 0, col.Width, h - 1);
                }
            }
        }

        void PaintSub(Graphics g)
        {
            Config c = st.Cfg;
            float scale = DpiScale;
            RectangleF cell = st.Cell(st.SelCol, st.SelRow);
            RectangleF first = st.SubCell(0);
            float px = Math.Max(7f, Math.Min(c.FontSize * scale, Math.Min(first.Height * 0.6f, first.Width * 0.75f)));
            using (var line = new Pen(c.LineColor))
            using (var hl = new Pen(c.Highlight, Math.Max(2f, 2f * scale)))
            using (var back = new SolidBrush(c.LabelBack))
            using (var hlBack = new SolidBrush(c.Highlight))
            using (var fore = new SolidBrush(c.LabelText))
            using (var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int i = 1; i < st.SubCols; i++)
                {
                    float x = cell.X + i * cell.Width / st.SubCols;
                    g.DrawLine(line, x, cell.Y, x, cell.Bottom);
                }
                for (int j = 1; j < st.SubRows; j++)
                {
                    float y = cell.Y + j * cell.Height / st.SubRows;
                    g.DrawLine(line, cell.X, y, cell.Right, y);
                }
                for (int i = 0; i < c.SubKeys.Length; i++)
                    DrawLabel(g, c.SubKeys[i].ToString().ToUpperInvariant(), st.SubCell(i), font,
                        i == st.SelSub ? hlBack : back, fore, scale * 0.5f);
                g.DrawRectangle(hl, cell.X, cell.Y, cell.Width, cell.Height);
            }
        }

        // Vimium-style labels at the top-left of each detected icon; the letters already typed are dimmed
        // and labels that no longer match are hidden.
        void PaintHints(Graphics g)
        {
            if (st.Hints == null || st.HintLabels == null) return;
            Config c = st.Cfg;
            float scale = DpiScale;
            string typed = st.HintTyped.ToUpperInvariant();
            using (var back = new SolidBrush(c.HintBack))
            using (var fore = new SolidBrush(c.HintText))
            using (var done = new SolidBrush(Color.FromArgb(140, c.HintText)))
            using (var border = new Pen(Color.FromArgb(200, 0, 0, 0)))
            using (var font = new Font("Segoe UI", 11f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmt = new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                float pad = 2 * scale;
                for (int i = 0; i < st.HintLabels.Length; i++)
                {
                    string label = st.HintLabels[i].ToUpperInvariant();
                    if (!label.StartsWith(typed)) continue;
                    Rectangle r = st.Hints[i];
                    float x = r.X - st.Bounds.X - 4 * scale, y = r.Y - st.Bounds.Y - 5 * scale;
                    SizeF sz = g.MeasureString(label, font, PointF.Empty, fmt);
                    var box = new RectangleF(x, y, sz.Width + 2 * pad, sz.Height + pad);
                    g.FillRectangle(back, box);
                    g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
                    float tx = box.X + pad, ty = box.Y + pad / 2;
                    if (typed.Length > 0)
                    {
                        g.DrawString(typed, font, done, tx, ty, fmt);
                        tx += g.MeasureString(typed, font, PointF.Empty, fmt).Width;
                    }
                    g.DrawString(label.Substring(typed.Length), font, fore, tx, ty, fmt);
                }
            }
        }

        // Status strip at the top centre: the drag in progress, or a short confirmation.
        void PaintBanner(Graphics g, int width)
        {
            string text = st.Dragging ? "TRASCINAMENTO  -  CapsLock+V o Spazio rilascia  -  Esc annulla" : st.Toast;
            if (text == null) return;
            Config c = st.Cfg;
            float scale = DpiScale;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var back = new SolidBrush(Color.FromArgb(235, 20, 20, 20)))
            using (var fore = new SolidBrush(st.Dragging ? c.Highlight : Color.FromArgb(255, 230, 230, 230)))
            using (var font = new Font("Segoe UI", 13f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, font, PointF.Empty, centered);
                float w = sz.Width + 28 * scale, h = sz.Height + 14 * scale;
                var box = new RectangleF((width - w) / 2, 12 * scale, w, h);
                g.FillRectangle(back, box);
                g.DrawString(text, font, fore, box, centered);
            }
        }

        // Saved marks as small numbered dots, so you can see what each digit jumps to.
        void PaintMarks(Graphics g)
        {
            if (st.Marks.Count == 0) return;
            Config c = st.Cfg;
            float scale = DpiScale;
            float r = 8f * scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var dot = new SolidBrush(c.Highlight))
            using (var text = new SolidBrush(Color.FromArgb(255, 20, 20, 20)))
            using (var font = new Font("Segoe UI", 11f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                foreach (KeyValuePair<int, Point> m in st.Marks)
                {
                    if (!st.Bounds.Contains(m.Value)) continue;
                    float x = m.Value.X - st.Bounds.X, y = m.Value.Y - st.Bounds.Y;
                    var box = new RectangleF(x - r, y - r, 2 * r, 2 * r);
                    g.FillEllipse(dot, box);
                    g.DrawString(m.Key.ToString(), font, text, box, centered);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        // Small marker around the cursor: the wheel goes to whatever is under it.
        void PaintScroll(Graphics g)
        {
            Config c = st.Cfg;
            float scale = DpiScale;
            Native.POINT p;
            Native.GetCursorPos(out p);
            float x = p.X - st.Bounds.X, y = p.Y - st.Bounds.Y;
            float r = 18f * scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ring = new Pen(c.Highlight, Math.Max(2f, 2.5f * scale)))
            using (var back = new SolidBrush(c.LabelBack))
            using (var fore = new SolidBrush(c.LabelText))
            using (var font = new Font("Segoe UI", c.FontSize * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawEllipse(ring, x - r, y - r, 2 * r, 2 * r);
                var below = new RectangleF(x - 60 * scale, y + r + 4 * scale, 120 * scale, c.FontSize * scale * 1.6f);
                DrawLabel(g, "SCROLL", below, font, back, fore, scale);
            }
        }

        string Label(int col, int row)
        {
            return (st.Cfg.GridKeys[col].ToString() + st.Cfg.GridKeys[row]).ToUpperInvariant();
        }

        void DrawLabel(Graphics g, string text, RectangleF cell, Font font, Brush back, Brush fore, float pad)
        {
            SizeF sz = g.MeasureString(text, font, PointF.Empty, centered);
            float bw = sz.Width + 6f * pad, bh = sz.Height + 2f * pad;
            float cx = cell.X + cell.Width / 2, cy = cell.Y + cell.Height / 2;
            var box = new RectangleF(cx - bw / 2, cy - bh / 2, bw, bh);
            g.FillRectangle(back, box);
            g.DrawString(text, font, fore, box, centered);
        }
    }

    // ------------------------------------------------------------------ Win32

    static class Native
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        public const uint LLKHF_INJECTED = 0x10;
        public const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                         WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        const int ULW_ALPHA = 2;
        const byte AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;
        public const uint INPUT_MOUSE = 0;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x2, MOUSEEVENTF_LEFTUP = 0x4,
                          MOUSEEVENTF_RIGHTDOWN = 0x8, MOUSEEVENTF_RIGHTUP = 0x10,
                          MOUSEEVENTF_MIDDLEDOWN = 0x20, MOUSEEVENTF_MIDDLEUP = 0x40;

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        // MOUSEINPUT is the largest member of the INPUT union, so this layout has the right size.
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public MOUSEINPUT mi; }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        public static void UpdateLayered(IntPtr hwnd, Bitmap bmp, Point pos, byte alpha)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));   // keeps the alpha channel
            IntPtr old = SelectObject(memDc, hBmp);
            try
            {
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new POINT();
                var dst = new POINT { X = pos.X, Y = pos.Y };
                var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = AC_SRC_ALPHA };
                if (!UpdateLayeredWindow(hwnd, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA))
                    Program.Log("UpdateLayeredWindow failed: " + Marshal.GetLastWin32Error());
            }
            finally
            {
                SelectObject(memDc, old);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        public static Rectangle GetWindowRectangle(IntPtr hwnd)
        {
            RECT r;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out r)) return Rectangle.Empty;
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

        public static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2: work in physical pixels everywhere.
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }

        public static uint GetDpi(IntPtr hwnd)
        {
            try { uint d = GetDpiForWindow(hwnd); return d == 0 ? 96u : d; }
            catch (EntryPointNotFoundException) { return 96; }
        }

        const uint MOUSEEVENTF_WHEEL = 0x0800, MOUSEEVENTF_HWHEEL = 0x1000;
        const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_VIRTUALDESK = 0x4000, MOUSEEVENTF_ABSOLUTE = 0x8000;
        const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77, SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;
        const uint KEYEVENTF_KEYUP = 0x2;

        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        static void Send(INPUT[] inputs)
        {
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) == 0)
                Program.Log("SendInput failed: " + Marshal.GetLastWin32Error());
        }

        // A single button transition (press or release) at the current pointer position.
        public static void Button(uint flag)
        {
            var inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dwFlags = flag;
            Send(inputs);
        }

        // Real pointer move event (unlike SetCursorPos), so drag-and-drop code sees the motion.
        public static void MoveAbs(int x, int y)
        {
            int vx = GetSystemMetrics(SM_XVIRTUALSCREEN), vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
            int vw = Math.Max(2, GetSystemMetrics(SM_CXVIRTUALSCREEN)), vh = Math.Max(2, GetSystemMetrics(SM_CYVIRTUALSCREEN));
            var inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            inputs[0].mi.dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            inputs[0].mi.dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
            Send(inputs);
        }

        // Ctrl+C to the focused window.
        public static void Copy()
        {
            keybd_event(0x11, 0, 0, UIntPtr.Zero);
            keybd_event(0x43, 0, 0, UIntPtr.Zero);
            keybd_event(0x43, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(0x11, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        // delta > 0 scrolls up (vertical) or right (horizontal); 120 = one wheel notch.
        public static void Wheel(int delta, bool horizontal)
        {
            var inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dwFlags = horizontal ? MOUSEEVENTF_HWHEEL : MOUSEEVENTF_WHEEL;
            inputs[0].mi.mouseData = unchecked((uint)delta);
            if (SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT))) == 0)
                Program.Log("SendInput wheel failed: " + Marshal.GetLastWin32Error());
        }

        public static void Click(uint downFlag, uint upFlag, int count)
        {
            var inputs = new INPUT[count * 2];
            for (int i = 0; i < count; i++)
            {
                inputs[i * 2].type = INPUT_MOUSE;
                inputs[i * 2].mi.dwFlags = downFlag;
                inputs[i * 2 + 1].type = INPUT_MOUSE;
                inputs[i * 2 + 1].mi.dwFlags = upFlag;
            }
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) == 0)
                Program.Log("SendInput failed: " + Marshal.GetLastWin32Error());
        }
    }
}
