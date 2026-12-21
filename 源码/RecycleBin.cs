using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Qibian
{
    internal partial class Dock
    {
        Button recycleButton;
        TextBlock recycleLabel;

        void BuildRecycleButton()
        {
            var area=LayoutMap.RecycleTarget;
            if (area.IsEmpty) return;
            bool caption=area.Height>=44 && area.Width>=39;
            double size=Math.Min(28,Math.Min(area.Width-5,area.Height-(caption?18:5)));
            var content=new StackPanel { IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center };
            var bin=Catalog.RecycleBin();
            content.Children.Add(UI.Icon(bin,size,app));
            recycleLabel=BarText(UI.Text("回收站",11,UI.Ink,true),labelInk);
            recycleLabel.TextAlignment=TextAlignment.Center;
            if (caption) content.Children.Add(recycleLabel);
            recycleButton=UI.Button(content,null,"双击打开回收站\n拖入文件或文件夹可回收，拖入栏内图标只移除入口");
            recycleButton.Focusable=false;
            recycleButton.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e) {
                if (e.ChangedButton==MouseButton.Left) { e.Handled=true; app.Launch(bin); }
            };
            Put(recycleButton,area.X,area.Y,area.Width,area.Height);
        }

        internal void HighlightRecycle(bool on,bool pin=false)
        {
            if (recycleButton==null) return;
            recycleButton.Background=on ? UI.B("#58FF7358") : Brushes.Transparent;
            recycleButton.BorderBrush=on ? UI.B("#F46A4D") : Brushes.Transparent;
            recycleLabel.Text=!on ? "回收站" : pin ? "移除" : "回收";
        }

        bool OverRecycleButton(Point screen)
        {
            if (collapsed || recycleButton==null) return false;
            var local=new Point(screen.X-Body.Left-1,screen.Y-Body.Top-1);
            return LayoutMap.RecycleTarget.Contains(local) && Native.UnderCursor(Handle);
        }

        internal bool ReturnPinToLibrary(Entry item)
        {
            if (item==null || !Items.Contains(item) || !app.Prefs.RemovePin(item)) return false;
            app.Prefs.Collect(item);
            return true;
        }

        internal void RecycleFiles(string[] files)
        {
            Busy=true;
            try
            {
                RecycleBin.Send(Handle,files);
                app.Icons.Invalidate(Catalog.RecycleBin());
                Build(0);
            }
            catch (Exception ex) { app.Notify("未能完成回收\n"+ex.GetBaseException().Message); }
            finally { Busy=false; leave=DateTime.UtcNow; }
        }
    }

    // This path is exclusively for file drops from Explorer. Dock entries
    // never pass their targets to the Windows file operation.
    public static class RecycleBin
    {
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IntPtr item);

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IntPtr sink,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr hwnd);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr folder);
            void CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr folder);
            void DeleteItem(IntPtr item,[MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder,uint attrs,IntPtr name,IntPtr template,IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }

        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IProgressSink
        {
            void StartOperations();
            void FinishOperations(int result);
            void PreRenameItem(uint flags,IntPtr item,IntPtr name);
            void PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr dest);
            void PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            void PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr dest);
            void PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name);
            void PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr dest);
            [PreserveSig] int PreDeleteItem(uint flags,IntPtr item);
            void PostDeleteItem(uint flags,IntPtr item,int result,IntPtr dest);
            void PreNewItem(uint flags,IntPtr folder,IntPtr name);
            void PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attrs,int result,IntPtr dest);
            void UpdateProgress(uint total,uint done);
            void ResetTimer();
            void PauseTimer();
            void ResumeTimer();
        }

        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        internal sealed class RecycleOnly : IProgressSink
        {
            public int Completed;
            public int PreDeleteItem(uint flags,IntPtr item)
            {
                const uint TSF_DELETE_RECYCLE_IF_POSSIBLE=0x80;
                return (flags&TSF_DELETE_RECYCLE_IF_POSSIBLE)!=0 ? 0 : unchecked((int)0x80004004);
            }
            public void PostDeleteItem(uint flags,IntPtr item,int result,IntPtr dest)
            {
                if (result>=0 && dest!=IntPtr.Zero) Completed++;
            }
            public void StartOperations() {}
            public void FinishOperations(int result) {}
            public void PreRenameItem(uint flags,IntPtr item,IntPtr name) {}
            public void PostRenameItem(uint flags,IntPtr item,IntPtr name,int result,IntPtr dest) {}
            public void PreMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name) {}
            public void PostMoveItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr dest) {}
            public void PreCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name) {}
            public void PostCopyItem(uint flags,IntPtr item,IntPtr folder,IntPtr name,int result,IntPtr dest) {}
            public void PreNewItem(uint flags,IntPtr folder,IntPtr name) {}
            public void PostNewItem(uint flags,IntPtr folder,IntPtr name,IntPtr template,uint attrs,int result,IntPtr dest) {}
            public void UpdateProgress(uint total,uint done) {}
            public void ResetTimer() {}
            public void PauseTimer() {}
            public void ResumeTimer() {}
        }

        internal static string LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
                path.IndexOf(':',2)>=0 || path.IndexOf('\0')>=0)
                throw new IOException("请拖入本机磁盘上的文件或文件夹。");
            var full=Path.GetFullPath(path).TrimEnd('\\');
            if (full.Length<=3 || full.Split('\\').Any(p=>p.Equals("$Recycle.Bin",StringComparison.OrdinalIgnoreCase)) ||
                new DriveInfo(Path.GetPathRoot(full)).DriveType!=DriveType.Fixed)
                throw new IOException("这个位置不支持安全回收。");
            if (!File.Exists(full) && !Directory.Exists(full)) throw new IOException("找不到要回收的项目。");
            return full;
        }

        public static void Send(IntPtr owner,string[] paths)
        {
            var files=paths.Select(LocalPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length==0) return;
            var type=Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"));
            var op=(IFileOperation)Activator.CreateInstance(type);
            try
            {
                const uint recycleOnDelete=0x80000,addUndoRecord=0x20000000,warnOnDestruction=0x4000,
                    noErrorUI=0x400,earlyFailure=0x100000;
                op.SetOperationFlags(recycleOnDelete|addUndoRecord|warnOnDestruction|noErrorUI|earlyFailure);
                op.SetOwnerWindow(owner);
                var sink=new RecycleOnly();
                var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                foreach (var path in files)
                {
                    IntPtr item;
                    SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                    try { op.DeleteItem(item,sink); }
                    finally { Marshal.Release(item); }
                }
                op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                if (aborted || sink.Completed!=files.Length)
                    throw new IOException("部分项目未移入回收站。请检查原位置。");
            }
            finally { Marshal.FinalReleaseComObject(op); }
        }
    }
}
