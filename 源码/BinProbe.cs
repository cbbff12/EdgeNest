using System;
using System.IO;
using System.Threading;
using Qibian;

class BinProbe
{
    [STAThread] static void Main()
    {
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixtures");
        string token="Qibian-"+Guid.NewGuid().ToString("N");
        string doc=Path.Combine(root,token+".txt");
        string folder=Path.Combine(root,token+"-folder");
        string child=Path.Combine(folder,"check.txt");
        Console.WriteLine("Framework "+Environment.Version+" isolated fixture "+token);
        Directory.CreateDirectory(folder);
        File.WriteAllText(doc,token);
        File.WriteAllText(child,token);
        try
        {
            RecycleBin.Send(IntPtr.Zero,new[]{doc,folder});
            if (File.Exists(doc) || Directory.Exists(folder)) throw new Exception("Still present");
        }
        finally
        {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic bin=shell.NameSpace(10);
            var matches=new System.Collections.Generic.List<dynamic>();
            foreach (dynamic item in bin.Items())
            {
                string name=item.Name;
                if ((name==token || name==token+".txt" || name==token+"-folder") &&
                    String.Equals((string)item.ExtendedProperty("System.Recycle.DeletedFrom"),root,StringComparison.OrdinalIgnoreCase))
                    matches.Add(item);
            }
            Console.WriteLine("In Windows Recycle Bin: "+matches.Count);
            foreach (dynamic item in matches) item.InvokeVerb("undelete");
            for(int i=0;i<50 && (!File.Exists(doc) || !File.Exists(child));i++) Thread.Sleep(100);
            if(File.ReadAllText(doc)==token && File.ReadAllText(child)==token)
            {
                Console.WriteLine("Restored and verified both fixture contents");
                File.Delete(doc); File.Delete(child); Directory.Delete(folder,false);
            }
        }
    }
}
