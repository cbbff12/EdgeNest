using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using System.Xml.Serialization;
using Forms=System.Windows.Forms;
using Edge=System.Windows.Controls.Dock;

namespace Qibian
{
    public class FolderAppearance
    {
        [XmlAttribute] public string Target;
        [XmlAttribute] public string Color;
        [XmlAttribute] public string Symbol;
        [XmlAttribute] public string Text;

        public static string Key(string path)
        {
            return path.TrimEnd('\\','/');
        }
        public FolderAppearance Copy()
        {
            return new FolderAppearance { Target=Key(Target),Color=Color,Symbol=Symbol,Text=Text };
        }
        public static FolderAppearance Default(string path)
        {
            string target=Key(path);
            var look=new FolderAppearance { Target=target,Color="#FFDA6A",Symbol="none" };
            switch(Path.GetFileName(target).ToLowerInvariant())
            {
                case "临时文件": look.Color="#FFCB55"; look.Symbol="clock"; break;
                case "dsh": look.Color="#56B4FF"; look.Symbol="books"; break;
                case "dsh-save": look.Color="#50D1BD"; look.Symbol="save"; break;
                case "大学文件": look.Color="#B7A0FF"; look.Symbol="college"; break;
                case "codex": look.Color="#7289A9"; look.Symbol="code"; break;
            }
            return look;
        }

        internal static readonly FolderTone[] Palette={
            new FolderTone("金黄","#FFDA6A","#EAA12D"),
            new FolderTone("琥珀","#FFCB55","#E48B18"),
            new FolderTone("珊瑚","#FF8F78","#DF4847"),
            new FolderTone("玫瑰","#FF90C0","#D53682"),
            new FolderTone("浅紫","#B7A0FF","#8152DB"),
            new FolderTone("靛蓝","#939DFF","#4745CE"),
            new FolderTone("蓝色","#56B4FF","#2872EB"),
            new FolderTone("湖蓝","#4CCBE6","#017CBB"),
            new FolderTone("青绿","#50D1BD","#079682"),
            new FolderTone("草绿","#8CD66A","#308C42"),
            new FolderTone("蓝灰","#7289A9","#304665")
        };

        internal static readonly FolderMark[] Marks={
            new FolderMark("none","无图案",""),
            new FolderMark("clock","时钟","\uE823"),
            new FolderMark("books","书籍","\uE8F1"),
            new FolderMark("save","保存","\uE74E"),
            new FolderMark("college","学习","\uE82D"),
            new FolderMark("code","代码","\uE943"),
            new FolderMark("star","收藏","\uE734"),
            new FolderMark("heart","喜欢","\uEB51"),
            new FolderMark("work","工作","\uE821"),
            new FolderMark("file","文档","\uE8A5"),
            new FolderMark("photo","图片","\uE91B"),
            new FolderMark("music","音乐","\uE8D6"),
            new FolderMark("video","视频","\uE714"),
            new FolderMark("game","游戏","\uE7FC"),
            new FolderMark("tools","工具","\uE90F"),
            new FolderMark("gear","设置","\uE713"),
            new FolderMark("home","主页","\uE80F"),
            new FolderMark("pc","电脑","\uE770"),
            new FolderMark("world","网络","\uE774"),
            new FolderMark("cloud","云端","\uE753"),
            new FolderMark("download","下载","\uE896"),
            new FolderMark("pin","固定","\uE718"),
            new FolderMark("lock","锁","\uE72E"),
            new FolderMark("light","闪电","\uE945")
        };

        [XmlIgnore] internal string Mark
        {
            get { var icon=Marks.FirstOrDefault(m=>m.Id==Symbol); return icon==null ? "" : icon.Glyph; }
        }
        [XmlIgnore] internal FolderTone Tone
        {
            get
            {
                var known=Palette.FirstOrDefault(t=>t.Light==Color);
                if (known!=null) return known;
                int rgb;
                if (String.IsNullOrEmpty(Color) || Color.Length!=7 || Color[0]!='#' ||
                    !int.TryParse(Color.Substring(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out rgb))
                    return Palette[0];
                int r=rgb>>16,g=(rgb>>8)&255,b=rgb&255;
                string shade=String.Format("#{0:X2}{1:X2}{2:X2}",r*7/10,g*7/10,b*7/10);
                var tone=new FolderTone("自选颜色",Color,shade);
                if ((299*r+587*g+114*b)>178000) tone.Ink="#192B42";
                return tone;
            }
        }
    }

    internal class FolderTone
    {
        public readonly string Name,Light,Shadow;
        public string Ink="#FFFFFF";
        public FolderTone(string name,string light,string shadow) {Name=name;Light=light;Shadow=shadow;}
    }
    internal class FolderMark
    {
        public readonly string Id,Name,Glyph;
        public FolderMark(string id,string name,string glyph) {Id=id;Name=name;Glyph=glyph;}
    }

    internal partial class Shelf
    {
        void EditLibraryFolder(Entry item)
        {
            modal=true;
            try
            {
                var window=new Shelf(app,4,toSide,anchorDock) { Owner=this };
                window.FolderEditor(item);
                window.Place();
                window.Left=Left+(Width-window.Width)/2;
                window.Top=Top+(Height-window.Height)/2;
                window.ShowDialog();
            }
            finally { modal=false; if(!closed) Activate(); }
        }

        static Border Dot(FolderTone tone)
        {
            return new Border { Width=23,Height=23,CornerRadius=new CornerRadius(12),
                Background=new LinearGradientBrush(UI.B(tone.Light).Color,UI.B(tone.Shadow).Color,80) };
        }

        string PickColor(string current)
        {
            modal=true;
            try
            {
                using (var picker=new Forms.ColorDialog { FullOpen=true,AnyColor=true,
                    Color=System.Drawing.ColorTranslator.FromHtml(current) })
                {
                    if(picker.ShowDialog(new OwnerWindow(this))!=Forms.DialogResult.OK) return null;
                    return String.Format("#{0:X2}{1:X2}{2:X2}",picker.Color.R,picker.Color.G,picker.Color.B);
                }
            }
            finally { modal=false; if (!closed) Activate(); }
        }

        public void FolderEditor(Entry item)
        {
            Header("文件夹图标");
            var draft=app.Prefs.Appearance(item.Target);
            var body=new StackPanel();
            var preview=new Grid { Width=80,Height=80,Margin=new Thickness(3,0,10,0) };
            var name=UI.Text(item.Name,15,UI.Ink,true);
            var path=UI.Text(item.Target,11.5,UI.Soft);
            path.Margin=new Thickness(0,4,6,0);
            var desc=new StackPanel { VerticalAlignment=VerticalAlignment.Center,ToolTip=item.Target };
            desc.Children.Add(name); desc.Children.Add(path);
            var summary=new DockPanel();
            DockPanel.SetDock(preview,Edge.Left);
            summary.Children.Add(preview); summary.Children.Add(desc);
            body.Children.Add(new Border { Background=UI.B("#EFF4FC"),CornerRadius=new CornerRadius(14),Child=summary,
                Margin=new Thickness(0,0,0,13) });

            var colors=new UniformGrid { Rows=1, Margin=new Thickness(-3,6,-3,11) };
            var marks=new UniformGrid { Columns=8, Rows=3, Margin=new Thickness(-2,5,-2,12) };
            var colorName=UI.Text("",12,UI.Soft);
            body.Children.Add(UI.Row(UI.Text("文件夹颜色",13,UI.Ink,true),colorName));
            body.Children.Add(colors);
            var glyphName=UI.Text("",12,UI.Soft);
            body.Children.Add(UI.Row(UI.Text("图案",13,UI.Ink,true),glyphName));
            body.Children.Add(marks);

            var note=UI.Text("最多 5 个字符",11.5,UI.Soft);
            body.Children.Add(UI.Row(UI.Text("自定义字符",13,UI.Ink,true),note));
            var input=new TextBox {Text=draft.Text ?? "", Background=Brushes.Transparent,Foreground=UI.B(UI.Ink),
                FontFamily=UI.Normal,FontSize=14,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
                Padding=new Thickness(10,0,34,0),MaxLength=32};
            AutomationProperties.SetName(input,"自定义字符");
            var placeholder=UI.Text("输入汉字、字母或符号代替图案",12.5,"#8092AE");
            placeholder.Margin=new Thickness(13,0,32,0); placeholder.IsHitTestVisible=false;
            var clear=Small("\uE711","清空字符，改用所选图案",delegate { input.Clear(); input.Focus(); });
            clear.HorizontalAlignment=HorizontalAlignment.Right;
            var editor=new Grid();
            editor.Children.Add(placeholder); editor.Children.Add(input); editor.Children.Add(clear);
            var inputFrame=new Border { CornerRadius=new CornerRadius(10),BorderBrush=UI.B(UI.Line),
                BorderThickness=new Thickness(1),Background=UI.B("#F2F6FC"),Height=38,
                Child=editor,Margin=new Thickness(0,7,0,4) };
            input.GotKeyboardFocus+=delegate { inputFrame.BorderBrush=UI.B(UI.Blue); };
            input.LostKeyboardFocus+=delegate { inputFrame.BorderBrush=UI.B(UI.Line); };
            body.Children.Add(inputFrame);
            var samples=UI.HStack();
            var sampleRow=UI.Row(UI.Text("小尺寸预览",12,UI.Soft),samples);
            sampleRow.Margin=new Thickness(1,4,3,0);
            body.Children.Add(sampleRow);

            var reset=UI.Button(UI.Text("恢复默认",13,UI.Soft),null,"恢复此文件夹的默认颜色和图案");
            reset.Height=36; reset.Width=78;
            var cancel=UI.Button(UI.Text("取消",13,UI.Ink,true),Close);
            cancel.Height=36; cancel.Width=70; cancel.Background=UI.B("#EBF1F8");
            var save=UI.Button(UI.Text("保存图标",13,"#FFFFFF",true),null);
            save.Height=36; save.Width=100; save.Margin=new Thickness(8,0,0,0); save.Background=UI.B(UI.Blue);
            reset.HorizontalAlignment=HorizontalAlignment.Left;
            var actions=UI.Row(reset,UI.HStack(cancel,save));
            actions.Margin=new Thickness(0,12,0,0);
            Add(actions,Edge.Bottom);
            root.Children.Add(new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});

            var custom=UI.Button(UI.Symbol("\uE790",16,UI.Blue),null,"自选颜色…");
            Action update=delegate {
                string text=input.Text.Trim();
                bool valid;
                try
                {
                    XmlConvert.VerifyXmlChars(text);
                    valid=StringInfo.ParseCombiningCharacters(text).Length<=5 && !text.Any(Char.IsControl);
                }
                catch(XmlException) { valid=false; }
                save.IsEnabled=valid;
                note.Text=valid?"最多 5 个字符":"请输入 1 到 5 个有效字符";
                note.Foreground=UI.B(valid?UI.Soft:"#BB3B2B");
                placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                clear.Visibility=input.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
                draft.Text=valid && text.Length>0 ? text : null;
                preview.Children.Clear();
                preview.Children.Add(UI.Folder(draft,68));
                samples.Children.Clear();
                foreach(var size in new[]{16,24,32})
                {
                    var sample=UI.Folder(draft,size);
                    sample.Margin=new Thickness(16,0,0,0);
                    samples.Children.Add(sample);
                }
                var tone=draft.Tone;
                bool own=!FolderAppearance.Palette.Contains(tone);
                colorName.Text=own?tone.Light:tone.Name;
                custom.Content=own?(object)Dot(tone):UI.Symbol("\uE790",16,UI.Blue);
                foreach(Button b in colors.Children)
                {
                    bool selected=b==custom?own:b.Tag==tone;
                    b.BorderBrush=selected?UI.B(UI.Blue):Brushes.Transparent;
                    b.Background=selected?UI.B("#FFFFFF"):Brushes.Transparent;
                }
                glyphName.Text=draft.Text==null?"无图案":"自定义字符";
                foreach(Button b in marks.Children)
                {
                    var mark=(FolderMark)b.Tag;
                    bool selected=draft.Text==null && mark.Id==draft.Symbol;
                    if(selected) glyphName.Text=mark.Name;
                    b.BorderBrush=selected?UI.B("#A0BCFF"):Brushes.Transparent;
                    b.Background=UI.B(selected?UI.Tint:"#EEF3FA");
                    ((TextBlock)b.Content).Foreground=UI.B(selected?UI.Blue:"#41567B");
                }
            };

            foreach (var tone in FolderAppearance.Palette)
            {
                var swatch=UI.Button(Dot(tone),delegate { draft.Color=tone.Light; update(); },tone.Name);
                swatch.Tag=tone; swatch.Height=32;
                colors.Children.Add(swatch);
            }
            custom.Height=32;
            custom.Click+=delegate {
                var color=PickColor(draft.Tone.Light);
                if (color!=null) { draft.Color=color; update(); }
            };
            colors.Children.Add(custom);
            foreach(var mark in FolderAppearance.Marks)
            {
                var graphic=mark.Id=="none"?UI.Text("无",12.5):UI.Symbol(mark.Glyph,17);
                var choice=UI.Button(graphic,delegate {draft.Symbol=mark.Id; input.Clear(); update();},mark.Name);
                choice.Tag=mark; choice.Height=34; choice.Margin=new Thickness(2,2,2,2);
                marks.Children.Add(choice);
            }
            input.TextChanged+=delegate {update();};
            reset.Click+=delegate {draft=FolderAppearance.Default(item.Target); input.Clear(); update();};
            Action commit=delegate {
                if(!save.IsEnabled) return;
                app.Prefs.SetAppearance(draft);
                app.Changed(); Close();
            };
            save.Click+=delegate {commit();};
            input.KeyDown+=delegate(object s,KeyEventArgs e) { if(e.Key==Key.Return) {e.Handled=true;commit();} };
            update();
        }
    }
}
