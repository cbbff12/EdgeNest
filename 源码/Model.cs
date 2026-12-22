using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace Qibian
{
    public class Entry
    {
        public string Name;
        public string Target;
        public bool Folder;
        public string Copy;
        public double X = -1, Y = -1;
        // Explicit coordinates refer to the image centre in the dock's own
        // logical pixels. Normal dragging uses the proportional X/Y pair.
        public double ExactX = -1, ExactY = -1;
        [XmlIgnore] public bool Precise { get { return ExactX>=0 && ExactY>=0; } }
        public double IconSize;
        [System.ComponentModel.DefaultValue(-1L)] public long GridCell=-1;
        public long Layer;
        public bool HideName;
        public Entry Shortcut() { return new Entry(Name,Target,Folder) { Copy=Copy }; }
        public void Unplace() { X=Y=ExactX=ExactY=-1; GridCell=-1; Layer=0; }
        public void SnapTo(long cell) { Unplace(); GridCell=cell; }
        internal void SwapPlacement(Entry other)
        {
            Exchange(ref X,ref other.X);
            Exchange(ref Y,ref other.Y);
            Exchange(ref ExactX,ref other.ExactX);
            Exchange(ref ExactY,ref other.ExactY);
            Exchange(ref IconSize,ref other.IconSize);
            Exchange(ref GridCell,ref other.GridCell);
            Exchange(ref Layer,ref other.Layer);
        }
        static void Exchange<T>(ref T a,ref T b) { T tmp=a; a=b; b=tmp; }
        [XmlIgnore] public string Source;

        public Entry() {}
        public Entry(string name, string target, bool folder = false, string source = null)
        { Name = name; Target = target; Folder = folder; Source = source; }

        public bool Same(string path)
        { return String.Equals(Target, path, StringComparison.OrdinalIgnoreCase); }

        [XmlIgnore] public bool IsSystem { get { return Target.StartsWith("::{", StringComparison.Ordinal) || StartItems.IsApp(Target); } }
        [XmlIgnore] public string HoverName
        {
            get
            {
                if(IsSystem || Folder) return Name;
                string ext=Path.GetExtension(Target);
                if (ext.Equals(".lnk",StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".url",StringComparison.OrdinalIgnoreCase)) return Name;
                return Path.GetFileName(Target);
            }
        }

        public static Entry FromFile(string path, string source = null)
        {
            bool dir = Directory.Exists(path);
            string name = dir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            if (String.IsNullOrWhiteSpace(name)) name = path;
            return new Entry(name, path, dir, source);
        }
    }

    public class BarFrame
    {
        public double X = -1, Y = -1;
        public double Width, Height;
        [System.ComponentModel.DefaultValue(0d)]
        public double MinThickness;
        public bool HideNames;
        public string BackgroundColor;
        public const int DefaultTransparency=3;
        [System.ComponentModel.DefaultValue(DefaultTransparency)]
        public int Transparency=DefaultTransparency;
        // Zero keeps the original proportional placement. 1..4 are TL, TR, BL, BR.
        [System.ComponentModel.DefaultValue(0)] public int Corner;
        [System.ComponentModel.DefaultValue(0d)] public double OffsetX;
        [System.ComponentModel.DefaultValue(0d)] public double OffsetY;
        [System.ComponentModel.DefaultValue(0d)] public double BottomClearance;
        public void ResetPosition() { X=Y=-1; Corner=0; OffsetX=OffsetY=0; }

        public void ResetSize() { Width=Height=MinThickness=BottomClearance=0; }
    }

    public class ExtraBar
    {
        public string Name;
        public bool Vertical;
        [System.ComponentModel.DefaultValue(0)] public int Rows;
        [System.ComponentModel.DefaultValue(0)] public int Columns;
        [System.ComponentModel.DefaultValue(0)] public int ExpandedRows;
        [XmlIgnore] public bool IsGrid { get { return !Vertical && Rows>0 && Columns>0; } }
        public int RowCount()
        {
            int rows=Math.Max(Math.Max(Rows,ExpandedRows),(int)Math.Ceiling(Items.Count/(double)Columns));
            foreach (var item in Items)
                if(item.GridCell>=0 && item.GridCell/Columns<int.MaxValue)
                    rows=Math.Max(rows,(int)(item.GridCell/Columns)+1);
            return rows;
        }

        // A legacy grid has no cell numbers. Read it without altering the
        // profile, then record the occupied cells before the first list edit.
        internal Dictionary<Entry,long> CellMap()
        {
            var cells=new Dictionary<Entry,long>();
            var used=new HashSet<long>();
            foreach(var item in Items)
                if(item.GridCell>=0 && item.GridCell/Columns<int.MaxValue && used.Add(item.GridCell))
                    cells.Add(item,item.GridCell);
            int rows=RowCount();
            foreach(var item in Items)
            {
                if(cells.ContainsKey(item) || item.X<0 || item.Y<0 || item.Precise) continue;
                long col=(long)Board.Clamp(Math.Floor(item.X*Columns),0,Columns-1);
                long row=(long)Board.Clamp(Math.Floor(item.Y*rows),0,rows-1);
                long cell=row*Columns+col;
                if(used.Add(cell)) cells.Add(item,cell);
            }
            for(int i=0;i<Items.Count;i++)
                if(!cells.ContainsKey(Items[i]) && used.Add(i)) cells.Add(Items[i],i);
            long next=0;
            foreach(var item in Items)
            {
                if(cells.ContainsKey(item)) continue;
                while(!used.Add(next)) next++;
                cells.Add(item,next++);
            }
            return cells;
        }
        internal void RememberCells(bool keepHeight=false)
        {
            if(!IsGrid) return;
            // Vacating an overflow row must not resize the other cells.
            if(keepHeight && RowCount()>Rows) ExpandedRows=RowCount();
            foreach(var pair in CellMap()) pair.Key.GridCell=pair.Value;
        }
        internal void ResizeGrid(int rows,int columns)
        {
            var old=CellMap();
            var used=new HashSet<long>();
            int height=Math.Max(rows,(int)Math.Ceiling(Items.Count/(double)columns));
            foreach(var pair in old)
            {
                long row=pair.Value/Columns,col=pair.Value%Columns;
                long next=row<height && col<columns ? row*columns+col : -1;
                pair.Key.SnapTo(next);
                if(next>=0) used.Add(next);
            }
            long free=0;
            foreach(var pair in old.Where(p=>p.Key.GridCell<0).OrderBy(p=>p.Value))
            {
                while(used.Contains(free)) free++;
                pair.Key.GridCell=free++;
            }
            Rows=rows; Columns=columns; ExpandedRows=0;
        }
        internal long AvailableCell(long preferred)
        {
            var used=new HashSet<long>(Items.Select(i=>i.GridCell));
            if(preferred>=0 && preferred<(long)RowCount()*Columns && !used.Contains(preferred))
                return preferred;
            long free=0;
            while(used.Contains(free)) free++;
            return free;
        }
        public BarFrame Frame = new BarFrame();
        public List<Entry> Items = new List<Entry>();
    }

    public class Preferences
    {
        // The work area in which the layout was arranged, in logical pixels.
        // Never replace it with the dimensions of a subsequent RDP session.
        [System.ComponentModel.DefaultValue(0d)] public double LayoutWidth,LayoutHeight;
        [XmlIgnore] public bool HasLayoutSize
        {
            get { return LayoutWidth>=240 && LayoutHeight>=180 &&
                !Double.IsInfinity(LayoutWidth) && !Double.IsInfinity(LayoutHeight); }
        }
        public void RememberLayoutSize(double width,double height)
        {
            if (HasLayoutSize || width<240 || height<180) return;
            LayoutWidth=width; LayoutHeight=height;
        }
        public bool Right;
        public int Size = 1;
        public int AutoHide;
        public bool Hotkey = true;
        public BarFrame SideFrame = new BarFrame();
        public BarFrame BottomFrame = new BarFrame();
        public List<ExtraBar> Extras = new List<ExtraBar>();
        public List<Entry> Library = new List<Entry>();
        [XmlElement("FolderIcon")]
        public List<FolderAppearance> FolderIcons = new List<FolderAppearance>();

        public FolderAppearance Appearance(string target)
        {
            var path=FolderAppearance.Key(target);
            var stored=FolderIcons.FirstOrDefault(f=>f!=null &&
                String.Equals(f.Target,path,StringComparison.OrdinalIgnoreCase));
            return stored==null ? FolderAppearance.Default(path) : stored.Copy();
        }
        public void SetAppearance(FolderAppearance look)
        {
            var path=FolderAppearance.Key(look.Target);
            var original=FolderAppearance.Default(path);
            FolderIcons.RemoveAll(f=>f==null || String.Equals(f.Target,path,StringComparison.OrdinalIgnoreCase));
            if(look.Color!=original.Color || look.Symbol!=original.Symbol || !String.IsNullOrEmpty(look.Text))
                FolderIcons.Add(look.Copy());
        }
        public IEnumerable<List<Entry>> Bars()
        {
            yield return Side; yield return Bottom;
            foreach (var extra in Extras) yield return extra.Items;
        }
        public ExtraBar NewBar(bool vertical,int rows=0,int columns=0)
        {
            int index=1;
            string prefix=vertical ? "竖栏 " : rows>0 ? "网格栏 " : "横栏 ";
            while (Extras.Any(x=>x.Name==prefix+index)) index++;
            var bar=new ExtraBar {Name=prefix+index,Vertical=vertical,Rows=rows,Columns=columns};
            Extras.Add(bar);
            return bar;
        }
        public void Collect(Entry entry)
        {
            if(!Library.Any(e=>e.Same(entry.Target))) Library.Insert(0,entry.Shortcut());
        }
        public void RemoveBar(ExtraBar bar)
        {
            foreach(var item in bar.Items) Collect(item);
            Extras.Remove(bar);
        }
        public BarFrame Frame(bool side) { return side ? SideFrame : BottomFrame; }
        public void ResetSizes()
        {
            Size=1;
            foreach (var e in Pins()) e.IconSize=0;
            SideFrame.ResetSize();
            BottomFrame.ResetSize();
            foreach(var bar in Extras) bar.Frame.ResetSize();
        }
        public void ResetPositions()
        {
            foreach (var e in Pins()) e.Unplace();
            SideFrame.ResetPosition(); BottomFrame.ResetPosition();
            foreach(var bar in Extras) { bar.Frame.ResetPosition(); bar.ExpandedRows=0; }
        }
        public List<Entry> Side = new List<Entry>();
        public List<Entry> Bottom = new List<Entry>();
        public List<Entry> Bar(bool vertical) { return vertical ? Side : Bottom; }
        public IEnumerable<Entry> Pins() { return Bars().SelectMany(b=>b); }
        public Entry Find(string path) { return Pins().FirstOrDefault(x => x.Same(path)); }
        ExtraBar GridOf(List<Entry> items) { return Extras.FirstOrDefault(b=>b.IsGrid && b.Items==items); }
        public bool RemovePin(Entry item)
        {
            var list=Bars().FirstOrDefault(b=>b.Contains(item));
            if(list==null) return false;
            var grid=GridOf(list);
            if(grid!=null) grid.RememberCells(true);
            list.Remove(item);
            return true;
        }
        public bool Swap(Entry first,Entry second)
        {
            if (first==null || second==null || first==second) return false;
            var a=Bars().FirstOrDefault(bar=>bar.Contains(first));
            var b=Bars().FirstOrDefault(bar=>bar.Contains(second));
            if (a==null || b==null) return false;
            var ga=GridOf(a); var gb=GridOf(b);
            if(ga!=null) ga.RememberCells();
            if(gb!=null && gb!=ga) gb.RememberCells();
            // Capture both slots before writing, including when a and b are the same list.
            int i=a.IndexOf(first), j=b.IndexOf(second);
            first.SwapPlacement(second);
            a[i]=second;
            b[j]=first;
            return true;
        }
        public void DropOnGrid(Entry item,ExtraBar grid,long cell)
        {
            if(!grid.IsGrid || cell<0 || cell>=(long)grid.Columns*grid.RowCount()) return;
            var source=Bars().FirstOrDefault(b=>b.Contains(item));
            if(source==null) return;
            grid.RememberCells(source==grid.Items);
            var other=grid.Items.FirstOrDefault(e=>e.GridCell==cell);
            if(other!=null && other!=item)
            {
                // The existing swap operation also keeps the size with the cell.
                if(!Swap(item,other)) return;
                if(GridOf(source)!=null) other.SnapTo(other.GridCell);
            }
            else if(source!=grid.Items) Move(item,grid.Items,Int32.MaxValue);
            item.SnapTo(cell);
        }
        public void Move(Entry item, bool vertical, int before)
        {
            Move(item,Bar(vertical),before);
        }
        public void Move(Entry item,List<Entry> dest,int before)
        {
            Entry pin = Find(item.Target);
            var grid=GridOf(dest);
            if(grid!=null) grid.RememberCells();
            if (pin != null)
            {
                int old = dest.IndexOf(pin);
                if (old >= 0 && old < before) before--;
                RemovePin(pin);
                if (old<0) pin.Unplace();
            }
            if (pin==null && Library.Contains(item)) item=item.Shortcut();
            var placed=pin ?? item;
            if(grid!=null)
            {
                placed.SnapTo(grid.AvailableCell(before==Int32.MaxValue ? -1 : before));
                dest.Add(placed);
            }
            else dest.Insert(Math.Max(0, Math.Min(dest.Count, before)), placed);
        }
    }

    internal static class Catalog
    {
        public static readonly string Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public static readonly string Shared = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        const string BinId="::{645FF040-5081-101B-9F08-00AA002F954E}";
        public static Entry RecycleBin()
        {
            return new Entry("回收站",BinId);
        }
        public static Entry[] SystemItems()
        {
            return new [] {
                RecycleBin(),
                new Entry("此电脑", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"),
                new Entry("网络", "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"),
                new Entry("控制面板", "::{26EE0668-A00A-44D7-9371-BEB064C98683}"),
            };
        }

        public static Preferences Defaults()
        {
            var p = new Preferences();
            p.Side.AddRange(SystemItems().Where(e=>!e.Same(BinId)));
            Add(p.Side, "Microsoft Edge.lnk", "Edge");
            Add(p.Side, "QQ.lnk");
            Add(p.Side, "微信.lnk");
            Add(p.Side, "钉钉.lnk");
            Add(p.Side, "图吧工具箱.lnk");
            Add(p.Bottom, "Remote Desktop Connection.lnk", "远程桌面");
            Add(p.Bottom, "Steam.lnk");
            Add(p.Bottom, "脉动VPN.lnk");
            Add(p.Bottom, "临时文件");
            Add(p.Bottom, "PyCharm 2026.1.lnk", "PyCharm");
            Add(p.Bottom, "嘉立创EDA(专业版).lnk", "嘉立创EDA");
            Add(p.Bottom, "DeepSeek Harness.lnk", "DeepSeek");
            Add(p.Bottom, "ChatGPT.lnk");
            Add(p.Bottom, "CC Switch.lnk");
            Add(p.Bottom, "dsh");
            Add(p.Bottom, "dsh-save");
            Add(p.Bottom, "大学文件");
            Add(p.Bottom, "codex");
            return p;
        }

        static void Add(List<Entry> bar, string file, string alias = null)
        {
            foreach (var dir in new [] { Desktop, Shared })
            {
                string path = Path.Combine(dir, file);
                if (!Directory.Exists(path) && !File.Exists(path)) continue;
                var e = Entry.FromFile(path);
                if (alias != null) e.Name = alias;
                bar.Add(e);
                return;
            }
        }

        static IEnumerable<Entry> Walk(string dir, bool desktop)
        {
            string[] files;
            try { files = Directory.GetFileSystemEntries(dir); }
            catch (Exception) { yield break; }
            foreach (var path in files)
            {
                FileAttributes attr;
                try { attr = File.GetAttributes(path); }
                catch (Exception) { continue; }
                if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                if ((attr & FileAttributes.Directory) != 0)
                {
                    if (desktop) yield return Entry.FromFile(path, "桌面文件夹");
                    else if ((attr & FileAttributes.ReparsePoint) == 0)
                        foreach (var e in Walk(path, false)) yield return e;
                    continue;
                }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".lnk" && ext != ".url" && ext != ".exe" && ext != ".appref-ms") continue;
                var item = Entry.FromFile(path, desktop ? "桌面" : "开始菜单");
                if (!desktop && (item.Name.StartsWith("卸载") ||
                    item.Name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase))) continue;
                yield return item;
            }
        }

        public static List<Entry> Read()
        {
            var special = SystemItems();
            foreach (var e in special) e.Source = "系统";
            var desktop = Walk(Desktop, true).Concat(Walk(Shared, true));
            var menu = Walk(Environment.GetFolderPath(Environment.SpecialFolder.Programs), false)
                .Concat(Walk(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), false));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return special.Concat(desktop.OrderBy(x=>x.Name)).Concat(menu.OrderBy(x=>x.Name))
                .Where(x=>names.Add((x.Folder ? "D" : "F") + x.Name)).ToList();
        }
    }

    internal class Storage
    {
        public readonly string Root;
        readonly string file;
        readonly string links;
        readonly XmlSerializer xml = new XmlSerializer(typeof(Preferences));
        public string Warning;

        public Storage(string root)
        {
            Root = root;
            file = Path.Combine(root, "settings.xml");
            links = Path.Combine(root, "Links");
        }

        public Preferences Read()
        {
            foreach (var path in new [] {file, file + ".bak"})
            {
                if (!File.Exists(path)) continue;
                try
                {
                    using (var stream = XmlReader.Create(path, new XmlReaderSettings {
                        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    {
                        var p = (Preferences)xml.Deserialize(stream);
                        p.Size = Math.Max(0, Math.Min(2, p.Size));
                        p.AutoHide = Math.Max(0, Math.Min(2, p.AutoHide));
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        p.Extras.RemoveAll(b=>b==null || b.Frame==null || b.Items==null);
                        foreach (var bar in p.Bars())
                            bar.RemoveAll(x=>x == null || String.IsNullOrWhiteSpace(x.Target) ||
                                String.IsNullOrWhiteSpace(x.Name) || !seen.Add(x.Target));
                        seen.Clear();
                        p.Library.RemoveAll(x=>x==null || String.IsNullOrWhiteSpace(x.Target) ||
                            String.IsNullOrWhiteSpace(x.Name) || !seen.Add(x.Target));
                        if (path != file) Warning = "配置损坏，已恢复上一次保存的布局。";
                        return p;
                    }
                }
                catch (Exception) { Warning = "无法读取布局，已使用初始布局。"; }
            }
            return Catalog.Defaults();
        }

        string Link(Entry e)
        {
            if (String.IsNullOrEmpty(e.Copy) || e.Copy != Path.GetFileName(e.Copy)) return null;
            return Path.Combine(links, e.Copy);
        }

        public string Resolve(Entry e)
        {
            if (e.IsSystem || String.IsNullOrEmpty(e.Copy) || File.Exists(e.Target)) return e.Target;
            string path = Link(e);
            return File.Exists(path) ? path : e.Target;
        }

        // Keep a local copy of a shortcut, never its destination or the user's files.
        public void Keep(Entry e)
        {
            if (e.IsSystem || e.Folder) return;
            var ext = Path.GetExtension(e.Target).ToLowerInvariant();
            if ((ext != ".lnk" && ext != ".url") || !File.Exists(e.Target)) return;
            try
            {
                Directory.CreateDirectory(links);
                if (Link(e) == null) e.Copy = Guid.NewGuid().ToString("N") + ext;
                string path = Link(e);
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) != File.GetLastWriteTimeUtc(e.Target))
                    File.Copy(e.Target, path, true);
            }
            catch (Exception) { Warning = "部分快捷方式无法备份，将使用原位置。"; }
        }

        public void Save(Preferences p)
        {
            Directory.CreateDirectory(Root);
            string temp = file + ".tmp";
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                xml.Serialize(output, p);
            if (File.Exists(file)) File.Replace(temp, file, file + ".bak", true);
            else File.Move(temp, file);
        }
    }

    internal struct Fit
    {
        public double Step, Length, Thickness, Lane;
        public int Capacity, Lanes;
        public static Fit Calculate(double available, double maxDepth, double fixedPart, int count,
            double desired, double min, double depth)
        {
            var f = new Fit();
            double room = Math.Max(1, Math.Floor(available - fixedPart));
            int slots = Math.Max(1, (int)(room / min));
            f.Lanes = Math.Max(1, (int)Math.Ceiling((double)count / slots));
            f.Capacity = Math.Max(1, (int)Math.Ceiling((double)count / f.Lanes));
            f.Step = Math.Min(desired, Math.Floor(room / f.Capacity));
            f.Length = fixedPart + (count == 0 ? 0 : f.Capacity * f.Step);
            f.Lane = Math.Min(Math.Max(min, depth - Math.Floor((desired - f.Step) * 0.72)),
                Math.Floor(maxDepth / f.Lanes));
            f.Thickness = f.Lane * f.Lanes;
            return f;
        }
    }
}
