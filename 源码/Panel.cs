using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Edge = System.Windows.Controls.Dock;

namespace Qibian
{
    internal partial class Shelf : Window
    {
        readonly Host app;
        public int Page;
        readonly bool toSide;
        readonly Dock anchorDock;
        Dock destination;
        Button targetButton;
        readonly DockPanel root = new DockPanel();
        readonly Border card;
        bool modal, closed;
        TextBox field;
        TextBlock count;
        StackPanel rows;
        ScrollViewer scroll;
        List<Entry> library;
        Entry first;
        int tab;
        string query="";
        UniformGrid filters;

        public Shelf(Host owner, int page, bool side,Dock anchor=null)
        {
            app=owner; Page=page; toSide=side;
            anchorDock=anchor ?? (side?app.Side:app.Bottom);
            destination=anchorDock;
            UI.Configure(this,page==0 ? "栖边 · 应用库" : page==1 ? "栖边 · 设置" : page==3 ? "栖边 · 设置精确位置" :
                page==4 ? "栖边 · 文件夹图标" : page==5 ? "栖边 · 栏目外观" : page>=6 ? "栖边 · 栏目布局" : "栖边 · 重命名",true);
            card=UI.Card(22,false);
            card.Margin=new Thickness(12); card.Padding=new Thickness(18,15,18,17);
            card.Child=root; Content=card;
            SourceInitialized+=delegate { Native.Tool(new WindowInteropHelper(this).Handle,false); };
            Closed+=delegate { closed=true; if (app.Panel==this) app.Panel=null; };
            Deactivated+=delegate {
                Dispatcher.BeginInvoke(new Action(delegate { if (!closed && !modal && !IsActive) Close(); }));
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs args) {
                if (args.Key==Key.Escape) { args.Handled=true; Close(); }
            };
            Loaded+=delegate { if (field!=null) Keyboard.Focus(field); };
            if (page==0) Library();
            if (page==1) Settings();
        }

        public void Place()
        {
            var work=app.Work;
            double want=Page==0 ? 670 : Page==1 ? 667 : Page==3 ? 356 : Page==4 ? 562 : Page==5 ? 350 :
                Page==6 ? 358 : Page==7 ? (creatingGrid?323:372) : 228;
            Width=Math.Min(Page==0 ? 465 : Page==4 ? 422 : 408,work.Width-4);
            Height=Math.Min(want,work.Height-8);
            Rect anchor=anchorDock.ScreenBody;
            double x=toSide ? anchor.Right+2 : Board.Center(anchor).X-Width/2;
            if(toSide && x+Width>work.Right) x=anchor.Left-Width-2;
            Left=Board.Clamp(x,work.Left+2,work.Right-Width-2);
            double y=Page==0 && toSide ? anchor.Y-12 : anchor.Bottom-Height+12;
            if (!toSide) y=anchor.Y>work.Top+Height ? anchor.Y-Height+5 : anchor.Bottom-5;
            Top=Math.Max(work.Top+2,Math.Min(work.Bottom-Height-4,y));
        }

        void Add(FrameworkElement e,Edge edge)
        {
            DockPanel.SetDock(e,edge);
            root.Children.Add(e);
        }
        static Button Small(string symbol,string tip,Action click)
        {
            var b=UI.Button(UI.Symbol(symbol,16),click,tip);
            b.Height=32; b.Width=32;
            return b;
        }
        void Header(string title)
        {
            var label=UI.Text(title,20,UI.Ink,true);
            count=UI.Text("",12,UI.Soft);
            count.Margin=new Thickness(9,4,0,0);
            var left=UI.HStack(label,count);
            var right=UI.HStack();
            if (Page==0) right.Children.Add(Small("\uE713","栖边设置",app.ToggleSettings));
            if (Page==1) right.Children.Add(Small("\uE80A","应用库",app.ToggleLibrary));
            right.Children.Add(Small("\uE711","关闭",Close));
            var h=UI.Row(left,right); h.Margin=new Thickness(1,0,0,13);
            Add(h,Edge.Top);
        }
        TextBox Input(string placeholder, bool search)
        {
            var g=new Grid();
            var box=new TextBox { Background=Brushes.Transparent, BorderThickness=new Thickness(0), FontFamily=UI.Normal,
                FontSize=14, Foreground=UI.B(UI.Ink), CaretBrush=UI.B(UI.Blue), VerticalContentAlignment=VerticalAlignment.Center,
                Padding=new Thickness(0), Margin=new Thickness(search?36:10,0,32,0) };
            var prompt=UI.Text(placeholder,13,"#8493A9");
            prompt.Margin=new Thickness(search?39:13,0,0,0);
            prompt.IsHitTestVisible=false;
            g.Children.Add(prompt);
            if (search)
            {
                var glass=UI.Symbol("\uE721",16);
                glass.HorizontalAlignment=HorizontalAlignment.Left; glass.Margin=new Thickness(13,0,0,0);
                g.Children.Add(glass);
            }
            var clear=Small("\uE711","清空",delegate { box.Clear(); box.Focus(); });
            clear.HorizontalAlignment=HorizontalAlignment.Right; clear.Visibility=Visibility.Collapsed;
            box.TextChanged+=delegate {
                clear.Visibility=box.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
                prompt.Visibility=box.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
            };
            g.Children.Add(box); g.Children.Add(clear);
            var border=new Border { Child=g, Height=42, CornerRadius=new CornerRadius(11), Background=UI.B("#F1F5FB"),
                BorderBrush=UI.B(UI.Line), BorderThickness=new Thickness(1) };
            box.GotKeyboardFocus+=delegate { border.BorderBrush=UI.B("#829EFF"); };
            box.LostKeyboardFocus+=delegate { border.BorderBrush=UI.B(UI.Line); };
            Add(border,Edge.Top);
            return box;
        }

        static UniformGrid Choice(string[] options, int active, Action<int> choose)
        {
            var g=new UniformGrid { Rows=1 };
            for (int i=0;i<options.Length;i++)
            {
                int index=i;
                var b=UI.Button(UI.Text(options[i],12.5,i==active ? UI.Blue : UI.Soft,i==active),delegate { choose(index); });
                b.Height=32; b.Margin=new Thickness(1,0,1,0);
                b.Background=UI.B(i==active ? UI.Tint : "#F0F4F9");
                g.Children.Add(b);
            }
            return g;
        }

        void Library()
        {
            Header("应用库");
            field=Input("搜索名称或文件路径",true);
            field.TextChanged+=delegate { query=field.Text.Trim(); Refresh(true); };
            field.KeyDown+=delegate(object s,KeyEventArgs e) {
                if (e.Key==Key.Return && first!=null) { e.Handled=true; app.Launch(first); }
                if (e.Key==Key.Down && rows.Children.Count!=0) rows.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            };
            filters=Choice(new [] {"全部","已固定","已添加","应用","文件夹"},0,Filter);
            filters.Margin=new Thickness(0,12,0,9);
            Add(filters,Edge.Top);
            if (app.ExtraDocks.Count>0)
            {
                targetButton=UI.ActionButton("\uE70D",destination.Label,ChooseDock);
                targetButton.Height=31; targetButton.MinWidth=128; targetButton.MaxWidth=210;
                var line=UI.Row(UI.Text("固定到栏目",12.5,UI.Soft),targetButton);
                line.Margin=new Thickness(4,0,1,6); Add(line,Edge.Top);
            }
            var pickers=new UniformGrid { Rows=1, Margin=new Thickness(-3,9,-3,0) };
            var pick=UI.ActionButton("\uECAA","添加应用",delegate { Pick(0); });
            var dir=UI.ActionButton("\uE8B7","添加文件夹",delegate { Pick(1); });
            var doc=UI.ActionButton("\uE8E5","添加文件",delegate { Pick(2); });
            foreach (var b in new[]{pick,dir,doc}) { b.Margin=new Thickness(3,0,3,0); pickers.Children.Add(b); }
            Add(pickers,Edge.Bottom);
            var help=UI.Text("拖入或选择项目可加入应用库，双击打开，点右侧按钮固定",11.5,UI.Soft);
            help.Margin=new Thickness(3,7,0,0); Add(help,Edge.Bottom);
            rows=new StackPanel();
            scroll=new ScrollViewer { Content=rows, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, PanningMode=PanningMode.VerticalOnly };
            root.Children.Add(scroll);
            library=new List<Entry>();
            AllowDrop=true;
            PreviewDragOver+=delegate(object s,DragEventArgs e) {
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
                e.Handled=true;
            };
            PreviewDrop+=delegate(object s,DragEventArgs e) {
                e.Handled=true;
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null) { Import(paths); e.Effects=DragDropEffects.Copy; }
            };
            Refresh(true);
            Task.Factory.StartNew<List<Entry>>(Catalog.Read).ContinueWith(result=> {
                if (result.IsFaulted) { app.Notify("部分应用未能读取。"); return; }
                if (closed) return;
                library=result.Result;
                Refresh(false);
            },TaskScheduler.FromCurrentSynchronizationContext());
        }

        void ChooseDock()
        {
            var choices=app.Docks.ToList();
            int i=Native.PickCommand(new WindowInteropHelper(this).Handle,choices.Select(d=>d.Label).ToList());
            if (i<0) return;
            destination=choices[i];
            targetButton.Content=UI.HStack(UI.Text(destination.Label+"   ",13,UI.Blue,true),UI.Symbol("\uE70D",12,UI.Blue));
            Refresh(false);
        }

        void Filter(int i)
        {
            tab=i;
            for(int j=0;j<filters.Children.Count;j++)
            {
                var b=(Button)filters.Children[j]; b.Background=UI.B(i==j?UI.Tint:"#F0F4F9");
                var t=(TextBlock)b.Content; t.Foreground=UI.B(i==j ? UI.Blue : UI.Soft);
                t.FontWeight=i==j ? FontWeights.SemiBold : FontWeights.Normal;
            }
            Refresh(true);
        }
        public void Import(string[] paths)
        {
            app.AddPaths(paths,null,0);
            field.Clear();
            Filter(2);
        }
        void Pick(int type)
        {
            modal=true;
            try
            {
                if (type==1)
                {
                    using (var picker=new Forms.FolderBrowserDialog())
                    {
                        picker.Description="选择要加入应用库的文件夹";
                        picker.ShowNewFolderButton=false;
                        if (picker.ShowDialog(new OwnerWindow(this))==Forms.DialogResult.OK)
                            Import(new [] {picker.SelectedPath});
                    }
                }
                else
                {
                    var picker=new Microsoft.Win32.OpenFileDialog { Multiselect=true, DereferenceLinks=false,
                        Title=type==0?"添加应用到应用库":"添加文件到应用库",
                        InitialDirectory=Catalog.Desktop, Filter=type==0?
                        "程序和快捷方式|*.exe;*.lnk;*.url;*.appref-ms|所有文件|*.*":"所有文件|*.*" };
                    if (picker.ShowDialog(this)==true) Import(picker.FileNames);
                }
            }
            finally { modal=false; Activate(); }
        }
        class OwnerWindow : Forms.IWin32Window
        {
            public IntPtr Handle {get;private set;}
            public OwnerWindow(Window w) { Handle=new WindowInteropHelper(w).Handle; }
        }

        void Refresh(bool reset)
        {
            double offset=reset ? 0 : scroll.VerticalOffset;
            first=null;
            rows.Children.Clear();
            var p=app.Prefs;
            var all=tab==1 ? p.Pins() : tab==2 ? p.Library.AsEnumerable() : p.Pins().Concat(p.Library).Concat(library);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found=all.Where(item=>seen.Add(item.Target)
                && (tab!=3 || IsApplication(item)) && (tab!=4 || item.Folder)
                && (query.Length==0 || item.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0
                    || item.Target.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)).ToList();
            if (query.Length>0) found=found.OrderByDescending(x=>x.Name.StartsWith(query,StringComparison.CurrentCultureIgnoreCase)).ToList();
            count.Text=found.Count+" 项";
            foreach (var item in found)
            {
                if (first==null) first=item;
                var buttons=targetButton==null ? UI.HStack(PinButton(item,app.Side),PinButton(item,app.Bottom)) :
                    UI.HStack(PinButton(item,destination));
                if(item.Folder) buttons.Children.Insert(0,Small("\uE790","自定义文件夹图标",delegate { EditLibraryFolder(item); }));
                if (tab==2)
                {
                    buttons.Children.Add(Small("\uE711","从已添加中移除，保留原文件和栏上入口",delegate {
                        p.Library.Remove(item); app.Save(); Refresh(false);
                    }));
                }
                var desc=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                desc.Children.Add(UI.Text(item.Name,13.5,UI.Ink,true));
                var owner=app.Docks.FirstOrDefault(d=>d.Items.Any(x=>x.Same(item.Target)));
                string from=owner!=null ? "已固定 · "+owner.Label :
                    item.IsSystem ? "系统" : item.Folder ? "文件夹" : item.Source ?? (IsApplication(item) ? "应用" : "文件");
                if(tab==2 && !item.IsSystem) from=item.Target;
                desc.Children.Add(UI.Text(from,11.5,UI.Soft));
                var ico=new Grid { Width=31, Height=31, Margin=new Thickness(5,0,10,0) };
                // Defer shell work until a row is actually near the displayed list.
                ico.Loaded+=delegate { LoadRow(ico,item); };
                ico.Tag=item;
                var inner=new DockPanel { LastChildFill=true };
                DockPanel.SetDock(ico,Edge.Left); inner.Children.Add(ico); inner.Children.Add(desc);
                var launch=UI.Button(inner,null,item.IsSystem ? item.Name : item.Target);
                if(item.Folder) launch.PreviewMouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs args) {
                    args.Handled=true; EditLibraryFolder(item);
                };
                launch.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs args) {
                    if(args.ChangedButton==MouseButton.Left) { args.Handled=true; app.Launch(item); }
                };
                launch.KeyDown+=delegate(object sender,KeyEventArgs args) {
                    if(args.Key==Key.Enter) { args.Handled=true; app.Launch(item); }
                };
                launch.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                launch.Height=49; launch.Padding=new Thickness(0,0,4,0);
                var row=UI.Row(launch,buttons); row.Tag=ico;
                rows.Children.Add(row);
            }
            if (first==null)
            {
                var empty=UI.Text(tab==2 && query==""?"拖入文件、文件夹或应用，即可收藏到这里":"没有匹配的入口",14,UI.Soft);
                empty.TextAlignment=TextAlignment.Center; empty.Margin=new Thickness(0,34,0,0);
                rows.Children.Add(empty);
            }
            scroll.ScrollChanged-=OnScroll; scroll.ScrollChanged+=OnScroll;
            scroll.ScrollToVerticalOffset(offset);
        }

        void OnScroll(object sender,ScrollChangedEventArgs args)
        {
            int start=Math.Max(0,(int)(scroll.VerticalOffset/49)-3);
            int end=Math.Min(rows.Children.Count,start+(int)(scroll.ViewportHeight/49)+8);
            for (int i=start;i<end;i++)
            {
                var icon=((FrameworkElement)rows.Children[i]).Tag as Grid;
                if (icon!=null && icon.Children.Count==0) LoadRow(icon,(Entry)icon.Tag);
            }
        }
        void LoadRow(Grid ico,Entry item)
        {
            if (ico.Children.Count!=0 || !ico.IsLoaded) return;
            var y=ico.TranslatePoint(new Point(),scroll).Y;
            if (y>=-100 && y<=scroll.ActualHeight+100) ico.Children.Add(UI.Icon(item,28,app));
        }

        static bool IsApplication(Entry item)
        {
            if(item.Folder) return false;
            var ext=Path.GetExtension(item.Target).ToLowerInvariant();
            return item.IsSystem || ext==".lnk" || ext==".exe" || ext==".url" || ext==".appref-ms";
        }
        Button PinButton(Entry item,Dock dock)
        {
            var pin=app.Prefs.Find(item.Target);
            bool active=pin!=null && dock.Items.Contains(pin);
            string name=dock.Label;
            var label=UI.Text(targetButton==null?name:active?"已固定":pin==null?"固定":"移到此栏",12,active ? UI.Blue : UI.Soft,active);
            var btn=UI.Button(label,delegate {
                if (active) app.Remove(pin);
                else app.Pin(item,dock,Int32.MaxValue);
            },(active ? "取消固定到" : pin==null ? "固定到" : "移动到")+name);
            btn.Width=targetButton==null?44:71; btn.Height=29; btn.Margin=new Thickness(2,0,2,0);
            btn.Background=UI.B(active ? UI.Tint : "#F1F4F9");
            if (active) btn.BorderBrush=UI.B("#B7CBFF");
            return btn;
        }
        public void UpdatePins() { Refresh(false); }

        public void RenameBar(Dock dock)
        {
            Header("重命名栏目");
            field=Input("输入栏目名称",false);
            field.MaxLength=12; field.Text=dock.Label; field.SelectAll();
            var note=UI.Text("最多 12 个字符",12,UI.Soft);
            note.Margin=new Thickness(3,7,0,12); Add(note,Edge.Top);
            Action save=delegate {
                string value=field.Text.Trim();
                if(value.Length==0 || app.Docks.Any(d=>d!=dock && d.Label==value))
                { note.Text="请输入未使用的栏目名称"; return; }
                dock.Extra.Name=value; dock.Title="栖边 · "+value;
                app.Changed(); Close();
            };
            field.KeyDown+=delegate(object sender,KeyEventArgs args) { if (args.Key==Key.Return) save(); };
            Add(UI.ActionButton("\uE73E","保存名称",save),Edge.Top);
        }

        public void Rename(Entry entry)
        {
            Header("重命名入口");
            field=Input("输入新名称",false);
            field.Text=entry.Name; field.SelectAll(); field.MaxLength=Math.Max(40,entry.Name.Length);
            Action ok=delegate {
                if (String.IsNullOrWhiteSpace(field.Text)) return;
                entry.Name=field.Text.Trim(); app.Changed(); Close();
            };
            field.KeyDown+=delegate(object s,KeyEventArgs e) { if (e.Key==Key.Return) ok(); };
            var text=UI.Text("只修改启动栏中的显示名称",12,UI.Soft);
            text.Margin=new Thickness(3,7,0,12); Add(text,Edge.Top);
            Add(UI.ActionButton("\uE73E","保存名称",ok),Edge.Top);
        }

        static Grid Setting(string title,FrameworkElement control)
        {
            var titleText=UI.Text(title,13.5,UI.Ink,true);
            var row=UI.Row(titleText,control); row.Margin=new Thickness(2,5,2,5); row.MinHeight=34;
            return row;
        }

        Button Switch(bool on,Action run)
        {
            var ball=new Border { Width=16,Height=16,CornerRadius=new CornerRadius(8),
                HorizontalAlignment=on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Background=Brushes.White,
                Margin=new Thickness(3,0,3,0) };
            var button=UI.Button(new Border { CornerRadius=new CornerRadius(12), Width=40,Height=22,
                Child=ball,Background=UI.B(on ? UI.Blue : "#AAB7CB") },run);
            button.Width=44; button.Height=27;
            return button;
        }

        public void Settings()
        {
            root.Children.Clear();
            Header("栖边设置");
            var p=app.Prefs;
            var items=new StackPanel();
            var pos=Choice(new [] {"左侧","右侧"},p.Right ? 1 : 0,delegate(int i) {
                p.Right=i==1; p.SideFrame.X=-1; p.SideFrame.Corner=0; app.Changed(); Settings();
            });
            pos.Width=164;
            items.Children.Add(Setting("侧栏位置",pos));
            var sizes=Choice(new [] {"小","中","大"},p.Size,app.SetSize);
            sizes.Width=164;
            items.Children.Add(Setting("图标尺寸",sizes));
            var modes=Choice(new [] {"始终展开","遮挡时收起","离开时收起"},p.AutoHide,delegate(int i) {
                p.AutoHide=i; app.Changed(); Settings();
            });
            var modeLabel=UI.Text("显示方式",13.5,UI.Ink,true);
            modeLabel.Margin=new Thickness(2,10,0,9);
            items.Children.Add(modeLabel); items.Children.Add(modes);
            string[] tips={"屏幕变小时，所有栏目按同一比例缩小，保持原布局。","前台窗口压到栏时收起，移到边缘展开。","鼠标离开后收起，移到边缘展开。"};
            var tip=UI.Text(tips[p.AutoHide],12,UI.Soft);
            tip.Margin=new Thickness(3,8,0,4);
            items.Children.Add(tip); items.Children.Add(UI.Rule(7));
            items.Children.Add(Setting("登录 Windows 时启动",Switch(Native.Startup,delegate {
                try { Native.Startup=!Native.Startup; } catch (Exception ex) { app.Notify(ex.Message); }
                Settings();
            })));
            items.Children.Add(Setting("Ctrl + Alt + 空格    打开应用库",Switch(p.Hotkey,delegate {
                p.Hotkey=!p.Hotkey; app.RegisterShortcut(); app.Changed(); Settings();
            })));
            if (p.Hotkey && !app.HotkeyActive) items.Children.Add(UI.Text("快捷键已被其他程序占用",12,"#BE6629"));
            items.Children.Add(UI.Rule(7));
            var restore=new UniformGrid {Rows=1,Margin=new Thickness(0,5,0,9)};
            var sizeReset=UI.ActionButton("\uE777","恢复全部原大小",app.ResetSizes);
            var positionReset=UI.ActionButton("\uE7B5","恢复默认位置",app.ResetPositions);
            sizeReset.ToolTip="重置所有栏和图标的尺寸，保留自定义位置";
            positionReset.ToolTip="清除手动摆放的位置，保留尺寸和固定的入口";
            sizeReset.Margin=new Thickness(0,0,4,0);
            positionReset.Margin=new Thickness(4,0,0,0);
            restore.Children.Add(sizeReset); restore.Children.Add(positionReset);
            items.Children.Add(restore);
            var create=new UniformGrid {Rows=1,Margin=new Thickness(0,0,0,8)};
            foreach(var vertical in new[]{false,true})
            {
                var b=UI.ActionButton("\uE710",vertical?"新建竖栏":"新建横栏",delegate { app.NewBar(vertical); });
                b.Margin=vertical?new Thickness(4,0,0,0):new Thickness(0,0,4,0);
                create.Children.Add(b);
            }
            var gridButton=UI.ActionButton("\uE710","新建网格栏",delegate { app.EditLayout(app.Side,7,true); });
            gridButton.Margin=new Thickness(5,0,0,0);
            create.Children.Add(gridButton);
            items.Children.Add(create);
            var appearance=new UniformGrid { Rows=1,Margin=new Thickness(0,0,0,7) };
            foreach (var dock in new[]{app.Side,app.Bottom})
            {
                var button=UI.ActionButton("\uE790",dock.Label+"外观",delegate { app.EditBarStyle(dock); });
                button.Margin=dock.Vertical ? new Thickness(0,0,4,0) : new Thickness(4,0,0,0);
                appearance.Children.Add(button);
            }
            items.Children.Add(appearance);
            foreach(var extra in app.ExtraDocks)
            {
                var row=Setting(extra.Label,UI.HStack(
                    Small("\uE80A","更改栏目形式和行列数",delegate { app.EditLayout(extra,7); }),
                    Small("\uE790","栏目颜色和透明度",delegate { app.EditBarStyle(extra); }),
                    Small("\uE8A7","定位栏目",delegate { Close(); extra.Collapse(false); extra.Activate(); }),
                    Small("\uE70F","重命名栏目",delegate { app.RenameBar(extra); }),
                    Small("\uE74D","移除栏目",delegate { app.DeleteBar(extra); })));
                items.Children.Add(row);
            }
            var guide=UI.Text("直接拖动图标，双击打开。网格栏内拖到占用格会交换位置。单击选中后可滚轮缩放或用方向键微调。按住 Alt 拖动可移动整栏。",12.5,UI.Soft);
            guide.TextWrapping=TextWrapping.Wrap;
            guide.LineHeight=21;
            guide.Margin=new Thickness(2,3,2,12);
            items.Children.Add(guide);
            var buttons=new UniformGrid { Rows=1 };
            var hide=UI.ActionButton("\uE76C","隐藏到托盘",app.HideBars);
            var quit=UI.ActionButton("\uE7E8","退出栖边",app.Quit);
            quit.Background=UI.B("#EFF3FA");
            hide.Margin=new Thickness(0,0,4,0); quit.Margin=new Thickness(4,0,0,0);
            buttons.Children.Add(hide); buttons.Children.Add(quit);
            items.Children.Add(buttons);
            root.Children.Add(new ScrollViewer { Content=items, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
        }
    }
}
