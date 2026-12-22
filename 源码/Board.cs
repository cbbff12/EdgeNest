using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Qibian
{
    // All boards share one coordinate system, including free positions, gaps
    // and corner offsets. Only their windows are fitted to the current desktop.
    internal struct DesktopView
    {
        public readonly Rect Layout;
        public readonly double Scale;
        readonly Point origin;

        public DesktopView(Preferences prefs,Rect screen)
        {
            Layout=prefs.HasLayoutSize ? new Rect(0,0,prefs.LayoutWidth,prefs.LayoutHeight) : screen;
            Scale=Math.Min(1,Math.Min(screen.Width/Layout.Width,screen.Height/Layout.Height));
            origin=new Point(prefs.Right ? screen.Right-Layout.Width*Scale : screen.Left,
                screen.Bottom-Layout.Height*Scale);
        }
        public Point ToLayout(Point p)
        {
            return Layout.TopLeft+(p-origin)/Scale;
        }
        public Rect ToScreen(Rect rect)
        {
            return new Rect(origin+(rect.TopLeft-Layout.TopLeft)*Scale,
                new Size(rect.Width*Scale,rect.Height*Scale));
        }
    }

    // Positions are fractions of the available space. Fitting to a smaller
    // remote desktop never writes the temporary bounds back to the profile.
    internal sealed class Board
    {
        public Rect Body, Field;
        public readonly Rect RecycleTarget;
        public double Header, Tail;
        public readonly List<Rect> Slots = new List<Rect>();
        public readonly Dictionary<Entry,Rect> Tiles = new Dictionary<Entry,Rect>();
        public readonly Dictionary<Entry,double> Icons = new Dictionary<Entry,double>();
        public readonly HashSet<Entry> Captions = new HashSet<Entry>();
        public readonly List<Entry> Items;
        public readonly bool Side;
        public readonly int GridRows,GridColumns;
        readonly Dictionary<long,Entry> occupants=new Dictionary<long,Entry>();
        readonly Preferences prefs;
        readonly Rect work;
        readonly BarFrame frame;
        readonly bool autoCross;
        readonly double autoThickness,depthLimit,defaultIcon;
        const double CaptionSpace=24;
        public static double Clamp(double v,double low,double high)
        {
            if (Double.IsNaN(v) || Double.IsInfinity(v)) return low;
            return Math.Max(low,Math.Min(high,v));
        }
        public static Point Center(Rect r) { return new Point(r.X+r.Width*.5,r.Y+r.Height*.5); }
        static Rect At(Point c,double w,double h) { return new Rect(c.X-w*.5,c.Y-h*.5,w,h); }
        static double Ratio(double offset,double room)
        {
            return room<.001 ? 0 : Clamp(offset/room,0,1);
        }

        public Board(Preferences p,bool vertical,Rect area,double occupied,ExtraBar extra=null)
        {
            prefs=p; work=area; Side=vertical;
            if(!Side && extra==null && p.SideFrame.BottomClearance>0)
                occupied=Math.Max(occupied,Math.Min(p.SideFrame.BottomClearance,work.Width*.4));
            frame=extra==null ? p.Frame(vertical) : extra.Frame;
            Items=extra==null ? p.Bar(vertical) : extra.Items;
            bool tiny=work.Height<340 || work.Width<540;
            Header=tiny ? 36 : 56; Tail=tiny ? 38 : 56;
            bool grid=extra!=null && extra.IsGrid;
            if (grid) { GridColumns=extra.Columns; GridRows=extra.RowCount(); }
            double desired=(Side?52:68)+p.Size*10;
            double depth=(Side?42:54)+p.Size*10;
            defaultIcon=27+p.Size*6;
            double min=tiny?25:Side?31:39;
            double binHeight=Side && extra==null ? (tiny ? 26 : 48) : 0;
            double controls=Side ? Header+binHeight+(extra==null ? Header+2 : 6) : Tail;
            double available=Side ? work.Height-16 : work.Width-occupied-24;
            double limit=(Side?work.Width:work.Height)*(tiny?.5:.4);
            var fit=Fit.Calculate(Math.Max(controls+min,available),limit,controls,Items.Count,desired,min,depth);
            double requested=Items.Count==0 ? 0 : Items.Max(e=>Clamp(e.IconSize,0,160));
            double autoDepth=Math.Max(fit.Thickness+10,Clamp(frame.MinThickness,0,limit));
            autoCross=!grid && (Side ? frame.Width<=0 : frame.Height<=0);
            autoThickness=autoDepth; depthLimit=limit;
            if (requested>0)
                autoDepth=Math.Max(autoDepth,Math.Min(limit,requested+(Side?20:36)));
            double width=frame.Width>0 ? frame.Width : Side ? autoDepth : fit.Length;
            double height=frame.Height>0 ? frame.Height : Side ? fit.Length : autoDepth;
            // Borrow spare spacing before growing the main bar into neighbours.
            // Reserve the full default icon and caption height in every slot.
            if (binHeight>0 && frame.Height<=0 && Items.Count>0)
                height-=Math.Min(binHeight,fit.Capacity*Math.Max(0,fit.Step-defaultIcon-CaptionSpace));
            if (grid)
            {
                if (frame.Width<=0) width=Tail+GridColumns*desired;
                if (frame.Height<=0) height=10+GridRows*depth;
            }
            else if (extra!=null && Items.Count==0)
            {
                if (!Side && frame.Width<=0) width=180;
                if (Side && frame.Height<=0) height=190;
            }
            width=Clamp(width,Side?39:Tail+Math.Min(90,(grid ? Math.Min(4,GridColumns) : Items.Count)*25),work.Width-16);
            height=Clamp(height,Math.Min(work.Height-16,Side?controls+Math.Min(75,Items.Count*25):36),work.Height-16);
            double margin=Side ? 0 : occupied+8;
            double left=frame.X>=0 ? frame.X*(work.Width-width-16) : p.Right ? work.Width-width-16-margin : margin;
            double top=frame.Y>=0 ? frame.Y*(work.Height-height-16) : (work.Height-height-16)*(Side?.5:1);
            Body=new Rect(work.Left+8+Clamp(Math.Round(left,4),0,work.Width-width-16),
                work.Top+8+Clamp(Math.Round(top,4),0,work.Height-height-16), width,height);
            if(frame.Corner>=1 && frame.Corner<=4)
            {
                double dx=Clamp(frame.OffsetX,0,work.Width-width),dy=Clamp(frame.OffsetY,0,work.Height-height);
                Body.X=frame.Corner%2==0 ? work.Right-width-dx : work.Left+dx;
                Body.Y=frame.Corner>=3 ? work.Bottom-height-dy : work.Top+dy;
            }
            Field=Side ? new Rect(4,Header+binHeight,width-10,height-controls) :
                new Rect(5,4,width-Tail,height-10);
            RecycleTarget=binHeight>0 ? new Rect(Field.X,Header-4,Field.Width,binHeight-1) : Rect.Empty;
            double length=Side ? Field.Height : Field.Width;
            double cross=Side ? Field.Width : Field.Height;
            int lanes=fit.Lanes,capacity=fit.Capacity;
            if (grid) { lanes=GridRows; capacity=GridColumns; }
            else if (frame.Width>0 || frame.Height>0 || available < fit.Length)
            {
                int across=Math.Max(1,(int)(length/min));
                lanes=Math.Max(1,(int)Math.Ceiling((double)Items.Count/across));
                // In a deliberately small frame choose the arrangement with the largest targets.
                if (cross/lanes<24 || length/Math.Max(1,Items.Count)<24 && lanes==1)
                {
                    double best=0;
                    for(int n=1;n<=Math.Max(1,Items.Count);n++)
                    {
                        double score=Math.Min(cross/n,length/Math.Max(1,Math.Ceiling((double)Items.Count/n)));
                        if (score>best) { best=score; lanes=n; }
                    }
                }
                capacity=Math.Max(1,(int)Math.Ceiling((double)Items.Count/lanes));
            }
            double step=length/capacity, lane=cross/lanes;
            var cells=grid ? extra.CellMap() : null;
            for(int i=0;i<Items.Count;i++)
            {
                if (grid)
                {
                    long cell=cells[Items[i]];
                    occupants[cell]=Items[i];
                    Slots.Add(CellRect(cell));
                    continue;
                }
                int row=i/capacity;
                if (Side && p.Right) row=lanes-row-1;
                var r=Side ? new Rect(Field.X+row*lane,Field.Y+i%capacity*step,lane,step)
                           : new Rect(Field.X+i%capacity*step,Field.Y+row*lane,step,lane);
                Slots.Add(r);
            }
            for (int i=0;i<Items.Count;i++) Arrange(Items[i],Slots[i]);
        }

        public long CellAt(Point point)
        {
            if(GridColumns==0 || !Field.Contains(point)) return -1;
            long col=(long)Clamp(Math.Floor((point.X-Field.Left)/Field.Width*GridColumns),0,GridColumns-1);
            long row=(long)Clamp(Math.Floor((point.Y-Field.Top)/Field.Height*GridRows),0,GridRows-1);
            return row*GridColumns+col;
        }
        public Rect CellRect(long cell)
        {
            double w=Field.Width/GridColumns,h=Field.Height/GridRows;
            return new Rect(Field.Left+(cell%GridColumns)*w,Field.Top+(cell/GridColumns)*h,w,h);
        }
        public Entry Occupant(long cell)
        {
            Entry entry;
            return occupants.TryGetValue(cell,out entry) ? entry : null;
        }
        public bool Centered(Entry item)
        {
            return GridColumns>0 && !item.Precise && item.X<0 && item.Y<0;
        }

        void Arrange(Entry item,Rect slot)
        {
            bool custom=item.IconSize>0;
            double w=slot.Width, h=slot.Height;
            bool label=w>=42 && h>=45;
            double size=Math.Max(4,Math.Min(Math.Min(w-10,h-(label ? CaptionSpace : 10)),defaultIcon));
            if(Centered(item))
            {
                // The image, rather than the combined image and caption, sits
                // on the cell centre. Leave room for individually enlarged icons.
                var middle=Center(slot);
                if(custom)
                {
                    double maxW=2*Math.Min(middle.X-Field.Left,Field.Right-middle.X);
                    double maxH=2*Math.Min(middle.Y-Field.Top,Field.Bottom-middle.Y);
                    size=Clamp(item.IconSize,4,Math.Min(maxW,maxH)-5);
                    w=Math.Min(maxW,Math.Max(w,size+6));
                    h=Math.Min(maxH,Math.Max(h,size+6));
                }
                if(ShowName(item) && w>=38 && h>=size+26) Captions.Add(item);
                Icons[item]=size;
                Tiles[item]=At(middle,w,h);
                return;
            }
            if (custom)
            {
                size=Clamp(item.IconSize,4,Math.Min(Field.Width,Field.Height)-6);
                label=Field.Height>=size+23 && size>=21 && Field.Width>=42;
                w=Math.Min(Field.Width,size+(label ? 42 : 10));
                h=Math.Min(Field.Height,size+(label ? 26 : 10));
                if (ShowName(item))
                {
                    w=Math.Max(w,Math.Min(62,Field.Width));
                    h=Math.Max(h,Math.Min(26,Field.Height));
                }
            }
            else if (item.X>=0 || frame.Width>0 || frame.Height>0)
            {
                w=Math.Min(w,size+(label?45:12));
                h=Math.Min(h,size+(label?30:12));
            }
            if (item.Precise)
            {
                // The canvas starts one unit inside the dock's border. Labels
                // below an icon contribute another 18 units to the tile.
                double half=size/2+2;
                var point=new Point(Clamp(item.ExactX-1,Field.Left+half,Field.Right-half),
                    Clamp(item.ExactY-1,Field.Top+half,Field.Bottom-half));
                double distance=Math.Min(point.X-Field.Left,Field.Right-point.X);
                w=Math.Min(Math.Max(w,Math.Min(62,Field.Width)),2*distance);
                bool below=ShowName(item) && size>=21 && w>=42 && point.Y+half+18<=Field.Bottom+.0001;
                h=size+4+(below?18:0);
                if (below) { point.Y+=9; Captions.Add(item); }
                Icons[item]=size;
                Tiles[item]=Inside(At(point,w,h));
                return;
            }
            Point center=Center(slot);
            if (item.X>=0 && item.Y>=0)
            {
                center=new Point(Field.X+Field.Width*item.X,Field.Y+Field.Height*item.Y);
                double across=2*Math.Min(center.X-Field.Left,Field.Right-center.X);
                double along=2*Math.Min(center.Y-Field.Top,Field.Bottom-center.Y);
                w=Math.Min(w,Math.Max(size+4,across));
                h=Math.Min(h,Math.Max(size+4,along));
                if (h<size+22) label=false;
            }
            if (label && ShowName(item)) Captions.Add(item);
            Icons[item]=size;
            var proposed=At(center,w,h);
            Tiles[item]=Inside(proposed);
        }

        public bool ShowName(Entry item) { return !frame.HideNames && !item.HideName; }

        public void AutoArrange(bool resetSizes=true)
        {
            if (Items.Count==0) return;
            // A large icon can widen an automatic side bar. Retain that space
            // so the neighbouring bottom bar stays put even after a restart.
            double thickness=Side ? Body.Width : Body.Height;
            if (autoCross && thickness>autoThickness) frame.MinThickness=thickness;

            // Read in the same direction as the default slots. Stable ordering
            // preserves the list order for icons with coincident centres.
            double lane=Side ? Slots[0].Width : Slots[0].Height;
            var ordered=Items.Select(e=>new { Item=e, Center=ImageCenter(e)-new Vector(1,1) })
                .OrderBy(x=>Math.Floor((!Side ? x.Center.Y-Field.Top :
                    prefs.Right ? Field.Right-x.Center.X : x.Center.X-Field.Left)/lane))
                .ThenBy(x=>Side ? x.Center.Y : x.Center.X)
                .Select(x=>x.Item).ToList();
            foreach (var item in ordered)
            {
                if(resetSizes) item.IconSize=0;
                item.Unplace();
            }
            Items.Clear();
            Items.AddRange(ordered);
        }

        public void Nudge(Entry item,Vector movement)
        {
            if(item.Precise || Centered(item))
            {
                var current=ImageCenter(item)+movement;
                var range=CenterRange(Field,Icons[item]);
                item.ExactX=Clamp(current.X,range.Left,range.Right);
                item.ExactY=Clamp(current.Y,range.Top,range.Bottom);
                item.Layer=Items.Max(e=>e.Layer)+1;
                return;
            }
            var center=Center(Tiles[item])+movement;
            double half=Icons[item]/2+2;
            center.X=Clamp(center.X,Field.Left+half,Field.Right-half);
            center.Y=Clamp(center.Y,Field.Top+half,Field.Bottom-half);
            SaveTile(item,center);
        }

        public void RefreshTile(Entry item)
        {
            Captions.Remove(item);
            Arrange(item,Slots[Items.IndexOf(item)]);
        }

        public Rect Inside(Rect r)
        {
            r.X=Clamp(r.X,Field.Left,Field.Right-r.Width);
            r.Y=Clamp(r.Y,Field.Top,Field.Bottom-r.Height);
            return r;
        }

        public Point ImageCenter(Entry item)
        {
            var center=Center(Tiles[item]);
            return new Point(center.X+1,center.Y+1-(Captions.Contains(item) && !Centered(item)?9:0));
        }

        static Rect CenterRange(Rect field,double size)
        {
            double margin=size/2+2;
            return new Rect(field.Left+margin+1,field.Top+margin+1,
                Math.Max(0,field.Width-2*margin),Math.Max(0,field.Height-2*margin));
        }

        // Compute the space the edited icon will have after auto-sizing
        // without mutating the live entry or its saved coordinates.
        public Rect RangeFor(Entry item,double size,out double maxSize)
        {
            double max=Items.Where(e=>e!=item).Select(e=>Clamp(e.IconSize,0,160)).DefaultIfEmpty().Max();
            double depth=Math.Max(size,max);
            var field=Field;
            if(autoCross)
            {
                double cross=Math.Max(autoThickness,Math.Min(depthLimit,depth+(Side?20:36)))-10;
                if(Side) field.Width=cross; else field.Height=cross;
            }
            double maxCross=autoCross ? Math.Max(autoThickness,depthLimit)-10 : Side ? Field.Width : Field.Height;
            maxSize=Math.Min(160,Math.Min(maxCross,Side?Field.Height:Field.Width)-6);
            return CenterRange(field,size);
        }

        public bool TryPosition(Entry item,double x,double y,double size,out string message)
        {
            double max;
            var range=RangeFor(item,size,out max);
            if(Double.IsNaN(size) || size<14 || size>max+.00001)
            {
                message="图标边长范围为 14 到 "+Math.Floor(max)+"。可先拉大栏目。";
                return false;
            }
            message=String.Format("X  {0:0.###} – {1:0.###}     Y  {2:0.###} – {3:0.###}",range.Left,range.Right,range.Top,range.Bottom);
            if(Double.IsNaN(x) || Double.IsNaN(y) || x<range.Left-.00001 || x>range.Right+.00001 ||
                y<range.Top-.00001 || y>range.Bottom+.00001) return false;
            item.ExactX=x; item.ExactY=y; item.IconSize=size;
            item.Layer=Items.Max(e=>e.Layer)+1;
            return true;
        }

        public void SaveTile(Entry item,Point center)
        {
            item.ExactX=item.ExactY=-1;
            item.X=Ratio(center.X-Field.X,Field.Width);
            item.Y=Ratio(center.Y-Field.Y,Field.Height);
            item.Layer=Items.Max(e=>e.Layer)+1;
        }

        public static Point Offsets(Rect work,Rect rect,int corner)
        {
            return new Point(corner%2==0 ? work.Right-rect.Right : rect.Left-work.Left,
                corner>=3 ? work.Bottom-rect.Bottom : rect.Top-work.Top);
        }

        public void SaveFrame(Rect rect,bool resize)
        {
            if (resize) { frame.Width=rect.Width; frame.Height=rect.Height; frame.MinThickness=frame.BottomClearance=0; }
            if (frame.Corner!=0)
            {
                var offset=Offsets(work,rect,frame.Corner);
                frame.OffsetX=Math.Max(0,offset.X); frame.OffsetY=Math.Max(0,offset.Y);
                return;
            }
            frame.X=Ratio(rect.X-work.X-8,work.Width-rect.Width-16);
            frame.Y=Ratio(rect.Y-work.Y-8,work.Height-rect.Height-16);
        }

        public Rect Transform(Rect start,Vector delta,int edges)
        {
            var a=work; if(frame.Corner==0) a.Inflate(-8,-8);
            double minW=Math.Min(a.Width,Side?39:Tail+Math.Min(90,(GridColumns>0 ? Math.Min(4,GridColumns) : Items.Count)*25));
            double minH=Math.Min(a.Height,Side?Body.Height-Field.Height+Math.Min(75,Items.Count*25):36);
            if (edges==0) return new Rect(Clamp(start.X+delta.X,a.Left,a.Right-start.Width),
                Clamp(start.Y+delta.Y,a.Top,a.Bottom-start.Height),start.Width,start.Height);
            double l=start.Left,r=start.Right,t=start.Top,b=start.Bottom;
            if ((edges&1)!=0) l=Clamp(l+delta.X,a.Left,r-minW);
            if ((edges&2)!=0) r=Clamp(r+delta.X,l+minW,a.Right);
            if ((edges&4)!=0) t=Clamp(t+delta.Y,a.Top,b-minH);
            if ((edges&8)!=0) b=Clamp(b+delta.Y,t+minH,a.Bottom);
            return new Rect(l,t,r-l,b-t);
        }
    }
}
