using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Collections.Generic;

namespace Qibian
{
    internal class Tests
    {
        static void Check(bool ok,string message) { if (!ok) throw new Exception(message); }
        static void Render(FrameworkElement root, double width, double height,string name)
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
            Check(rows.Children.Count==22,"pin list");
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
            Check(app.Files.Read().Side.Count==10,"pin immediately saved");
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
            Check(app.Work.Contains(app.Side.Body) && app.Work.Contains(app.Bottom.Body),"off-screen");
            Check(!app.Side.Body.IntersectsWith(app.Bottom.Body),"overlap");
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
                Check(taken.Count==app.Prefs.Bar(side).Count+(side?2:1),"missing pin");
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
                Check(p.Side.Count==9 && p.Bottom.Count==13,"expected original desktop");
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
                Check(app.Files.Root==dir,"isolated files");
                var pin=p.Side[1];
                p.Move(pin,false,2);
                Check(p.Bottom[2]==pin && !p.Side.Contains(pin),"cross-dock move");
                p.Move(pin,false,7);
                Check(p.Bottom[6]==pin && p.Pins().Count()==22,"reorder");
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
            protected override void OnStartup(StartupEventArgs e) {}
        }
    }
}
