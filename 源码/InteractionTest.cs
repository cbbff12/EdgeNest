using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Qibian
{
    // An isolated interactive fixture. Launch requests only increment a counter.
    sealed class InteractionTest : Host
    {
        int launches;
        [STAThread] static void Main()
        {
            new InteractionTest().Run();
        }
        public override void Launch(Entry e) { launches++; Report(); }
        void Report()
        {
            Bottom.Title="栖边交互测试 · "+launches+" 次 · "+Math.Round(Bottom.Body.Width)+" × "+Math.Round(Bottom.Body.Height);
        }
        protected override void OnStartup(StartupEventArgs e)
        {
            Resources=ReadTheme();
            Files=new Storage(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"interaction"));
            Prefs=new Preferences();
            foreach(var s in new[]{"单击测试","双击测试","拖动测试","菜单测试"}) Prefs.Bottom.Add(new Entry(s,Path.Combine(Files.Root,s),true));
            Prefs.Bottom[2].IconSize=15;
            Prefs.Bottom[3].IconSize=56;
            Prefs.BottomFrame.Height=82;
            Prefs.BottomFrame.X=.12; Prefs.BottomFrame.Y=.04;
            Icons=new ShellIcons(Files);
            Side=new Dock(this,true); Bottom=new Dock(this,false);
            Layout(); Report(); Bottom.Show();
            var until=DateTime.UtcNow.AddMinutes(3);
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(400) };
            timer.Tick+=delegate { if(DateTime.UtcNow>until) Shutdown(); else Report(); };
            timer.Start();
        }
    }
}
