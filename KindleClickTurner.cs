using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyFileVersion("1.4.0.0")]
static class Program {
    [STAThread]
    static int Main(string[] args) {
        if (args.Length == 1 && args[0] == "--self-test") return SelfTest();
        if (args.Length == 1 && args[0] == "--check-hotkey") {
            using (var key = new HotKey(delegate {})) return key.Name.EndsWith("+K") ? 41 : key.Name.EndsWith("+J") ? 42 : 43;
        }
        if (args.Length == 1 && args[0] == "--check-legacy") {
            if (!RegisterHotKey(IntPtr.Zero,1,0x4003,0x4B))
                return Marshal.GetLastWin32Error() == 1409 ? 51 : 52;
            UnregisterHotKey(IntPtr.Zero,1); return 50;
        }
        if (args.Length == 1 && args[0] == "--probe") {
            foreach (Process p in Process.GetProcessesByName("Kindle")) using (p) {
                IntPtr h = p.MainWindowHandle;
                if (!LooksLikeKindle(h)) continue;
                Rectangle b = ClientBounds(h);
                return ReaderVisible(h,b) ? 20 : 10;
            }
            return 30;
        }
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) {}
        bool first;
        using (var mutex = new System.Threading.Mutex(true, "Local\\Fairy.KindleClickTurner", out first)) {
            if (!first) { MessageBox.Show("すでに起動しています。タスクトレイの本アイコンから終了できます。","Kindle クリック送り"); return 0; }
            Application.EnableVisualStyles();
            using (var app = new Controller()) Application.Run(app);
        }
        return 0;
    }

    static readonly PropertyCondition Shelf = new PropertyCondition(AutomationElement.AutomationIdProperty, "filter-button");
    static readonly PropertyCondition Document = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document);
    static readonly OrCondition Chevrons = new OrCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, "page-chevron-container-right"),
        new PropertyCondition(AutomationElement.AutomationIdProperty, "page-chevron-container-left"),
        new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
            new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty,"left"),
                new PropertyCondition(AutomationElement.AutomationIdProperty,"right"))));
    static bool ReaderVisible(IntPtr h, Rectangle bounds) {
        if (bounds.Width < 260 || bounds.Height < 260) return false;
        try {
            var root = AutomationElement.FromHandle(h);
            if (root == null || root.FindFirst(TreeScope.Descendants,Shelf) != null) return false;
            return root.FindFirst(TreeScope.Descendants,Document) != null &&
                root.FindFirst(TreeScope.Descendants,Chevrons) != null;
        } catch (Exception) { return false; }
    }

    static Rectangle ReadingArea(Rectangle b) {
        int top = Math.Max(76,b.Height * 12 / 100);
        int bottom = Math.Max(66,b.Height * 12 / 100);
        return Rectangle.FromLTRB(b.Left,b.Top+top,b.Right,b.Bottom-bottom);
    }
    static ushort ScanForClick(int x, int width) { return (ushort)(2L*x < width ? 0x4B : 0x4D); }
    static int SelfTest() {
        int expected = IntPtr.Size == 8 ? 40 : 28;
        if (Marshal.SizeOf(typeof(INPUT)) != expected) return 1;
        Rectangle b = new Rectangle(-2048,100,2048,886);
        Rectangle a = ReadingArea(b);
        if (a.Left != -2048 || a.Width != 2048 || a.Top != 206 || a.Bottom != 880) return 2;
        if (ScanForClick(0,a.Width)!=0x4B || ScanForClick(1023,a.Width)!=0x4B ||
            ScanForClick(1024,a.Width)!=0x4D || ScanForClick(2047,a.Width)!=0x4D) return 3;
        return 0;
    }
    static bool LooksLikeKindle(IntPtr hwnd) {
        if (hwnd == IntPtr.Zero) return false;
        uint pid; GetWindowThreadProcessId(hwnd, out pid);
        IntPtr p = OpenProcess(0x1000,false,pid);
        if (p == IntPtr.Zero) return false;
        try {
            int len = 128; var name = new StringBuilder(len);
            return GetPackageFamilyName(p,ref len,name) == 0 &&
                String.Equals(name.ToString(), "AMZNKindle.AmazonKindleReadingApp_m1sc522ngdk36", StringComparison.OrdinalIgnoreCase);
        } finally { CloseHandle(p); }
    }
    static Rectangle ClientBounds(IntPtr hwnd) {
        RECT r; POINT p = new POINT();
        if (!GetClientRect(hwnd,out r) || !ClientToScreen(hwnd,ref p)) return Rectangle.Empty;
        return new Rectangle(p.X,p.Y,r.R-r.L,r.B-r.T);
    }

    sealed class Controller : ApplicationContext {
                readonly HookProc callback;
        readonly System.Collections.Generic.Queue<Point> pending = new System.Collections.Generic.Queue<Point>();
        IntPtr mouseHook;
        POINT pressedAt;
        bool pressed, dragged;
        readonly HotKey hotkey;
        readonly NotifyIcon tray;
        readonly Timer timer, delayed;
        IntPtr target;
        Rectangle cachedBounds;
        int lastProbe; bool recheck; IntPtr lastOtherWindow; bool waitingForKindle;
        public Controller() {
            callback = Mouse;
            var menu = new ContextMenuStrip();
            menu.Items.Add("使い方", null, delegate { Guide(); });
            menu.Items.Add("5秒後に開始", null, delegate { QueueStart(); });
            menu.Items.Add("一時停止", null, delegate { delayed.Stop(); Stop(); });
            menu.Items.Add("終了", null, delegate { ExitThread(); });
            tray = new NotifyIcon { Icon=SystemIcons.Information, Text="Kindle クリック送り（停止中）", ContextMenuStrip=menu, Visible=true };
            tray.DoubleClick += delegate { Guide(); };
            hotkey = new HotKey(Toggle);
            timer = new Timer { Interval=40 };
            timer.Tick += delegate { Refresh(); };
            delayed = new Timer { Interval=5000 };
            delayed.Tick += delegate { delayed.Stop(); Start(); };
            timer.Start();
            Hint(hotkey.Registered ? ("Kindleで本を開いて " + hotkey.Name) : "タスクトレイの「5秒後に開始」を使ってください。");
        }
        void Guide() {
            delayed.Stop(); Stop();
            string instruction = hotkey.Registered ? hotkey.Name+"で開始／停止。" : "トレイの「5秒後に開始」を選んでKindleに戻る。";
            MessageBox.Show("新しいWindows版Kindleで本を開き、"+instruction+"\n読書画面の左半分を左クリック：次、右半分：前。\n画面上下の操作バーはそのままです。本棚では待機し、本を開くと自動で再開します。別のアプリに切り替えると一時待機し、Kindleに戻ると自動で再開します。\n通常表示・全画面表示で使えます。本文内を選択するときは停止してください。","Kindle クリック送り");
        }
        void Hint(string text) { tray.ShowBalloonTip(2500,"Kindle クリック送り",text,ToolTipIcon.Info); }
        void Stop() {
            target=IntPtr.Zero; lastOtherWindow=IntPtr.Zero; waitingForKindle=false;
            SuspendCapture();
            tray.Text="Kindle クリック送り（停止中）";
        }
        void SuspendCapture() {
            if (mouseHook!=IntPtr.Zero) { UnhookWindowsHookEx(mouseHook); mouseHook=IntPtr.Zero; }
            pressed=false; pending.Clear();
            if (target!=IntPtr.Zero) tray.Text="Kindle クリック送り（読書画面を待機中）";
        }
        void QueueStart() {
            Stop();
            delayed.Stop();
            delayed.Start();
            Hint("5秒以内にKindleの読書画面へ戻ってください。");
        }
        void Toggle() {
            delayed.Stop();
            if (target != IntPtr.Zero) { Stop(); Hint("停止しました"); return; }
            Start();
        }
        void Start() {
            IntPtr h = GetForegroundWindow();
            Rectangle b = ClientBounds(h);
            if (!LooksLikeKindle(h) || !ReaderVisible(h,b)) {
                Hint("新しいKindleで本を開き、読書画面を前面にしてください。");
                return;
            }
            if (GetForegroundWindow()!=h) return;
            target=h; cachedBounds=b; lastProbe=Environment.TickCount; recheck=false;
            lastOtherWindow=IntPtr.Zero; waitingForKindle=false;
            BeginCapture();
        }
        void BeginCapture() {
            if (mouseHook!=IntPtr.Zero) return;
            mouseHook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
            if (mouseHook==IntPtr.Zero) { Stop(); Hint("クリック受付を開始できませんでした。"); return; }
            tray.Text="Kindle クリック送り（有効）";
        }
        void Refresh() {
            if (target==IntPtr.Zero) return;
            IntPtr h=GetForegroundWindow();
            if (h!=target) {
                if (waitingForKindle && h==lastOtherWindow) return;
                if (!LooksLikeKindle(h)) { WaitForKindle(h); return; }
                SuspendCapture(); target=h; recheck=true;
            }
            if (waitingForKindle) { waitingForKindle=false; lastOtherWindow=IntPtr.Zero; recheck=true; }
            if (!IsWindow(target)) { Stop(); return; }
            Rectangle b=ClientBounds(target);
            if (IsIconic(target) || b.Width<260 || b.Height<260) { SuspendCapture(); return; }
            if (recheck || b!=cachedBounds || unchecked(Environment.TickCount-lastProbe)>(mouseHook==IntPtr.Zero?140:280)) {
                bool reader=ReaderVisible(target,b);
                cachedBounds=b; lastProbe=Environment.TickCount; recheck=false;
                if (GetForegroundWindow()!=target) return;
                if (reader) BeginCapture(); else SuspendCapture();
            }
            if (pending.Count!=0) Click(pending.Dequeue());
        }
        void WaitForKindle(IntPtr h) {
            if (!IsWindow(target)) { Stop(); return; }
            if (!waitingForKindle) SuspendCapture();
            waitingForKindle=true; lastOtherWindow=h; recheck=true;
            tray.Text="Kindle クリック送り（Kindleに戻るまで待機中）";
        }
        IntPtr Mouse(int code, IntPtr wm, IntPtr info) {
            int kind=wm.ToInt32();
            try {
                if (code>=0 && target!=IntPtr.Zero && GetForegroundWindow()==target &&
                    (kind==0x201 || (pressed && (kind==0x200 || kind==0x202)))) {
                    POINT p=(POINT)Marshal.PtrToStructure(info,typeof(POINT));
                    var screen=new Point(p.X,p.Y);
                    if (kind==0x201) {
                        var b=ClientBounds(target);
                        if (recheck) return CallNextHookEx(mouseHook,code,wm,info);
                        if (!ReadingArea(b).Contains(screen)) {
                            recheck=true; pending.Clear();
                            return CallNextHookEx(mouseHook,code,wm,info);
                        }
                        if (b.Width>=260 && b.Height>=260 &&
                            GetAncestor(WindowFromPoint(p),2)==target &&
                            !HeldModifier()) {
                            pressedAt=p; pressed=true; dragged=false; return new IntPtr(1);
                        }
                    } else if (kind==0x200) {
                        if (Math.Abs(p.X-pressedAt.X)>7 || Math.Abs(p.Y-pressedAt.Y)>7) dragged=true;
                    } else {
                        pressed=false;
                        if (!dragged && pending.Count<8 && GetAncestor(WindowFromPoint(p),2)==target) pending.Enqueue(screen);
                        return new IntPtr(1);
                    }
                }
            } catch (Exception) { pressed=false; }
            return CallNextHookEx(mouseHook,code,wm,info);
        }
        static bool HeldModifier() {
            return (GetAsyncKeyState(0x10)&0x8000)!=0 || (GetAsyncKeyState(0x11)&0x8000)!=0 ||
                (GetAsyncKeyState(0x12)&0x8000)!=0 || (GetAsyncKeyState(0x5B)&0x8000)!=0 ||
                (GetAsyncKeyState(0x5C)&0x8000)!=0;
        }
        void Click(Point pt) {
            IntPtr h=target;
            if (h==IntPtr.Zero) return;
            if (GetForegroundWindow()!=h) { WaitForKindle(GetForegroundWindow()); return; }
            if ((GetAsyncKeyState(0x10)&0x8000)!=0 || (GetAsyncKeyState(0x11)&0x8000)!=0 || (GetAsyncKeyState(0x12)&0x8000)!=0 ||
                (GetAsyncKeyState(0x5B)&0x8000)!=0 || (GetAsyncKeyState(0x5C)&0x8000)!=0) return;
            var b=ClientBounds(h);
            if (!ReaderVisible(h,b)) { SuspendCapture(); return; }
            var a=ReadingArea(b);
            if (!a.Contains(pt) || GetForegroundWindow()!=h) return;
            ushort scan=ScanForClick(pt.X-a.Left,a.Width);
            INPUT[] keys={Key(scan,0x9),Key(scan,0xB)};
            if (SendInput(2,keys,Marshal.SizeOf(typeof(INPUT)))!=2) { Stop(); Hint("Kindleにキー入力を送れなかったので停止しました。"); }
        }
        protected override void ExitThreadCore() {
            timer.Stop(); delayed.Stop(); Stop(); tray.Visible=false; base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) { timer.Dispose(); delayed.Dispose(); hotkey.Dispose(); Stop(); tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            base.Dispose(disposing);
        }
    }
    sealed class HotKey : NativeWindow, IDisposable {
        readonly Action action;
        public readonly bool Registered; public readonly string Name;
        public HotKey(Action action) {
            this.action=action;
            CreateHandle(new CreateParams { Parent=new IntPtr(-3) });
                        if (RegisterHotKey(Handle,1,0x4007,0x4B)) { Registered=true; Name="Ctrl+Alt+Shift+K"; }
            else if (RegisterHotKey(Handle,1,0x4007,0x4A)) { Registered=true; Name="Ctrl+Alt+Shift+J"; }
            else { Registered=false; Name=""; }
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg==0x0312 && m.WParam.ToInt32()==1) action();
            else base.WndProc(ref m);
        }
        public void Dispose(){ if(Registered) UnregisterHotKey(Handle,1); DestroyHandle(); }
    }
    static INPUT Key(ushort scan,uint flags) {
        var i=new INPUT(); i.Type=1; i.Data.Keyboard.Scan=scan; i.Data.Keyboard.Flags=flags; return i;
    }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint Type; public UNION Data; }
    [StructLayout(LayoutKind.Explicit)] struct UNION {
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
        [FieldOffset(0)] public MOUSEINPUT Mouse;
    }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk,Scan; public uint Flags,Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
    delegate IntPtr HookProc(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,HookProc callback,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr msg,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string module);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref POINT p);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint n,INPUT[] inputs,int size);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetPackageFamilyName(IntPtr h,ref int len,StringBuilder name);
}