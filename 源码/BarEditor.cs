using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Edge=System.Windows.Controls.Dock;

namespace Qibian
{
    internal sealed class BarStyle
    {
        public readonly string Hex;
        public readonly int Transparency;
        public readonly bool Dark;

        public BarStyle(string color,int transparency)
        {
            Transparency=Math.Max(0,Math.Min(100,transparency));
            int rgb;
            if (color!=null && color.Length==7 && color[0]=='#' &&
                int.TryParse(color.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb))
            {
                Hex=color.ToUpperInvariant();
                Dark=299*(rgb>>16)+587*((rgb>>8)&255)+114*(rgb&255)<145000;
            }
        }

        public Brush Fill()
        {
            double opacity=1-Transparency/100.0;
            if (Hex!=null) return new SolidColorBrush(UI.B(Hex).Color) { Opacity=opacity };
            if (Transparency==BarFrame.DefaultTransparency)
                return new LinearGradientBrush(UI.B("#FAFFFFFF").Color,UI.B("#F5EDF4FC").Color,75);
            return new LinearGradientBrush(Colors.White,UI.B("#EDF4FC").Color,75) { Opacity=opacity };
        }
    }

    internal partial class Dock
    {
        readonly List<TextBlock> barText=new List<TextBlock>();
        readonly SolidColorBrush labelInk=new SolidColorBrush(), softInk=new SolidColorBrush(),
            accent=new SolidColorBrush(), gripInk=new SolidColorBrush(), separator=new SolidColorBrush();
        readonly DropShadowEffect textShadow=new DropShadowEffect {
            Color=Colors.Black, Opacity=.95, BlurRadius=3, ShadowDepth=1, Direction=270 };
        BarStyle previewStyle;

        TextBlock BarText(TextBlock text,Brush ink)
        {
            text.Foreground=ink;
            barText.Add(text);
            return text;
        }

        public void PreviewStyle(BarStyle style)
        {
            previewStyle=style;
            ApplyBarStyle();
        }

        void ApplyBarStyle()
        {
            var style=previewStyle ?? new BarStyle(Frame.BackgroundColor,Frame.Transparency);
            bool overWallpaper=style.Transparency>=50;
            bool light=style.Dark || overWallpaper;
            double strength=Math.Min(1,(100-style.Transparency)/97.0);
            card.Background=style.Fill();
            card.BorderBrush=new SolidColorBrush(Colors.White) {
                Opacity=strength*(style.Hex==null ? 232/255.0 : .35) };
            ((DropShadowEffect)card.Effect).Opacity=.27*strength;
            // Layered Windows skip zero-alpha pixels during hit testing.
            // Keep blank areas draggable and right-clickable even at 100%.
            canvas.Background=style.Transparency==100 ? UI.B("#01000000") : Brushes.Transparent;
            labelInk.Color=UI.B(light ? "#FFFFFF" : UI.Ink).Color;
            softInk.Color=UI.B(light ? "#F0F6FF" : style.Hex==null ? UI.Soft : "#364763").Color;
            accent.Color=UI.B(light ? "#F4F8FF" : UI.Blue).Color;
            gripInk.Color=UI.B(light ? "#DAE5FA" : "#7287AB").Color;
            separator.Color=UI.B(light ? "#80FFFFFF" : "#CCD7E8").Color;
            separator.Opacity=strength;
            foreach (var text in barText) text.Effect=overWallpaper ? textShadow : null;
            grip.Background=card.Background;
            ((Border)grip.Child).Background=accent;
        }
    }

    internal partial class Shelf
    {
        public void BarEditor()
        {
            Header("栏目外观");
            count.Text=anchorDock.Label;
            count.MaxWidth=145;
            var frame=anchorDock.Frame;
            var draft=new BarStyle(frame.BackgroundColor,frame.Transparency);
            var body=new StackPanel();
            var colorName=UI.Text("",12,UI.Soft);
            colorName.Margin=new Thickness(10,0,0,0);
            var custom=UI.ActionButton("\uE790","自选颜色",null);
            custom.Width=100; custom.Height=30;
            body.Children.Add(UI.Row(UI.HStack(UI.Text("背景颜色",13,UI.Ink,true),colorName),custom));
            var palette=new UniformGrid { Columns=8,Rows=2,Margin=new Thickness(-3,6,-3,10) };
            body.Children.Add(palette);
            var percent=UI.Text("",14,UI.Blue,true);
            body.Children.Add(UI.Row(UI.Text("背景透明度",13,UI.Ink,true),percent));
            var slider=new Slider { Style=(Style)FindResource("BarTransparencySlider"),Minimum=0,Maximum=100,Value=draft.Transparency,
                IsSnapToTickEnabled=true,TickFrequency=1,IsMoveToPointEnabled=true,
                SmallChange=1,LargeChange=10,Margin=new Thickness(3,6,3,0) };
            AutomationProperties.SetName(slider,"背景透明度");
            body.Children.Add(slider);
            var scale=new Grid { Height=26 };
            foreach (int value in new[]{0,50,100})
            {
                string label=value==0 ? "不透明" : value==50 ? "半透明" : "全透明";
                var b=UI.Button(UI.Text(label,12,UI.Soft),delegate { slider.Value=value; });
                b.HorizontalAlignment=value==0 ? HorizontalAlignment.Left :
                    value==50 ? HorizontalAlignment.Center : HorizontalAlignment.Right;
                scale.Children.Add(b);
            }
            body.Children.Add(scale);

            var reset=UI.Button(UI.Text("恢复默认",13,UI.Soft),null);
            reset.Width=78; reset.Height=36; reset.HorizontalAlignment=HorizontalAlignment.Left;
            var cancel=UI.Button(UI.Text("取消",13,UI.Ink,true),Close);
            cancel.Width=70; cancel.Height=36; cancel.Background=UI.B("#EBF1F8");
            var save=UI.Button(UI.Text("保存",13,"#FFFFFF",true),null);
            save.Width=90; save.Height=36; save.Background=UI.B(UI.Blue);
            save.Margin=new Thickness(8,0,0,0); save.IsDefault=true;
            var actions=UI.Row(reset,UI.HStack(cancel,save));
            actions.Margin=new Thickness(0,10,0,0);
            Add(actions,Edge.Bottom);
            root.Children.Add(new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });

            // A preview affects only the brushes of this dock, never its saved frame.
            Action update=delegate {
                anchorDock.PreviewStyle(draft);
                percent.Text=draft.Transparency+"%";
                colorName.Text=draft.Hex ?? "默认渐变";
                bool preset=false;
                foreach (Button button in palette.Children)
                {
                    bool selected=(string)button.Tag==draft.Hex;
                    preset|=selected;
                    button.BorderBrush=selected ? UI.B(UI.Blue) : Brushes.Transparent;
                    ((Border)button.Content).Child.Visibility=selected ? Visibility.Visible : Visibility.Hidden;
                }
                custom.BorderBrush=preset ? Brushes.Transparent : UI.B(UI.Blue);
            };
            string[] colors={ null,"#FFFFFF","#D9E9FF","#E8DFFF","#F9DEE9","#FFE4CC","#FFF1BB","#CCF3E7",
                "#171C26","#384762","#1B519A","#493B91","#883D6C","#A44232","#835626","#12665D" };
            string[] names={ "默认渐变","白色","浅蓝","浅紫","粉色","杏色","奶黄","薄荷",
                "墨黑","蓝灰","深蓝","深紫","莓紫","砖红","棕色","松绿" };
            for(int i=0;i<colors.Length;i++)
            {
                var choice=new BarStyle(colors[i],0);
                var chip=new Border { Width=30,Height=25,CornerRadius=new CornerRadius(7),
                    Background=choice.Fill(),BorderThickness=new Thickness(1),BorderBrush=UI.B("#23203659"),
                    Child=UI.Symbol("\uE73E",14,choice.Dark ? "#FFFFFF" : UI.Ink) };
                var b=UI.Button(chip,delegate {
                    draft=new BarStyle(choice.Hex,draft.Transparency); update();
                },names[i]);
                b.Tag=choice.Hex; b.Height=34; b.Margin=new Thickness(2,1,2,1);
                palette.Children.Add(b);
            }
            custom.Click+=delegate {
                var color=PickColor(draft.Hex ?? "#F6FAFE");
                if(color!=null) { draft=new BarStyle(color,draft.Transparency); update(); }
            };
            slider.ValueChanged+=delegate { draft=new BarStyle(draft.Hex,(int)Math.Round(slider.Value)); update(); };
            reset.Click+=delegate {
                draft=new BarStyle(null,BarFrame.DefaultTransparency);
                slider.Value=draft.Transparency; update();
            };
            save.Click+=delegate {
                frame.BackgroundColor=draft.Hex;
                frame.Transparency=draft.Transparency;
                app.Save(); Close();
            };
            Closed+=delegate { anchorDock.PreviewStyle(null); };
            update();
        }
    }
}
