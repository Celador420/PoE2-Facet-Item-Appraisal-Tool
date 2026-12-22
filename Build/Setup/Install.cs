// Per-user, offline update of the tested Windows pair. C# 5, Windows .NET Framework.
// Only files in the embedded, checksummed release are placed. Never update stock Sidekick.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
[assembly:AssemblyTitle("Facet Setup")]
[assembly:AssemblyVersion("0.8.0.0")]

internal static class Install {
    const string App="Sidekick + Facet.exe", Data="Files/Checksums.sha256";
    const string Edition="Files/Sidekick add-on/Edition/";
    const string Name="Facet (PoE 2).lnk", Caption="Facet Setup";
    static readonly Assembly Self=Assembly.GetExecutingAssembly();
    static readonly StringComparer Equal=StringComparer.OrdinalIgnoreCase;
    static string DefaultPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","PoE2 Facet");}}
    static string LinkPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Name);}}
    static void Require(bool ok,string detail){if(!ok)throw new IOException(detail);}
    static string Hash(Stream stream){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");}
    static string Digest(string path){using(var f=File.OpenRead(path))return Hash(f);}
    static void Plain(string path){
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            if(File.Exists(p)||Directory.Exists(p))
                Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Choose a local folder without links or junctions.\n"+p);
        }
    }
    static string Member(string root,string relative){
        Require(!Path.IsPathRooted(relative)&&relative.IndexOfAny(new[]{':','\\','\n','\r'})<0&&
            !relative.Split('/').Any(s=>s==""||s.TrimEnd(' ','.')!=s),"Unsafe package path.");
        var p=Path.GetFullPath(Path.Combine(root,relative.Replace('/','\\')));
        Require(p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)&&p.Length<258,"Use a shorter installation path.");
        Plain(p);return p;
    }
    static Dictionary<string,string> Inventory(Stream stream){
        var items=new Dictionary<string,string>(Equal);
        using(var reader=new StreamReader(stream,Encoding.UTF8)){
            string line;
            while((line=reader.ReadLine())!=null){
                Require(line.Length>66&&line.Substring(64,2)=="  "&&line.Take(64).All(Uri.IsHexDigit),"Invalid installation inventory.");
                items.Add(line.Substring(66),line.Substring(0,64));
            }
        }
        foreach(var file in new[]{App,"Uninstall Facet.exe","Files/Facet/Facet.dll",Edition+"Sidekick.exe",Edition+"Sidekick.Modules.Items.dll"})
            Require(items.ContainsKey(file),"This is not a paired Facet installation.");
        return items;
    }
    static Dictionary<string,string> Unpack(string stage,Action<int,string> progress){
        const string prefix="Sidekick + Facet/";
        using(var payload=Self.GetManifestResourceStream("pair")){
            string expected;
            using(var src=new StreamReader(Self.GetManifestResourceStream("digest")))expected=src.ReadToEnd().Trim();
            Require(Hash(payload)==expected,"The download is damaged. Download Setup again.");
            payload.Position=0;
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read)){
                var entry=zip.GetEntry(prefix+Data);
                var items=Inventory(entry.Open());
                using(var data=entry.Open())items.Add(Data,Hash(data));
                Require(items.Count==zip.Entries.Count,"Incomplete package.");
                int done=0;
                foreach(var e in zip.Entries){
                    Require(e.FullName.StartsWith(prefix,StringComparison.Ordinal),"Wrong package root.");
                    var name=e.FullName.Substring(prefix.Length);
                    var path=Member(stage,name);
                    Require(items.ContainsKey(name),"Unlisted package file.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var output=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var input=e.Open())input.CopyTo(output);
                    Require(Digest(path)==items[name],"Verification failed for "+name);
                    if(++done%20==0)progress(done*65/items.Count,"Checking Facet and Sidekick…");
                }
                return items;
            }
        }
    }
    static void Closed(string target){
        foreach(var name in new[]{"Facet","Sidekick","Sidekick + Facet","Uninstall Facet"})
            foreach(var p in Process.GetProcessesByName(name))using(p){
                string path=null;
                try{path=p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                Require(path==null||!path.StartsWith(target+"\\",StringComparison.OrdinalIgnoreCase),
                    "Exit this copy of Facet and its paired Sidekick from the tray, then retry. You can leave the game open.");
            }
    }
    static void Relocate(string source,string destination,Stack<Action> undo){
        Plain(source);Plain(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Move(source,destination);
        undo.Push(delegate{File.Move(destination,source);});
    }
    static bool Existing(string target){return File.Exists(Member(target,Data))&&File.Exists(Member(target,App));}
    // Older development editions have a separate layout. Import only the three
    // user files and the one recognised local network preference on explicit
    // Install + import. Never replace a development tree or a personal file.
    static string Legacy(string selected){
        try{
            string dir=Path.GetFullPath(selected).TrimEnd('\\');
            var name=Path.GetFileName(dir);
            if(Equal.Equals(name,"Share")||Equal.Equals(name,"App 0.4"))dir=Path.GetDirectoryName(dir);
            if(String.IsNullOrEmpty(dir)||dir.StartsWith(@"\\")||dir.Length<=3)return null;
            Plain(dir);
            var dll=Member(dir,"App 0.4/Facet.dll");
            if(!File.Exists(dll)||!File.Exists(Member(dir,"App 0.4/Facet.exe"))||
                !File.Exists(Member(dir,"Sidekick add-on/Edition/Facet.local.txt"))||
                !File.Exists(Member(dir,"Sidekick add-on/Edition/Sidekick.exe")))return null;
            var identity=AssemblyName.GetAssemblyName(dll);
            return identity.Name=="Facet"&&identity.Version<=Self.GetName().Version?dir:null;
        }catch(Exception){return null;}
    }
    static void Import(string previous,string stage,string target,Dictionary<string,string> files){
        Require(Legacy(previous)==previous&&!Existing(target),"Choose your previous Facet folder again.");
        Closed(previous);
        foreach(var key in new[]{"Local/paired-keys.json","Local/settings.json","Local/saved.json",
                "Sidekick add-on/Edition/Sidekick.runtimeconfig.dev.json"}){
            var source=Member(previous,key);
            var member="Files/"+key;
            if(!File.Exists(source)||File.Exists(Member(target,member)))continue;
            if(key.EndsWith(".runtimeconfig.dev.json",StringComparison.Ordinal)){
                if(new FileInfo(source).Length>2048)continue;
                var json=Regex.Replace(File.ReadAllText(source),@"[ \t\r\n]","");
                if(!Regex.IsMatch(json,@"^\{""runtimeOptions"":\{""configProperties"":\{""System\.Net\.DisableIPv6"":(true|false)\}\}\}$"))continue;
            }
            var dest=Member(stage,member);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(source,dest,false);
            files.Add(member,Digest(dest));
        }
    }
    static void Apply(string target,string stage,Dictionary<string,string> items,string backup,Action<int,string> progress){
        var old=new Dictionary<string,string>(Equal);
        if(Existing(target)){
            var list=Member(target,Data);
            using(var file=File.OpenRead(list))old=Inventory(file);
            old.Add(Data,Digest(list));
            Require(old.Keys.All(k=>items.ContainsKey(k)),"The installed layout differs. Keep the existing folder and use a separate installation.");
            var installed=Member(target,"Files/Facet/Facet.dll");
            if(File.Exists(installed)){
                var oldVersion=AssemblyName.GetAssemblyName(installed).Version;
                Require(oldVersion<=Self.GetName().Version,"A newer version of Facet is already installed.");
            }
        }else Require(Equal.Equals(target,DefaultPath)||!Directory.Exists(target)||!Directory.EnumerateFileSystemEntries(target).Any(),
            "Choose an empty folder or the old Sidekick + Facet folder containing its launcher.");
        // Never rotate a whole directory. The private Local folder, a per-PC
        // runtime override, WebView2, stock app, profiles and extras stay put.
        var change=new List<string>();
        foreach(var key in items.Keys){
            var path=Member(target,key);
            Require(!Directory.Exists(path),"A folder occupies a program path.\n"+path);
            if(File.Exists(path)){
                var saved=Digest(path);
                Require(old.ContainsKey(key)&&old[key]==saved,"A local program file differs. Nothing was replaced.\n"+path);
                if(items[key]==saved)continue;
            }
            change.Add(key);
        }
        Closed(target);
        var undo=new Stack<Action>();
        try{
            int done=0;
            foreach(var name in change.OrderBy(k=>k==App?2:k==Data?1:0)){
                var file=Member(target,name);
                if(File.Exists(file)){
                    Require(old.ContainsKey(name)&&old[name]==Digest(file),"A program file changed during setup.");
                    Relocate(file,Member(backup,name),undo);
                }
                Relocate(Member(stage,name),file,undo);
                if(++done%20==0)progress(67+done*24/change.Count,"Installing the tested pair…");
#if QA
                if(done==4&&File.Exists(Path.Combine(target,"simulate-error")))throw new IOException("Simulated interruption");
#endif
            }
            progress(93,"Verifying installed files…");
            foreach(var pair in items)Require(Digest(Member(target,pair.Key))==pair.Value,"Installed file failed verification.");
        }catch(Exception failure){
            bool restored=true;
            while(undo.Count!=0)try{undo.Pop()();}catch(Exception){restored=false;}
            if(!restored)throw new IOException("Recovery incomplete. Keep both folders.\n"+backup+"\n"+stage,failure);
            throw;
        }
    }
    // A shell link is never followed to execute a program. Only reuse our own
    // registered target if it still has the portable package identity.
    static string Shortcut(string link,string install){
        object shell=null,lnk=null;
        try{
            Plain(link);
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            lnk=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{link});
            Type type=lnk.GetType();
            string path=(string)type.InvokeMember("TargetPath",BindingFlags.GetProperty,null,lnk,null);
            string args=(string)type.InvokeMember("Arguments",BindingFlags.GetProperty,null,lnk,null);
            if(File.Exists(link)){
                if(!Equal.Equals(Path.GetFileName(path),App)||!String.IsNullOrEmpty(args))return null;
                if(install==null)return Path.GetDirectoryName(path);
                if(!Equal.Equals(path,Member(install,App)))return null;
            }
            if(install==null)return null;
            type.InvokeMember("TargetPath",BindingFlags.SetProperty,null,lnk,new object[]{Member(install,App)});
            type.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,lnk,new object[]{install});
            type.InvokeMember("Save",BindingFlags.InvokeMethod,null,lnk,null);
            return install;
        }finally{
            if(lnk!=null)Marshal.FinalReleaseComObject(lnk);
            if(shell!=null)Marshal.FinalReleaseComObject(shell);
        }
    }
    static string Location(){
        try{
            if(Existing(DefaultPath))return DefaultPath;
            string prior=Shortcut(LinkPath,null);
            if(!String.IsNullOrEmpty(prior)&&!prior.StartsWith(@"\\")&&Existing(prior))return prior;
            string here=Path.GetDirectoryName(Self.Location);
            if(Existing(here))return here;
            var sibling=Path.Combine(here,"Sidekick + Facet");
            if(Existing(sibling))return sibling;
        }catch(Exception){}
        return DefaultPath;
    }
    static void ClearStage(string stage){
        // Only the fresh staging tree created by this invocation is eligible.
        Plain(stage);
        foreach(var file in Directory.EnumerateFiles(stage)){Plain(file);File.Delete(file);}
        foreach(var dir in Directory.EnumerateDirectories(stage))ClearStage(dir);
        Directory.Delete(stage,false);
    }
    static string Run(string path,string link,Action<int,string> progress,string previous=null){
        string target=Path.GetFullPath(path).TrimEnd('\\');
        Require(!target.StartsWith(@"\\")&&target.Length>3&&target.Length<94,"Choose a short local folder path.");
        Plain(target);Closed(target);
        if(previous!=null)Closed(previous);
        string parent=Path.GetDirectoryName(target);
        string token=Guid.NewGuid().ToString("N").Substring(0,12);
        var stage=Path.Combine(parent,".Facet-"+token);
        var backup=Path.Combine(parent,"Cleanup","Facet-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+token);
        Plain(stage);Plain(backup);
        Require(!Directory.Exists(stage)&&!Directory.Exists(backup),"Please retry setup.");
        Directory.CreateDirectory(stage);
        bool cleanup=true;
        try{
            var payload=Unpack(stage,progress);
            if(previous!=null)Import(previous,stage,target,payload);
            Apply(target,stage,payload,backup,progress);
            progress(100,"Ready");
            try{
                if(Shortcut(link,target)!=null)return "Ready. Open Facet (PoE 2) from the Start menu.";
            }catch(Exception){}
            return "Ready. Use Sidekick + Facet.exe in the folder above.";
        }catch(IOException ex){
            if(ex.InnerException!=null)cleanup=false;
            throw;
        }finally{if(cleanup)try{ClearStage(stage);}catch(Exception){}}
    }
    [STAThread] static int Main(string[] args){
        using(var gate=new Mutex(true,@"Local\Facet.Paired.Setup",out acquired)){
            if(!acquired)return 2;
            if(args.SequenceEqual(new[]{"--verify"})){
                try{
                    using(var s=Self.GetManifestResourceStream("pair"))
                    using(var r=new StreamReader(Self.GetManifestResourceStream("digest")))return Hash(s)==r.ReadToEnd().Trim()?0:1;
                }catch(Exception){return 1;}
            }
#if QA
            if(args.Length==2&&args[0]=="--qa"){
                try{
                    string dir=Path.GetDirectoryName(Self.Location);
                    Require(File.Exists(Path.Combine(dir,"QA.sandbox"))&&args[1].All(Char.IsLetterOrDigit)&&args[1].Length>0,"Use the QA directory.");
                    var previous=args[1]=="Pair"?Legacy(Path.Combine(dir,"Legacy","Share")):null;
                    if(Existing(Path.Combine(dir,args[1])))previous=null;
                    string result=Run(Path.Combine(dir,args[1]),Path.Combine(dir,Name),delegate{},previous);
                    File.WriteAllText(Path.Combine(dir,"status.txt"),result);return 0;
                }catch(Exception e){
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Self.Location),"failure.txt"),e.ToString());
                    return 1;
                }
            }
#endif
            if(args.Length!=0)return 64;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new Form{Text=Caption,ClientSize=new Size(555,228),StartPosition=FormStartPosition.CenterScreen,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,Font=new Font("Segoe UI",10),AutoScaleMode=AutoScaleMode.Dpi}){
                string target=Location();
                string previous=Existing(target)?null:Legacy(Path.GetDirectoryName(Self.Location));
                var title=new Label{Text="Facet "+Self.GetName().Version.ToString(3)+"  +  Sidekick",AutoSize=true,Location=new Point(20,15),Font=new Font("Segoe UI",16,FontStyle.Bold)};
                var label=new Label{Text="Your settings and separate Sidekick installation stay in place.",Bounds=new Rectangle(22,56,514,26)};
                var dest=new TextBox{ReadOnly=true,Text=target,Bounds=new Rectangle(24,87,391,29)};
                var browse=new Button{Text="Choose folder",Bounds=new Rectangle(419,84,112,32)};
                var bar=new ProgressBar{Bounds=new Rectangle(24,131,507,7)};
                var status=new Label{Text="Have a portable copy? Choose its folder to update it.",Bounds=new Rectangle(22,158,330,58)};
                var button=new Button{Text=Existing(target)?"Update both":"Install both",Bounds=new Rectangle(362,156,169,46)};
                Action showChoice=delegate{
                    bool installed=Existing(dest.Text);
                    button.Text=installed?"Update both":previous!=null?"Install + import":"Install both";
                    status.Text=installed?"Updates the pair in place. Local files stay here.":
                        previous!=null?"Copy settings and saved items from your local edition. Keep the old copy.":
                        "Have a portable copy? Choose its folder to update it.";
                };
                showChoice();
                bool busy=false,done=false;
                form.FormClosing+=(s,e)=>{e.Cancel=busy;};
                browse.Click+=delegate{
                    using(var pick=new FolderBrowserDialog{Description="Choose the folder containing Sidekick + Facet.exe, or a new empty folder."}){
                        if(pick.ShowDialog(form)!=DialogResult.OK)return;
                        try{
                            string source=Legacy(pick.SelectedPath);
                            var choice=source!=null?DefaultPath:pick.SelectedPath;
                            if(Existing(choice))source=null;
                            previous=source;dest.Text=choice;showChoice();
                        }
                        catch(Exception ex){MessageBox.Show(form,ex.Message,Caption);}
                    }
                };
                button.Click+=async delegate{
                    if(done){form.Close();return;}
                    busy=true;button.Enabled=browse.Enabled=false;
                    var folder=dest.Text;
                    try{
                        status.Text="Checking the download…";
                        status.Text=await Task.Run(()=>Run(folder,LinkPath,(n,msg)=>form.Invoke((Action)delegate{bar.Value=n;status.Text=msg;}),previous));
                        button.Text="Finish";done=true;
                    }catch(Exception ex){
                        status.Text="Setup could not finish.";browse.Enabled=true;
                        MessageBox.Show(form,ex.Message,Caption,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    }finally{busy=false;button.Enabled=true;}
                };
                form.Controls.AddRange(new Control[]{title,label,dest,browse,bar,status,button});
                form.AcceptButton=button;
                Application.Run(form);
            }
            return 0;
        }
    }
    static bool acquired;
}
