using FacetLink;
using Forms=System.Windows.Forms;
using System.Windows.Threading;

namespace Facet;
internal sealed partial class Desk
{
    internal const string ShowEventName=@"Local\Facet.PoE2.Desktop.Show";
    private EventWaitHandle? restoreRequest;
    private RegisteredWaitHandle? restoreWorker;
    private Forms.NotifyIcon? tray;
    private Forms.ContextMenuStrip? trayMenu;
    private System.Drawing.Icon? trayIcon;
    private Forms.ToolStripMenuItem? exitItem;
    private bool exiting,askingExit,closed,sessionEnding;
    internal static bool ShowExisting(){
        try{
            using var e=EventWaitHandle.OpenExisting(ShowEventName);
            return e.Set();
        }catch(Exception e) when(e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException){return false;}
    }
    private void SetIdentity(){
        Title=linked?Release.Pair:Release.App+"  ·  PoE 2 Item Appraisal";
        if(tray!=null)tray.Text=Title;
        if(exitItem!=null)exitItem.Text=linked?"Exit Facet and Sidekick":"Exit Facet";
        if(editionLabel!=null)editionLabel.Text=linked?Release.Partner:"POE 2   /   ITEM APPRAISAL";
    }
    private readonly TextBlock editionLabel=Txt("",11,Dim,true);
    internal void Reveal(bool settings=false){
        if(closed||exiting||sessionEnding)return;
        ShowActivated=true;
        if(!ShowInTaskbar)ShowInTaskbar=true;
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
        if(settings)SettingsView();else UpdateIfVisible();
    }
    private void HideToTray(){
        if(tray?.Visible!=true)return;
        Hide();
        ShowInTaskbar=false;
    }
    void SetupTray(){
        try{
            trayIcon=new System.Drawing.Icon(Settings.Data("Facet.ico"),new System.Drawing.Size(32,32));
            trayMenu=new Forms.ContextMenuStrip { ShowImageMargin=false, Padding=new Forms.Padding(3) };
            void Ui(Action action){
                if(!closed&&!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Normal,action);
            }
            Forms.ToolStripMenuItem Add(string caption,Action action){
                var item=new Forms.ToolStripMenuItem(caption);
                item.Click+=(_,_)=>Ui(action);
                trayMenu.Items.Add(item);
                return item;
            }
            Add("Open "+Release.App,()=>Reveal());
            Add("Settings and shortcuts",()=>Reveal(true));
            if(linked)updateItem=Add(UpdateCaption,()=>_=CheckPair());
            if(linked&&!preview&&PublisherBridge.Enabled){
                var publisher=Add(PublisherBridge.Caption,PublisherBridge.Review);
                trayMenu.Opening+=(_,_)=>publisher.Text=PublisherBridge.Caption;
            }
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            exitItem=Add("Exit Facet",()=>RequestExit());
            tray=new Forms.NotifyIcon{Icon=trayIcon,Text=Title,ContextMenuStrip=trayMenu};
            tray.MouseClick+=(_,a)=>{if(a.Button==Forms.MouseButtons.Left)Ui(()=>Reveal());};
            SetIdentity();tray.Visible=true;
            restoreRequest=new EventWaitHandle(false,EventResetMode.AutoReset,ShowEventName);
            restoreWorker=ThreadPool.RegisterWaitForSingleObject(restoreRequest,(_,_)=>Ui(()=>Reveal()),null,Timeout.Infinite,false);
            if(Application.Current!=null)Application.Current.SessionEnding+=EndingSession;
        }catch(Exception e) when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
            DisposeTray();ShowInTaskbar=true;
            Error("Tray unavailable. Keep this window open for item checks.");
        }
    }
    private void EndingSession(object sender,SessionEndingCancelEventArgs e)=>sessionEnding=true;
    void DisposeTray(){
        if(Application.Current!=null)Application.Current.SessionEnding-=EndingSession;
        restoreWorker?.Unregister(null);restoreWorker=null;
        restoreRequest?.Dispose();restoreRequest=null;
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        trayMenu?.Dispose();trayMenu=null;trayIcon?.Dispose();trayIcon=null;
    }
    private void CloseProcess(){
        if(closed||exiting)return;
        exiting=true;
        popup?.Dismiss();
        Close();
    }
    internal async void RequestExit(){
        if(closed||exiting||askingExit||sessionEnding)return;
        if(!linked||host?.Running!=true){CloseProcess();return;}
        askingExit=true;
        try{
            // The child acknowledges the request before calling Sidekick's own Shutdown method.
            var result=await host.Control(new(PairAction.Exit),4000);
            if(closed||exiting||sessionEnding)return;
            bool stopped=result?.Status==PairStatus.Ok&&await host.WaitForStop();
            if(closed||exiting||sessionEnding)return;
            if(stopped||!host.Running){CloseProcess();return;}
            Reveal();
            Error("Exit Sidekick from its tray menu to finish. Facet will follow.");
        }finally{askingExit=false;}
    }
    internal bool ShouldHide=>!exiting&&!sessionEnding&&!closed&&tray?.Visible==true&&Application.Current?.Dispatcher.HasShutdownStarted!=true;
}
