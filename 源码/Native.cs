using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Qibian
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Box { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] internal struct Pixel { public int X, Y; }
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int param, out Box value, int update);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Pixel p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pixel point);
        public static bool UnderCursor(IntPtr window)
        {
            Pixel p;
            return GetCursorPos(out p) && WindowFromPoint(p)==window;
        }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Box b);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, int mod, int key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr h,uint command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr key,string name);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr reserved);
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);

        // Let Windows own click-away, keyboard navigation and dismissal, even
        // when the command is opened over a different foreground application.
        public static int PickCommand(IntPtr owner,IList<string> labels)
        {
            IntPtr popup=CreatePopupMenu();
            if (popup==IntPtr.Zero) return -1;
            try
            {
                for(int i=0;i<labels.Count;i++)
                {
                    var text=labels[i];
                    AppendMenu(popup,text==null?0x800u:0u,(UIntPtr)(uint)(i+1),
                        text==null ? null : text.Replace("&","&&"));
                }
                Pixel point; GetCursorPos(out point);
                SetForegroundWindow(owner);
                int result=TrackPopupMenuEx(popup,0x102,point.X,point.Y,owner,IntPtr.Zero);
                PostMessage(owner,0,IntPtr.Zero,IntPtr.Zero);
                return result-1;
            }
            finally { DestroyMenu(popup); }
        }
        public static readonly int Wake = RegisterWindowMessage("Qibian.Launcher.Wake.2026.1");
        static readonly int Pid = Process.GetCurrentProcess().Id;

        const int NoSize=1, NoMove=2, NoZOrder=4, NoActivate=0x10, Showing=0x40, NoOwnerZOrder=0x200;
        static readonly IntPtr Bottom=new IntPtr(1);
        const uint NextWindow=2,PreviousWindow=3;
        const int ExtendedStyle=-20,TopmostStyle=8;

        // Show Desktop raises Explorer's desktop above ordinary windows.
        // Follow the window that hosts the desktop icons, never the taskbar.
        internal static IntPtr DesktopHost()
        {
            var shell=GetShellWindow();
            if(shell==IntPtr.Zero || FindWindowEx(shell,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)
                return shell;
            uint shellPid;
            GetWindowThreadProcessId(shell,out shellPid);
            IntPtr worker=IntPtr.Zero;
            for(int i=0;i<128;i++)
            {
                worker=FindWindowEx(IntPtr.Zero,worker,"WorkerW",null);
                if(worker==IntPtr.Zero) break;
                uint pid;
                GetWindowThreadProcessId(worker,out pid);
                if(pid==shellPid && IsWindowVisible(worker) &&
                    FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)
                    return worker;
            }
            return shell;
        }

        static IntPtr DesktopPredecessor(IntPtr dock)
        {
            var desk=DesktopHost();
            if(desk==IntPtr.Zero || !IsWindowVisible(desk)) return Bottom;
            var above=GetWindow(desk,PreviousWindow);
            // Never promote a dock into the always-on-top band.
            if(above!=IntPtr.Zero && (GetWindowLong(above,ExtendedStyle)&TopmostStyle)!=0)
                return IntPtr.Zero; // HWND_TOP within the normal band
            return above;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowPos
        {
            public IntPtr Window, After;
            public int X, Y, Width, Height, Flags;
        }

        public static void KeepDockBelow(IntPtr data)
        {
            if(data==IntPtr.Zero) return;
            var pos=(WindowPos)Marshal.PtrToStructure(data,typeof(WindowPos));
            if((pos.Flags & (NoZOrder|Showing))==NoZOrder) return;
            // Preserve activation so a selected icon can still receive arrow keys.
            pos.After=DesktopPredecessor(pos.Window);
            pos.Flags|=NoOwnerZOrder;
            if(pos.After==pos.Window) pos.Flags|=NoZOrder;
            else pos.Flags&=~NoZOrder;
            Marshal.StructureToPtr(pos,data,false);
        }

        public static void Lower(IntPtr h)
        {
            var after=DesktopPredecessor(h);
            if(after!=h)
                SetWindowPos(h,after,0,0,0,0,NoMove|NoSize|NoActivate|NoOwnerZOrder);
        }

        public static bool NeedsPlacement(IntPtr dock,HashSet<IntPtr> docks,IntPtr desktop)
        {
            if(IsIconic(dock)) { ShowWindow(dock,4); return true; } // SW_SHOWNOACTIVATE
            // Stop at the desktop: when it is raised, the windows below it
            // must not pull the docks back down behind the desktop.
            IntPtr next=dock;
            for(int i=0;i<1024;i++)
            {
                next=GetWindow(next,NextWindow);
                if(next==desktop) return false;
                if(next==IntPtr.Zero || next==dock) return desktop!=IntPtr.Zero;
                if(docks.Contains(next) || !IsWindowVisible(next) || IsIconic(next)) continue;
                var cls=new StringBuilder(64);
                GetClassName(next,cls,cls.Capacity);
                if(cls.ToString()=="Progman" || cls.ToString()=="WorkerW") continue;
                return true;
            }
            return false;
        }

        public static void Tool(IntPtr h, bool noActivate)
        {
            SetWindowLong(h, -20, (GetWindowLong(h, -20) | 0x80 | (noActivate ? 0x08000000 : 0)) & ~0x40000);
        }

        public static Rect Work(IntPtr window, out double dpi)
        {
            Box r;
            dpi = Math.Max(1, GetDpiForWindow(window) / 96.0);
            if (!SystemParametersInfo(48, 0, out r, 0) || r.R <= r.L || r.B <= r.T)
                return SystemParameters.WorkArea;
            return new Rect(r.L/dpi, r.T/dpi, Math.Floor((r.R-r.L)/dpi), Math.Floor((r.B-r.T)/dpi));
        }

        public static Point Mouse(double dpi)
        {
            Pixel p; GetCursorPos(out p);
            return new Point(p.X/dpi, p.Y/dpi);
        }

        public static Rect Foreground(double dpi)
        {
            var h = GetForegroundWindow();
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == Pid) return Rect.Empty;
            var kind = new StringBuilder(100);
            GetClassName(h, kind, kind.Capacity);
            switch (kind.ToString())
            {
                case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": return Rect.Empty;
            }
            Box r;
            if (!GetWindowRect(h, out r) || r.R <= r.L || r.B <= r.T) return Rect.Empty;
            return new Rect(r.L/dpi, r.T/dpi, (r.R-r.L)/dpi, (r.B-r.T)/dpi);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Startup
        {
            get
            {
                try { using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && String.Equals(key.GetValue("QibianDock") as string,
                        "\"" + System.Windows.Forms.Application.ExecutablePath + "\"", StringComparison.OrdinalIgnoreCase); }
                catch (Exception) { return false; }
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue("QibianDock", "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    else key.DeleteValue("QibianDock", false);
                }
            }
        }

        public static void Open(string path, bool system)
        {
            if (system)
            {
                if (StartItems.IsApp(path))
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(
                        Environment.SpecialFolder.Windows),"explorer.exe"),"\""+path+"\"") {UseShellExecute=true});
                    return;
                }
                foreach (var e in Catalog.SystemItems())
                    if (e.Same(path))
                    {
                        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(
                            Environment.SpecialFolder.Windows), "explorer.exe"), "shell:" + e.Target) { UseShellExecute = true });
                        return;
                    }
                throw new ArgumentException("未知的系统入口。");
            }
            if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException("原位置已失效，请重新拖入入口。");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" });
        }
    }

    // Request the unadorned system image list icon. Never read a shortcut's command line.
    internal class ShellIcons
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Info
        {
            public IntPtr icon;
            public int index;
            public uint attr;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)] public string type;
        }
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attrs, out Info info, uint size, uint flags);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr ctx, out IntPtr pidl, uint attr, out uint attrOut);
        [DllImport("shell32.dll", EntryPoint="SHGetFileInfoW")] static extern IntPtr GetPidlInfo(IntPtr pidl, uint attrs, out Info info, uint size, uint flags);
        [DllImport("comctl32.dll")] static extern IntPtr ImageList_GetIcon(IntPtr list, int index, int flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        internal static ImageSource Read(string path, bool sys)
        {
            Info info;
            IntPtr list;
            uint size = (uint)Marshal.SizeOf(typeof(Info));
            if (sys)
            {
                uint attrs; IntPtr id;
                if (SHParseDisplayName(path, IntPtr.Zero, out id, 0, out attrs) != 0) return null;
                try { list = GetPidlInfo(id, 0, out info, size, 0x4008); }
                finally { Marshal.FreeCoTaskMem(id); }
            }
            else list = SHGetFileInfo(path, 0, out info, size, 0x4000);
            if (list == IntPtr.Zero) return null;
            var icon = ImageList_GetIcon(list, info.index, 1);
            if (icon == IntPtr.Zero) return null;
            try
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            }
            finally { DestroyIcon(icon); }
        }

        readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, List<Action<ImageSource>>> waiting = new Dictionary<string, List<Action<ImageSource>>>(StringComparer.OrdinalIgnoreCase);
        readonly BlockingCollection<Entry> queue = new BlockingCollection<Entry>();
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Storage files;

        public ShellIcons(Storage storage)
        {
            files = storage;
            var t = new Thread(Loop) { IsBackground = true, Name = "Qibian Shell Icons" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        public void Load(Entry e, Action<ImageSource> apply)
        {
            ImageSource image;
            if (cache.TryGetValue(e.Target, out image)) { apply(image); return; }
            List<Action<ImageSource>> listeners;
            if (waiting.TryGetValue(e.Target, out listeners)) { listeners.Add(apply); return; }
            waiting.Add(e.Target, new List<Action<ImageSource>> {apply});
            queue.Add(e);
        }
        public void Invalidate(Entry item) { cache.Remove(item.Target); }
        void Loop()
        {
            foreach (Entry e in queue.GetConsumingEnumerable())
            {
                ImageSource image = null;
                try { image = Read(files.Resolve(e), e.IsSystem); } catch (Exception) {}
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (image != null) cache[e.Target] = image;
                    var list = waiting[e.Target];
                    waiting.Remove(e.Target);
                    foreach (var callback in list) callback(image);
                }));
            }
        }
    }
}
