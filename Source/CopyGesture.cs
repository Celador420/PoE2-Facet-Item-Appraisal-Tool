using System.Runtime.InteropServices;
using System.Windows.Threading;
namespace Facet;

// Pure state machine. Only one rising edge may consume a new copy. No timer reads item content by itself.
internal sealed class CopyGate
{
    private bool pressed,pending,primed;
    public bool Pending=>pending;
    private uint before,consumed;
    private long ready,expires;
    public void Reset(){pressed=pending=primed=false;}
    public enum Step{Idle,Read,NoChange}
    public Step Update(bool mod,bool key,uint serial,long tick)
    {
        if(!primed){
            before=serial;primed=true;pressed=key;
            if(key){pending=true;ready=tick+65;expires=tick+420;return Step.Idle;}
        }
        if(!mod&&!pending){pressed=false;before=serial;return Step.Idle;}
        if(!key&&!pending){pressed=false;before=serial;return Step.Idle;}
        if(mod&&key&&!pressed&&!pending){
            pressed=true;ready=tick+65;expires=tick+420;pending=true;
        }
        if(!pending||tick<ready)return Step.Idle;
        if(tick>expires){pending=false;before=serial;pressed=key;return Step.NoChange;}
        if(serial!=0&&serial!=before&&serial!=consumed){
            consumed=serial;before=serial;pending=false;pressed=key;return Step.Read;
        }
        return Step.Idle;
    }
}
internal sealed class CopyGesture:IDisposable
{
    [DllImport("user32.dll")]internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder sb,int size);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")]static extern bool CloseClipboard();
    [DllImport("user32.dll")]static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr handle);
    private readonly DispatcherTimer timer=new(DispatcherPriority.Input);
    readonly CopyTrigger trigger=new();
    CopyMode mode;
    Chord chord=Chord.Default;
    private IntPtr previous;
    private bool active;
    public Action<string?,IntPtr>? OnCopy;
    public Action? OnLeave;
    public void Enable(Preferences? p){
        timer.Stop();timer.Tick-=Tick;trigger.Reset();previous=IntPtr.Zero;active=false;
        if(p?.Overlay==true){
            mode=p.Mode;chord=p.ConfirmKey.Valid?p.ConfirmKey:Chord.Default;
            timer.Tick+=Tick;timer.Interval=TimeSpan.FromMilliseconds(100);timer.Start();
        }
    }
    static bool Down(int key)=>(GetAsyncKeyState(key)&0x8000)!=0;
    internal static bool IsTitle(string s)=>s is "Path of Exile 2" or "Path of Exile 2 (Steam)" or "Path of Exile 2 (64-bit)";
    void Tick(object? sender,EventArgs args){
        var h=GetForegroundWindow();
        if(h!=previous){
            if(active)OnLeave?.Invoke();
            trigger.Reset();previous=h;
            StringBuilder title=new(100);
            active=h!=IntPtr.Zero&&GetWindowText(h,title,title.Capacity)>0&&IsTitle(title.ToString());
            timer.Interval=TimeSpan.FromMilliseconds(active?15:150);
        }
        if(!active)return;
        // Check the configured chord and ordinary copy key only. This counter does not read copied text.
        bool ctrl=Down(0x11);
        bool hot=mode==CopyMode.Confirm&&Down(chord.KeyCode);
        int mods=(ctrl?2:0);
        if(ctrl||hot)mods|=(Down(0x12)?1:0)|(Down(0x10)?4:0)|(Down(0x5B)||Down(0x5C)?8:0);
        uint serial=GetClipboardSequenceNumber();
        var step=trigger.Poll(mode,chord,mods,Down(0x43),hot,serial,Environment.TickCount64);
        if(step==CopyGate.Step.Idle||GetForegroundWindow()!=h)return;
        OnCopy?.Invoke(step==CopyGate.Step.Read?ReadOnce(serial):null,h);
    }
    internal static string? ReadOnce(uint expected=0){
        if(!OpenClipboard(IntPtr.Zero))return null;
        try{
            if(expected!=0&&GetClipboardSequenceNumber()!=expected)return null;
            var text=GetClipboardData(13); // CF_UNICODETEXT. Never enumerate formats, clear or restore the clipboard.
            if(text==IntPtr.Zero)return null;
            ulong size=GlobalSize(text).ToUInt64();
            if(size<2||size>50000)return null;
            var p=GlobalLock(text);if(p==IntPtr.Zero)return null;
            try{
                var s=Marshal.PtrToStringUni(p,(int)(size/2));
                int end=s?.IndexOf('\0')??-1;return end>=0?s![..end]:s;
            }finally{GlobalUnlock(text);}
        }finally{CloseClipboard();}
    }
    public void Dispose()=>Enable(null);
}
