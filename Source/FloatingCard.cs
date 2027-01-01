using System.Windows.Threading;
using FacetLink;
using System.Runtime.InteropServices;
namespace Facet;

internal readonly record struct CardArea(int Left,int Top,int Right,int Bottom,int Width,int Height)
{
    internal int DeltaX=>Max(0,Right-Left-Width);
    internal int DeltaY=>Max(0,Bottom-Top-Height);
    internal (int X,int Y) ClampPoint(int x,int y)=>(Clamp(x,Left,Left+DeltaX),Clamp(y,Top,Top+DeltaY));
    internal (int X,int Y) Place(Preferences p,int margin)=>p.Moved?
        (Left+(int)Round(p.CardX!.Value*DeltaX),Top+(int)Round(p.CardY!.Value*DeltaY)):
        ClampPoint(p.Position%2==0?Left+margin:Right-Width-margin,p.Position<2?Top+margin:Bottom-Height-margin);
    internal void Remember(Preferences p,int x,int y){
        var at=ClampPoint(x,y);
        p.CardX=DeltaX>0?(at.X-Left)/(double)DeltaX:0;
        p.CardY=DeltaY>0?(at.Y-Top)/(double)DeltaY:0;
    }
}
// The body is a separate transparent-to-input layered window. Only the title strip
// handles mouse input, and that strip responds MA_NOACTIVATE to WM_MOUSEACTIVATE.
internal sealed class Popup:Window
{
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetStyle(IntPtr hwnd,int index,IntPtr value);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr w,uint flags);
    [StructLayout(LayoutKind.Sequential)]struct R{public int L,T,Rt,B;}
    [StructLayout(LayoutKind.Sequential)]struct MI{public int size;public R screen,work;public int flags;}
    [StructLayout(LayoutKind.Sequential)]struct Pt{public int X,Y;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr mon,ref MI info);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out Pt point);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder sb,int size);
    internal static bool TargetCurrent(IntPtr w){
        if(w==0||CopyGesture.GetForegroundWindow()!=w)return false;
        StringBuilder s=new(108);
        return GetWindowText(w,s,s.Capacity)>0&&CopyGesture.IsTitle(s.ToString());
    }
    readonly DispatcherTimer timer=new();
    readonly DispatcherTimer watch=new(DispatcherPriority.Input);
    readonly Action? save;
    readonly Action? changed;
    internal Window? Strip{get;private set;}
    private Result? item;
    private Preferences? pref;
    private bool dragging,suspended,example;
    private long quoteFor,quoteDeadline,mapExpiry;
    private MapQuote? visibleMap;
    private string? quoteWarning;
    internal bool WaitingForPrice=>quoteFor!=0;
    internal bool UpdateAsk(nint from,AskUpdate result){
        if(!result.Valid||quoteFor==0||quoteFor!=result.For||from!=target||item==null||pref==null)return false;
        if(result.State==AskState.MapAsks&&item.Map==null||item.Map!=null&&result.State is not
           (AskState.MapAsks or AskState.Failed or AskState.TimedOut or AskState.Busy))return false;
        // Never show, activate or move a window on a price response. The title strip
        // and its drag and pin state stay intact even when the game loses focus.
        quoteFor=0;
        if(result.Map is {Main:not null} price){
            visibleMap=price;
            mapExpiry=Environment.TickCount64+(MapQuote.Lifetime-price.AgeSeconds)*1000L;
        }
        var panel=Cards.QuickBody(item,quoteWarning,result);
        panel.LayoutTransform=new ScaleTransform(zoom,zoom);
        Content=panel;
        if(!dragging)StartTimer();
        return true;
    }
    private Pt origin;
    private int anchorX,anchorY,x,y,barH,pxW,pxH;
    private double zoom=1;
    private CardArea area;
    private IntPtr target;
    internal bool Held=>pref?.CardPinned==true;
    internal (int X,int Y) At=>(x,y);
    internal bool Timed=>timer.IsEnabled;
    internal static nint MouseGuard(nint hwnd,int message,nint w,nint l,ref bool handled){
        if(message==0x21){handled=true;return 3;}
        return 0;
    }
    static void Setup(Window window,bool pass){
        window.ShowInTaskbar=false;window.WindowStyle=WindowStyle.None;
        window.ResizeMode=ResizeMode.NoResize;window.AllowsTransparency=true;
        window.ShowActivated=false;window.Topmost=true;window.IsHitTestVisible=!pass;
        window.Focusable=false;window.Background=Brushes.Transparent;
        window.SizeToContent=SizeToContent.WidthAndHeight;window.UseLayoutRounding=true;
        window.FontFamily=Face;window.WindowStartupLocation=WindowStartupLocation.Manual;
        window.SourceInitialized+=(_,_)=>{
            IntPtr hwnd=new WindowInteropHelper(window).Handle;
            SetStyle(hwnd,-20,(IntPtr)(GetStyle(hwnd,-20).ToInt64()|0x08000000L|0x80L|(pass?0x20L:0L)));
            if(!pass)HwndSource.FromHwnd(hwnd)?.AddHook(MouseGuard);
        };
    }
    public Popup(Action? save=null,Action? changed=null){
        this.save=save;this.changed=changed;
        Setup(this,true);
        timer.Tick+=(_,_)=>{if(Strip?.IsMouseOver!=true&&!dragging)Dismiss();};
        watch.Tick+=(_,_)=>Follow();
        Closed+=(_,_)=>{timer.Stop();watch.Stop();Strip?.Close();Strip=null;};
    }
    void StopWatch(){watch.Stop();timer.Stop();dragging=false;suspended=false;quoteFor=0;mapExpiry=0;visibleMap=null;quoteWarning=null;}
    public void Dismiss(){
        StopWatch();
        if(IsVisible)Hide();if(Strip?.IsVisible==true)Strip.Hide();
        item=null;pref=null;target=0;Content=null;
        if(Strip!=null)Strip.Content=null;
    }
    public void Leave(){
        if(example)return;
        if(!Held||item==null){Dismiss();return;}
        Suspend();
    }
    void Suspend(){
        if(dragging)EndDrag();
        suspended=true;
        if(IsVisible)Hide();if(Strip?.IsVisible==true)Strip.Hide();
    }
    // A pinned card can outlive a quote. Age the displayed aggregate without
    // asking Sidekick for new data, moving the card or extending its lifetime.
    internal void AgeMap(long tick){
        if(visibleMap==null||item==null)return;
        if(tick>=mapExpiry){
            visibleMap=null;
            mapExpiry=0;
        }else{
            int age=MapQuote.Lifetime-(int)((mapExpiry-tick+999)/1000);
            if(age/60<=visibleMap.AgeSeconds/60)return;
            visibleMap=visibleMap with{AgeSeconds=age};
        }
        var panel=Cards.QuickBody(item,quoteWarning,new(1,AskState.MapAsks,Map:visibleMap??new(MapRead.Expired)));
        panel.LayoutTransform=new ScaleTransform(zoom,zoom);
        Content=panel;
    }
    void Follow(){
        if(!IsWindow(target)){Dismiss();return;}
        AgeMap(Environment.TickCount64);
        if(WaitingForPrice&&Environment.TickCount64>=quoteDeadline)UpdateAsk(target,new(quoteFor,AskState.TimedOut));
        if(example&&Opacity!=0&&CopyGesture.GetForegroundWindow()!=target){Dismiss();return;}
        if(!example&&!TargetCurrent(target)){
            if(!suspended)Leave();
            return;
        }
        if(suspended){
            suspended=false;
            if(pref!=null&&Content is FrameworkElement e)Display(e,target,pref,true);
            return;
        }
        if(!dragging)return;
        if((GetAsyncKeyState(1)&0x8000)==0||!GetCursorPos(out Pt p)){EndDrag();return;}
        DragTo(p.X,p.Y);
    }
    void StartDrag(){
        if(!GetCursorPos(out Pt current))return;
        BeginDrag(current.X,current.Y);
    }
    internal void BeginDrag(int cursorX,int cursorY){
        if(pref==null||item==null||!IsVisible)return;
        origin=new Pt{X=cursorX,Y=cursorY};anchorX=x;anchorY=y;
        timer.Stop();dragging=true;watch.Interval=TimeSpan.FromMilliseconds(15);
    }
    internal void DragTo(int cursorX,int cursorY){
        if(!dragging)return;
        (x,y)=area.ClampPoint(anchorX+cursorX-origin.X,anchorY+cursorY-origin.Y);
        Position();
    }
    internal void EndDrag(){
        if(!dragging||pref==null)return;
        dragging=false;watch.Interval=TimeSpan.FromMilliseconds(100);
        area.Remember(pref,x,y);save?.Invoke();StartTimer();changed?.Invoke();
    }
    internal void FlipPin(){
        if(pref==null||item==null)return;
        pref.CardPinned=!pref.CardPinned;
        if(!pref.CardPinned&&pref.Seconds==0)pref.Seconds=6;
        SetBar();
        StartTimer();save?.Invoke();changed?.Invoke();
    }
    void SetBar(){
        if(Strip==null||item==null||pref==null)return;
        var bar=Cards.QuickBar(item,pref.CardPinned,FlipPin,Dismiss,StartDrag,example);
        bar.LayoutTransform=new ScaleTransform(zoom,zoom);
        Strip.Content=bar;
    }
    void StartTimer(){
        timer.Stop();
        if(pref==null||pref.CardPinned||WaitingForPrice)return;
        int seconds=example?10:pref.Seconds;
        if(seconds>0){timer.Interval=TimeSpan.FromSeconds(seconds);timer.Start();}
    }
    static void Move(Window win,int left,int top,int width,int height){
        var h=new WindowInteropHelper(win).EnsureHandle();
        SetWindowPos(h,new IntPtr(-1),left,top,width,height,0x0010|0x0200);
    }
    void Position(){
        Move(this,x,y+barH,pxW,pxH);
        if(Strip!=null&&barH>0)Move(Strip,x,y,pxW,barH);
    }
    bool Display(FrameworkElement panel,IntPtr targetWindow,Preferences settings,bool interactive){
        MI info=new(){size=Marshal.SizeOf<MI>()};
        if(!GetMonitorInfo(MonitorFromWindow(targetWindow,2),ref info))return false;
        var r=info.work;
        double scale=Max(1,GetDpiForWindow(targetWindow)/96d);
        panel.LayoutTransform=Transform.Identity;
        panel.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double w=panel.DesiredSize.Width,h=panel.DesiredSize.Height;
        var header=interactive?65:0;
        zoom=Max(.1,Min(1,Min((r.Rt-r.L-8)/(Max(1,w)*scale),(r.B-r.T-8)/(Max(1,h+header)*scale))));
        panel.LayoutTransform=new ScaleTransform(zoom,zoom);
        pxW=(int)Round(w*scale*zoom);pxH=(int)Round(h*scale*zoom);
        barH=(int)Round(header*scale*zoom);
        area=new(r.L,r.T,r.Rt,r.B,pxW,pxH+barH);
        (x,y)=area.Place(settings,(int)Round(24*scale));
        Content=panel;
        if(interactive){
            if(Strip==null){Strip=new Window();Setup(Strip,false);}
            Strip.Opacity=Opacity;SetBar();
        }
        Position();
        Show();
        if(interactive)Strip!.Show();
        Position();
        return true;
    }
    public void Appraise(Result a,IntPtr targetWindow,Preferences settings,string? warning=null,bool sample=false,long waitFor=0){
        StopWatch();item=a;pref=settings;target=targetWindow;example=sample;
        quoteFor=waitFor;quoteDeadline=Environment.TickCount64+9500;quoteWarning=warning;
        AskUpdate? quote=WaitingForPrice?new(waitFor,AskState.Waiting):null;
        if(!Display(Cards.QuickBody(a,warning,quote),targetWindow,settings,true)){Dismiss();return;}
        watch.Interval=TimeSpan.FromMilliseconds(100);watch.Start();
        StartTimer();
    }
    public void Present(FrameworkElement panel,IntPtr targetWindow,Preferences settings,bool temporary=false){
        Dismiss();target=targetWindow;example=false;
        if(!Display(panel,targetWindow,settings,false))return;
        int seconds=temporary?4:settings.Seconds;
        if(seconds>0){timer.Interval=TimeSpan.FromSeconds(seconds);timer.Start();}
        watch.Interval=TimeSpan.FromMilliseconds(100);watch.Start();
    }
}
