using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("栖边")]
[assembly: AssemblyDescription("支持自定义栏目的桌面启动器")]
[assembly: AssemblyVersion("1.13.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace Qibian
{
    internal class Host : Application
    {
        public Preferences Prefs;
        public Storage Files;
        public ShellIcons Icons;
        public ImageSource Mark;
        public Rect Work;
        public double Dpi;
        public DesktopView View { get { return new DesktopView(Prefs,Work); } }
        public Point LayoutMouse() { return View.ToLayout(Native.Mouse(Dpi)); }
        public bool DragActive, RefreshSoon, HotkeyActive;
        public Dock Side, Bottom;
        public readonly List<Dock> ExtraDocks=new List<Dock>();
        public IEnumerable<Dock> Docks { get { return new[]{Side,Bottom}.Concat(ExtraDocks); } }
        public Entry SwapSource { get; private set; }
        public Shelf Panel;
        DispatcherTimer watch;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem showItem;
        System.Drawing.Icon trayIcon;
        bool hidden, closing;
        int ticks;
        IntPtr lastDesktop, lastAbove;

        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\QibianDock.Desktop.1",out first))
            {
                if (!first)
                {
                    Native.PostMessage(new IntPtr(0xffff),Native.Wake,IntPtr.Zero,IntPtr.Zero);
                    return;
                }
                var host = new Host { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                try { host.Run(); }
                catch (Exception ex)
                {
                    MessageBox.Show("栖边启动时遇到问题。\n"+ex.GetBaseException().Message,"栖边");
                }
                finally { host.Cleanup(); }
                GC.KeepAlive(mutex);
            }
        }

        public static ResourceDictionary ReadTheme()
        {
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                return (ResourceDictionary)XamlReader.Load(stream);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Resources=ReadTheme();
            Files = new Storage(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QibianDock"));
            Prefs=Files.Read();
            Icons=new ShellIcons(Files);
            foreach (var pin in Prefs.Pins().Concat(Prefs.Library)) Files.Keep(pin);
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Qibian.ico"))
            {
                trayIcon = new System.Drawing.Icon(stream,32,32);
                Mark = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(trayIcon.Handle, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                Mark.Freeze();
            }
            CreateTray();
            Side=new Dock(this,true);
            Bottom=new Dock(this,false);
            foreach(var bar in Prefs.Extras) ExtraDocks.Add(new Dock(this,bar.Vertical,bar));
            RegisterShortcut();
            Layout();
            foreach(var dock in Docks) dock.Show();
            Save();
            if (Files.Warning!=null) Notify(Files.Warning);
            watch = new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromMilliseconds(125) };
            watch.Tick+=Tick; watch.Start();
        }

        void CreateTray()
        {
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("打开应用库",null,delegate { ToggleLibrary(); });
            menu.Items.Add("栖边设置",null,delegate { ToggleSettings(); });
            menu.Items.Add("新建横栏",null,delegate { NewBar(false); });
            menu.Items.Add("新建竖栏",null,delegate { NewBar(true); });
            menu.Items.Add("新建网格栏…",null,delegate { EditLayout(Side,7,true); });
            showItem = new Forms.ToolStripMenuItem("暂时隐藏所有栏");
            showItem.Click+=delegate { if (hidden) ShowBars(); else HideBars(); };
            menu.Items.Add(showItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出栖边",null,delegate { Quit(); });
            tray=new Forms.NotifyIcon { Icon=trayIcon, Text="栖边 · 桌面启动栏", ContextMenuStrip=menu, Visible=true };
            tray.MouseClick+=delegate(object s,Forms.MouseEventArgs args) {
                if (args.Button==Forms.MouseButtons.Left) { if (hidden) ShowBars(); else ToggleLibrary(); }
            };
        }

        void Tick(object sender,EventArgs args)
        {
            if (closing || DragActive || Docks.Any(d=>d.Busy)) return;
            bool recheck=RefreshSoon || (++ticks%8)==0;
            if (recheck)
            {
                double dpi;
                Rect current=Native.Work(Side.Handle,out dpi);
                if (RefreshSoon || Work!=current || Math.Abs(dpi-Dpi)>.001) Layout();
            }
            if (!hidden) CheckDesktopLayer(recheck);
            if (hidden || Prefs.AutoHide==0) return;
            var mouse=Native.Mouse(Dpi);
            var front=Native.Foreground(Dpi);
            foreach(var dock in Docks) dock.Check(mouse,front,Panel!=null || SwapSource!=null || dock.HasSelection);
        }

        public void BeginSwap(Entry item)
        {
            if (item==null || !Prefs.Pins().Contains(item)) return;
            SwapSource=item;
            foreach (var dock in Docks) dock.RefreshSwap();
        }

        public void EndSwap(Entry target=null)
        {
            if (SwapSource==null) return;
            var first=SwapSource;
            SwapSource=null;
            if (Prefs.Swap(first,target)) Changed();
            else foreach (var dock in Docks) dock.RefreshSwap();
        }

        protected override void OnDeactivated(EventArgs e)
        {
            // Moving between our own docks keeps the pending selection.
            EndSwap();
            base.OnDeactivated(e);
        }

        internal void CheckDesktopLayer(bool force=true)
        {
            // Explorer reorders its own window without notifying the docks.
            // Track that boundary even when auto-hide has been disabled.
            IntPtr desktop=Native.DesktopHost();
            IntPtr above=desktop==IntPtr.Zero ? IntPtr.Zero : Native.GetWindow(desktop,3);
            if(!force && desktop==lastDesktop && above==lastAbove) return;
            var handles=new HashSet<IntPtr>(Docks.Select(d=>d.Handle));
            foreach(var dock in Docks)
                if(dock.IsVisible && Native.NeedsPlacement(dock.Handle,handles,desktop))
                    Native.Lower(dock.Handle);
            lastDesktop=desktop;
            lastAbove=desktop==IntPtr.Zero ? IntPtr.Zero : Native.GetWindow(desktop,3);
        }

        public void Layout()
        {
            RefreshSoon=false;
            Work=Native.Work(Side.Handle,out Dpi);
            if (Work.Width<240 || Work.Height<180) { RefreshSoon=true; return; }
            Prefs.RememberLayoutSize(Work.Width,Work.Height);
            RenderBars();
        }
        public void RenderBars()
        {
            Side.Build(0);
            Bottom.Build(Side.Body.Width);
            foreach(var dock in ExtraDocks)
            {
                dock.Build(0);
                if (dock.Frame.Corner==0 && dock.Frame.X<0 && dock.Frame.Y<0)
                {
                    PlaceNew(dock);
                    dock.Build(0);
                }
            }
            if (Panel!=null) Panel.Place();
        }

        void PlaceNew(Dock dock)
        {
            var area=View.Layout;
            var previous=Docks.TakeWhile(d=>d!=dock).Select(d=>d.Body).ToArray();
            Rect best=dock.Body;
            double score=Double.MaxValue;
            double w=best.Width,h=best.Height;
            for(double offset=0;offset<=(dock.Vertical?area.Width-w:area.Height-h);offset+=dock.Vertical?w+10:h+10)
            {
                for(double along=0;along<=(dock.Vertical?area.Height-h:area.Width-w);along+=dock.Vertical?h+12:w+12)
                {
                    Rect test=new Rect(area.Right-w-8-(dock.Vertical?offset:along),area.Top+8+(dock.Vertical?along:offset),w,h);
                    if(!area.Contains(test)) continue;
                    double overlap=0;
                    foreach(var old in previous)
                    {
                        var r=Rect.Intersect(test,old);
                        if(!r.IsEmpty) overlap+=r.Width*r.Height;
                    }
                    if(overlap<score) { score=overlap; best=test; }
                    if(score==0) break;
                }
                if(score==0) break;
            }
            dock.LayoutMap.SaveFrame(best,false);
        }
        public void NewBar(bool vertical,int rows=0,int columns=0)
        {
            ClosePanel();
            ShowBars();
            var bar=Prefs.NewBar(vertical,rows,columns);
            var dock=new Dock(this,vertical,bar);
            ExtraDocks.Add(dock);
            RenderBars(); Save(); dock.Show();
        }
        public void DeleteBar(Dock dock)
        {
            if(dock.Extra==null) return;
            if(dock.Items.Count>0 && MessageBox.Show(dock,"移除“"+dock.Label+"”后，里面的入口将保留在应用库的“已添加”中。继续吗？",
                "移除栏目",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
            ClosePanel();
            Prefs.RemoveBar(dock.Extra);
            ExtraDocks.Remove(dock); dock.Close(); Changed();
        }

        public void EditLayout(Dock dock,int page,bool create=false)
        {
            if(page==7 && !create && dock.Extra==null) return;
            ClosePanel();
            if(hidden) ShowBars();
            dock.Collapse(false);
            Panel=new Shelf(this,page,dock.Vertical,dock);
            if(page==6) Panel.BarPosition(); else Panel.BarForm(create);
            Panel.Place(); Panel.Show(); Panel.Activate();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(Panel).Handle);
        }

        public void EditBarStyle(Dock dock)
        {
            ClosePanel();
            if (hidden) ShowBars();
            dock.Collapse(false);
            Panel=new Shelf(this,5,dock.Vertical,dock);
            Panel.BarEditor();
            Panel.Place(); Panel.Show(); Panel.Activate();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(Panel).Handle);
        }

        public void EditFolder(Dock dock,Entry item)
        {
            if(!item.Folder) return;
            ClosePanel();
            Panel=new Shelf(this,4,dock.Vertical,dock);
            Panel.FolderEditor(item);
            Panel.Place(); Panel.Show(); Panel.Activate();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(Panel).Handle);
        }

        public void EditPosition(Dock dock,Entry item)
        {
            ClosePanel();
            Panel=new Shelf(this,3,dock.Vertical,dock);
            Panel.PositionEditor(item);
            Panel.Place(); Panel.Show(); Panel.Activate();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(Panel).Handle);
        }
        public void RenameBar(Dock dock)
        {
            ClosePanel();
            Panel=new Shelf(this,2,dock.Vertical,dock);
            Panel.RenameBar(dock);
            Panel.Place(); Panel.Show(); Panel.Activate();
        }

        public void ShowBars()
        {
            hidden=false;
            if(showItem!=null) showItem.Text="暂时隐藏所有栏";
            foreach(var dock in Docks) { dock.Collapse(false); dock.Show(); }
        }
        public void HideBars()
        {
            ClosePanel();
            hidden=true;
            if(showItem!=null) showItem.Text="显示所有栏";
            foreach(var dock in Docks) dock.Hide();
        }
        public void ClosePanel()
        {
            EndSwap();
            if (Panel!=null) Panel.Close();
        }
        public void ToggleLibrary()
        {
            if (Panel!=null && Panel.Page==0) ClosePanel();
            else OpenPanel(0,true);
        }
        public void ToggleSettings()
        {
            if (Panel!=null && Panel.Page==1) ClosePanel();
            else OpenPanel(1,true);
        }
        public void OpenPanel(int page,bool side,Dock anchor=null)
        {
            ClosePanel();
            ShowBars();
            Panel=new Shelf(this,page,side,anchor);
            Panel.Place(); Panel.Show(); Panel.Activate();
            Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(Panel).Handle);
        }

        public void RegisterShortcut()
        {
            if (HotkeyActive) Native.UnregisterHotKey(Side.Handle,42);
            HotkeyActive=Prefs.Hotkey && Native.RegisterHotKey(Side.Handle,42,0x4003,0x20);
        }

        public void Save()
        {
            try { Files.Save(Prefs); }
            catch (Exception ex) { Notify("布局保存失败\n"+ex.Message); }
        }
        public void Changed()
        {
            Save(); Layout();
            if (Panel!=null && Panel.Page==0) Panel.UpdatePins();
        }
        public void SetSize(int size)
        {
            size=Math.Max(0,Math.Min(2,size));
            if (size==Prefs.Size) return;
            Prefs.Size=size; Changed();
            if (Panel!=null && Panel.Page==1) Panel.Settings();
        }
        public void ResetSizes()
        {
            Prefs.ResetSizes(); Changed();
            if (Panel!=null && Panel.Page==1) Panel.Settings();
        }
        public void ResetPositions()
        {
            Prefs.ResetPositions(); Layout(); Save();
        }
        public virtual void Launch(Entry e)
        {
            ClosePanel();
            try { Native.Open(Files.Resolve(e),e.IsSystem); }
            catch (System.ComponentModel.Win32Exception err) { if (err.NativeErrorCode!=1223) Notify("无法打开 "+e.Name+"\n"+err.Message); }
            catch (Exception ex) { Notify("无法打开 "+e.Name+"\n"+ex.Message); }
        }
        public void Pin(Entry e,bool side,int position)
        {
            Pin(e,side?Side:Bottom,position);
        }
        public void Pin(Entry e,Dock dock,int position)
        {
            Prefs.Move(e,dock.Items,position);
            Files.Keep(Prefs.Find(e.Target));
            Changed();
        }
        public void AddPaths(string[] paths,Dock dock,int position)
        {
            AddEntries(paths.Where(path=>File.Exists(path) || Directory.Exists(path)).Select(path=>{
                var entry=Entry.FromFile(path);
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if (!entry.Folder && ext!=".lnk" && ext!=".exe" && ext!=".url" && ext!=".appref-ms")
                    entry.Name=Path.GetFileName(path);
                return entry;
            }),dock,position);
        }
        public void AddEntries(IEnumerable<Entry> entries,Dock dock,int position)
        {
            foreach (var imported in entries)
            {
                var existing=Prefs.Find(imported.Target);
                if (existing!=null && dock!=null && dock.Items.Contains(existing)) continue;
                var entry=existing ?? Prefs.Library.FirstOrDefault(x=>x.Same(imported.Target)) ?? imported;
                Files.Keep(entry);
                if (dock==null) Prefs.Collect(entry);
                else Prefs.Move(entry,dock.Items,position);
                if (position < Int32.MaxValue) position++;
            }
            if (dock==null) Save(); else Changed();
        }
        public void Remove(Entry e)
        {
            Prefs.RemovePin(e);
            Changed();
        }
        public void Rename(Entry e)
        {
            ClosePanel();
            ShowBars();
            var anchor=Docks.FirstOrDefault(d=>d.Items.Contains(e)) ?? Side;
            Panel=new Shelf(this,2,anchor.Vertical,anchor);
            Panel.Rename(e);
            Panel.Place(); Panel.Show(); Panel.Activate();
        }
        public void Notify(string text)
        {
            if (tray!=null) tray.ShowBalloonTip(3600,"栖边",text,Forms.ToolTipIcon.Info);
        }

        void Cleanup()
        {
            if (closing) return;
            closing=true;
            if (watch!=null) watch.Stop();
            if (HotkeyActive && Side!=null) Native.UnregisterHotKey(Side.Handle,42);
            if (tray!=null) { tray.Visible=false; tray.Dispose(); }
            if (trayIcon!=null) trayIcon.Dispose();
        }
        public void Quit()
        {
            Cleanup();
            Shutdown();
        }
        protected override void OnExit(ExitEventArgs e) { Cleanup(); base.OnExit(e); }
    }
}
