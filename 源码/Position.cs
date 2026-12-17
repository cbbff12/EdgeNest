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

        public void PositionEditor(Entry item)
        {
            root.Children.Clear();
            Header("设置精确位置");
            count.Text=anchorDock.Label;
            var map=anchorDock.LayoutMap;
            var current=map.ImageCenter(item);
            var list=anchorDock.Items;
            var icon=UI.Icon(item,25,app.Icons);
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
