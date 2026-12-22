// Windows x64. Recovery is an ordinary same-volume move, never a recursive delete.
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
[assembly:AssemblyTitle("Uninstall Facet 0.8.0")]
[assembly:AssemblyDescription("Remove this copy of Facet and its paired Sidekick")]
[assembly:AssemblyVersion("0.8.0.0")]

internal static class Remove {
    const string Caption="Uninstall Facet 0.8.0";
    static readonly string Self=Assembly.GetExecutingAssembly().Location;
    static readonly string Root=Path.GetFullPath(Path.GetDirectoryName(Self));
    static readonly string Launcher="Uninstall Facet.exe";
    static readonly Dictionary<string,string> Shipped=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static readonly List<Tuple<string,string>> Moves=new List<Tuple<string,string>>();
    static bool Portable;
    static int Changed;
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","");}
    static string Digest(string f){
        using(var sha=SHA256.Create())using(var stream=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.Read))
            return Hex(sha.ComputeHash(stream));
    }
    static string Resolve(string root,string relative){
        var p=Path.GetFullPath(Path.Combine(root,relative.Replace('/','\\')));
        if(!p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)||relative.Contains(":")||
            relative.Split('/','\\').Any(x=>x==""||x=="."||x==".."))throw new InvalidDataException("Unsafe package path.");
        return p;
    }
    static void CheckTree(string path){
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("A link or junction needs manual review. No linked folders can be removed.\n"+p);
        }
    }
    static void ReadManifest(){
        if(!Same(Path.GetFileName(Self),Launcher))throw new IOException("Keep the original file name beside the app.");
        CheckTree(Self);
        using(var s=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("items"),Encoding.UTF8)){
            Portable=s.ReadLine()=="portable";
            string row;
            while((row=s.ReadLine())!=null)Shipped.Add(row.Substring(66),row.Substring(0,64));
        }
        var anchor=Portable?"Sidekick + Facet.exe":"App 0.4/Facet.exe";
        var check=Resolve(Root,anchor);
        CheckTree(check);
        if(!File.Exists(check)||!Same(Digest(check),Shipped[anchor]))throw new IOException("Keep this uninstaller with its matching version of Facet.");
        if(Portable){
            var rows=Shipped.Concat(new[]{new KeyValuePair<string,string>(Launcher,Digest(Self))});
            string manifest=String.Concat(rows.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Value+"  "+x.Key+"\r\n"));
            using(var sha=SHA256.Create())Shipped.Add("Files/Checksums.sha256",Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(manifest))));
        }
    }
    static void CheckProcesses(){
        foreach(string name in new[]{"Facet","Sidekick","Sidekick + Facet"})foreach(var p in Process.GetProcessesByName(name))
            using(p){
                string path=null;
                try{path=p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                if(path!=null&&path.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Exit Facet and Sidekick from the tray by the clock first. Then run this file again.");
            }
    }
    static IEnumerable<Tuple<string,string>> Shortcuts(){
        var app=Resolve(Root,Portable?"Sidekick + Facet.exe":"App 0.4/Facet.exe");
        var tools=Directory.GetParent(Root).FullName;
#if QA
        string desktop=Path.Combine(tools,"Test desktop");
        string programs=tools;
#else
        string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
#endif
        foreach(string dir in (Portable?new[]{programs}:new[]{tools,desktop}))
        foreach(string stem in (Portable?new[]{"Facet (PoE 2)"}:new[]{"Sidekick + Facet","Facet - PoE 2 Appraisal"})){
            if(String.IsNullOrEmpty(dir))continue;
            string source=Path.Combine(dir,stem+".lnk");
            if(!File.Exists(source)||(File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)continue;
            object shell=null,lnk=null;
            bool matched=false;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                lnk=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{source});
                string path=(string)lnk.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,lnk,null);
                string args=(string)lnk.GetType().InvokeMember("Arguments",BindingFlags.GetProperty,null,lnk,null);
                matched=Same(path,app)&&args==(stem=="Sidekick + Facet"?"--sidekick":"");
            }catch(COMException){}
            finally{
                if(lnk!=null)Marshal.FinalReleaseComObject(lnk);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
            if(matched)yield return Tuple.Create(source,"Shortcuts/"+(Portable?"Start menu - ":dir==tools?"Tools - ":"Desktop - ")+stem+".lnk");
        }
    }
    static string Recovery(){
        var parent=Directory.GetParent(Root);
        if(!Portable&&Same(parent.Name,"PoE2 Tools"))parent=parent.Parent;
        var store=Resolve(parent.FullName,"Cleanup");
        CheckTree(store);
        var target=Resolve(store,DateTime.Now.ToString("yyyy-MM-dd HHmmss")+" Facet 0.8.0 removed "+Guid.NewGuid().ToString("N").Substring(0,6));
        if(Directory.Exists(target)||File.Exists(target))throw new IOException("Recovery location already exists.");
        return target;
    }
    static void Move(string source,string target){
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        if(Same(Path.GetPathRoot(source),Path.GetPathRoot(target)))File.Move(source,target);
        else{
            // A redirected Desktop may be on another drive. Only verified matching shortcuts can get here.
            if(!source.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))throw new IOException("Cannot change drives.");
            File.Copy(source,target,false);
            if(!Same(Digest(source),Digest(target)))throw new IOException("Shortcut backup did not verify.");
            File.Delete(source);
        }
    }
    static void Commit(string target){
        var done=new Stack<Tuple<string,string>>();
        try{
            foreach(var pair in Moves){
                var path=Resolve(target,pair.Item2);
                CheckTree(path);
                if(pair.Item1.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase))CheckTree(pair.Item1);
                Move(pair.Item1,path);
                done.Push(Tuple.Create(path,pair.Item1));
            }
        }catch{
            foreach(var entry in done)try{Move(entry.Item1,entry.Item2);}catch(Exception){}
            throw;
        }
        var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var n in Shipped.Keys)for(var d=Path.GetDirectoryName(Resolve(Root,n));!Same(d,Root);d=Path.GetDirectoryName(d))dirs.Add(d);
        foreach(var d in dirs.OrderByDescending(x=>x.Length))
            try{if(Directory.Exists(d)){CheckTree(d);Directory.Delete(d,false);}}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    [STAThread] static int Main(string[] args){
        bool dry=args.Length==1&&args[0]=="--verify";
        bool unattended=false;
#if QA
        unattended=args.Length==1&&args[0]=="--qa"&&File.Exists(Path.Combine(Root,"QA.sandbox"));
#endif
        string target=null;
        try{
            ReadManifest();
            if(!dry)CheckProcesses();
            foreach(var x in Shipped){
                var path=Resolve(Root,x.Key);
                CheckTree(path);
                if(!File.Exists(path)){if(dry)throw new IOException("Missing "+x.Key);continue;}
                if(!Same(Digest(path),x.Value)){Changed++;if(dry)throw new IOException("Changed "+x.Key);continue;}
                Moves.Add(Tuple.Create(path,x.Key));
            }
            Moves.AddRange(Shortcuts());
            Moves.Add(Tuple.Create(Self,Launcher));
            target=Recovery();
            if(dry)return 0;
            if(!unattended&&MessageBox.Show("Remove this copy of Facet and its paired Sidekick?\n\n"+Root+
                "\n\nYour saved items, settings, separate Sidekick and other files stay in place."+
                (Changed>0?"\nChanged files kept: "+Changed:"")+"\n\nProgram files move to\n"+target,Caption,MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return 0;
            CheckProcesses();
            Commit(target);
            if(!unattended)MessageBox.Show("Removed this edition. Your data stays in place.\n\nRecovery folder\n"+target,Caption,MessageBoxButtons.OK,MessageBoxIcon.Information);
            return 0;
        }catch(Exception ex){
            if(!dry&&!unattended)MessageBox.Show("Removal did not finish.\n\n"+ex.Message+(target==null?"":"\n\nCheck the recovery folder if present\n"+target),Caption,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            else Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
