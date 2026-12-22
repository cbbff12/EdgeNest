using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;

namespace Qibian
{
    internal class Tests
    {
        static void Check(bool ok,string message) { if (!ok) throw new Exception(message); }
        static RenderTargetBitmap Render(FrameworkElement root, double width, double height,string name)
        {
            var size=new Size(width,height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)width,(int)height,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"))) encoder.Save(f);
            return bmp;
        }
        static void TestPanel(Host app)
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Layout();
            var panel=new Shelf(app,0,true);
            panel.Place();
            var card=(Border)panel.Content;
            var root=(DockPanel)card.Child;
            var scroll=(ScrollViewer)root.Children[root.Children.Count-1];
            var rows=(StackPanel)scroll.Content;
            var field=((Grid)((Border)root.Children[1]).Child).Children.OfType<TextBox>().First();
            Check(rows.Children.Count==21,"pin list");
            field.Text="pycharm";
            Check(rows.Children.Count==1,"filter pins");
            field.Text="";
            var frame=new DispatcherFrame();
            var wait=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1200) };
            wait.Tick+=delegate { wait.Stop(); frame.Continue=false; };
            wait.Start();
            Dispatcher.PushFrame(frame);
            Check(rows.Children.Count>40,"load application library");
            Render(card,panel.Width,panel.Height,"library");
            app.Panel=panel;
            field.Text="pycharm";
            var py=app.Prefs.Bottom.Single(x=>x.Name=="PyCharm");
            var actions=(StackPanel)((Grid)rows.Children[0]).Children[1];
            var sideButton=(Button)actions.Children[0];
            sideButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(app.Prefs.Side.Contains(py) && !app.Prefs.Bottom.Contains(py),"click to pin");
            Check(app.Files.Read().Side.Count==9,"pin immediately saved");
            app.Pin(py,false,4);
            Check(app.Prefs.Bottom[4]==py,"move back");
            app.Panel=null;
            panel.Close();
            var settings=new Shelf(app,1,true);
            settings.Place();
            Render((Border)settings.Content,settings.Width,settings.Height,"settings");
            settings.Close();
            var rename=new Shelf(app,2,true);
            rename.Rename(app.Prefs.Side.First());
            rename.Place();
            Render((Border)rename.Content,rename.Width,rename.Height,"rename");
            rename.Close();
            Console.WriteLine("Library, filter, pin button, settings and rename passed");
        }
        static void TestLayout(Host app,int width,int height,int size)
        {
            app.Work=new Rect(0,0,width,height);
            app.Prefs.Size=size;
            app.Side.Build(0);
            app.Bottom.Build(app.Side.Body.Width);
            Check(app.Work.Contains(app.Side.ScreenBody) && app.Work.Contains(app.Bottom.ScreenBody),"off-screen");
            Check(!app.Side.ScreenBody.IntersectsWith(app.Bottom.ScreenBody),"overlap");
            foreach (var dock in new[] {app.Side,app.Bottom})
            {
                var c=(Canvas)((Border)dock.Content).Child;
                var taken=new List<Rect>();
                foreach (var btn in c.Children.OfType<Button>())
                {
                    Rect hit=new Rect(Canvas.GetLeft(btn),Canvas.GetTop(btn),btn.Width,btn.Height);
                    Check(hit.Width>=22 && hit.Height>=22,"tiny target "+hit);
                    Check(hit.Right<=dock.Body.Width && hit.Bottom<=dock.Body.Height && hit.X>=0 && hit.Y>=0,"clipped tile");
                    Check(!taken.Any(b=>b.IntersectsWith(hit)), "overlapping buttons");
                    taken.Add(hit);
                }
                bool side=dock==app.Side;
                Check(taken.Count==app.Prefs.Bar(side).Count+(side?3:1),"missing pin");
                var bin=dock.LayoutMap.RecycleTarget;
                Check(side ? bin==taken[1] && bin.Top>taken[0].Bottom && bin.Bottom<dock.LayoutMap.Field.Top :
                    bin.IsEmpty,"reserved recycle target");
            }
        }
        static void CustomLayout(Host host)
        {
            var p=Catalog.Defaults();
            Rect screen=new Rect(0,0,2048,1104);
            var side=new Board(p,true,screen,0);
            var bottom=new Board(p,false,screen,side.Body.Width);
            var larger=bottom.Transform(bottom.Body,new Vector(145,-60),6);
            bottom.SaveFrame(larger,true);
            bottom=new Board(p,false,screen,side.Body.Width);
            Check(larger==bottom.Body,"drag edges");
            var moved=bottom.Transform(larger,new Vector(212,-185),0);
            bottom.SaveFrame(moved,false);
            side.SaveFrame(new Rect(29,54,96,670),true);
            p.Side[0].IconSize=55; p.Bottom[2].IconSize=59;
            side=new Board(p,true,screen,0);
            bottom=new Board(p,false,screen,side.Body.Width);
            Check(bottom.Body==moved && side.Icons[p.Side[0]]==55 && bottom.Icons[p.Bottom[2]]==59,"custom sizes");
            side.SaveTile(p.Side[1],new Point(59,183));
            var c=Board.Center(bottom.Tiles[p.Bottom[5]]);
            bottom.SaveTile(p.Bottom[4],new Point(c.X-26,c.Y));
            bottom=new Board(p,false,screen,side.Body.Width);
            var adjacent=bottom.Tiles[p.Bottom[5]];
            var custom=bottom.Tiles[p.Bottom[4]];
            Check(custom.Contains(Board.Center(adjacent)) && Math.Abs(Board.Center(custom).X-c.X+26)<.00001,"overlap kept exactly");
            Check(bottom.Captions.Contains(p.Bottom[4]) && bottom.Captions.Contains(p.Bottom[5]),"overlap leaves captions below");
            host.Files.Save(p);
            var q=host.Files.Read();
            var small=new Rect(0,0,600,380);
            var smallSide=new Board(q,true,small,0);
            var smallBottom=new Board(q,false,small,smallSide.Body.Width);
            foreach(var board in new[]{smallSide,smallBottom})
            {
                Check(small.Contains(board.Body),"remote resize");
                var bounds=board.Field; bounds.Inflate(.01,.01);
                foreach(var rect in board.Tiles.Values) Check(bounds.Contains(rect),"fitted tile");
            }
            side=new Board(q,true,screen,0);
            var restored=new Board(q,false,screen,side.Body.Width);
            Check(restored.Body==moved && restored.Tiles[q.Bottom[4]]==custom,"restore after reconnect");
            Check(q.Side[0].IconSize==55 && q.Side[1].Y>0 && q.Bottom[2].IconSize==59,"saved independent size and position");
            double left=q.BottomFrame.X,dx=q.Bottom[4].X;
            q.ResetSizes();
            Check(q.BottomFrame.Width==0 && q.SideFrame.Height==0 && q.Pins().All(x=>x.IconSize==0)
                && q.Bottom[4].X==dx && q.BottomFrame.X==left,"size reset preserves positions");
            q.ResetPositions();
            Check(q.BottomFrame.X<0 && q.Pins().All(x=>x.X<0) && q.Bottom.Count==13,"position reset");
            Console.WriteLine("Free placement, overlap, independent sizing, persistence, remote fit and reset passed");
        }

        static void Precision(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=Catalog.Defaults();
            app.Layout();
            var dock=app.Bottom;
            var item=p.Bottom[3];
            var other=p.Bottom[4];
            var position=new Point(287.5,28.75);
            var editor=new Shelf(app,3,false,dock);
            editor.PositionEditor(item);
            editor.Place();
            var outer=(Border)editor.Content;
            var root=(DockPanel)outer.Child;
            var area=(StackPanel)((ScrollViewer)root.Children[root.Children.Count-1]).Content;
            var inputs=((System.Windows.Controls.Primitives.UniformGrid)area.Children[1]).Children.OfType<StackPanel>()
                .Select(c=>(TextBox)((Border)c.Children[1]).Child).ToList();
            var save=(Button)((System.Windows.Controls.Primitives.UniformGrid)root.Children[2]).Children[1];
            Check(save.IsEnabled,"current position is valid");
            inputs[0].Text="NaN";
            Check(!save.IsEnabled,"reject non-number");
            inputs[0].Text="-20";
            Check(!save.IsEnabled,"reject outside bar");
            inputs[0].Text="287.5"; inputs[1].Text="28.75"; inputs[2].Text="32";
            Check(save.IsEnabled && !item.Precise,"unsaved edit is temporary");
            Render(outer,editor.Width,editor.Height,"precision");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(dock.LayoutMap.ImageCenter(item)==position && dock.LayoutMap.Icons[item]==32,"editor commit");
            var tile=dock.LayoutMap.Tiles[item];
            string message;
            Check(dock.LayoutMap.TryPosition(other,position.X,position.Y,32,out message),"place second icon");
            app.Layout();
            Check(dock.LayoutMap.Tiles[other]==tile && dock.LayoutMap.Tiles[item]==tile,"exact full overlap");
            Check(dock.LayoutMap.Captions.Contains(item) && dock.LayoutMap.Captions.Contains(other),"no caption relocation");
            Check(dock.LayoutMap.TryPosition(other,position.X+3,position.Y,15,out message),"mixed caption mode");
            app.Layout();
            Check(dock.LayoutMap.Tiles[item]==tile && dock.LayoutMap.ImageCenter(other).Y==position.Y &&
                !dock.LayoutMap.Captions.Contains(other),"unaltered geometry with small overlay");
            Check(!dock.LayoutMap.TryPosition(other,0,0,99,out message) && other.ExactX==position.X+3,"invalid leaves state intact");
            var top=p.Side[1];
            Check(app.Side.LayoutMap.TryPosition(top,30.25,133.5,25,out message),"vertical coordinates");
            app.Layout();
            Check(app.Side.LayoutMap.ImageCenter(top)==new Point(30.25,133.5),"vertical alignment");
            app.Files.Save(p);
            var q=app.Files.Read();
            var shrunk=new Board(q,false,new Rect(0,0,330,260),62);
            var back=new Board(q,false,app.Work,app.Side.Body.Width);
            Check(shrunk.Field.Contains(shrunk.Tiles[q.Bottom[3]]) && back.ImageCenter(q.Bottom[3])==position,"absolute positions survive remote fit");
            back.Nudge(q.Bottom[3],new Vector(1,0));
            Check(q.Bottom[3].ExactX==position.X+1,"precise nudge");
            q.ResetPositions(); Check(!q.Pins().Any(it=>it.Precise),"reset clears precise anchors");
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Coordinate panel, validation, full overlap, captions, precision and replay passed");
        }

        static void TestColumns(Host app)
        {
            var previous=app.Prefs;
            var p=app.Prefs=new Preferences();
            app.Layout();
            var folder=app.Files.Root;
            var doc=Path.Combine(folder,"示例文档.txt");
            File.WriteAllText(doc,"test");
            var exe=typeof(Tests).Assembly.Location;
            var library=new Shelf(app,0,true);
            library.Import(new[]{folder,doc,exe,doc});
            Check(p.Library.Count==3 && p.Pins().Count()==0,"persistent library separate from pins");
            Check(p.Library.Any(e=>e.Name=="示例文档.txt") && p.Library.Any(e=>e.Folder),"file and folder types");
            library.Close();
            for(int i=0;i<6;i++)
            {
                var bar=p.NewBar(i%2==0);
                app.ExtraDocks.Add(new Dock(app,bar.Vertical,bar));
            }
            app.Layout();
            Check(app.Docks.Count()==8 && app.Docks.Select(x=>x.Body).Distinct().Count()==8,"separate bar positions");
            Check(app.Docks.All(d=>app.Work.Contains(d.Body)),"bar fit");
            var v=app.ExtraDocks[0]; var h=app.ExtraDocks[1];
            app.Pin(p.Library[0],v,0);
            app.Pin(p.Library[1],h,0);
            Check(v.Items.Count==1 && h.Items.Count==1 && !p.Library.Contains(h.Items[0]),"pin to custom columns");
            var item=v.Items[0];
            Check(v.LayoutMap.Captions.Contains(item),"vertical captions");
            var before=Board.Center(v.LayoutMap.Tiles[item]);
            v.LayoutMap.Nudge(item,new Vector(1,-1));
            v.Build(0);
            var after=Board.Center(v.LayoutMap.Tiles[item]);
            Check((after-before-new Vector(1,-1)).Length<.001,"arrow keys move both axes");
            item.IconSize=15; v.Build(0);
            Check(v.LayoutMap.ShowName(item) && v.LayoutMap.Tiles[item].Width>=42,"readable tiny caption");
            item.HideName=true; v.Build(0);
            Check(!v.LayoutMap.ShowName(item),"per icon toggle");
            item.HideName=false;
            for(int i=0;i<4;i++) h.Items.Add(new Entry("测试图标"+i,Path.Combine(folder,"item"+i),true));
            h.Items[2].IconSize=14; h.Items[3].IconSize=58; h.Build(0);
            Render((Border)h.Content,h.Width,h.Height,"horizontal");
            v.Items.Add(new Entry("测试文件夹",Path.Combine(folder,"dir"),true)); v.Build(0);
            Render((Border)v.Content,v.Width,v.Height,"vertical");
            var picker=new Shelf(app,0,false,h);
            picker.Place();
            Render((Border)picker.Content,picker.Width,picker.Height,"targets");
            picker.Close();
            v.Frame.HideNames=true;
            v.Extra.Name="工作";
            app.Files.Save(p);
            var restored=app.Files.Read();
            Check(restored.Extras.Count==6 && restored.Extras[0].Name=="工作" && restored.Extras[0].Frame.HideNames &&
                restored.Extras[0].Items[0].X==item.X && restored.Library.Count==3,"multi-bar restart");
            p.Move(item,h.Items,0);
            Check(!v.Items.Contains(item) && h.Items[0]==item && item.X<0,"cross-bar transfer");
            p.RemoveBar(h.Extra);
            Check(p.Library.Count==7 && File.Exists(doc),"removed bar retains library items");
            foreach(var extra in app.ExtraDocks) extra.Close();
            app.ExtraDocks.Clear(); app.Prefs=previous;
            app.Layout();
            Console.WriteLine("Library import, six extra docks, name visibility, nudge, move, removal and persistence passed");
        }

        static IEnumerable<T> Controls<T>(DependencyObject root) where T:DependencyObject
        {
            if(root is T) yield return (T)root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var item in Controls<T>(VisualTreeHelper.GetChild(root,i))) yield return item;
        }
        static void Click(Button b)
        {
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void TestFolderEditor(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var entry=new Entry("开发项目",@"D:\Work\开发项目",true);
            p.Bottom.Add(entry); p.Collect(entry);
            p.NewBar(true);
            app.Layout();
            Check(p.Appearance(@"D:\dsh").Symbol=="books" && p.Appearance(@"D:\大学文件").Symbol=="college","preserve old defaults");
            var editor=new Shelf(app,4,false);
            editor.FolderEditor(entry); editor.Place();
            var outer=(Border)editor.Content;
            Render(outer,editor.Width,editor.Height,"folder_editor");
            var root=(DockPanel)outer.Child;
            var actions=(Grid)root.Children[1];
            var save=(Button)((StackPanel)actions.Children[1]).Children[1];
            var input=Controls<TextBox>(outer).Single();
            var buttons=Controls<Button>(outer).ToList();
            var red=buttons.Single(b=>b.ToolTip as string=="珊瑚");
            var code=buttons.Single(b=>b.ToolTip as string=="代码");
            Click(red); Click(code);
            Render(outer,editor.Width,editor.Height,"folder_code");
            input.Text="123456";
            Check(!save.IsEnabled,"character limit");
            input.Text="项目";
            Check(save.IsEnabled && p.FolderIcons.Count==0,"preview is temporary");
            Render(outer,editor.Width,editor.Height,"folder_text");
            Click(save);
            var loaded=app.Files.Read();
            var look=loaded.Appearance(@"d:\WORK\开发项目\");
            Check(look.Color=="#FF8F78" && look.Symbol=="code" && look.Text=="项目","custom appearance persistence");
            Check(loaded.Appearance(@"D:\Other\开发项目").Symbol=="none","same name different path");
            loaded.Move(loaded.Library[0],loaded.Extras[0].Items,0);
            Check(loaded.Appearance(loaded.Extras[0].Items[0].Target).Text=="项目","appearance follows pin");
            var cancel=new Shelf(app,4,false);
            cancel.FolderEditor(entry); cancel.Place();
            Render((Border)cancel.Content,cancel.Width,cancel.Height,"folder_reopen");
            var options=Controls<Button>((Border)cancel.Content);
            Click(options.Single(b=>b.ToolTip as string=="书籍"));
            Check(Controls<TextBox>((Border)cancel.Content).Single().Text=="","preset replaces text");
            cancel.Close();
            Check(p.Appearance(entry.Target).Text=="项目","cancel keeps style");
            var reset=new Shelf(app,4,false);
            reset.FolderEditor(entry); reset.Place();
            var grid=(Grid)((DockPanel)((Border)reset.Content).Child).Children[1];
            Click((Button)grid.Children[0]);
            Click((Button)((StackPanel)grid.Children[1]).Children[1]);
            Check(app.Files.Read().FolderIcons.Count==0 && p.Appearance(entry.Target).Symbol=="none","reset folder");
            look.Color="#A1FFFF"; look.Text="C++";
            p.SetAppearance(look); app.Files.Save(p);
            Check(app.Files.Read().Appearance(entry.Target).Tone.Light=="#A1FFFF" && look.Tone.Ink!="#FFFFFF","custom color");
            var icons=new StackPanel {Orientation=Orientation.Horizontal,Background=Brushes.White};
            foreach(string test in new[]{"临时文件","dsh","dsh-save","大学文件","codex","开发项目"})
            {
                var icon=UI.Icon(new Entry(test,@"D:\Work\"+test,true),34,app);
                icon.Margin=new Thickness(5); icons.Children.Add(icon);
            }
            Render(icons,264,44,"icons");
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Folder colors, symbols, characters, path matching, pinning, cancel, reset and persistence passed");
        }
        static void TestAutoArrange(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences { Size=2, Right=true };
            app.Work=new Rect(0,0,1366,720);
            foreach (bool side in new[]{true,false})
            {
                var extra=p.NewBar(side);
                extra.Frame=new BarFrame { X=.35, Y=.4, Width=side?142:216, Height=side?228:146 };
                app.ExtraDocks.Add(new Dock(app,side,extra));
            }
            foreach (var d in app.Docks)
                for (int i=0;i<4;i++)
                    d.Items.Add(new Entry("item"+i,d.Label+i,true) {
                        IconSize=i==3 && d.Extra==null ? 100 : 20, HideName=i==0 });
            app.RenderBars();
            foreach (var d in app.Docks)
            {
                var map=d.LayoutMap;
                for (int i=0;i<4;i++) map.SaveTile(d.Items[i],Board.Center(map.Slots[i]));
                var first=Board.Center(map.Slots[0]);
                d.Items[0].ExactX=first.X+1;
                d.Items[0].ExactY=first.Y+1;
                d.Items.Reverse();
            }
            app.RenderBars();
            var bounds=app.Docks.Select(d=>d.Body).ToArray();
            foreach (var target in app.Docks)
            {
                var others=app.Docks.Where(d=>d!=target).ToArray();
                var layouts=others.Select(d=>d.LayoutMap).ToArray();
                var pins=others.SelectMany(d=>d.Items).ToArray();
                var positions=pins.Select(e=>new { e.X,e.Y,e.ExactX,e.ExactY,e.IconSize,e.Layer }).ToArray();
                target.AutoArrange();
                Check(others.Select(d=>d.LayoutMap).SequenceEqual(layouts),"only rebuild selected bar");
                Check(others.SelectMany(d=>d.Items).SequenceEqual(pins) &&
                    pins.Select(e=>new { e.X,e.Y,e.ExactX,e.ExactY,e.IconSize,e.Layer }).SequenceEqual(positions),
                    "other bar order, positions and sizes unchanged");
                var order=new[]{"item0","item1","item2","item3"};
                Check(target.Items.Select(e=>e.Name).SequenceEqual(order),"visual order "+target.Label);
                Check(target.Items.All(e=>e.X==-1 && e.Y==-1 && e.ExactX==-1 && e.ExactY==-1 &&
                    e.IconSize==0 && e.Layer==0) && target.Items[0].HideName,"clear only layout overrides");
                Check(p.Size==2 && (target.Extra!=null || target.LayoutMap.Icons.Values.All(s=>s==39)),
                    "current default size");
                target.AutoArrange();
                app.RenderBars();
                Check(app.Docks.Select(d=>d.Body).SequenceEqual(bounds),"preserve all frames");
                var q=app.Files.Read();
                var side=new Board(q,true,app.Work,0);
                var bottom=new Board(q,false,app.Work,side.Body.Width);
                Check(side.Body==bounds[0] && bottom.Body==bounds[1],"no drift on restart");
                var restored=q.Bars().ElementAt(app.Docks.ToList().IndexOf(target));
                Check(restored.Select(e=>e.Name).SequenceEqual(order) &&
                    restored.All(e=>e.IconSize==0 && !e.Precise && e.X==-1),"repeat and persist arrangement");
            }
            p.ResetSizes();
            Check(p.SideFrame.MinThickness==0 && p.BottomFrame.MinThickness==0,"clear reserved space on global reset");
            foreach(var extra in app.ExtraDocks) extra.Close();
            app.ExtraDocks.Clear();
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Per-dock auto arrange, wrapping, overrides, other bars and restart passed");
        }
        static Button FindTile(Dock dock,Entry item)
        {
            var canvas=(Canvas)((Border)dock.Content).Child;
            return canvas.Children.OfType<Button>().Single(b=>b.Tag==item);
        }
        static void PickSwapTarget(Dock dock,Entry item)
        {
            var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left)
            {
                RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent,
                Source=item==null ? dock.Content : FindTile(dock,item)
            };
            dock.RaiseEvent(click);
            Check(click.Handled,"swap consumes target click");
        }
        static void TestSwap(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var a=new Entry("A","a",true) { IconSize=32, X=.25, Y=.5, Layer=7 };
            var b=new Entry("B","b",true) { IconSize=26, ExactX=200.5, ExactY=32.25, Layer=3 };
            var c=new Entry("C","c",true);
            var d=new Entry("D","d",true);
            var e=new Entry("E","e",true) { HideName=true, IconSize=22, ExactX=35, ExactY=112 };
            p.Bottom.AddRange(new[]{a,c,b});
            p.BottomFrame.Width=380; p.BottomFrame.Height=90;
            p.Side.Add(d);
            var bar=p.NewBar(true);
            bar.Frame.Width=90; bar.Frame.Height=280;
            bar.Items.Add(e);
            var extra=new Dock(app,true,bar);
            app.ExtraDocks.Add(extra);
            app.Layout();
            var bottom=app.Bottom;
            var map=bottom.LayoutMap;
            var posA=map.ImageCenter(a);
            var posB=map.ImageCenter(b);
            var posC=map.ImageCenter(c);
            var posE=extra.LayoutMap.ImageCenter(e);
            app.BeginSwap(a);
            Render((Border)bottom.Content,bottom.Width,bottom.Height,"swap_selection");
            Check(FindTile(bottom,a).ToolTip.ToString()=="A" &&
                FindTile(extra,e).ToolTip.ToString()=="E","only names on hover during swap");
            PickSwapTarget(bottom,b);
            Check(app.SwapSource==null && !app.DragActive && p.Bottom.SequenceEqual(new[]{b,c,a}),"same-bar slot exchange");
            Check(bottom.LayoutMap.ImageCenter(a)==posB && bottom.LayoutMap.ImageCenter(b)==posA &&
                bottom.LayoutMap.ImageCenter(c)==posC && a.Layer==3 && b.Layer==7 && b.X==.25 &&
                a.IconSize==26 && b.IconSize==32 && bottom.LayoutMap.Icons[a]==26 && bottom.LayoutMap.Icons[b]==32,
                "swap sizes with exact and proportional coordinates");
            app.BeginSwap(a);
            PickSwapTarget(extra,e);
            Check(p.Bottom[2]==e && bar.Items.Single()==a && p.Side.Single()==d &&
                extra.LayoutMap.ImageCenter(a)==posE && bottom.LayoutMap.ImageCenter(e)==posB &&
                e.HideName && !a.HideName && e.IconSize==26 && a.IconSize==22 &&
                extra.LayoutMap.Icons[a]==22 && bottom.LayoutMap.Icons[e]==26,"cross-dock size stays with slot");
            app.BeginSwap(c);
            PickSwapTarget(app.Side,d);
            Check(bottom.LayoutMap.ImageCenter(d)==posC && p.Side.Single()==c && !d.Precise && d.X<0,
                "default slots still responsive");
            var read=app.Files.Read();
            Check(read.Pins().Select(x=>x.Name).SequenceEqual(new[]{"C","B","D","E","A"}) &&
                read.Extras[0].Items[0].ExactY==112 && read.Bottom[2].ExactX==200.5 && read.Bottom[2].HideName &&
                read.Extras[0].Items[0].IconSize==22 && read.Bottom[2].IconSize==26 && read.Bottom[0].IconSize==32,
                "swap saved");
            app.BeginSwap(b); PickSwapTarget(app.Side,c);
            Check(c.IconSize==32 && b.IconSize==0 && app.Side.LayoutMap.Icons[b]==33 &&
                bottom.LayoutMap.Icons[c]==32,"swap with a default-size slot");
            app.BeginSwap(c); PickSwapTarget(app.Side,b);
            app.BeginSwap(e); PickSwapTarget(bottom,e);
            Check(app.SwapSource==null && p.Bottom[2]==e,"repeat source cancels");
            app.BeginSwap(e); PickSwapTarget(app.Side,null);
            Check(app.SwapSource==null && p.Bottom[2]==e,"background cancels");
            app.BeginSwap(e);
            var esc=new KeyEventArgs(Keyboard.PrimaryDevice,System.Windows.Interop.HwndSource.FromHwnd(bottom.Handle),
                Environment.TickCount,Key.Escape) { RoutedEvent=Keyboard.PreviewKeyDownEvent };
            bottom.RaiseEvent(esc);
            Check(esc.Handled && app.SwapSource==null && FindTile(bottom,e).ToolTip.ToString()=="E",
                "escape resets mode");
            Check(!p.Swap(a,new Entry("missing","missing")) && bar.Items.Single()==a &&
                p.Bottom.SequenceEqual(new[]{b,d,e}),"missing target ignored");
            app.ExtraDocks.Remove(extra); extra.Close();
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Same and cross-bar swap, second click, sizes, layers, exact positions, persistence and cancellation passed");
        }
        static Button TextButton(DependencyObject root,string label)
        {
            return Controls<Button>(root).Single(b=>b.Content is TextBlock && ((TextBlock)b.Content).Text==label);
        }
        static void TestBarStyle(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            p.SideFrame.BackgroundColor="#CCF3E7"; p.SideFrame.Transparency=14;
            p.BottomFrame.Width=370; p.BottomFrame.Height=86;
            foreach (var name in new[]{"临时文件","大学文件","codex","资料"})
                p.Bottom.Add(new Entry(name,@"D:\Sample\"+name,true));
            var bar=p.NewBar(true);
            bar.Frame.BackgroundColor="#173398"; bar.Frame.Transparency=23;
            var extra=new Dock(app,true,bar);
            app.ExtraDocks.Add(extra);
            app.Layout();
            var dock=app.Bottom;
            var card=(Border)dock.Content;
            var layout=dock.LayoutMap;
            var sideBackground=((Border)app.Side.Content).Background;
            var extraBackground=((Border)extra.Content).Background;
            Func<Shelf> editor=delegate {
                var win=new Shelf(app,5,false,dock);
                win.BarEditor(); win.Place();
                Render((Border)win.Content,win.Width,win.Height,"bar_editor");
                return win;
            };
            var panel=editor();
            var root=(Border)panel.Content;
            Check(Controls<ScrollViewer>(root).First().ScrollableHeight<1,"editor fits without scrolling");
            Click(Controls<Button>(root).Single(b=>b.ToolTip as string=="深蓝"));
            var slider=Controls<Slider>(root).Single();
            slider.Value=27;
            Render(root,panel.Width,panel.Height,"bar_editor_blue");
            Render(card,dock.Width,dock.Height,"bar_blue");
            Check(((SolidColorBrush)card.Background).Color==UI.B("#1B519A").Color &&
                Math.Abs(card.Background.Opacity-.73)<.001 && card.Opacity==1 &&
                Controls<TextBlock>(card).Single(t=>t.Text=="资料").Foreground.ToString()=="#FFFFFFFF",
                "dark background has light text and independent opacity");
            Check(p.BottomFrame.BackgroundColor==null && p.BottomFrame.Transparency==BarFrame.DefaultTransparency &&
                dock.LayoutMap==layout && ((Border)app.Side.Content).Background==sideBackground &&
                ((Border)extra.Content).Background==extraBackground,"live preview does not mutate preferences, layout or neighbours");
            Click(TextButton(root,"取消"));
            Check(card.Background is LinearGradientBrush,"cancel reverts preview");
            panel=editor(); root=(Border)panel.Content;
            Click(Controls<Button>(root).Single(b=>b.ToolTip as string=="深蓝"));
            Click(TextButton(root,"全透明"));
            var image=Render(card,dock.Width,dock.Height,"bar_clear");
            var pixel=new byte[4];
            image.CopyPixels(new Int32Rect(12,40,1,1),pixel,4,0);
            Check(card.Background.Opacity==0 && pixel[3]==1 && FindTile(dock,p.Bottom[0]).Opacity==1,
                "transparent bar keeps a clickable canvas and opaque icons");
            Click(TextButton(root,"不透明"));
            Check(card.Background.Opacity==1,"opaque endpoint");
            Click(TextButton(root,"半透明")); Click(TextButton(root,"保存"));
            var read=app.Files.Read();
            Check(read.BottomFrame.BackgroundColor=="#1B519A" && read.BottomFrame.Transparency==50 &&
                read.SideFrame.BackgroundColor=="#CCF3E7" && read.SideFrame.Transparency==14 &&
                read.Extras[0].Frame.BackgroundColor=="#173398" && read.Extras[0].Frame.Transparency==23,
                "independent side, bottom and extra appearances persisted");
            dock.Build(app.Side.Body.Width);
            Check(card.Background is SolidColorBrush && card.Background.Opacity==.5,"appearance survives layout change");
            panel=editor(); root=(Border)panel.Content;
            Click(TextButton(root,"恢复默认"));
            Check(card.Background is LinearGradientBrush,"preview reset");
            panel.Close();
            Check(card.Background is SolidColorBrush && card.Background.Opacity==.5,"closing rolls back unsaved reset");
            panel=editor(); root=(Border)panel.Content;
            Click(TextButton(root,"恢复默认")); Click(TextButton(root,"保存"));
            read=app.Files.Read();
            Check(read.BottomFrame.BackgroundColor==null && read.BottomFrame.Transparency==BarFrame.DefaultTransparency &&
                read.BottomFrame.Width==370 && read.Extras[0].Frame.Transparency==23,"reset only the chosen bar appearance");
            Check(new BarStyle("not-a-color",144).Hex==null && new BarStyle("#ededed",144).Transparency==100,
                "invalid style fallback");
            app.ExtraDocks.Remove(extra); extra.Close();
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Bar palette, transparency endpoints, preview, cancel, reset, isolation and restart passed");
        }
        static void TestRecycleBin(TestHost app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var file=Path.Combine(app.Files.Root,"bin-preserve.txt");
            File.WriteAllText(file,"keep my document");
            var doc=Entry.FromFile(file);
            var folder=Entry.FromFile(app.Files.Root);
            var application=Entry.FromFile(typeof(Tests).Assembly.Location);
            p.Side.Add(doc);
            p.Bottom.Add(folder);
            var added=p.NewBar(false);
            added.Items.Add(application);
            var extra=new Dock(app,false,added);
            app.ExtraDocks.Add(extra);
            app.Layout();
            var side=app.Side;
            var card=(Border)side.Content;
            var button=((Canvas)card.Child).Children.OfType<Button>().Single(b=>
                (b.ToolTip as string ?? "").StartsWith("双击打开回收站"));
            var target=Board.Center(side.LayoutMap.RecycleTarget);
            var input=new DataObject(DataFormats.FileDrop,new[]{file});
            Check(side.DropEffect(target,input,DragDropEffects.All)==DragDropEffects.Move &&
                side.DropEffect(target,input,DragDropEffects.Copy)==DragDropEffects.None &&
                side.DropEffect(target,new DataObject(DataFormats.Text,"text"),DragDropEffects.All)==DragDropEffects.None,
                "bin only accepts movable shell files");
            Check(side.DropEffect(Board.Center(side.LayoutMap.Field),input,DragDropEffects.All)==DragDropEffects.Copy &&
                extra.DropEffect(target,input,DragDropEffects.All)==DragDropEffects.Copy,
                "ordinary drop still pins");
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left) {
                RoutedEvent=Control.MouseDoubleClickEvent });
            Check(app.LastLaunch!=null && app.LastLaunch.Same(Catalog.RecycleBin().Target),"open system recycle bin");
            side.HighlightRecycle(true,true);
            Render(card,side.Width,side.Height,"recycle_remove");
            Check(Controls<TextBlock>(card).Any(t=>t.Text=="移除"),"unpin feedback");
            side.HighlightRecycle(true);
            Check(Controls<TextBlock>(card).Any(t=>t.Text=="回收"),"file drop feedback");
            side.HighlightRecycle(false);
            Render(card,side.Width,side.Height,"recycle_idle");
            Check(!side.ReturnPinToLibrary(folder) && side.ReturnPinToLibrary(doc) &&
                app.Bottom.ReturnPinToLibrary(folder) && extra.ReturnPinToLibrary(application),"return from all bars");
            app.Changed();
            var q=app.Files.Read();
            Check(!q.Pins().Any() && q.Library.Count==3 && File.ReadAllText(file)=="keep my document" &&
                File.Exists(application.Target) && Directory.Exists(folder.Target) &&
                side.LayoutMap.RecycleTarget.Contains(target),"pin removal keeps targets, library and fixed bin");
            var guard=new RecycleBin.RecycleOnly();
            Check(guard.PreDeleteItem(0,IntPtr.Zero)<0 && guard.PreDeleteItem(0x80,IntPtr.Zero)==0,
                "veto non-recycling delete operations");
            try
            {
                RecycleBin.LocalPath(Path.GetPathRoot(file));
                throw new Exception("accepted drive root");
            }
            catch(IOException) { Check(File.Exists(file),"reject drive root"); }
            var profile=new Preferences();
            profile.SideFrame.X=0; profile.SideFrame.Y=.5204081632653067;
            for (int i=0;i<10;i++) profile.Side.Add(new Entry("pin"+i,"path"+i,true));
            var neighbour=profile.NewBar(false);
            neighbour.Frame=new BarFrame {Width=290.8,Height=74,X=.0027473,Y=.9112426};
            var screen=new Rect(0,0,2048,1104);
            var primary=new Board(profile,true,screen,0);
            var below=new Board(profile,false,screen,0,neighbour);
            Check(primary.Body.Height==734 && !primary.Body.IntersectsWith(below.Body) &&
                primary.Icons.Values.All(size=>size==33) && primary.Captions.Count==10,
                "keep side dimensions, labels, icon size and gap above horizontal bar");
            app.ExtraDocks.Remove(extra); extra.Close();
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Recycle button, file drop routing, safe pin removal, rejection and persistence passed");
        }
        static Point DropPoint(Dock dock,long cell)
        {
            var r=dock.LayoutMap.CellRect(cell);
            // Deliberately aim near one corner, not the centre.
            return new Point(dock.Body.X+1+r.Left+.81*r.Width,dock.Body.Y+1+r.Top+.17*r.Height);
        }
        static void TestGridMoves(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var grid=p.NewBar(false,3,3);
            var other=p.NewBar(false,2,2);
            var dock=new Dock(app,false,grid);
            var second=new Dock(app,false,other);
            app.ExtraDocks.Add(dock); app.ExtraDocks.Add(second);
            var items=Enumerable.Range(0,6).Select(i=>new Entry("图标"+(i+1),"cell-"+i,true)).ToArray();
            var a=items[0]; var b=items[1];
            a.IconSize=24; b.IconSize=37;
            grid.Items.AddRange(items);
            var extra=new Entry("另一栏","other-grid",true){ IconSize=28 };
            other.Items.Add(extra);
            app.Layout();
            var initial=dock.LayoutMap;
            var bounds=dock.Body;
            Check(initial.CellAt(initial.Field.BottomRight)==8 && initial.CellAt(new Point(0,0))==-1,
                "grid hit testing including last cell");
            dock.MoveInto(a,DropPoint(dock,7)); app.Changed();
            var map=dock.LayoutMap;
            Check(map.Occupant(0)==null && map.Occupant(7)==a && a.GridCell==7 &&
                map.ImageCenter(a)==Board.Center(map.CellRect(7))+new Vector(1,1),"snap image to centre and leave hole");
            Check(items.Skip(1).All(e=>map.Tiles[e]==initial.Tiles[e]),"moving to empty cell keeps neighbours stationary");
            dock.MoveInto(a,DropPoint(dock,1)); app.Changed();
            map=dock.LayoutMap;
            Check(map.Occupant(7)==b && map.Occupant(1)==a && a.IconSize==37 && b.IconSize==24 &&
                items.Skip(2).All(e=>map.Tiles[e]==initial.Tiles[e]),"occupied cell swaps only the pair, retaining slot sizes");
            dock.MoveInto(items[4],DropPoint(dock,8)); app.Changed();
            Check(dock.LayoutMap.Occupant(4)==null && dock.LayoutMap.Occupant(5)==items[5],"middle hole stays open");
            Render((Border)dock.Content,dock.Width,dock.Height,"sparse_grid");
            var restored=app.Files.Read();
            foreach(var work in new[]{app.Work,new Rect(-600,0,600,450)})
            {
                var board=new Board(restored,false,work,0,restored.Extras[0]);
                Check(board.Occupant(0)==null && board.Occupant(4)==null && board.Occupant(8).Name==items[4].Name &&
                    board.Occupant(1).Name==a.Name && board.Occupant(7).Name==b.Name,
                    "holes and swapped cells survive reload at different resolution");
            }
            dock.MoveInto(extra,DropPoint(dock,7)); app.Changed();
            Check(second.LayoutMap.Occupant(0)==b && dock.LayoutMap.Occupant(7)==extra &&
                extra.IconSize==24 && b.IconSize==28,"cross-grid swap");
            second.MoveInto(items[2],DropPoint(second,3)); app.Changed();
            Check(dock.LayoutMap.Occupant(2)==null && second.LayoutMap.Occupant(3)==items[2] &&
                dock.LayoutMap.Occupant(8)==items[4] && dock.Body==bounds,"cross-grid move leaves original cell vacant");
            app.Remove(a);
            Check(dock.LayoutMap.Occupant(1)==null && dock.LayoutMap.Occupant(8)==items[4],"removal keeps independent cells");
            var added=new Entry("新入口","add-in-gap",true);
            app.AddEntries(new[]{added},dock,4);
            Check(dock.LayoutMap.Occupant(4)==added && dock.LayoutMap.Occupant(0)==null,"external pin targets specified gap");
            dock.ChangeForm(false,4,4);
            Check(dock.LayoutMap.Occupant(10)==items[4] && dock.LayoutMap.Occupant(5)==added &&
                dock.LayoutMap.Occupant(0)==null,"expanding grid preserves row and column");
            dock.AutoArrange();
            Check(Enumerable.Range(0,grid.Items.Count).All(i=>dock.LayoutMap.Occupant(i)!=null) &&
                dock.Items.All(e=>e.IconSize==0),"explicit auto-arrange compacts gaps");
            for(int i=0;i<3;i++) app.Pin(new Entry("新图标","over"+i,true),second,Int32.MaxValue);
            var last=second.LayoutMap.Occupant(4);
            var held=second.Body;
            app.Remove(last);
            Check(second.Body==held && second.LayoutMap.GridRows==3,"removing from overflow row keeps other rows steady");
            second.ResetBarSize();
            Check(second.LayoutMap.GridRows==2,"reset clears reserved empty row");
            foreach(var d in app.ExtraDocks) d.Close();
            app.ExtraDocks.Clear(); app.Prefs=saved; app.Layout();
            Console.WriteLine("Grid centre snap, occupied swaps, gaps, cross-grid moves, resize, restart and explicit compaction passed");
        }
        static void TestLayoutTools(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var grid=p.NewBar(false,2,3);
            var gridDock=new Dock(app,false,grid);
            app.ExtraDocks.Add(gridDock);
            for(int i=0;i<6;i++) grid.Items.Add(new Entry("图标"+i,"grid"+i,true));
            var doc=new Entry("文档",@"D:\Tests\完整的文档名称.txt");
            p.Bottom.Add(doc);
            p.Bottom.Add(new Entry("第二个","second",true){IconSize=41,ExactX=170,ExactY=36});
            p.BottomFrame.Width=423; p.BottomFrame.Height=114;
            p.Side.Add(new Entry("侧栏","rail",true){IconSize=86});
            app.Layout();
            var bottom=app.Bottom;
            var map=gridDock.LayoutMap;
            Check(map.GridRows==2 && map.GridColumns==3 && map.Slots[0].Left==map.Slots[3].Left &&
                map.Slots[2].Top==map.Slots[0].Top && map.Slots[5].Top>map.Slots[2].Top,"2 by 3 grid");
            Render((Border)gridDock.Content,gridDock.Width,gridDock.Height,"grid_dock");
            var button=FindTile(bottom,doc);
            Check(button.ToolTip.ToString()=="完整的文档名称.txt" &&
                bottom.IconGesture(doc,false,false)==Dock.Gesture.Icon && bottom.IconGesture(doc,true,false)==Dock.Gesture.Icon,
                "plain filename and immediate drag without resize");
            var handle=(Border)((Grid)button.Content).Children.Cast<UIElement>().Last();
            Check(handle.Visibility==Visibility.Hidden,"no handle before selection");
            bottom.SelectItem(doc);
            Check(handle.Visibility==Visibility.Visible && bottom.IconGesture(doc,false,false)==Dock.Gesture.Icon &&
                bottom.IconGesture(doc,true,false)==Dock.Gesture.IconSize,"selected drag and resize");
            var icon=(FrameworkElement)((StackPanel)((Grid)button.Content).Children[0]).Children[0];
            var scale=icon.RenderTransform as ScaleTransform;
            Check(scale!=null && scale.HasAnimatedProperties,"selection starts squash and spring on icon only");
            var old=bottom.LayoutMap.ImageCenter(doc);
            for(int i=0;i<4;i++)
                bottom.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,System.Windows.Interop.HwndSource.FromHwnd(bottom.Handle),
                    Environment.TickCount,Key.Right) { RoutedEvent=Keyboard.PreviewKeyDownEvent });
            Check(FindTile(bottom,doc)==button && Math.Abs(bottom.LayoutMap.ImageCenter(doc).X-old.X-4)<.001,
                "same hovered control across repeated arrow keys");
            double size=bottom.LayoutMap.Icons[doc];
            bottom.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,120) {
                RoutedEvent=Mouse.PreviewMouseWheelEvent,Source=button });
            Check(doc.IconSize==size+4,"wheel resizes selected item");
            var before=bottom.Body; var untouched=bottom.LayoutMap;
            app.Side.ResetBarSize();
            Check(untouched==bottom.LayoutMap && before==bottom.Body && p.Side[0].IconSize==0 && doc.IconSize==size+4,
                "side reset isolated");
            app.RenderBars();
            Check(before==bottom.Body,"preserve bottom clearance after side reset");
            var other=gridDock.LayoutMap;
            bottom.ResetBarSize();
            Check(p.BottomFrame.Width==0 && p.BottomFrame.Height==0 && bottom.Body.Width<423 &&
                p.Bottom.All(e=>e.IconSize==0 && e.X<0 && !e.Precise && e.Layer==0) &&
                gridDock.LayoutMap==other && p.Size==1,"single action restores bar, icon sizes and order");
            var pos=Board.Center(gridDock.Body);
            var displaced=gridDock.LayoutMap.Occupant(gridDock.LayoutMap.CellAt(
                new Point(pos.X-gridDock.Body.Left-1,pos.Y-gridDock.Body.Top-1)));
            gridDock.MoveInto(doc,pos); app.Changed();
            Check(!p.Bottom.Contains(doc) && grid.Items.Contains(doc) && p.Bottom.Contains(displaced) &&
                gridDock.LayoutMap.GridRows==2 && gridDock.LayoutMap.Tiles.Count==6,"cross-dock drag swaps at occupied cell");
            app.Pin(new Entry("more","grid-overflow",true),gridDock,Int32.MaxValue);
            Check(gridDock.LayoutMap.GridRows==3 && grid.Rows==2 && gridDock.LayoutMap.Tiles.Count==7,
                "adding to full grid creates overflow row");
            var make=new Shelf(app,7,false,bottom);
            make.BarForm(true); make.Place();
            Render((Border)make.Content,make.Width,make.Height,"new_grid");
            make.Close();
            var edit=new Shelf(app,7,false,gridDock);
            edit.BarForm(false); edit.Place();
            var panel=(Border)edit.Content;
            Render(panel,edit.Width,edit.Height,"change_grid");
            var counts=Controls<TextBox>(panel).ToArray();
            counts[0].Text="0";
            Check(!TextButton(panel,"保存形式").IsEnabled,"reject nonpositive row count");
            counts[0].Text="3"; counts[1].Text="4";
            Click(TextButton(panel,"保存形式"));
            Check(grid.Rows==3 && grid.Columns==4,"configure row and column counts");
            gridDock.ChangeForm(true,0,0);
            Check(gridDock.Vertical && !grid.IsGrid && grid.Items.Count==7 &&
                ((Canvas)((Border)gridDock.Content).Child).Children.OfType<Button>().Count()==8,"vertical without gear");
            gridDock.ChangeForm(false,0,0);
            Check(!gridDock.Vertical && !grid.IsGrid && gridDock.LayoutMap.GridRows==0,"convert to horizontal");
            bottom.ChangeForm(true,0,0); app.Side.ChangeForm(false,4,5);
            Check(!bottom.Vertical && app.Side.Vertical,"fixed main forms");
            gridDock.ChangeForm(false,3,4);
            var coords=new Shelf(app,6,false,gridDock);
            coords.BarPosition(); coords.Place(); panel=(Border)coords.Content;
            Render(panel,coords.Width,coords.Height,"bar_position");
            Click(TextButton(panel,"右下角"));
            var fields=Controls<TextBox>(panel).ToArray();
            fields[0].Text="24.5"; fields[1].Text="30";
            Click(TextButton(panel,"保存位置"));
            var read=app.Files.Read();
            var restored=read.Extras.Single();
            Check(restored.Frame.Corner==4 && restored.Rows==3 && restored.Columns==4 && restored.Items.Count==7,
                "grid and anchors persisted");
            foreach(int corner in new[]{1,2,3,4})
            {
                restored.Frame.Corner=corner;
                foreach(var area in new[]{new Rect(-800,20,800,600),new Rect(0,0,1920,1080)})
                {
                    var replay=new Board(read,false,area,0,restored);
                    Check(Board.Offsets(area,replay.Body,corner)==new Point(24.5,30),"fixed margins across resolutions");
                }
            }
            restored.Frame.OffsetX=4000;
            var small=new Rect(0,0,420,280);
            Check(small.Contains(new Board(read,false,small,0,restored).Body) && restored.Frame.OffsetX==4000,
                "remote clamp keeps anchor");
            app.ExtraDocks.Remove(gridDock); gridDock.Close();
            app.Prefs=saved; app.Layout();
            Console.WriteLine("Selection, wheel, stable arrows, isolated reset, cross-bar move, editable grid, form and desktop anchors passed");
        }

        [System.Runtime.InteropServices.ComImport,System.Runtime.InteropServices.Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),
            System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IDragItem
        {
            void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out System.Runtime.InteropServices.ComTypes.IDataObject data);
        }
        [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string text,IntPtr ctx,ref Guid iid,out IDragItem item);
        static void TestStartItems(Host app)
        {
            var calculator=@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
            var id=typeof(IDragItem).GUID;
            IDragItem item;
            if(SHCreateItemFromParsingName(calculator,IntPtr.Zero,ref id,out item)==0)
            {
                var handler=new Guid("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4");
                var iid=typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
                System.Runtime.InteropServices.ComTypes.IDataObject raw;
                item.BindToHandler(IntPtr.Zero,ref handler,ref iid,out raw);
                var data=new DataObject(raw);
                var entries=StartItems.Read(data,app.Files);
                Console.WriteLine("Shell drag: "+String.Join(", ",data.GetFormats(false))+"; entries: "+
                    String.Join(", ",entries.Select(e=>e.Target)));
                Check(entries.Count==1 && entries[0].Same(calculator) && entries[0].IsSystem &&
                    ShellIcons.Read(entries[0].Target,true)!=null,"real Windows packaged app drag and icon");
                var target=app.Bottom;
                Check(target.DropEffect(Board.Center(target.LayoutMap.Field),data,DragDropEffects.Link)==DragDropEffects.Link,
                    "link-only Start menu drag");
                var saved=app.Prefs;
                app.Prefs=new Preferences(); app.Layout();
                app.AddEntries(entries,target,0);
                Check(app.Files.Read().Bottom.Single().Same(calculator),"Start menu pin persistence");
                app.Prefs=saved; app.Layout();
            }
            var lnk=Catalog.Defaults().Side.First(e=>e.Target.EndsWith(".lnk"));
            var link=new DataObject(DataFormats.FileDrop,new[]{lnk.Target});
            Check(app.Side.DropEffect(Board.Center(app.Side.LayoutMap.Field),link,DragDropEffects.Link)==DragDropEffects.Link &&
                app.Side.DropEffect(Board.Center(app.Side.LayoutMap.RecycleTarget),link,DragDropEffects.Link)==DragDropEffects.None,
                "link-only desktop shortcut drop does not recycle");
        }

        static void TestRemoteDesktop(Host app)
        {
            var saved=app.Prefs;
            var p=app.Prefs=new Preferences();
            var original=app.Work=new Rect(0,0,2048,1104);
            p.RememberLayoutSize(original.Width,original.Height);
            p.SideFrame.X=0; p.SideFrame.Y=.67;
            p.BottomFrame.X=.01; p.BottomFrame.Y=1;
            for(int i=0;i<10;i++) p.Side.Add(new Entry("Side"+i,"side-"+i,true));
            for(int i=0;i<16;i++) p.Bottom.Add(new Entry("Bottom"+i,"bottom-"+i,true));
            for(int n=0;n<10;n++)
            {
                bool vertical=n==1 || n==2;
                var extra=p.NewBar(vertical,n==3?3:0,n==3?3:0);
                int count=n==0?5:n==3?6:3;
                for(int i=0;i<count;i++) extra.Items.Add(new Entry("Item"+i,"remote-"+n+"-"+i,true));
                if(n==0) { extra.Frame.X=.834; extra.Frame.Y=1; }
                else if(n==1 || n==2) { extra.Frame.X=n==1?.04:.08; extra.Frame.Y=.58; }
                else if(n==3)
                {
                    extra.Frame.Corner=3; extra.Frame.OffsetX=240; extra.Frame.OffsetY=360;
                    extra.Items[2].SnapTo(8);
                }
                else
                {
                    extra.Frame.Corner=1;
                    extra.Frame.OffsetX=85+310*((n-4)%3);
                    extra.Frame.OffsetY=790+85*((n-4)/3);
                }
                app.ExtraDocks.Add(new Dock(app,vertical,extra));
            }
            var item=p.Bottom[0];
            item.ExactX=41.5; item.ExactY=27; item.IconSize=25;
            app.RenderBars();
            var docks=app.Docks.ToList();
            var bodies=docks.Select(d=>d.Body).ToArray();
            var grid=app.ExtraDocks[3];
            var cells=grid.LayoutMap.Slots.ToArray();
            var initialSide=app.Side.LayoutMap.Tiles.Values.ToArray();
            var initialBottom=app.Bottom.LayoutMap.Tiles.Values.ToArray();
            app.Save();
            string path=Path.Combine(app.Files.Root,"settings.xml");
            string before=File.ReadAllText(path);
            int countScreens=0;
            foreach(var screen in new[]{new Rect(0,0,1536,816),new Rect(0,0,1280,672),
                new Rect(0,0,1024,720),new Rect(-800,42,800,558),new Rect(0,0,1920,500),
                new Rect(0,0,768,1024),new Rect(0,0,3840,2112),original})
            {
                app.Work=screen;
                p.RememberLayoutSize(screen.Width,screen.Height);
                app.RenderBars();
                var view=app.View;
                Check(view.Layout==original && view.Scale<=1 && view.Scale>0,"unchanged reference desktop");
                Check(docks.Select(d=>d.Body).SequenceEqual(bodies) && grid.LayoutMap.Slots.SequenceEqual(cells) &&
                    app.Bottom.LayoutMap.Tiles.Values.SequenceEqual(initialBottom) &&
                    app.Side.LayoutMap.Tiles.Values.SequenceEqual(initialSide),"no reflow on reconnect");
                Check(app.Bottom.LayoutMap.ImageCenter(item)==new Point(41.5,27),"precision coordinates stable");
                for(int i=0;i<docks.Count;i++)
                {
                    var d=docks[i]; var visible=d.ScreenBody;
                    Check(screen.Contains(visible),"visible after resize "+screen+" "+d.Label);
                    Check(!docks.Take(i).Any(b=>b.ScreenBody.IntersectsWith(visible)),"no remote overlap "+d.Label);
                    // Native window placement rounds to physical pixel boundaries.
                    double pixel=1/app.Dpi+.001;
                    Check(Math.Abs(d.Left+6-visible.Left)<pixel && Math.Abs(d.Top+6-visible.Top)<pixel &&
                        Math.Abs(d.Width-12-visible.Width)<pixel && Math.Abs(d.Height-12-visible.Height)<pixel,
                        "window tracks scaled bounds "+d.Label+" expected "+visible+" actual "+
                            new Rect(d.Left+6,d.Top+6,d.Width-12,d.Height-12));
                    var root=(Border)d.Content;
                    Check(root.LayoutTransform.Value.M11==view.Scale && root.LayoutTransform.Value.M22==view.Scale,
                        "window scales uniformly");
                    var relative=view.ToLayout(visible.TopLeft);
                    Check((relative-bodies[i].TopLeft).Length<.001,"mouse coordinate mapping");
                    if(screen==original) Check(d.Body==visible,"native size restored");
                }
                Check((app.Bottom.ScreenBody.TopLeft-app.Side.ScreenBody.TopLeft-
                    (app.Bottom.Body.TopLeft-app.Side.Body.TopLeft)*view.Scale).Length<.001,"relative spacing");
                if(countScreens++==0)
                {
                    Render((Border)grid.Content,grid.Width,grid.Height,"remote_grid");
                    Render((Border)app.Side.Content,app.Side.Width,app.Side.Height,"remote_side");
                    var canvas=(Canvas)((Border)grid.Content).Child;
                    Check(Math.Abs(canvas.ActualWidth-(grid.Body.Width-2))<2,"grid arranged at design width");
                    var button=FindTile(grid,grid.Items[2]);
                    var card=(Border)grid.Content;
                    var onCard=button.TransformToAncestor(card).Transform(new Point(button.ActualWidth/2,button.ActualHeight/2));
                    var onScreen=VisualTreeHelper.GetTransform(card).Transform(onCard)+VisualTreeHelper.GetOffset(card);
                    var layout=view.ToLayout(new Point(grid.Left+onScreen.X,grid.Top+onScreen.Y));
                    var point=new Point(layout.X-grid.Body.X-1,layout.Y-grid.Body.Y-1);
                    Check(grid.LayoutMap.CellAt(point)==8 && (point-Board.Center(cells[2])).Length<2,"scaled WPF grid hit test");
                    app.Side.Collapse(true);
                    Check(screen.Contains(new Rect(app.Side.Left,app.Side.Top,app.Side.Width,app.Side.Height)),"visible grip");
                    app.Side.Collapse(false);
                    var shelf=new Shelf(app,6,false,grid);
                    shelf.BarPosition(); shelf.Place();
                    Check(screen.Contains(new Rect(shelf.Left,shelf.Top,shelf.Width,shelf.Height)) && shelf.Width==408,
                        "unscaled editor in physical work area");
                    shelf.Close();
                }
            }
            app.Save();
            Check(before==File.ReadAllText(path),"reconnections do not alter saved layout");
            var reload=app.Files.Read();
            var remote=new DesktopView(reload,new Rect(0,0,1536,816));
            Check(remote.Layout==original && Math.Abs(remote.Scale-816.0/1104)<.00001 && reload.Extras[3].Items[2].GridCell==8,
                "relaunch from smaller work area");
            reload.Right=true;
            var right=new DesktopView(reload,new Rect(100,50,1600,700));
            Check(Math.Abs(right.ToScreen(original).Right-1700)<.001,"right anchored layout");
            foreach(var d in app.ExtraDocks) d.Close();
            app.ExtraDocks.Clear(); app.Prefs=saved; app.Layout();
            Console.WriteLine("12 docks on 8 work areas, WPF scaling, drag targets, editor bounds, restart and return passed");
        }
        static bool Above(IntPtr higher,IntPtr lower)
        {
            var current=higher;
            for(int i=0;i<4096;i++)
            {
                current=Native.GetWindow(current,2);
                if(current==lower) return true;
                if(current==IntPtr.Zero || current==higher) break;
            }
            return false;
        }

        static void DesktopLayer(Host app)
        {
            var regular=new Window { Width=140,Height=120,Left=-30000,Top=-30000,
                ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None };
            var extra=app.Prefs.NewBar(false);
            var third=new Dock(app,false,extra);
            app.ExtraDocks.Add(third);
            app.Layout();
            try
            {
                regular.Show();
                var normal=new System.Windows.Interop.WindowInteropHelper(regular).Handle;
                foreach(var d in app.Docks)
                {
                    d.Left=-30000; d.Top=-30000;
                    d.Show();
                    Check(!d.Topmost && !d.ShowActivated && Above(normal,d.Handle),"initial desktop layer "+d.Label);
                    Native.SetWindowPos(d.Handle,IntPtr.Zero,0,0,0,0,0x13);
                    Check(Above(normal,d.Handle),"front request intercepted "+d.Label);
                    d.Activate();
                    Check(Above(normal,d.Handle),"activation raised "+d.Label);
                    d.Left-=10;
                    Check(Above(normal,d.Handle),"drag raised "+d.Label);
                    d.Hide(); d.Show();
                    Check(Above(normal,d.Handle),"restore raised "+d.Label);
                }
                // Simulate a shell operation that bypasses WM_WINDOWPOSCHANGING.
                Native.SetWindowPos(app.Side.Handle,IntPtr.Zero,0,0,0,0,0x0413);
                app.CheckDesktopLayer();
                Check(app.Docks.All(d=>Above(normal,d.Handle)),"recover desktop layer");
                var panel=new Shelf(app,1,true);
                panel.Left=-30000; panel.Top=-30000; panel.Show();
                var ph=new System.Windows.Interop.WindowInteropHelper(panel).Handle;
                Check(!panel.Topmost && app.Docks.All(d=>Above(ph,d.Handle)),"interactive panel above bars");
                panel.Close();
                Console.WriteLine("Window Z order passed for side, bottom, extra, activation, move, restore, shell recovery, panel");
            }
            finally
            {
                foreach(var d in app.Docks) d.Hide();
                app.ExtraDocks.Remove(third); third.Close();
                app.Prefs.RemoveBar(extra); regular.Close();
            }
        }

        [STAThread] public static int Main()
        {
            try
            {
                var app=new TestHost { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources=Host.ReadTheme();
                string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
                Directory.CreateDirectory(dir);
                app.Files=new Storage(dir);
                app.Icons=new ShellIcons(app.Files);
                app.Prefs=Catalog.Defaults();
                var p=app.Prefs;
                Console.WriteLine("Side: "+String.Join(" | ",p.Side.Select(x=>x.Name)));
                Console.WriteLine("Bottom: "+String.Join(" | ",p.Bottom.Select(x=>x.Name)));
                Check(p.Side.Count==8 && p.Bottom.Count==13 && p.Find(Catalog.RecycleBin().Target)==null,
                    "expected original desktop with one fixed recycle bin");
                Console.WriteLine("Catalog: "+Catalog.Read().Count);
                int bad=0;
                foreach (var e in p.Pins().Where(x=>!x.Folder))
                {
                    var source=ShellIcons.Read(e.Target,e.IsSystem);
                    if (source==null) { bad++; Console.WriteLine("No icon: "+e.Name); }
                }
                Console.WriteLine("Shell icons unavailable: "+bad);
                app.Side=new Dock(app,true); app.Bottom=new Dock(app,false);
                double dpi;
                Console.WriteLine("Work area: "+Native.Work(app.Side.Handle,out dpi)+" DPI factor "+dpi);
                int n=0;
                foreach (var size in new [] {0,1,2})
                    foreach (var right in new [] {true,false})
                        foreach (var screen in new [] {new Size(3840,2160),new Size(2560,1440),new Size(1920,1080),
                            new Size(1366,768),new Size(1280,720),new Size(1024,768),new Size(800,600),new Size(640,480)})
                            foreach (var scale in new [] {1,1.25,1.5,2})
                            {
                                p.Right=right;
                                TestLayout(app,(int)(screen.Width/scale),(int)(screen.Height/scale)-48,size); n++;
                            }
                Console.WriteLine(n+" layout checks passed");
                CustomLayout(app);
                p.Right=false; p.Size=1;
                TestPanel(app);
                Precision(app);
                TestColumns(app);
                TestFolderEditor(app);
                TestAutoArrange(app);
                TestSwap(app);
                TestBarStyle(app);
                TestRecycleBin(app);
                TestLayoutTools(app);
                TestGridMoves(app);
                TestStartItems(app);
                TestRemoteDesktop(app);
                DesktopLayer(app);
                Check(app.Files.Root==dir,"isolated files");
                var pin=p.Side[1];
                p.Move(pin,false,2);
                Check(p.Bottom[2]==pin && !p.Side.Contains(pin),"cross-dock move");
                p.Move(pin,false,7);
                Check(p.Bottom[6]==pin && p.Pins().Count()==21,"reorder");
                p.Move(pin,true,1);
                app.Files.Save(p);
                var p2=app.Files.Read();
                Check(p2.Bottom.Count==13 && p2.Side[1].Name==pin.Name,"save/load");
                p2.Side.Clear(); app.Files.Save(p2);
                Check(app.Files.Read().Side.Count==0,"empty rail persisted");
                var test=new Entry("example",Path.Combine(dir,"fixture.url"));
                File.WriteAllText(test.Target,"[InternetShortcut]\r\nURL=about:blank\r\n");
                test.Copy="test-backup.url";
                app.Files.Keep(test);
                test.Target=Path.Combine(dir,"missing.url");
                Check(File.Exists(app.Files.Resolve(test)),"fallback shortcut");
                for (int i=0;i<20;i++) {p.Bottom.Add(new Entry("n"+i,"fixture-"+i,true));p.Side.Add(new Entry("x"+i,"test-"+i,true));}
                TestLayout(app,800,550,2);
                Console.WriteLine("Persistence, fallback, extra pins and ordering passed");
                return 0;
            }
            catch(Exception e) { Console.WriteLine(e); return 1; }
        }
        sealed class TestHost : Host
        {
            internal Entry LastLaunch;
            public override void Launch(Entry item) { LastLaunch=item; }
            protected override void OnStartup(StartupEventArgs e) {}
        }
    }
}
