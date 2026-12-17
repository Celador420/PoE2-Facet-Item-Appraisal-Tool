using Facet;
using System.Text.Json;
using Step=Facet.CopyGate.Step;
internal static partial class QA{
    static void ShortcutChecks(){
        var trigger=new CopyTrigger();
        var mode=CopyMode.OnCopy;var shortcut=Chord.Default;
        Step Poll(long t,uint seq,int mods=0,bool c=false,bool hot=false)=>trigger.Poll(mode,shortcut,mods,c,hot,seq,t);
        void Begin(CopyMode m=CopyMode.OnCopy){mode=m;trigger=new();Poll(0,100);}
        bool Copy(bool alt=false)=>Poll(20,101,alt?3:2,true)==Step.Idle&&Poll(92,101)==Step.Read;
        Begin();Check(Copy(),"Ordinary Ctrl+C is the default");
        Begin();Check(Copy(true),"Advanced copy is also accepted by default");
        Begin(CopyMode.Advanced);Check(!Copy()&&!trigger.Pending,"Advanced mode ignores ordinary copies");
        Begin(CopyMode.Advanced);Check(Copy(true),"Advanced mode honours Ctrl+Alt+C");
        foreach(int mod in new[]{0,1,4,6,7,10}){
            Begin();Check(Poll(20,101,mod,true)==Step.Idle&&Poll(120,101)==Step.Idle&&!trigger.Pending,"Ignore unrelated C modifiers "+mod);
        }
        Begin();Poll(15,100,2,true);Check(Poll(100,100,2,true)==Step.Idle&&Poll(450,100,2,true)==Step.NoChange,"Unchanged clipboard expires");
        Begin();Poll(20,101,2,true);Check(Poll(90,101,2,true)==Step.Read&&Poll(100,102,2,true)==Step.Idle&&Poll(200,102,2,true)==Step.Idle,"One read per press even if serial changes again");
        Poll(270,102,0,true);Poll(290,103,2,true);Check(Poll(375,103,2,true)==Step.Idle&&!trigger.Pending,"Tapping Ctrl while C stays down cannot rearm");
        Poll(380,103,2);Poll(410,104,2,true);Check(Poll(510,104)==Step.Read,"Releasing C permits next check");
        trigger.Reset();Poll(50,150,2,true);Check(Poll(120,151,2,true)==Step.Idle&&!trigger.Pending,"C held on focus entry is ignored");
        Begin();Poll(10,100,2,true);trigger.Reset();Check(Poll(80,101)==Step.Idle&&!trigger.Pending,"Focus reset cancels pending capture");
        void Arm(){
            Begin(CopyMode.Confirm);Poll(20,120,2,true);Check(Poll(102,120)==Step.Idle&&trigger.Armed,"Confirmation waits, no clipboard text read on copy");
        }
        Arm();Check(Poll(150,120,0,false,true)==Step.Read&&Poll(200,120,0,false,true)==Step.Idle&&!trigger.Armed,"F7 consumes one fresh copy");
        Poll(300,120);Check(Poll(400,120,0,false,true)==Step.NoChange,"F7 cannot reread consumed copy");
        Arm();Check(Poll(180,121,0,false,true)==Step.NoChange&&!trigger.Armed,"Different clipboard cancels confirmation");
        Arm();Check(Poll(10103,120,0,false,true)==Step.NoChange&&!trigger.Armed,"Old copy refused");
        Arm();trigger.Reset();Poll(200,120);Check(Poll(260,120,0,false,true)==Step.NoChange,"Old copy cannot cross focus sessions");
        Begin(CopyMode.Confirm);Poll(10,101,3,true);Check(Poll(36,101,0,false,true)==Step.Idle&&Poll(85,101)==Step.Read&&!trigger.Armed,"Quick confirmation before clipboard settles");
        Begin(CopyMode.Confirm);Poll(10,100,2,true);Poll(55,100,0,false,true);Check(Poll(490,100)==Step.Idle&&!trigger.Armed,"Quick confirmation without copy stays closed");
        Arm();Poll(200,121,2,true);Poll(270,121);Check(Poll(320,121,0,false,true)==Step.Read,"Second fresh copy replaces first");
        shortcut=new(0x4A,6);Arm();Check(Poll(200,120,2,false,true)==Step.Idle&&Poll(220,120,6,false,true)==Step.Idle&&trigger.Armed,"Held key cannot be confirmed by toggling modifiers");
        Poll(235,120);Check(Poll(310,120,6,false,true)==Step.Read&&shortcut.Label=="Ctrl + Shift + J","User chord consumes a copy");
        Check(Chord.Default.Valid&&Chord.Default.KeyCode==0x76&&Chord.Default.Label=="F7"&&new Chord(0x39,1).Valid&&new Chord(0x7A,6).Valid,"Function key, modifier with digit");
        foreach(var c in new Chord[]{new(0x43,3),new(0x43,2),new(0x43,1),new(0x56,2),new(0x41,2),new(0x73,1),new(0x7B,0),new(0x42,8),new(0x44,0),new(0x41,4),new(0,0)})
            Check(!c.Valid,"Unsafe shortcut blocked "+c);
        var p=Preferences.Decode("""{"Overlay":true,"Market":false,"Position":3,"Seconds":4}""");
        Check(!p.Pinned&&p.CardsEnabled&&p.Mode==CopyMode.OnCopy&&p.Gesture=="Ctrl + C"&&p.Position==3&&p.Seconds==4&&!p.Market,"Earlier preferences load without losing settings");
        p.Pinned=true;p.Seconds=0;p.Mode=CopyMode.Confirm;p.ConfirmKey=shortcut;p.CardsEnabled=false;
        var q=Preferences.Decode(JsonSerializer.Serialize(p));
        Check(q.Pinned&&q.Seconds==0&&q.Mode==CopyMode.Confirm&&q.Gesture=="Ctrl + C → Ctrl + Shift + J"&&!q.CardsEnabled,"Pin, mode and custom chord round trip");
        var bad=Preferences.Decode("""{"Mode":501,"Position":-5,"Seconds":-3,"ConfirmKey":{"KeyCode":67,"Modifiers":3}}""");
        Check(bad.Mode==CopyMode.OnCopy&&bad.ConfirmKey==Chord.Default&&bad.Seconds==6&&bad.Position==0,"Invalid values reset safely");
        var a=new Analyst(C,new Market("",false)).Read(Cases["fulgent"]);
        Check(!q.Show(a),"Window only disables result cards");
        q.CardsEnabled=true;q.HighlightsOnly=true;Check(q.Show(a),"Strong pair visible even in Highlights");
        q.Overlay=false;Check(q.Gesture=="Ctrl + V"&&!q.Show(a),"Paste only disables game cards");
    }
}
