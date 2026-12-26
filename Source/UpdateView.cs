using System.Diagnostics;
using System.Net.Http;
using FacetLink;
using Forms=System.Windows.Forms;
namespace Facet;

internal sealed partial class Desk
{
    private Forms.ToolStripMenuItem? updateItem;
    private PairRelease? offered;
    private bool checkingUpdate;
    private string? updateStatus;
    private string UpdateCaption=>checkingUpdate?"Checking for updates…":offered!=null?"Update to Facet "+offered.Version:"Check for updates";
    private void UpdateMessage(string message,bool refresh=true){
        updateStatus=message;
        if(updateItem!=null&&!updateItem.IsDisposed){
            updateItem.Text=UpdateCaption;
            updateItem.Enabled=!checkingUpdate;
        }
        if(refresh&&inspecting&&center.Content is ScrollViewer {Tag:"Preferences"}&&!closed&&!exiting)SettingsView();
    }
    private async Task CheckPair(bool startup=false){
        if(preview||!linked||checkingUpdate||sessionEnding||closed||exiting)return;
        checkingUpdate=true;
        string info="Checking the official GitHub release…";
        UpdateMessage(info);
        try{
            var cancel=lifetime.Token;
            // A registered maintainer may prepare a candidate independently of the player check.
            if(PublisherBridge.Enabled)
                _=Task.Run(()=>PublisherBridge.Run(startup?PublisherBridge.Mode.Startup:PublisherBridge.Mode.Manual),cancel);
            var release=await PairUpdater.Check(cancel);
            if(closed||sessionEnding||exiting)return;
            offered=release;
            if(release==null){
                info="No newer approved pair is available. "+Release.Pair;
                if(!startup)MessageBox.Show(info,"Facet updates",MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            info=$"Facet {release.Version} with Sidekick {release.Partner} is available.";
            if(startup)return; // Only a tray/settings label. Don't interrupt play.
            if(MessageBox.Show(info+$"\n\nDownload the verified pair ({release.Size/1048576.0:0} MB)? You can choose when to restart. Your settings and separate Sidekick installation stay in place.",
                "Facet updates",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var folder=PairUpdater.DirectoryName;
            var display=new Progress<int>(percent=>{
                if(!checkingUpdate||closed||exiting)return;
                string text=percent<100?"Downloading both apps · "+percent+"%":"Verifying the download…";
                if(updateItem!=null&&!updateItem.IsDisposed)updateItem.Text=text;
                if(updateText!=null)updateText.Text=text;
            });
            string file=await Task.Run(()=>PairUpdater.Download(release,folder,display,cancel),cancel);
            info="Download verified. Choose Update when you’re ready to restart the pair.";
            if(closed||sessionEnding||exiting||cancel.IsCancellationRequested)return;
            if(MessageBox.Show("Facet verified the installer and the package for both apps.\n\nRestart Facet and its paired Sidekick to install now? Choose No to keep playing and apply it later from the tray.",
                "Update ready",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            // Hold a read-only handle from the final digest check through launch.
            using var pinned=File.OpenRead(file);
            await Task.Run(()=>PairUpdater.Verify(pinned,release),cancel);
            if(closed||sessionEnding||exiting||askingExit||cancel.IsCancellationRequested)return;
            using var setup=Process.Start(PairUpdater.Authorize(release,file))??throw new IOException();
            info="Setup is waiting for this pair to exit.";
            RequestExit();
        }catch(Exception error) when(error is not OutOfMemoryException){
            if(closed||sessionEnding||exiting)return;
            info=error is HttpRequestException or OperationCanceledException?
                "GitHub is unavailable. Try again later. Your current installation is unchanged.":
                "The paired update could not be verified or started. Your current installation is unchanged.";
            if(!startup)MessageBox.Show(info,"Facet updates",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{
            checkingUpdate=false;
            if(!closed&&!sessionEnding)UpdateMessage(info);
        }
    }
    private TextBlock? updateText;
}
