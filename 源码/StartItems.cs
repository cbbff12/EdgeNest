using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Com=System.Runtime.InteropServices.ComTypes;

namespace Qibian
{
    // Start can offer an existing .lnk, an AppsFolder shell item, or a
    // virtual shortcut. Only actual filesystem drops can go to the bin.
    internal static class StartItems
    {
        const string Apps=@"shell:AppsFolder\";
        const string AppsId=@"::{4234D49B-0245-4DF3-B780-3893943456E1}\";
        const string ShellList="Shell IDList Array", Group="FileGroupDescriptorW", Contents="FileContents";
        static readonly string[] AppIdFormats={"AppUserModelID","ApplicationUserModelID","AppUserModelId"};
        public static bool IsApp(string value)
        {
            return value!=null && value.StartsWith(Apps,StringComparison.OrdinalIgnoreCase) &&
                value.Length>Apps.Length && value.Substring(Apps.Length).IndexOfAny(Path.GetInvalidFileNameChars())<0;
        }
        public static bool CanRead(IDataObject data)
        {
            return data.GetDataPresent(ShellList,false) || data.GetDataPresent(Group,false) ||
                AppIdFormats.Any(name=>data.GetDataPresent(name,false));
        }
        [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemArray
        {
            void BindToHandler(); void GetPropertyStore(); void GetPropertyDescriptionList(); void GetAttributes();
            void GetCount(out uint count);
            void GetItemAt(uint index,out IShellItem item);
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(); void GetParent();
            [PreserveSig] int GetDisplayName(uint kind,out IntPtr value);
        }
        [DllImport("shell32.dll")]
        static extern int SHCreateShellItemArrayFromDataObject(Com.IDataObject source,ref Guid iid,out IShellItemArray items);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string text,IntPtr ctx,ref Guid iid,out IShellItem item);
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref Com.STGMEDIUM medium);

        static string Display(IShellItem item,uint kind)
        {
            IntPtr value;
            if(item.GetDisplayName(kind,out value)!=0 || value==IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(value); }
            finally { Marshal.FreeCoTaskMem(value); }
        }
        internal static Entry FromShellName(string path,string name)
        {
            if(String.IsNullOrEmpty(path)) return null;
            if(path.StartsWith(AppsId,StringComparison.OrdinalIgnoreCase)) path=Apps+path.Substring(AppsId.Length);
            if(IsApp(path))
                return new Entry(String.IsNullOrWhiteSpace(name)?path.Substring(Apps.Length):name,path,false,"开始菜单");
            if(File.Exists(path) || Directory.Exists(path)) return Entry.FromFile(path,"开始菜单");
            return null;
        }
        static void ReadShell(Com.IDataObject source,List<Entry> result)
        {
            var iid=typeof(IShellItemArray).GUID;
            IShellItemArray items;
            if(source==null || SHCreateShellItemArrayFromDataObject(source,ref iid,out items)!=0) return;
            try
            {
                uint count; items.GetCount(out count);
                for(uint i=0;i<count;i++)
                {
                    IShellItem item; items.GetItemAt(i,out item);
                    try
                    {
                        string name=Display(item,0);
                        string parsingName=Display(item,0x80028000);
                        var entry=FromShellName(parsingName,name) ?? FromShellName(Display(item,0x80058000),name);
                        // AppsFolder also returns bare application IDs as parsing names.
                        if(entry==null) entry=InstalledApp(parsingName);
                        if(entry!=null) result.Add(entry);
                    }
                    finally { Marshal.ReleaseComObject(item); }
                }
            }
            finally { Marshal.ReleaseComObject(items); }
        }
        static byte[] Bytes(object data)
        {
            var stream=data as MemoryStream;
            return stream==null ? data as byte[] : stream.ToArray();
        }
        static Entry ReadAppId(IDataObject data,string format)
        {
            var value=data.GetData(format,false);
            var bytes=Bytes(value);
            string id=bytes==null ? value as string : Encoding.Unicode.GetString(bytes).TrimEnd('\0');
            return InstalledApp(id);
        }
        static Entry InstalledApp(string id)
        {
            if(!IsApp(Apps+id)) return null;
            var iid=typeof(IShellItem).GUID;
            IShellItem item;
            if(SHCreateItemFromParsingName(Apps+id,IntPtr.Zero,ref iid,out item)!=0) return null;
            try { return FromShellName(Apps+id,Display(item,0)); }
            finally { Marshal.ReleaseComObject(item); }
        }
        static byte[] ShortcutBytes(IDataObject data)
        {
            // Some shell sources require lindex 0 for the first virtual file.
            var source=data as Com.IDataObject;
            if(source!=null)
            {
                var format=new Com.FORMATETC {cfFormat=unchecked((short)DataFormats.GetDataFormat(Contents).Id),
                    dwAspect=Com.DVASPECT.DVASPECT_CONTENT,lindex=0,tymed=Com.TYMED.TYMED_ISTREAM};
                if(source.QueryGetData(ref format)==0)
                {
                    Com.STGMEDIUM medium;
                    source.GetData(ref format,out medium);
                    try
                    {
                        var stream=(Com.IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
                        try
                        {
                            Com.STATSTG stat; stream.Stat(out stat,1);
                            if(stat.cbSize<76 || stat.cbSize>4194304) return null;
                            var b=new byte[stat.cbSize]; stream.Seek(0,0,IntPtr.Zero);
                            stream.Read(b,b.Length,IntPtr.Zero); return b;
                        }
                        finally { Marshal.ReleaseComObject(stream); }
                    }
                    finally { ReleaseStgMedium(ref medium); }
                }
            }
            return Bytes(data.GetData(Contents,false));
        }
        static Entry ReadShortcut(IDataObject data,Storage files)
        {
            var group=Bytes(data.GetData(Group,false));
            if(group==null || group.Length<596 || BitConverter.ToUInt32(group,0)!=1) return null;
            string name=Path.GetFileName(Encoding.Unicode.GetString(group,76,520).Split('\0')[0]);
            if(!name.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) return null;
            var b=ShortcutBytes(data);
            if(b==null || b.Length<76 || b.Length>4194304 || BitConverter.ToInt32(b,0)!=76 ||
                new Guid(b.Skip(4).Take(16).ToArray())!=new Guid("00021401-0000-0000-C000-000000000046")) return null;
            var folder=Path.Combine(files.Root,"Start");
            Directory.CreateDirectory(folder);
            var path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".lnk");
            File.WriteAllBytes(path,b);
            return new Entry(Path.GetFileNameWithoutExtension(name),path,false,"开始菜单");
        }
        public static List<Entry> Read(IDataObject data,Storage files)
        {
            var result=new List<Entry>();
            if(data.GetDataPresent(ShellList,false))
            {
                try { ReadShell(data as Com.IDataObject,result); }
                catch(COMException) { }
            }
            foreach(string name in AppIdFormats)
            {
                if(result.Count!=0 || !data.GetDataPresent(name,false)) continue;
                var app=ReadAppId(data,name);
                if(app!=null) result.Add(app);
            }
            if(result.Count==0 && data.GetDataPresent(Group,false))
            {
                var entry=ReadShortcut(data,files);
                if(entry!=null) result.Add(entry);
            }
            return result;
        }
    }
}
