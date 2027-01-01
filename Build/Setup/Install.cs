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
[assembly:AssemblyVersion("0.9.5.0")]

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
            progress(3,"Verifying the download…");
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
                    if(++done%20==0)progress(6+done*53/items.Count,"Unpacking and checking both apps…");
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
        progress(60,"Checking the destination…");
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
        int scanned=0;
        foreach(var key in items.Keys){
            if(++scanned%25==0)progress(60+scanned*11/items.Count,"Checking existing program files…");
            var path=Member(target,key);
            Require(!Directory.Exists(path),"A folder occupies a program path.\n"+path);
            if(File.Exists(path)){
                var saved=Digest(path);
                // A stopped upgrade may already have placed this exact file.
                // Accept only the published new bytes or the inventoried old ones.
                if(old.Count!=0&&items[key]==saved)continue;
                Require(old.ContainsKey(key)&&old[key]==saved,"A local program file differs. Nothing was replaced.\n"+path);
            }
            change.Add(key);
        }
        Closed(target);
        var undo=new Stack<Action>();
        try{
            int done=0;
            progress(72,"Installing Facet and Sidekick…");
            // Replace each existing file atomically. The old inventory remains
            // available through the last substitution if Windows interrupts us.
            foreach(var name in change.OrderBy(k=>k==Data?2:k==App?1:0)){
                var file=Member(target,name);
                var fresh=Member(stage,name);
                if(File.Exists(file)){
                    Require(old.ContainsKey(name)&&old[name]==Digest(file),"A program file changed during setup.");
                    var prior=Member(backup,name);
                    Directory.CreateDirectory(Path.GetDirectoryName(prior));
                    File.Replace(fresh,file,prior);
                    undo.Push(delegate{File.Replace(prior,file,fresh);});
                }else Relocate(fresh,file,undo);
                if(++done%12==0)progress(72+done*15/change.Count,"Installing Facet and Sidekick…");
#if QA
                if(done==4&&File.Exists(Path.Combine(target,"simulate-error")))throw new IOException("Simulated interruption");
#endif
            }
            progress(88,"Verifying the installed files…");
            int verified=0;
            foreach(var pair in items){
                Require(Digest(Member(target,pair.Key))==pair.Value,"Installed file failed verification.");
                if(++verified%25==0)progress(88+verified*10/items.Count,"Verifying the installed files…");
            }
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
        // Sidekick owns its roaming settings, session and browser data. Never
        // treat that directory as installable content or as a migration source.
        string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Sidekick");
#if QA
        profile=Path.Combine(Path.GetDirectoryName(Self.Location),"Sidekick");
#endif
        foreach(string candidate in new[]{target,previous}){
            if(String.IsNullOrEmpty(candidate))continue;
            string folder=Path.GetFullPath(candidate).TrimEnd('\\')+"\\";
            Require(!folder.StartsWith(profile+"\\",StringComparison.OrdinalIgnoreCase),
                "Choose an application folder outside the Sidekick profile.");
        }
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
            progress(99,"Finishing setup…");
            try{
                if(Shortcut(link,target)!=null)return "Open Facet (PoE 2) from the Start menu.";
            }catch(Exception){}
            return "Open Sidekick + Facet.exe in the folder above.";
        }catch(IOException ex){
            if(ex.InnerException!=null)cleanup=false;
            throw;
        }finally{if(cleanup)try{ClearStage(stage);}catch(Exception){}}
    }
    // Use the native Explorer picker with an editable address bar. It owns
    // the shell items only while this STA form is in the modal call.
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {
        void BindToHandler(IntPtr context,ref Guid handler,ref Guid id,out IntPtr output);
        void GetParent(out IShellItem item);
        void GetDisplayName(uint kind,out IntPtr value);
        void GetAttributes(uint mask,out uint attributes);
        void Compare(IShellItem other,uint flags,out int result);
    }
    [ComImport,Guid("D57C7288-D4AD-4768-BE02-9D969532D960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog {
        [PreserveSig]int Show(IntPtr owner);
        void SetFileTypes(uint count,IntPtr filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr sink,out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint flags);
        void GetOptions(out uint flags);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem folder);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string value);
        void GetFileName(out IntPtr value);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string value);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string value);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string value);
        void GetResult(out IShellItem item);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid type,out IShellItem result);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
    static string PickFolder(Form form,string selected,bool inspect){
        var dialog=(IFileOpenDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
        IShellItem start=null,choice=null;
        IntPtr value=IntPtr.Zero;
        try{
            uint options;
            dialog.GetOptions(out options);
            dialog.SetOptions(options|0x20|0x40|0x800|0x8|0x02000000);
            dialog.SetTitle("Choose an empty folder or the existing Facet folder");
            dialog.SetOkButtonLabel("Use this folder");
            string path=selected;
            while(!String.IsNullOrEmpty(path)&&!Directory.Exists(path))path=Path.GetDirectoryName(path);
            var id=typeof(IShellItem).GUID;
            if(!String.IsNullOrEmpty(path)){
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out start));
                dialog.SetFolder(start);
            }
            if(inspect){
                dialog.GetOptions(out options);
                Require(start!=null&&(options&0x60)==0x60,"Explorer folder selection unavailable.");
                return selected;
            }
            int result=dialog.Show(form.Handle);
            if(result==unchecked((int)0x800704C7))return null;
            Marshal.ThrowExceptionForHR(result);
            dialog.GetResult(out choice);
            choice.GetDisplayName(0x80058000,out value);
            return Marshal.PtrToStringUni(value);
        }finally{
            if(value!=IntPtr.Zero)Marshal.FreeCoTaskMem(value);
            if(choice!=null)Marshal.ReleaseComObject(choice);
            if(start!=null)Marshal.ReleaseComObject(start);
            Marshal.ReleaseComObject(dialog);
        }
    }
    // A verified download can service only its own existing pair.
    // The one-use marker binds an explicit restart to these exact bytes.
    static string UpdateTarget(string token){
        Require(Regex.IsMatch(token,@"\A[a-f0-9]{32}\z"),"Invalid request.");
        string here=Path.GetDirectoryName(Self.Location);
        string target=Path.GetFullPath(Path.Combine(here,@"..\..\.."));
        Require(!target.StartsWith(@"\\")&&target.Length>3&&target.Length<94&&
            Equal.Equals(Member(target,"Files/Local/Updates"),here)&&Existing(target),"Invalid target.");
        string marker=Member(here,"apply-"+token+".txt");
        Require(File.Exists(marker)&&new FileInfo(marker).Length==64&&Equal.Equals(File.ReadAllText(marker),Digest(Self.Location)),"Invalid package.");
        File.Delete(marker);
        const string dll="Files/Facet/Facet.dll";
        string installed=Member(target,dll);
        var version=AssemblyName.GetAssemblyName(installed).Version;
        Require(version<=Self.GetName().Version,"A newer pair is installed.");
        if(version==Self.GetName().Version){
            // Apply writes the inventory last. A power loss after replacing Facet.dll
            // can leave its new version beside the previous pair's inventory.
            // Resume only when that DLL exactly matches this verified payload.
            using(var payload=Self.GetManifestResourceStream("pair"))
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read))
            using(var list=File.OpenRead(Member(target,Data))){
                var claimed=Inventory(list);
                var incoming=Inventory(zip.GetEntry("Sidekick + Facet/"+Data).Open());
                Require(!Equal.Equals(claimed[dll],incoming[dll])&&Equal.Equals(Digest(installed),incoming[dll]),"Already updated.");
            }
        }
        return target;
    }
    static void WaitForPair(string path){
        for(int i=0;i<80;i++){
            try{Closed(path);return;}catch(IOException){Thread.Sleep(250);}
        }
        Closed(path);
    }
    sealed class Meter : Control {
        internal int Value;
        internal Meter(){DoubleBuffered=true;AccessibleName="Installation progress";AccessibleRole=AccessibleRole.ProgressBar;}
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Color.FromArgb(216,226,235));
            using(var fill=new SolidBrush(Color.FromArgb(0,122,111)))
                e.Graphics.FillRectangle(fill,0,0,Width*Value/100,Height);
        }
    }
    sealed class SetupWindow : Form {
        readonly Label title=new Label(),caption=new Label(),folder=new Label(),status=new Label(),percent=new Label(),hint=new Label();
        readonly TextBox dest=new TextBox();
        readonly Button browse=new Button(),button=new Button();
        readonly Meter bar=new Meter();
        readonly float scale;
        bool busy,done,updating,handed;
        string previous;
        int Px(int n){return (int)Math.Round(n*scale);}
        void Put(Control item,int x,int y,int width,int height,int size,bool bold){
            item.Font=new Font("Segoe UI",size*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            item.Bounds=new Rectangle(Px(x),Px(y),Px(width),Px(height));
            Controls.Add(item);
        }
        internal SetupWindow(string target,float factor,bool fromApp){
            scale=factor;handed=fromApp;AutoScaleMode=AutoScaleMode.None;
            Text=Caption;StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
            ClientSize=new Size(Px(604),Px(343));BackColor=Color.FromArgb(248,250,252);ForeColor=Color.FromArgb(27,43,61);
            var teal=Color.FromArgb(0,103,95);
            var slate=Color.FromArgb(70,87,106);
            title.Text="Facet + Sidekick";
            Put(title,26,16,321,37,25,true);
            caption.Text="Facet "+Self.GetName().Version.ToString(3)+"   /   Windows x64";
            caption.ForeColor=slate;caption.TextAlign=ContentAlignment.MiddleRight;
            Put(caption,350,21,225,28,14,false);
            folder.Text="Installation folder";Put(folder,27,69,548,23,14,true);
            dest.ReadOnly=true;dest.Text=target;dest.BackColor=Color.White;
            Put(dest,29,98,407,30,16,false);dest.TabStop=false;
            browse.Text="Choose folder";browse.Enabled=!fromApp;
            Put(browse,446,94,130,34,15,false);
            Put(status,26,157,480,32,18,true);
            percent.ForeColor=teal;percent.TextAlign=ContentAlignment.TopRight;
            Put(percent,510,157,68,32,18,true);
            Put(bar,29,195,546,16,13,false);
            hint.ForeColor=slate;
            Put(hint,27,223,548,48,15,false);
            button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;
            button.BackColor=teal;button.ForeColor=Color.White;
            Put(button,391,278,184,43,16,true);
            AcceptButton=button;ActiveControl=button;
            previous=Existing(target)?null:Legacy(Path.GetDirectoryName(Self.Location));
            Choose();
            FormClosing+=(s,e)=>{e.Cancel=busy;};
            browse.Click+=delegate{
                try{
                    string selected=PickFolder(this,dest.Text,false);
                    if(selected==null)return;
                    string source=Legacy(selected);
                    string path=source==null?selected:DefaultPath;
                    if(Existing(path))source=null;
                    previous=source;dest.Text=path;Choose();
                }catch(Exception ex){MessageBox.Show(this,ex.Message,Caption,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            button.Click+=delegate{if(done){Close();return;}Begin();};
            if(fromApp)Shown+=delegate{Begin();};
        }
        void Choose(){
            updating=Existing(dest.Text);
            button.Text=updating?"Update both":previous!=null?"Install + import":"Install both";
            Progress(0,updating?"Ready to update both apps":"Ready to install both apps");
            hint.Text=updating?"Your settings, saved items and separate Sidekick installation stay in place.":
                previous!=null?"Copy your settings and saved items from the local edition. Keep the original copy.":
                "To update a portable copy, choose the folder containing Sidekick + Facet.exe.";
        }
        internal void Progress(int value,string message){
            bar.Value=value;bar.AccessibleDescription=value+"%";bar.Invalidate();
            percent.Text=value+"%";status.Text=message;
        }
        internal void Complete(bool update,string next){
            Progress(100,update?"Facet and Sidekick updated successfully":"Facet and Sidekick installed successfully");
            status.ForeColor=Color.FromArgb(0,103,95);
            hint.Text=next;button.Text="Finish";button.Enabled=true;browse.Enabled=false;done=true;
            ActiveControl=button;
        }
        async void Begin(){
            if(busy||done)return;
            busy=true;button.Enabled=browse.Enabled=false;
            var folderPath=dest.Text;
            button.Text=updating?"Updating…":"Installing…";
            Progress(1,handed?"Waiting for the pair to close…":"Preparing setup…");
            hint.Text="Keep this window open while both apps are verified.";
            try{
                string next=await Task.Run(delegate{
                    if(handed)WaitForPair(folderPath);
                    return Run(folderPath,LinkPath,(n,msg)=>Invoke((Action)delegate{Progress(n,msg);}),previous);
                });
                Complete(updating,next);
                if(handed){
                    try{
                        Process.Start(new ProcessStartInfo(Member(folderPath,App)){WorkingDirectory=folderPath,UseShellExecute=false});
                        hint.Text="Opening the updated pair. You can close this window.";
                    }catch(Exception){hint.Text=next;}
                }
            }catch(Exception ex){
                handed=false;browse.Enabled=true;Choose();
                Progress(0,"Setup could not finish");
                hint.Text="Check the message, then retry when you are ready.";
                MessageBox.Show(this,ex.Message,Caption,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }finally{busy=false;button.Enabled=true;}
        }
#if QA
        internal void Preview(string path){
            if(!Visible){
                ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
                Location=new Point(-32000,-32000);Show();
            }
            PerformLayout();Update();
            foreach(Control item in Controls){
                Require(ClientRectangle.Contains(item.Bounds),"Control outside dialog.");
                if(item is Label&&item!=hint)
                    Require(TextRenderer.MeasureText(item.Text,item.Font).Width<=item.Width,"Cropped label "+item.Text);
                if(item==hint)
                    Require(TextRenderer.MeasureText(item.Text,item.Font,new Size(item.Width,1000),TextFormatFlags.WordBreak).Height<=item.Height,"Cropped hint");
                foreach(Control other in Controls)if(item!=other)Require(!item.Bounds.IntersectsWith(other.Bounds),"Overlapping controls "+item.Text+" / "+other.Text);
            }
            using(var bitmap=new Bitmap(Width,Height)){
                DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
                bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            }
        }
#endif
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
            if(args.Length==2&&args[0]=="--qa-pair"){
                try{
                    string folder=UpdateTarget(args[1]);
                    string area=Path.GetDirectoryName(folder);
                    Require(File.Exists(Path.Combine(area,"QA.sandbox"))&&Path.GetFileName(folder)=="Upgrade","QA only");
                    WaitForPair(folder);
                    int last=0;
                    Run(folder,Path.Combine(area,Name),delegate(int step,string text){
                        Require(step>=last&&step<100&&text.Length>0,"Invalid progress.");last=step;
                    });
                    Require(last==99,"Missing verification.");
                    return 0;
                }catch(Exception e){
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Self.Location),"failure.txt"),e.ToString());
                    return 1;
                }
            }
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
            try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#if QA
            if(args.SequenceEqual(new[]{"--preview"})){
                string dir=Path.GetDirectoryName(Self.Location);
                if(!File.Exists(Path.Combine(dir,"QA.sandbox")))return 64;
                try{
                    foreach(var scale in new int[]{100,125,150,175,200}){
                        using(var f=new SetupWindow(Path.Combine(dir,"Pair"),scale/100f,false)){
                            string stem=Path.Combine(dir,"Setup-"+scale);
                            f.Preview(stem+"-choose.png");
                            f.Progress(56,"Unpacking and checking both apps…");f.Preview(stem+"-progress.png");
                            f.Complete(false,"Open Facet (PoE 2) from the Start menu.");f.Preview(stem+"-install.png");
                            f.Complete(true,"Open Sidekick + Facet.exe in the folder above.");f.Preview(stem+"-update.png");
                            if(scale==100)PickFolder(f,dir,true);
                        }
                    }
                    return 0;
                }catch(Exception e){File.WriteAllText(Path.Combine(dir,"preview-error.txt"),e.ToString());return 1;}
            }
#endif
            bool update=args.Length==2&&args[0]=="--apply";
            if(!update&&args.Length!=0)return 64;
            string target;
            try{target=update?UpdateTarget(args[1]):Location();}
            catch(Exception){MessageBox.Show("The update could not be verified. Reopen Facet and check for updates again.",Caption);return 1;}
            float factor;
            using(var context=Graphics.FromHwnd(IntPtr.Zero))factor=Math.Max(1f,context.DpiX/96f);
            using(var form=new SetupWindow(target,factor,update))Application.Run(form);
            return 0;
        }
    }
    static bool acquired;
}
