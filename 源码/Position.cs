using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Qibian
{
    internal partial class Shelf
    {
        static string Number(double v) { return v.ToString("0.###",CultureInfo.InvariantCulture); }
        static double ReadNumber(TextBox input)
        {
            double value;
            string s=input.Text.Trim().Replace('。','.').Replace('．','.');
            return Double.TryParse(s,NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,out value) && !Double.IsInfinity(value) ? value : double.NaN;
        }
        static FrameworkElement NumberField(string name,double initial,out TextBox box)
        {
            var stack=new StackPanel {Margin=new Thickness(4,0,4,0)};
            var title=UI.Text(name,12.5,UI.Soft,true);
            title.Margin=new Thickness(2,0,0,6); stack.Children.Add(title);
            var input=new TextBox { Text=Number(initial),FontSize=15,FontFamily=UI.Normal,MaxLength=14,
                BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
                Background=Brushes.Transparent,Foreground=UI.B(UI.Ink),Padding=new Thickness(6,0,2,0) };
            AutomationProperties.SetName(input,name);
            var border=new Border { Child=input,Height=38,CornerRadius=new CornerRadius(8),
                Background=UI.B("#F3F6FC"),BorderBrush=UI.B(UI.Line),BorderThickness=new Thickness(1) };
            input.GotKeyboardFocus+=delegate { border.BorderBrush=UI.B("#7293FE"); input.SelectAll(); };
            input.LostKeyboardFocus+=delegate { border.BorderBrush=UI.B(UI.Line); };
            input.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs args) {
                if(!input.IsKeyboardFocusWithin) { args.Handled=true; input.Focus(); }
            };
            input.PreviewKeyDown+=delegate(object s,KeyEventArgs args) {
                if(args.Key!=Key.Up && args.Key!=Key.Down) return;
                double v=ReadNumber(input);
                if(Double.IsNaN(v)) return;
                int amount=Keyboard.Modifiers==ModifierKeys.Shift?10:1;
                input.Text=Number(v+(args.Key==Key.Up ? amount : -amount));
                input.SelectAll(); args.Handled=true;
            };
            stack.Children.Add(border);
            box=input;
            return stack;
        }

        static UniformGrid Segments(string[] labels,int current,Action<int> change)
        {
            var choices=new UniformGrid { Rows=1,Margin=new Thickness(-2,0,-2,12) };
            Action<int> paint=delegate(int selected) {
                for (int i=0;i<choices.Children.Count;i++)
                {
                    var b=(Button)choices.Children[i];
                    b.Background=UI.B(i==selected ? UI.Tint : "#F0F4F9");
                    b.BorderBrush=i==selected ? UI.B("#A8BEFA") : Brushes.Transparent;
                    ((TextBlock)b.Content).Foreground=UI.B(i==selected ? UI.Blue : UI.Soft);
                }
            };
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                var b=UI.Button(UI.Text(labels[i],13,UI.Ink,true),delegate { paint(index); change(index); });
                b.Height=35; b.Margin=new Thickness(2,0,2,0);
                choices.Children.Add(b);
            }
            paint(current);
            return choices;
        }

        Button LayoutActions(StackPanel body,string label)
        {
            var cancel=UI.Button(UI.Text("取消",13,UI.Ink,true),Close);
            var save=UI.Button(UI.Text(label,13,"#FFFFFF",true),null);
            cancel.Background=UI.B("#EBF1F8"); save.Background=UI.B(UI.Blue);
            cancel.Width=80; save.Width=106; save.IsDefault=true;
            cancel.Height=save.Height=36; save.Margin=new Thickness(8,0,0,0);
            var buttons=UI.HStack(cancel,save);
            buttons.HorizontalAlignment=HorizontalAlignment.Right;
            buttons.Margin=new Thickness(0,9,0,0);
            Add(buttons,System.Windows.Controls.Dock.Bottom);
            root.Children.Add(new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
            return save;
        }

        public void BarPosition()
        {
            Header("栏目精确位置");
            count.Text=anchorDock.Label; count.MaxWidth=135;
            var body=new StackPanel();
            var frame=anchorDock.Frame;
            var rect=anchorDock.Body;
            var work=app.View.Layout;
            var mid=Board.Center(rect); var screen=Board.Center(work);
            int corner=frame.Corner>=1 && frame.Corner<=4 ? frame.Corner :
                1+(mid.X>screen.X ? 1 : 0)+(mid.Y>screen.Y ? 2 : 0);
            var offsets=Board.Offsets(work,rect,corner);
            TextBox x,y;
            var fields=new UniformGrid { Rows=1,Margin=new Thickness(-4,0,-4,0) };
            fields.Children.Add(NumberField("水平距离 X",offsets.X,out x));
            fields.Children.Add(NumberField("垂直距离 Y",offsets.Y,out y));
            field=x;
            var title=UI.Text("基准工作区参考角   "+Number(work.Width)+" × "+Number(work.Height),13,UI.Ink,true);
            title.Margin=new Thickness(0,0,0,7); body.Children.Add(title);
            body.Children.Add(Segments(new[]{"左上角","右上角","左下角","右下角"},corner-1,delegate(int i) {
                int next=i+1;
                double dx=ReadNumber(x),dy=ReadNumber(y);
                if (corner%2!=next%2 && !Double.IsNaN(dx)) x.Text=Number(Math.Max(0,work.Width-rect.Width-dx));
                if ((corner>=3)!=(next>=3) && !Double.IsNaN(dy)) y.Text=Number(Math.Max(0,work.Height-rect.Height-dy));
                corner=next;
            }));
            body.Children.Add(fields);
            var note=UI.Text("",12,UI.Soft); note.Margin=new Thickness(0,8,0,6);
            body.Children.Add(note);
            var hint=UI.Text("从所选角向内计算，单位为逻辑像素。小屏幕上边距随整个布局等比缩小。",12,UI.Soft);
            hint.TextWrapping=TextWrapping.Wrap; body.Children.Add(hint);
            var save=LayoutActions(body,"保存位置");
            Action check=delegate {
                double dx=ReadNumber(x),dy=ReadNumber(y);
                save.IsEnabled=dx>=0 && dy>=0 && dx<=work.Width-rect.Width+.001 && dy<=work.Height-rect.Height+.001;
                note.Text="X   0 – "+Number(work.Width-rect.Width)+"       Y   0 – "+Number(work.Height-rect.Height);
                note.Foreground=UI.B(save.IsEnabled?UI.Soft:"#C43633");
            };
            x.TextChanged+=delegate { check(); }; y.TextChanged+=delegate { check(); };
            check();
            save.Click+=delegate {
                if(!save.IsEnabled) return;
                frame.Corner=corner; frame.OffsetX=ReadNumber(x); frame.OffsetY=ReadNumber(y);
                anchorDock.Build(anchorDock==app.Bottom ? app.Side.Body.Width : 0);
                app.Save(); Close();
            };
        }

        bool creatingGrid;
        public void BarForm(bool create)
        {
            creatingGrid=create;
            Header(create ? "新建网格栏" : "更改栏目形式");
            var extra=anchorDock.Extra;
            if (!create) { count.Text=anchorDock.Label; count.MaxWidth=135; }
            var body=new StackPanel();
            int kind=create || extra.IsGrid ? 2 : extra.Vertical ? 1 : 0;
            var fields=new UniformGrid { Rows=1,Margin=new Thickness(-4,0,-4,0) };
            TextBox rows,cols;
            fields.Children.Add(NumberField("行数",!create && extra.IsGrid ? extra.Rows : 2,out rows));
            fields.Children.Add(NumberField("列数",!create && extra.IsGrid ? extra.Columns : 3,out cols));
            var note=UI.Text("",12,UI.Soft);
            note.TextWrapping=TextWrapping.Wrap; note.Margin=new Thickness(0,9,0,2);
            var preview=new UniformGrid {Width=100,Height=45,HorizontalAlignment=HorizontalAlignment.Left};
            var summary=UI.Text("",14,UI.Ink,true);
            var sample=UI.Row(preview,summary);
            var save=LayoutActions(body,create?"创建网格栏":"保存形式");
            int r=0,c=0;
            Action update=delegate {
                bool grid=kind==2;
                fields.Visibility=grid ? Visibility.Visible : Visibility.Collapsed;
                save.IsEnabled=!grid || (int.TryParse(rows.Text,out r) && int.TryParse(cols.Text,out c) && r>0 && c>0);
                preview.Children.Clear();
                if(!save.IsEnabled)
                {
                    note.Text="行数和列数都需要填写正整数。"; summary.Text=""; return;
                }
                int across=grid ? c : kind==0 ? 5 : 1;
                int down=grid ? r : kind==1 ? 4 : 1;
                preview.Rows=Math.Min(5,down); preview.Columns=Math.Min(10,across);
                preview.Width=Math.Min(100,preview.Columns*21); preview.Height=Math.Min(45,preview.Rows*18);
                for(int i=0;i<preview.Rows*preview.Columns;i++)
                    preview.Children.Add(new Border { Background=UI.B("#6986E3"),CornerRadius=new CornerRadius(3),Margin=new Thickness(1.5) });
                summary.Text=grid ? r+" 行 × "+c+" 列" : kind==0 ? "横向排列" : "竖向排列";
                note.Text=grid ? "拖到空格可移动，拖到已有图标的格子会交换位置。" :
                    "按现有顺序重新排齐图标，保留图标大小和栏目配色。";
                if(grid && !create && (long)r*c<extra.Items.Count)
                    note.Text="已有 "+extra.Items.Count+" 个图标，将自动扩展到 "+Math.Ceiling((double)extra.Items.Count/c)+" 行。";
            };
            if(!create) body.Children.Add(Segments(new[]{"横栏","竖栏","网格栏"},kind,delegate(int i) { kind=i; update(); }));
            body.Children.Add(new Border { Height=59,Padding=new Thickness(12,6,12,6),Background=UI.B("#EEF3FD"),
                CornerRadius=new CornerRadius(11),Child=sample,Margin=new Thickness(0,0,0,10) });
            body.Children.Add(fields); body.Children.Add(note);
            rows.TextChanged+=delegate { update(); }; cols.TextChanged+=delegate { update(); };
            if(kind==2) field=rows;
            save.Click+=delegate {
                if(!save.IsEnabled) return;
                if(create) app.NewBar(false,r,c);
                else { anchorDock.ChangeForm(kind==1,kind==2?r:0,kind==2?c:0); Close(); }
            };
            update();
        }

        public void PositionEditor(Entry item)
        {
            root.Children.Clear();
            Header("设置精确位置");
            count.Text=anchorDock.Label;
            var map=anchorDock.LayoutMap;
            var current=map.ImageCenter(item);
            var list=anchorDock.Items;
            var icon=UI.Icon(item,25,app);
            var name=UI.Text(item.Name,14,UI.Ink,true);
            name.MaxWidth=212; name.Margin=new Thickness(10,0,0,0);
            var selector=UI.Button(UI.Row(UI.HStack(icon,name),UI.Symbol("\uE70D",13)),delegate {
                var choices=list.Select((e,i)=>(i+1)+"   "+e.Name+(e==item?"    ✓":"")).ToList();
                int chosen=Native.PickCommand(new WindowInteropHelper(this).Handle,choices);
                if(chosen<0 || list[chosen]==item) return;
                PositionEditor(list[chosen]); field.Focus();
            },"切换到本栏的其他图标，包括被遮住的图标");
            selector.Height=42; selector.Background=UI.B("#EFF4FF");
            selector.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            selector.Padding=new Thickness(12,0,12,0);
            Add(selector, System.Windows.Controls.Dock.Top);

            var hint=UI.Text("以栏目左上角为原点，X 向右、Y 向下，定位图标中心。",12,UI.Soft);
            hint.Margin=new Thickness(1,11,0,11);
            hint.TextWrapping=TextWrapping.Wrap;
            var body=new StackPanel(); body.Children.Add(hint);
            var fields=new UniformGrid {Rows=1,Margin=new Thickness(-4,0,-4,0)};
            TextBox x,y,size;
            fields.Children.Add(NumberField("X 坐标",current.X,out x));
            fields.Children.Add(NumberField("Y 坐标",current.Y,out y));
            fields.Children.Add(NumberField("图标边长",map.Icons[item],out size));
            field=x;
            body.Children.Add(fields);
            var range=UI.Text("",11.5,UI.Soft);
            range.Margin=new Thickness(1,8,0,3); range.TextWrapping=TextWrapping.Wrap;
            body.Children.Add(range);
            body.Children.Add(UI.Text("单位为逻辑像素。按 ↑ ↓ 微调，按 Enter 保存。",11.5,UI.Soft));
            var buttons=new UniformGrid {Rows=1,Margin=new Thickness(-4,10,-4,0)};
            var cancel=UI.Button(UI.Text("取消",13,UI.Soft,true),Close);
            var save=UI.Button(UI.Text("保存位置",13,"#FFFFFF",true),null);
            cancel.Background=UI.B("#EFF3FA"); save.Background=UI.B(UI.Blue);
            foreach(var b in new[]{cancel,save})
            {
                b.Height=36; b.Margin=new Thickness(4,0,4,0); buttons.Children.Add(b);
            }
            Add(buttons,System.Windows.Controls.Dock.Bottom);
            root.Children.Add(new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
            Action refresh=delegate {
                var currentMap=anchorDock.LayoutMap;
                double edge=ReadNumber(size),left=ReadNumber(x),top=ReadNumber(y),max;
                Rect r=currentMap.RangeFor(item,Double.IsNaN(edge)?14:edge,out max);
                bool valid=false;
                if (double.IsNaN(edge) || double.IsNaN(left) || double.IsNaN(top))
                    range.Text="请填写有效的数字，可输入小数。";
                else if(edge<14 || edge>max+.00001)
                    range.Text="图标边长范围为 14 到 "+Number(max)+"。可先拉大栏目。";
                else
                {
                    range.Text="X  "+Number(r.Left)+" – "+Number(r.Right)+"       Y  "+Number(r.Top)+" – "+Number(r.Bottom);
                    valid=left>=r.Left-.00001 && left<=r.Right+.00001 && top>=r.Top-.00001 && top<=r.Bottom+.00001;
                    if(!valid) range.Text="超出范围    "+range.Text;
                }
                range.Foreground=UI.B(valid?UI.Soft:"#BD462C");
                save.IsEnabled=valid;
            };
            Action commit=delegate {
                refresh();
                if(!save.IsEnabled) return;
                string message;
                if(!anchorDock.LayoutMap.TryPosition(item,ReadNumber(x),ReadNumber(y),ReadNumber(size),out message))
                { range.Text=message; return; }
                app.Changed(); Close();
            };
            foreach(var input in new[]{x,y,size})
            {
                input.TextChanged+=delegate { refresh(); };
                input.KeyDown+=delegate(object s,KeyEventArgs args) {
                    if(args.Key==Key.Enter) { args.Handled=true; commit(); }
                };
            }
            save.Click+=delegate { commit(); };
            refresh();
        }
    }
}
