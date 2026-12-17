namespace Facet;
internal enum CopyMode { OnCopy, Advanced, Confirm }

// Windows virtual key plus Alt / Control / Shift. No keyboard hook or global shortcut registration.
internal readonly record struct Chord(int KeyCode,int Modifiers)
{
    internal static Chord Default=>new(0x76,0); // F7. F8 is the game's screenshot key.
    internal bool Valid=>Modifiers is >=0 and <=7&&
        (KeyCode is >=0x70 and <=0x7A&&!(KeyCode==0x73&&(Modifiers&1)!=0)||
         KeyCode is >=0x30 and <=0x39 or >=0x41 and <=0x5A && (Modifiers&3)!=0&&
         KeyCode!=0x43&&!(Modifiers==2&&KeyCode is 0x41 or 0x56 or 0x58 or 0x5A));
    internal string Label {
        get{
            if(!Valid)return Default.Label;
            var parts=new List<string>();
            if((Modifiers&2)!=0)parts.Add("Ctrl");
            if((Modifiers&1)!=0)parts.Add("Alt");
            if((Modifiers&4)!=0)parts.Add("Shift");
            parts.Add(KeyCode>=0x70?"F"+(KeyCode-0x6F):((char)KeyCode).ToString());
            return string.Join(" + ",parts);
        }
    }
    internal bool Matches(int mods,bool key)=>Valid&&key&&mods==Modifiers;
}

// A two-step shortcut remembers only the serial of a fresh native copy in this focus session.
// Never inspect the text to decide whether to arm the shortcut. One press can consume it at most once.
internal sealed class CopyTrigger
{
    internal const int WindowMs=10000;
    readonly CopyGate gate=new();
    uint armed;
    long until;
    bool held,confirmEarly,hasBaseline,copyHeld,validPress;
    internal bool Pending=>gate.Pending;
    internal bool Armed=>armed!=0;
    internal void Reset(){gate.Reset();held=confirmEarly=hasBaseline=copyHeld=validPress=false;armed=0;until=0;}
    internal CopyGate.Step Poll(CopyMode mode,Chord chord,int mods,bool cDown,bool hotDown,uint serial,long tick)
    {
        // No action for keys already held on focus entry, or on modifier changes while holding C.
        bool matchesCopy=mods==3||mods==2&&mode!=CopyMode.Advanced;
        if(!cDown||!matchesCopy)validPress=false;
        if(cDown&&!copyHeld&&hasBaseline&&matchesCopy)validPress=true;
        copyHeld=cDown;
        bool confirmKey=mode==CopyMode.Confirm&&chord.Matches(mods,hotDown);
        bool confirmPress=confirmKey&&!held&&hasBaseline;
        held=hotDown;hasBaseline=true;
        var step=gate.Update(matchesCopy,validPress,serial,tick);
        if(mode!=CopyMode.Confirm)return step;
        if(armed!=0&&(serial!=armed||tick>until))armed=0;
        if(gate.Pending){
            armed=0;
            confirmEarly|=confirmPress;
            return CopyGate.Step.Idle;
        }
        if(step==CopyGate.Step.Read){
            armed=serial;until=tick+WindowMs;
            confirmPress|=confirmEarly;
        }
        confirmEarly=false;
        if(!confirmPress)return CopyGate.Step.Idle;
        if(armed==0)return CopyGate.Step.NoChange;
        armed=0;return CopyGate.Step.Read;
    }
}
