using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Qibian
{
    internal partial class Dock : Window
    {
        readonly Host app;
        readonly bool vertical;
        readonly Canvas canvas = new Canvas { Background = Brushes.Transparent };
        readonly List<Rect> places = new List<Rect>();
        readonly Border marker = new Border { Background = UI.B(UI.Blue), CornerRadius = new CornerRadius(2), IsHitTestVisible = false };
        readonly Border swapBadge = new Border {
            Background=UI.B(UI.Blue), CornerRadius=new CornerRadius(5), IsHitTestVisible=false,
            Child=new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M 2 4 L 13 4 L 10 1 M 13 10 L 2 10 L 5 13"),
                Stroke=Brushes.White, StrokeThickness=1.5,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center }
        };
        readonly Border card, grip;
        public IntPtr Handle;
        public Rect Body;
        const int Rim = 6;
        bool collapsed;
        DateTime leave = DateTime.UtcNow, hover = DateTime.MinValue;
        public bool Busy;
        public readonly ExtraBar Extra;
        public bool Vertical { get { return vertical; } }
        public string Label { get { return Extra==null ? (vertical?"侧栏":"底栏") : Extra.Name; } }
        public BarFrame Frame { get { return Extra==null?app.Prefs.Frame(vertical):Extra.Frame; } }
        public List<Entry> Items { get { return Extra==null?app.Prefs.Bar(vertical):Extra.Items; } }
        Entry selected;
        public bool HasSelection { get { return selected!=null && IsActive; } }

        public Dock(Host owner, bool side, ExtraBar extra=null)
        {
            app = owner;
            vertical = side;
            Extra=extra;
            UI.Configure(this, "栖边 · "+Label, false);
            canvas.Focusable=true;
            canvas.FocusVisualStyle=null;
            PreviewKeyDown+=KeyPress;
            Deactivated+=delegate { SelectItem(null); };
            card = UI.Card(19,true);
            card.Margin = new Thickness(Rim);
            card.Child = canvas;
            Content = card;
            grip = new Border { Background = UI.B("#F3FBFDFF"), CornerRadius = new CornerRadius(6),
                Child = new Border { Background = UI.B(UI.Blue), CornerRadius = new CornerRadius(3),
                    Margin = side ? new Thickness(4,12,4,12) : new Thickness(12,4,12,4) } };
            grip.MouseLeftButtonDown += delegate { Collapse(false); };
            AllowDrop=true;
            PreviewDragEnter+=Dragging;
            PreviewDragOver+=Dragging;
            PreviewDragLeave+=delegate { marker.Visibility=Visibility.Collapsed; HighlightRecycle(false); };
            PreviewDrop+=Dropped;
            PreviewMouseWheel+=Wheel;
            PreviewMouseLeftButtonDown+=Down;
            PreviewMouseMove+=Motion;
            PreviewMouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e) {
                if (gesture!=Gesture.None) { e.Handled=true; EndGesture(true); }
            };
            PreviewMouseRightButtonUp+=RightUp;
            canvas.LostMouseCapture+=delegate { if(Mouse.Captured!=canvas) EndGesture(false); };
            SourceInitialized += delegate {
                Handle = new WindowInteropHelper(this).Handle;
#if INTERACTION_TEST
                ShowInTaskbar=true;
#else
                Native.Tool(Handle, false);
#endif
                HwndSource.FromHwnd(Handle).AddHook(Hook);
            };
            IsVisibleChanged+=delegate {
                if(IsVisible && Handle!=IntPtr.Zero) Native.Lower(Handle);
            };
            new WindowInteropHelper(this).EnsureHandle();
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if(msg==0x0046) Native.KeepDockBelow(l); // WM_WINDOWPOSCHANGING
            if(msg==0x0112 && (w.ToInt64()&0xfff0)==0xf020) // SC_MINIMIZE
            {
                handled=true;
                return IntPtr.Zero;
            }
            if (vertical && Extra==null)
            {
                if (msg == Native.Wake || (msg == 0x312 && w.ToInt32()==42))
                {
                    Dispatcher.BeginInvoke(new Action(app.ToggleLibrary));
                    handled=true;
                }
                if (msg == 0x7E || msg == 0x2E0 || msg == 0x1A || msg == 0x218)
                    app.RefreshSoon = true;
            }
            return IntPtr.Zero;
        }

        internal Board LayoutMap;
        enum Gesture { None, Icon, IconSize, Frame }
        Gesture gesture;
        Entry active, lastClick;
        Button activeButton;
        Rect startBox;
        Point startMouse;
        double startSize;
        bool moving, launchAfterUp;
        int edges;
        const int HandleSize=13;
        public void Build(double occupied)
        {
            LayoutMap=new Board(app.Prefs,vertical,app.Work,occupied,Extra);
            if (!Items.Contains(selected)) selected=null;
            var map=LayoutMap;
            Body=map.Body;
            canvas.Children.Clear();
            barText.Clear();
            places.Clear();
            var field=map.Field;
            if (vertical)
            {
                double iconSize=Math.Max(14,Math.Min(map.Header-16,Math.Min(32,field.Width-6)));
                var mark=new Image {Source=app.Mark,Width=iconSize,Height=iconSize};
                RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);
                var home=Extra==null ? UI.Button(mark,app.ToggleLibrary,app.HotkeyActive ? "应用库    Ctrl + Alt + 空格" : "应用库") :
                    UI.Button(BarText(UI.Symbol("\uE710",18),accent),delegate { app.OpenPanel(0,true,this); },"添加到"+Label);
                Put(home,4,4,field.Width,map.Header-10);
                BuildRecycleButton();
                Line(Body.Width*.5-15,field.Top-2,28,1);
                Line(Body.Width*.5-15,Body.Height-map.Header,28,1);
                var settings=UI.Button(BarText(UI.Symbol("\uE713",20),softInk),app.ToggleSettings,"栖边设置");
                Put(settings,4,Body.Height-map.Header+5,field.Width,map.Header-11);
            }
            else
            {
                double w=map.Tail>=70 ? 42 : 24;
                var plus=UI.Button(BarText(UI.Symbol("\uE710",18),accent),delegate { app.OpenPanel(0,false,this); },"添加到"+Label);
                Put(plus,Body.Width-w-6,(Body.Height-Math.Min(44,field.Height))/2-1,w,Math.Min(44,field.Height));
                if (map.Tail>=70) 
                {
                    var gripPad=new Grid { Background=Brushes.Transparent, Cursor=Cursors.SizeAll,
                        ToolTip="拖动"+Label+" · 拖边框调整宽高" };
                    var dots=new UniformGrid { Columns=2,Rows=3, Width=12,Height=18 };
                    for (int i=0;i<6;i++) dots.Children.Add(new Border { Background=gripInk,
                        Width=3.3,Height=3.3,CornerRadius=new CornerRadius(2) });
                    gripPad.Children.Add(dots);
                    Put(gripPad,field.Right+1,3,24,Body.Height-8);
                }
            }
            if(Items.Count==0 && field.Width>20 && field.Height>16)
            {
                var empty=BarText(UI.Text(Extra==null?"拖入图标":Label,11,UI.Soft,true),softInk);
                empty.TextAlignment=TextAlignment.Center;
                empty.IsHitTestVisible=false;
                Put(empty,field.Left,field.Top+(field.Height-17)/2,field.Width,17);
            }
            foreach (var item in Items)
            {
                var box=map.Tiles[item];
                places.Add(box);
                var button=Tile(item,box);
                Put(button,box.X+1,box.Y+1,box.Width-2,box.Height-2);
                Canvas.SetZIndex(button,(int)Math.Min(100000,item.Layer));
            }
            marker.Visibility=Visibility.Collapsed;
            canvas.Children.Add(marker); Canvas.SetZIndex(marker,100002);
            ShowSwapBadge();
            card.CornerRadius=new CornerRadius(Math.Min(19,Math.Min(Body.Width,Body.Height)/3));
            ApplyBarStyle();
            Collapse(false);
        }
        void Line(double x,double y,double w,double h)
        {
            Put(new Border { Background=separator,IsHitTestVisible=false },x,y,w,h);
        }
        void Put(FrameworkElement e,double x,double y,double w,double h)
        {
            e.Width=Math.Max(1,w); e.Height=Math.Max(1,h);
            Canvas.SetLeft(e,x); Canvas.SetTop(e,y); canvas.Children.Add(e);
        }
        Button Tile(Entry item, Rect box)
        {
            double size=LayoutMap.Icons[item];
            var content=new StackPanel { Width=Math.Max(1,box.Width-5), VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false };
            content.Children.Add(UI.Icon(item,size,app));
            var root=new Grid { IsHitTestVisible=false,ClipToBounds=true };
            root.Children.Add(content);
            if (LayoutMap.ShowName(item))
            {
                bool below=LayoutMap.Captions.Contains(item);
                var caption=BarText(UI.Text(item.Name,box.Width<58 ? 10.5 : 12,UI.Ink,true),labelInk);
                caption.TextAlignment=TextAlignment.Center;
                var fit=new Viewbox {StretchDirection=StretchDirection.DownOnly, Child=caption,
                    Height=below?16:14,MaxWidth=Math.Max(5,box.Width-(below?6:9))};
                caption.MaxWidth=Math.Max(20,box.Width*1.27);
                if (below)
                {
                    fit.Margin=new Thickness(0,2,0,0);
                    content.Children.Add(fit);
                }
                else
                {
                    fit.HorizontalAlignment=HorizontalAlignment.Center;
                    fit.VerticalAlignment=VerticalAlignment.Center;
                    root.Children.Add(fit);
                }
            }
            var corner=new Border { Width=HandleSize,Height=HandleSize, Visibility=Visibility.Hidden,
                CornerRadius=new CornerRadius(4), Background=UI.B("#E93F65DB"),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
                Child=new System.Windows.Shapes.Path { Data=Geometry.Parse("M 3 9 L 9 3 M 7 10 L 10 7"),
                    Stroke=Brushes.White, StrokeThickness=1.25 } };
            root.Children.Add(corner);
            var btn=UI.Button(root,null);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            btn.VerticalContentAlignment=VerticalAlignment.Stretch;
            btn.Focusable=false; btn.Tag=item;
            SetTileHint(btn,item);
            btn.MouseEnter+=delegate { if (gesture==Gesture.None && app.SwapSource==null) corner.Visibility=Visibility.Visible; };
            btn.MouseLeave+=delegate { corner.Visibility=Visibility.Hidden; };
            ToolTipService.SetPlacement(btn,vertical ? (app.Prefs.Right?PlacementMode.Left:PlacementMode.Right) : PlacementMode.Top);
            return btn;
        }

        void SetTileHint(Button btn,Entry item)
        {
            var first=app.SwapSource;
            string hint=first==null ? item.Name+"  ·  双击打开  ·  Ctrl + 单击交换位置" :
                first==item ? "单击另一个图标交换位置  ·  Esc 取消" :
                "单击交换「"+first.Name+"」和「"+item.Name+"」的位置";
            UI.SetTip(btn,hint,first==null ? 340 : 100);
            Highlight(btn,item==selected || item==first);
        }

        void ShowSwapBadge()
        {
            canvas.Children.Remove(swapBadge);
            Rect box;
            if (app.SwapSource==null || !LayoutMap.Tiles.TryGetValue(app.SwapSource,out box)) return;
            Put(swapBadge,box.Right-19,box.Top,19,18);
            Canvas.SetZIndex(swapBadge,100003);
        }

        internal void RefreshSwap()
        {
            lastClick=selected=null;
            ForceCursor=false; Cursor=null;
            foreach (var btn in canvas.Children.OfType<Button>())
                if (btn.Tag is Entry)
                {
                    btn.Cursor=Cursors.Hand;
                    SetTileHint(btn,(Entry)btn.Tag);
                }
            ShowSwapBadge();
            if (app.SwapSource!=null)
            {
                if (collapsed) Collapse(false);
                if (Items.Contains(app.SwapSource)) Keyboard.Focus(canvas);
            }
        }

        static void Highlight(Button b,bool on)
        {
            b.BorderBrush=on ? UI.B("#577DF3") : Brushes.Transparent;
            b.Background=on ? UI.B("#24577DF3") : Brushes.Transparent;
        }
        void SelectItem(Entry item)
        {
            selected=item;
            foreach(var btn in canvas.Children.OfType<Button>())
                if(btn.Tag is Entry) Highlight(btn,btn.Tag==selected || btn.Tag==app.SwapSource);
            if(item!=null) Keyboard.Focus(canvas);
        }
        void KeyPress(object sender,KeyEventArgs e)
        {
            if (gesture==Gesture.Icon && e.Key==Key.Escape)
            {
                EndGesture(false); e.Handled=true; return;
            }
            if (app.SwapSource!=null && e.Key==Key.Escape)
            {
                app.EndSwap(); e.Handled=true; return;
            }
            if(selected==null || gesture!=Gesture.None || !Items.Contains(selected)) return;
            if(e.Key==Key.Escape) { SelectItem(null); e.Handled=true; return; }
            int step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0 ? 10 : 1;
            int x=e.Key==Key.Left?-step:e.Key==Key.Right?step:0;
            int y=e.Key==Key.Up?-step:e.Key==Key.Down?step:0;
            if(x==0 && y==0) return;
            e.Handled=true;
            LayoutMap.Nudge(selected,new Vector(x,y));
            Build(this==app.Bottom ? app.Side.Body.Width : 0);
            app.Save();
        }

        static Button ParentButton(object origin)
        {
            var d=origin as DependencyObject;
            while (d is Visual && !(d is Button)) d=VisualTreeHelper.GetParent(d);
            return d as Button;
        }
        int HitEdges(Point p)
        {
            double w=Body.Width-2,h=Body.Height-2;
            bool near=(p.X<12 || p.X>w-12) && (p.Y<12 || p.Y>h-12);
            double pad=near ? 10 : 4;
            return (p.X<pad?1:p.X>w-pad?2:0) | (p.Y<pad?4:p.Y>h-pad?8:0);
        }
        static Cursor EdgeCursor(int n)
        {
            if (n==1 || n==2) return Cursors.SizeWE;
            if (n==4 || n==8) return Cursors.SizeNS;
            if (n==5 || n==10) return Cursors.SizeNWSE;
            if (n==6 || n==9) return Cursors.SizeNESW;
            return Cursors.SizeAll;
        }
        bool Corner(Button b,Point p)
        {
            double zone=Math.Min(HandleSize+1,Math.Min(b.Width,b.Height)*.38);
            return p.X>=b.Width-zone && p.Y>=b.Height-zone;
        }
        void Down(object s,MouseButtonEventArgs e)
        {
            if (collapsed || gesture!=Gesture.None) return;
            var btn=ParentButton(e.OriginalSource);
            var item=btn==null ? null : btn.Tag as Entry;
            if (app.SwapSource!=null)
            {
                // Consume the target click before resize, drag and double-click handling.
                // The add and settings buttons can still run on this click.
                e.Handled=btn==null || item!=null;
                app.EndSwap(item);
                return;
            }
            if (item!=null && Keyboard.Modifiers==ModifierKeys.Control)
            {
                e.Handled=true;
                app.BeginSwap(item);
                return;
            }
            edges=HitEdges(e.GetPosition(canvas));
            active=item;
            if (edges==0 && active==null && btn!=null) return;
            e.Handled=true;
            moving=false; startMouse=Native.Mouse(app.Dpi);
            launchAfterUp=false;
            if (edges!=0 || active==null)
            {
                SelectItem(null);
                gesture=Gesture.Frame; startBox=Body;
            }
            else
            {
                activeButton=btn; startBox=LayoutMap.Tiles[active];
                startSize=LayoutMap.Icons[active];
                gesture=Corner(btn,e.GetPosition(btn)) || Keyboard.Modifiers==ModifierKeys.Shift ?
                    Gesture.IconSize : Gesture.Icon;
                launchAfterUp=gesture==Gesture.Icon && e.ClickCount==2 && lastClick==active;
            }
            lastClick=null;
            app.DragActive=true;
            if (!Mouse.Capture(canvas, CaptureMode.Element)) EndGesture(false);
        }

        void Motion(object s,MouseEventArgs e)
        {
            if (collapsed) return;
            if (gesture==Gesture.None)
            {
                var button=ParentButton(e.OriginalSource);
                int n=HitEdges(e.GetPosition(canvas));
                if(n!=0) { Cursor=EdgeCursor(n); ForceCursor=true; }
                else if(button!=null)
                {
                    ForceCursor=false; Cursor=null;
                    button.Cursor=app.SwapSource==null && button.Tag is Entry && Corner(button,e.GetPosition(button)) ? Cursors.SizeNWSE : Cursors.Hand;
                }
                else { ForceCursor=false; Cursor=Cursors.SizeAll; }
                return;
            }
            if(e.LeftButton!=MouseButtonState.Pressed) { EndGesture(false); return; }
            Point mouse=Native.Mouse(app.Dpi);
            Vector delta=mouse-startMouse;
            if(!moving && delta.Length<4) return;
            moving=true; ForceCursor=true;
            Cursor=gesture==Gesture.Frame ? EdgeCursor(edges) : gesture==Gesture.IconSize ? Cursors.SizeNWSE : Cursors.SizeAll;
            if(gesture==Gesture.Frame)
            {
                var r=LayoutMap.Transform(startBox,delta,edges);
                LayoutMap.SaveFrame(r,edges!=0);
                if(edges==0)
                {
                    Body=r; Left=Body.Left-Rim; Top=Body.Top-Rim;
                }
                else app.RenderBars();
            }
            else if(gesture==Gesture.IconSize)
            {
                double change=Math.Abs(delta.X)>Math.Abs(delta.Y)?delta.X:delta.Y;
                double size=Board.Clamp(Math.Round(startSize+change),14,160);
                if (active.IconSize!=size) { active.IconSize=size; app.RenderBars(); }
            }
            else
            {
                foreach(var dock in app.Docks) if(dock.collapsed) dock.Collapse(false);
                bool removing=app.Side.OverRecycleButton(mouse);
                app.Side.HighlightRecycle(removing,true);
                activeButton.Opacity=removing || Destination(mouse)!=null ? .45 : .95;
                var rect=startBox; rect.Offset(delta);
                rect=LayoutMap.Inside(rect);
                Canvas.SetZIndex(activeButton,100001);
                Canvas.SetLeft(activeButton,rect.X+1); Canvas.SetTop(activeButton,rect.Y+1);
            }
        }

        Dock Destination(Point point)
        {
            if(Body.Contains(point)) return null;
            return app.Docks.LastOrDefault(d=>d!=this && d.Body.Contains(point));
        }
        void EndGesture(bool released)
        {
            var action=gesture;
            if(action==Gesture.None) return;
            gesture=Gesture.None;
            app.DragActive=false; ForceCursor=false; Cursor=null;
            app.Side.HighlightRecycle(false);
            if(Mouse.Captured==canvas) Mouse.Capture(null);
            if (moving)
            {
                if(action==Gesture.Icon && released)
                {
                    Point mouse=Native.Mouse(app.Dpi);
                    var dest=Destination(mouse);
                    if(app.Side.OverRecycleButton(mouse))
                    {
                        ReturnPinToLibrary(active);
                    }
                    else if(dest!=null)
                    {
                        app.Prefs.Move(active,dest.Items,Int32.MaxValue);
                        app.RenderBars();
                        dest.LayoutMap.SaveTile(active,new Point(mouse.X-dest.Body.Left-1,mouse.Y-dest.Body.Top-1));
                    }
                    else
                    {
                        var center=new Point(Canvas.GetLeft(activeButton)-1+startBox.Width/2,
                            Canvas.GetTop(activeButton)-1+startBox.Height/2);
                        LayoutMap.SaveTile(active,center);
                    }
                }
                app.Changed();
            }
            else if (released && action==Gesture.Icon)
            {
                if(launchAfterUp) app.Launch(active);
                else { lastClick=active; SelectItem(active); }
            }
            active=null; activeButton=null;
        }

        void Wheel(object sender,MouseWheelEventArgs e)
        {
            if(Keyboard.Modifiers!=ModifierKeys.Control || gesture!=Gesture.None) return;
            app.EndSwap();
            var btn=ParentButton(e.OriginalSource);
            var item=btn==null ? null : btn.Tag as Entry;
            if (item==null) app.SetSize(app.Prefs.Size+Math.Sign(e.Delta));
            else ResizeIcon(item,Math.Sign(e.Delta)*4);
            e.Handled=true;
        }

        void ResizeIcon(Entry item,int amount)
        {
            item.IconSize=amount==0 ? 0 : Board.Clamp(LayoutMap.Icons[item]+amount,14,160);
            app.Changed();
        }

        internal void AutoArrange()
        {
            if (Items.Count==0) return;
            SelectItem(null);
            lastClick=null;
            LayoutMap.AutoArrange();
            Build(this==app.Bottom ? app.Side.Body.Width : 0);
            app.Save();
            if (app.Panel!=null && app.Panel.Page==0) app.Panel.UpdatePins();
        }

        void RightUp(object sender,MouseButtonEventArgs e)
        {
            e.Handled=true;
            if (collapsed || Busy || app.DragActive) return;
            app.EndSwap();
            var btn=ParentButton(e.OriginalSource);
            var item=btn==null ? null : btn.Tag as Entry;
            var labels=new List<string>(); var handlers=new List<Action>();
            Action<string,Action> option=(text,click)=> { labels.Add(text);handlers.Add(click); };
            if(recycleButton!=null && btn==recycleButton)
                option("打开回收站",delegate { app.Launch(Catalog.RecycleBin()); });
            if (item!=null)
            {
                option("打开  "+item.Name,delegate { app.Launch(item); });
                option("交换位置",delegate { app.BeginSwap(item); });
                if(item.Folder) option("自定义文件夹图标…",delegate { app.EditFolder(this,item); });
                option("设置精确位置…",delegate { app.EditPosition(this,item); });
                option("重命名入口",delegate { app.Rename(item); });
                option(LayoutMap.ShowName(item)?"隐藏名称":"显示名称",delegate {
                    if(Frame.HideNames)
                    {
                        Frame.HideNames=false;
                        foreach(var other in Items) other.HideName=true;
                    }
                    item.HideName=!item.HideName; app.Changed();
                });
                option("放大图标",delegate { ResizeIcon(item,6); });
                option("缩小图标",delegate { ResizeIcon(item,-6); });
                option("恢复此图标原大小",delegate { ResizeIcon(item,0); });
                option("恢复此图标位置",delegate { item.Unplace(); app.Changed(); });
                option("移动到其他栏…",delegate { ChooseBar(item); });
                option("从栏中移除",delegate { app.Remove(item); });
                option(null,null);
            }
            if(Items.Count>0) option("自动排序",AutoArrange);
            option("栏目颜色和透明度…",delegate { app.EditBarStyle(this); });
            if(item==null && Items.Count>0)
                option("设置精确位置…",delegate { app.EditPosition(this,Items[0]); });
            option("添加到"+Label+"…",delegate { app.OpenPanel(0,vertical,this); });
            option(Frame.HideNames?"显示本栏所有名称":"隐藏本栏所有名称",delegate {
                Frame.HideNames=!Frame.HideNames;
                if(!Frame.HideNames) foreach(var other in Items) other.HideName=false;
                app.Changed();
            });
            option("新建横栏",delegate { app.NewBar(false); });
            option("新建竖栏",delegate { app.NewBar(true); });
            if(Extra!=null)
            {
                option("重命名栏目",delegate { app.RenameBar(this); });
                option("移除此栏",delegate { app.DeleteBar(this); });
            }
            option("恢复原大小",app.ResetSizes);
            option("栖边设置",app.ToggleSettings);
            option("暂时隐藏所有栏",app.HideBars);
            option("退出栖边",app.Quit);
            Busy=true;
            int choice;
            try { choice=Native.PickCommand(Handle,labels); }
            finally { Busy=false; leave=DateTime.UtcNow; }
            if (choice>=0 && choice<handlers.Count && handlers[choice]!=null) handlers[choice]();
        }

        void ChooseBar(Entry item)
        {
            var other=app.Docks.Where(d=>d!=this).ToList();
            int chosen=other.Count==1 ? 0 : Native.PickCommand(Handle,other.Select(d=>d.Label).ToList());
            if(chosen>=0) app.Pin(item,other[chosen],Int32.MaxValue);
        }

        int Insertion(Point p, bool show)
        {
            if (places.Count==0) return 0;
            int best=0;
            double distance=Double.MaxValue;
            for (int i=0; i<places.Count; i++)
            {
                var r=places[i];
                double d=(p-new Point(r.X+r.Width/2,r.Y+r.Height/2)).LengthSquared;
                if (d < distance) { distance=d; best=i; }
            }
            var box=places[best];
            bool after=vertical ? p.Y>box.Y+box.Height/2 : p.X>box.X+box.Width/2;
            if (show)
            {
                marker.Width=vertical ? Math.Max(1,box.Width-10) : 3;
                marker.Height=vertical ? 3 : Math.Max(1,box.Height-10);
                Canvas.SetLeft(marker,vertical ? box.X+5 : (after ? box.Right : box.Left)-1.5);
                Canvas.SetTop(marker,vertical ? (after ? box.Bottom : box.Top)-1.5 : box.Y+5);
                marker.Visibility=Visibility.Visible;
            }
            return best + (after ? 1 : 0);
        }

        void Dragging(object sender, DragEventArgs e)
        {
            app.EndSwap();
            if (collapsed) Collapse(false);
            var point=e.GetPosition(canvas);
            bool bin=LayoutMap.RecycleTarget.Contains(point);
            e.Effects=DropEffect(point,e.Data,e.AllowedEffects);
            marker.Visibility=Visibility.Collapsed;
            HighlightRecycle(bin && e.Effects==DragDropEffects.Move);
            if (!bin && e.Effects==DragDropEffects.Copy) Insertion(point,true);
            e.Handled=true;
        }
        internal DragDropEffects DropEffect(Point point,IDataObject data,DragDropEffects allowed)
        {
            if (!data.GetDataPresent(DataFormats.FileDrop,false)) return DragDropEffects.None;
            return allowed & (LayoutMap.RecycleTarget.Contains(point) ? DragDropEffects.Move : DragDropEffects.Copy);
        }
        void Dropped(object sender, DragEventArgs e)
        {
            marker.Visibility=Visibility.Collapsed;
            HighlightRecycle(false);
            e.Handled=true;
            e.Effects=DragDropEffects.None;
            var point=e.GetPosition(canvas);
            var effect=DropEffect(point,e.Data,e.AllowedEffects);
            if(effect==DragDropEffects.None) return;
            var files=e.Data.GetData(DataFormats.FileDrop,false) as string[];
            if (files==null || files.Length==0) return;
            if (effect==DragDropEffects.Move)
            {
                // The shell operation owns the move. Don't ask the drag source
                // to delete anything or hold the Explorer drag loop open.
                Dispatcher.BeginInvoke(new Action(delegate { RecycleFiles(files); }));
                return;
            }
            app.AddPaths(files,this,Insertion(point,false));
            e.Effects=DragDropEffects.Copy;
        }

        public void Collapse(bool hide)
        {
            collapsed=hide;
            hover=DateTime.MinValue;
            leave=DateTime.UtcNow;
            if (hide)
            {
                Width=vertical ? 12 : 92; Height=vertical ? 92 : 12;
                Left=vertical ? (app.Prefs.Right ? app.Work.Right-Width : app.Work.Left) : Body.X + (Body.Width-Width)/2;
                Top=vertical ? Body.Top+(Body.Height-Height)/2 : app.Work.Bottom-Height;
                Content=grip;
            }
            else
            {
                Width=Body.Width+Rim*2; Height=Body.Height+Rim*2;
                Left=Body.X-Rim; Top=Body.Y-Rim;
                Content=card;
            }
        }

        public void Check(Point mouse, Rect foreground, bool hold)
        {
            DateTime now = DateTime.UtcNow;
            if (collapsed)
            {
                if (hold) { Collapse(false); return; }
                if (new Rect(Left,Top,Width,Height).Contains(mouse))
                {
                    if (hover==DateTime.MinValue) hover=now;
                    if ((now-hover).TotalMilliseconds>=125) Collapse(false);
                }
                else hover=DateTime.MinValue;
                return;
            }
            Rect near=Body;
            near.Inflate(12,12);
            if (hold || near.Contains(mouse) || Busy) { leave=now; return; }
            if ((now-leave).TotalMilliseconds < 770) return;
            bool covered = foreground.IntersectsWith(Body);
            if (app.Prefs.AutoHide==2 || (app.Prefs.AutoHide==1 && covered)) Collapse(true);
        }
    }
}
