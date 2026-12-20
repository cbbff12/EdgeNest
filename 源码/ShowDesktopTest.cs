using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Reflection;

// Explicit, interactive integration test only. Not included in the launcher
// or the normal build. Exercise Explorer's Show Desktop and undo the toggle.
internal static class ShowDesktopTest
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L,T,R,B; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X,Y; }
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr parent);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint cmd);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w,uint cmd);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Rect r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder name,int max);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr w,IntPtr start,string name,string title);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int attr,out int value,int len);
    static string Kind(IntPtr w)
    {
        var b=new StringBuilder(128); GetClassName(w,b,b.Capacity);
        return b.ToString();
    }
    static int pid;
    static bool Sample(string label)
    {
        var shell=GetShellWindow(); var front=GetForegroundWindow();
        Console.WriteLine(label+"   desk="+shell+"  focus="+Kind(front));
        int count=0,hits=0,n=0,apps=0;
        var visited=new HashSet<IntPtr>();
        for(var w=GetTopWindow(IntPtr.Zero);w!=IntPtr.Zero && visited.Add(w) && n<2048;w=GetWindow(w,2))
        {
            n++;
            int owner; GetWindowThreadProcessId(w,out owner);
            bool visible=IsWindowVisible(w);
            if(!visible && owner!=pid && w!=shell) continue;
            string name=Kind(w);
            bool dock=owner==pid && name.StartsWith("HwndWrapper") && visible;
            bool desktop=w==shell || name=="WorkerW" || name=="Progman";
            bool minimized=IsIconic(w);
            int cloak; DwmGetWindowAttribute(w,14,out cloak,4);
            int ex=GetWindowLong(w,-20);
            if(!desktop && !dock)
            {
                if(visible && cloak==0 && !minimized && (ex&8)==0) apps++;
                continue;
            }
            Rect r; GetWindowRect(w,out r);
            var hit=GetAncestor(WindowFromPoint(new Point{ X=(r.L+r.R)/2,Y=(r.T+r.B)/2 }),2);
            var view=FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null);
            if(dock) { count++; if(hit==w) hits++; }
            Console.WriteLine("z={0} {1} {2} min={3} cloak={4} top={5} view={6} center={7} hit={8} appsAbove={9}",
                n,dock?"dock":name,w,minimized,cloak,(ex&8)!=0,view,hit,hit==w?"self":Kind(hit),apps);
        }
        return count>=2 && hits==count;
    }

    [STAThread] static int Main(string[] args)
    {
        pid=int.Parse(args[0]);
        Sample("before");
        if(args.Length<2 || args[1]!="--toggle") return 0;
        object shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        Action toggle=delegate { shell.GetType().InvokeMember("ToggleDesktop",BindingFlags.InvokeMethod,null,shell,null); };
        bool ok=false;
        toggle();
        try
        {
            Thread.Sleep(550); Sample("shown 550ms");
            Thread.Sleep(1150); ok=Sample("shown 1700ms");
        }
        finally
        {
            toggle();
            Thread.Sleep(800); Sample("after");
            Marshal.ReleaseComObject(shell);
        }
        return ok?0:2;
    }
}
