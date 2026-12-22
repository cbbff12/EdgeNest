using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Qibian
{
    internal partial class Dock : Window
    {
        readonly Host app;
        readonly bool mainVertical;
        bool vertical { get { return Extra==null ? mainVertical : Extra.Vertical; } }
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
        public Rect ScreenBody { get { return app.View.ToScreen(Body); } }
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
            mainVertical = side;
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
        internal enum Gesture { None, Icon, IconSize, Frame }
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
            LayoutMap=new Board(app.Prefs,vertical,app.View.Layout,occupied,Extra);
            if (!Items.Contains(selected)) selected=null;
            var map=LayoutMap;
            Body=map.Body;
            canvas.Children.Clear();
            barText.Clear();
            places.Clear();
            ((Border)grip.Child).Margin=vertical ? new Thickness(4,12,4,12) : new Thickness(12,4,12,4);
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
                if(Extra==null)
                {
                    Line(Body.Width*.5-15,Body.Height-map.Header,28,1);
                    var settings=UI.Button(BarText(UI.Symbol("\uE713",20),softInk),app.ToggleSettings,"栖边设置");
                    Put(settings,4,Body.Height-map.Header+5,field.Width,map.Header-11);
                }
            }
            else
            {
                double w=map.Tail-14;
                var plus=UI.Button(BarText(UI.Symbol("\uE710",18),accent),delegate { app.OpenPanel(0,false,this); },"添加到"+Label);
                Put(plus,Body.Width-w-6,(Body.Height-Math.Min(44,field.Height))/2-1,w,Math.Min(44,field.Height));
                if (map.GridRows>0 && field.Width/map.GridColumns>=22 && field.Height/map.GridRows>=22)
                {
                    for (int i=1;i<map.GridColumns;i++)
                        Line(field.Left+field.Width*i/map.GridColumns,field.Top+5,1,field.Height-10);
                    for (int i=1;i<map.GridRows;i++)
                        Line(field.Left+5,field.Top+field.Height*i/map.GridRows,field.Width-10,1);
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
            marker.Background=UI.B(UI.Blue); marker.BorderThickness=new Thickness(0);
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
        sealed class PinArt : Grid
        {
            public FrameworkElement Icon;
            public Border Grip;
            public TextBlock Caption;
        }
        PinArt Artwork(Entry item, Rect box)
        {
            double size=LayoutMap.Icons[item];
            var content=new StackPanel { Width=Math.Max(1,box.Width-5), VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false };
            var root=new PinArt { IsHitTestVisible=false,ClipToBounds=true };
            root.Icon=UI.Icon(item,size,app);
            content.Children.Add(root.Icon);
            root.Children.Add(content);
            if (LayoutMap.ShowName(item))
            {
                bool below=LayoutMap.Captions.Contains(item);
                var caption=BarText(UI.Text(item.Name,box.Width<58 ? 10.5 : 12,UI.Ink,true),labelInk);
                root.Caption=caption;
                caption.TextAlignment=TextAlignment.Center;
                var fit=new Viewbox {StretchDirection=StretchDirection.DownOnly, Child=caption,
                    Height=below?16:14,MaxWidth=Math.Max(5,box.Width-(below?6:9))};
                caption.MaxWidth=Math.Max(20,box.Width*1.27);
                if (below && LayoutMap.Centered(item))
                {
                    fit.Height=Math.Min(16,(box.Height-size)/2-3);
                    fit.VerticalAlignment=VerticalAlignment.Center;
                    fit.HorizontalAlignment=HorizontalAlignment.Center;
                    fit.RenderTransform=new TranslateTransform(0,(size+fit.Height)/2+1);
                    root.Children.Add(fit);
                }
                else if (below)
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
            root.Grip=corner;
            return root;
        }
        Button Tile(Entry item, Rect box)
        {
            var btn=UI.Button(Artwork(item,box),null);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            btn.VerticalContentAlignment=VerticalAlignment.Stretch;
            btn.Focusable=false; btn.Tag=item;
            SetTileHint(btn,item);
            ToolTipService.SetPlacement(btn,PlacementMode.MousePoint);
            return btn;
        }

        void SetTileHint(Button btn,Entry item)
        {
            UI.SetTip(btn,item.HoverName);
            Highlight(btn,item==selected || item==app.SwapSource);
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

        void Highlight(Button b,bool on)
        {
            ((PinArt)b.Content).Grip.Visibility=on && b.Tag==selected ? Visibility.Visible : Visibility.Hidden;
            b.BorderBrush=on ? UI.B("#577DF3") : Brushes.Transparent;
            b.Background=on ? UI.B("#24577DF3") : Brushes.Transparent;
        }
        internal void SelectItem(Entry item)
        {
            selected=item;
            foreach(var btn in canvas.Children.OfType<Button>())
                if(btn.Tag is Entry) Highlight(btn,btn.Tag==selected || btn.Tag==app.SwapSource);
            if(item!=null)
            {
                Keyboard.Focus(canvas);
                Bounce(canvas.Children.OfType<Button>().First(b=>b.Tag==item));
            }
        }
        static void Bounce(Button button)
        {
            var icon=((PinArt)button.Content).Icon;
            var scale=new ScaleTransform();
            icon.RenderTransformOrigin=new Point(.5,.92);
            icon.RenderTransform=scale;
            Action<DependencyProperty,double,double> animate=(property,press,spring)=> {
                var motion=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop,
                    Duration=TimeSpan.FromMilliseconds(295) };
                motion.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.Zero)));
                motion.KeyFrames.Add(new EasingDoubleKeyFrame(press,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70)),new QuadraticEase()));
                motion.KeyFrames.Add(new EasingDoubleKeyFrame(spring,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(165)),new QuadraticEase()));
                motion.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(295)),new QuadraticEase()));
                scale.BeginAnimation(property,motion);
            };
            animate(ScaleTransform.ScaleXProperty,1.10,.96);
            animate(ScaleTransform.ScaleYProperty,.72,1.08);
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
            bool centered=LayoutMap.Centered(selected);
            LayoutMap.Nudge(selected,new Vector(x,y));
            // Keep the hovered button (and its popup) alive while a key repeats.
            LayoutMap.RefreshTile(selected);
            var btn=canvas.Children.OfType<Button>().First(b=>b.Tag==selected);
            var box=LayoutMap.Tiles[selected];
            int index=Items.IndexOf(selected);
            if(centered || box.Size!=places[index].Size)
            {
                barText.Remove(((PinArt)btn.Content).Caption);
                btn.Content=Artwork(selected,box);
                btn.Width=Math.Max(1,box.Width-2); btn.Height=Math.Max(1,box.Height-2);
                Highlight(btn,true); ApplyBarStyle();
            }
            places[index]=box;
            Canvas.SetLeft(btn,box.X+1); Canvas.SetTop(btn,box.Y+1);
            Canvas.SetZIndex(btn,(int)Math.Min(100000,selected.Layer));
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
        internal Gesture IconGesture(Entry item,bool resize,bool launch)
        {
            return item==selected && resize && !launch ? Gesture.IconSize : Gesture.Icon;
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
            active=Keyboard.Modifiers==ModifierKeys.Alt ? null : item;
            if (active!=null) edges=0;
            if (Keyboard.Modifiers==ModifierKeys.Alt) btn=null;
            if (edges==0 && active==null && btn!=null) return;
            e.Handled=true;
            moving=false; startMouse=app.LayoutMouse();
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
                launchAfterUp=e.ClickCount==2 && lastClick==active;
                gesture=IconGesture(active,Corner(btn,e.GetPosition(btn)) || Keyboard.Modifiers==ModifierKeys.Shift,launchAfterUp);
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
                    button.Cursor=selected!=null && button.Tag==selected && Corner(button,e.GetPosition(button)) ? Cursors.SizeNWSE : Cursors.Hand;
                }
                else { ForceCursor=false; Cursor=Cursors.SizeAll; }
                return;
            }
            if(e.LeftButton!=MouseButtonState.Pressed) { EndGesture(false); return; }
            Point mouse=app.LayoutMouse();
            Vector delta=mouse-startMouse;
            if(!moving && delta.Length*app.View.Scale<4) return;
            if(!moving && gesture==Gesture.Icon && selected!=active) SelectItem(null);
            moving=true; ForceCursor=true;
            Cursor=gesture==Gesture.Frame ? EdgeCursor(edges) : gesture==Gesture.IconSize ? Cursors.SizeNWSE : Cursors.SizeAll;
            if(gesture==Gesture.Frame)
            {
                var r=LayoutMap.Transform(startBox,delta,edges);
                LayoutMap.SaveFrame(r,edges!=0);
                if(edges==0)
                {
                    Body=r;
                    var visible=ScreenBody;
                    Left=visible.Left-Rim; Top=visible.Top-Rim;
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
                var destination=removing ? null : Destination(mouse);
                foreach(var dock in app.Docks) dock.marker.Visibility=Visibility.Collapsed;
                if(destination!=null) destination.Insertion(destination.LocalPoint(mouse),true,active);
                long cell=destination==null && !removing ? LayoutMap.CellAt(LocalPoint(mouse)) : -1;
                var rect=startBox;
                if(cell>=0)
                {
                    ShowCell(cell,active);
                    var center=Board.Center(LayoutMap.CellRect(cell));
                    rect.Offset(center-(LayoutMap.ImageCenter(active)-new Vector(1,1)));
                }
                else if(LayoutMap.GridColumns==0)
                {
                    rect.Offset(delta);
                    rect=LayoutMap.Inside(rect);
                }
                var occupant=LayoutMap.Occupant(cell);
                activeButton.Opacity=removing || destination!=null || (occupant!=null && occupant!=active) ? .45 : .95;
                Canvas.SetZIndex(activeButton,100001);
                Canvas.SetLeft(activeButton,rect.X+1); Canvas.SetTop(activeButton,rect.Y+1);
            }
        }

        Dock Destination(Point point)
        {
            return app.Docks.FirstOrDefault(d=>d!=this && d.Body.Contains(point) && Native.UnderCursor(d.Handle));
        }
        Point LocalPoint(Point screen) { return new Point(screen.X-Body.Left-1,screen.Y-Body.Top-1); }
        internal void MoveInto(Entry item,Point screen)
        {
            var local=LocalPoint(screen);
            if(LayoutMap.GridColumns>0)
            {
                long cell=LayoutMap.CellAt(local);
                if(cell>=0) app.Prefs.DropOnGrid(item,Extra,cell);
                else if(!Items.Contains(item)) app.Prefs.Move(item,Items,Int32.MaxValue);
                return;
            }
            int position=Insertion(local,false);
            app.Prefs.Move(item,Items,position);
            Build(this==app.Bottom ? app.Side.Body.Width : 0);
            LayoutMap.SaveTile(item,LocalPoint(screen));
        }
        void EndGesture(bool released)
        {
            var action=gesture;
            if(action==Gesture.None) return;
            gesture=Gesture.None;
            app.DragActive=false; ForceCursor=false; Cursor=null;
            app.Side.HighlightRecycle(false);
            foreach(var dock in app.Docks) dock.marker.Visibility=Visibility.Collapsed;
            if(Mouse.Captured==canvas) Mouse.Capture(null);
            if (moving)
            {
                if(action==Gesture.Icon && released)
                {
                    Point mouse=app.LayoutMouse();
                    var dest=Destination(mouse);
                    if(app.Side.OverRecycleButton(mouse))
                    {
                        ReturnPinToLibrary(active);
                    }
                    else if(dest!=null)
                    {
                        dest.MoveInto(active,mouse);
                    }
                    else if(LayoutMap.GridColumns>0)
                    {
                        MoveInto(active,mouse);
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
            if(gesture!=Gesture.None || app.SwapSource!=null || e.Delta==0) return;
            var btn=ParentButton(e.OriginalSource);
            var item=btn==null ? null : btn.Tag as Entry;
            if (item==null && Keyboard.Modifiers==ModifierKeys.Control) app.SetSize(app.Prefs.Size+Math.Sign(e.Delta));
            else if (selected!=null && Items.Contains(selected)) ResizeIcon(selected,Math.Sign(e.Delta)*4);
            else return;
            e.Handled=true;
        }

        void ResizeIcon(Entry item,int amount)
        {
            item.IconSize=amount==0 ? 0 : Board.Clamp(LayoutMap.Icons[item]+amount,14,160);
            app.Changed();
        }

        internal void AutoArrange() { ArrangeBar(false); }
        internal void ResetBarSize() { ArrangeBar(true); }
        void ArrangeBar(bool resetFrame)
        {
            if (Items.Count==0 && !resetFrame) return;
            SelectItem(null);
            lastClick=null;
            LayoutMap.AutoArrange();
            if(Extra!=null) Extra.ExpandedRows=0;
            double reserved=Math.Max(Body.Width,Frame.BottomClearance);
            if(resetFrame) Frame.ResetSize();
            Build(this==app.Bottom ? app.Side.Body.Width : 0);
            if(resetFrame && this==app.Side && Body.Width<reserved)
                Frame.BottomClearance=reserved;
            app.Save();
            if (app.Panel!=null && app.Panel.Page==0) app.Panel.UpdatePins();
        }

        internal void ChangeForm(bool side,int rows,int columns)
        {
            if(Extra==null || rows<0 || columns<0 || (rows==0)!=(columns==0) || (side && rows>0)) return;
            if (Extra.Vertical==side && Extra.Rows==rows && Extra.Columns==columns) return;
            SelectItem(null); lastClick=null;
            if(Extra.IsGrid && rows>0) Extra.ResizeGrid(rows,columns);
            else
            {
                LayoutMap.AutoArrange(false);
                Extra.Vertical=side; Extra.Rows=rows; Extra.Columns=columns; Extra.ExpandedRows=0;
            }
            Frame.ResetSize();
            Build(0); app.Save();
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
                option("恢复此图标位置",delegate { item.SnapTo(item.GridCell); app.Changed(); });
                option("移动到其他栏…",delegate { ChooseBar(item); });
                option("从栏中移除",delegate { app.Remove(item); });
                option(null,null);
            }
            if(Items.Count>0) option("自动排序",AutoArrange);
            option("恢复原大小并自动排序（仅本栏）",ResetBarSize);
            option("设置栏目精确位置…",delegate { app.EditLayout(this,6); });
            if(Extra!=null) option("更改栏目形式和行列数…",delegate { app.EditLayout(this,7); });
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
            option("新建网格栏…",delegate { app.EditLayout(this,7,true); });
            if(Extra!=null)
            {
                option("重命名栏目",delegate { app.RenameBar(this); });
                option("移除此栏",delegate { app.DeleteBar(this); });
            }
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

        void ShowCell(long cell,Entry dragged)
        {
            var box=LayoutMap.CellRect(cell);
            var other=LayoutMap.Occupant(cell);
            bool swap=dragged!=null && other!=null && other!=dragged;
            marker.Width=Math.Max(1,box.Width-4); marker.Height=Math.Max(1,box.Height-4);
            marker.BorderThickness=new Thickness(2);
            marker.Background=UI.B(swap ? "#26FFAE47" : "#23385DDB");
            marker.BorderBrush=UI.B(swap ? "#E88B21" : "#5176EB");
            Canvas.SetLeft(marker,box.X+2); Canvas.SetTop(marker,box.Y+2);
            marker.Visibility=Visibility.Visible;
        }

        int Insertion(Point p,bool show,Entry dragged=null)
        {
            if(LayoutMap.GridColumns>0)
            {
                long cell=LayoutMap.CellAt(p);
                if(cell<0) return Int32.MaxValue;
                if(dragged==null && LayoutMap.Occupant(cell)!=null)
                {
                    cell=0;
                    while(LayoutMap.Occupant(cell)!=null) cell++;
                }
                if(show && cell<(long)LayoutMap.GridRows*LayoutMap.GridColumns) ShowCell(cell,dragged);
                return (int)Math.Min(Int32.MaxValue,cell);
            }
            if (places.Count==0)
            {
                if(show)
                {
                    marker.Width=vertical ? LayoutMap.Field.Width : 3;
                    marker.Height=vertical ? 3 : LayoutMap.Field.Height;
                    Canvas.SetLeft(marker,LayoutMap.Field.Left); Canvas.SetTop(marker,LayoutMap.Field.Top);
                    marker.Visibility=Visibility.Visible;
                }
                return 0;
            }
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
            if (!bin && e.Effects!=DragDropEffects.None) Insertion(point,true);
            e.Handled=true;
        }
        internal DragDropEffects DropEffect(Point point,IDataObject data,DragDropEffects allowed)
        {
            bool file=data.GetDataPresent(DataFormats.FileDrop,false);
            if(LayoutMap.RecycleTarget.Contains(point)) return file ? allowed & DragDropEffects.Move : DragDropEffects.None;
            if(!file && !StartItems.CanRead(data)) return DragDropEffects.None;
            return (allowed & DragDropEffects.Copy)!=0 ? DragDropEffects.Copy : allowed & DragDropEffects.Link;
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
            try
            {
                var files=e.Data.GetDataPresent(DataFormats.FileDrop,false) ?
                    e.Data.GetData(DataFormats.FileDrop,false) as string[] : null;
                if (effect==DragDropEffects.Move)
                {
                    if (files!=null && files.Length>0)
                        Dispatcher.BeginInvoke(new Action(delegate { RecycleFiles(files); }));
                    return;
                }
                int index=Insertion(point,false);
                if(files!=null && files.Any(p=>System.IO.File.Exists(p) || System.IO.Directory.Exists(p)))
                    app.AddPaths(files,this,index);
                else
                {
                    var imported=StartItems.Read(e.Data,app.Files);
                    if(imported.Count==0) { app.Notify("未能识别拖入的应用。"); return; }
                    app.AddEntries(imported,this,index);
                }
                e.Effects=effect;
            }
            catch (Exception ex) { app.Notify("无法添加拖入的项目\n"+ex.GetBaseException().Message); }
        }

        public void Collapse(bool hide)
        {
            collapsed=hide;
            hover=DateTime.MinValue;
            leave=DateTime.UtcNow;
            var visible=ScreenBody;
            if (hide)
            {
                Width=vertical ? 12 : 92; Height=vertical ? 92 : 12;
                Left=vertical ? (app.Prefs.Right ? app.Work.Right-Width : app.Work.Left) :
                    Board.Clamp(visible.X+(visible.Width-Width)/2,app.Work.Left,app.Work.Right-Width);
                Top=vertical ? Board.Clamp(visible.Top+(visible.Height-Height)/2,app.Work.Top,app.Work.Bottom-Height) :
                    app.Work.Bottom-Height;
                Content=grip;
            }
            else
            {
                double scale=app.View.Scale;
                card.LayoutTransform=scale==1 ? Transform.Identity : new ScaleTransform(scale,scale);
                Width=visible.Width+Rim*2; Height=visible.Height+Rim*2;
                Left=visible.X-Rim; Top=visible.Y-Rim;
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
            Rect near=ScreenBody;
            near.Inflate(12,12);
            if (hold || near.Contains(mouse) || Busy) { leave=now; return; }
            if ((now-leave).TotalMilliseconds < 770) return;
            bool covered = foreground.IntersectsWith(ScreenBody);
            if (app.Prefs.AutoHide==2 || (app.Prefs.AutoHide==1 && covered)) Collapse(true);
        }
    }
}
