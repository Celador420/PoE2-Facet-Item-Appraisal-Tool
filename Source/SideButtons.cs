using FacetLink;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Facet;

internal sealed partial class Desk
{
    const string MouseError="Mouse buttons unavailable. Use an unused F-key instead.";
    private SideButtons? sideButtons;
    private bool checkingButton;
    static bool UsesSideButton(PairKeys keys)=>keys.Full is "Mouse 4" or "Mouse 5"||keys.Quick is "Mouse 4" or "Mouse 5";
    private bool SetMouseBinding(PairKeys keys){
        if(!linked||closed||preview||!UsesSideButton(keys)){
            sideButtons?.Dispose();sideButtons=null;return true;
        }
        if(sideButtons==null&&PresentationSource.FromVisual(this) is HwndSource window)
            sideButtons=SideButtons.Attach(window,CheckButton);
        return sideButtons!=null;
    }
    private async void CheckButton(ushort flags){
        if(closed||!linked||checkingButton||applying||syncing||host==null||
            SideButtons.Action(flags,bindings) is not {} action)return;
        var target=CopyGesture.GetForegroundWindow();
        if(!Popup.TargetCurrent(target))return;
        checkingButton=true;
        try{
            var reply=await host.Control(new(action),3000);
            if(reply?.Status!=PairStatus.Ok&&linked&&!closed&&Popup.TargetCurrent(target))
                Error("The paired shortcut did not respond. Check the tray settings.");
        }finally{checkingButton=false;}
    }
}

// Subscribe only when the player chooses a side button. Ignore movement,
// keyboard input, button releases and simultaneous side-button presses.
// Windows still delivers the button normally. Leave it unassigned in game.
internal sealed class SideButtons(HwndSource window,Action<ushort> dispatch):IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Device {public ushort Page,Usage;public uint Flags;public nint Window;}
    // Windows x64 RAWINPUTHEADER + RAWMOUSE. Only the button flags are used.
    [StructLayout(LayoutKind.Explicit,Size=48)]
    struct Packet {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(28)] public ushort Buttons;
    }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterRawInputDevices(ref Device device,uint count,uint size);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint GetRawInputData(nint raw,uint command,out Packet result,ref uint bytes,uint headerSize);
    static bool Register(nint handle){
        var device=new Device{Page=1,Usage=2,Flags=handle==0?1u:0x100u,Window=handle};
        return RegisterRawInputDevices(ref device,1,(uint)Marshal.SizeOf<Device>());
    }
    internal static SideButtons? Attach(HwndSource window,Action<ushort> dispatch){
        if(nint.Size!=8||window.Handle==0||!Register(window.Handle))return null;
        var subscription=new SideButtons(window,dispatch);
        window.AddHook(subscription.Receive);
        return subscription;
    }
    internal static PairAction? Action(ushort flags,PairKeys keys)=>(flags&0x140) switch{
        0x40 when keys.Full=="Mouse 4"||keys.Quick=="Mouse 4"=>PairAction.Mouse4,
        0x100 when keys.Full=="Mouse 5"||keys.Quick=="Mouse 5"=>PairAction.Mouse5,
        _=>null
    };
    nint Receive(nint hwnd,int message,nint w,nint raw,ref bool handled){
        if(message!=0xFF)return 0;
        uint bytes=48;
        if(GetRawInputData(raw,0x10000003,out var input,ref bytes,24)==48&&input.Type==0&&(input.Buttons&0x140)!=0)
            dispatch(input.Buttons);
        return 0;
    }
    public void Dispose(){
        Register(0);
        if(!window.IsDisposed)window.RemoveHook(Receive);
    }
}
