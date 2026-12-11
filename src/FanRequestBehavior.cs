using System;
using System.Collections.Generic;

// A minimum request is not a target or a ceiling. Routine edits must never
// pulse the global fan state or rewrite the other fan's unchanged request.
internal static class FanRequestWriter {
    internal static void Apply(bool[] modes,int[] values,bool[] previousModes,int[] previousValues,bool globalTransition,Action transition,Action<byte,int> minimum) {
        if(modes.Length!=2||values.Length!=2||previousModes.Length!=2||previousValues.Length!=2)throw new ArgumentException("Two fans required");
        for(int i=0;i<2;i++)FanController.ToRpm(values[i]);
        if(globalTransition)transition();
        for(byte fan=1;fan<=2;fan++) {
            int i=fan-1,requested=modes[i]?0:FanController.ToRpm(values[i]),previous=previousModes[i]?0:FanController.ToRpm(previousValues[i]);
            if(globalTransition||requested!=previous)minimum(fan,requested);
        }
    }
}

internal sealed class FanFeedback {
    bool initialized,automatic;int percent,candidate=-1,samples;double changedAt;
    internal string Text="";internal bool Attention;
    internal void Reset(){initialized=false;candidate=-1;samples=0;Text="확인 중";Attention=false;}
    internal void Observe(bool auto,int value,int rpm,double seconds) {
        if(!initialized||automatic!=auto||percent!=value){initialized=true;automatic=auto;percent=value;changedAt=seconds;candidate=-1;samples=0;}
        Attention=false;
        if(auto){Text="";return;}
        if(value==0){Text="";return;}
        int request=FanController.ToRpm(value),tolerance=Math.Max(200,(int)(request*.08));
        int relation=rpm==0?-1:rpm>request+tolerance?1:rpm<request-tolerance?-1:0;
        if(candidate==relation)samples++;else{candidate=relation;samples=1;}
        if(seconds-changedAt<5||samples<3){Text="확인 중";return;}
        Text=relation>0?"요청보다 높음":relation<0?"요청보다 낮음":"요청 부근";
        Attention=relation<0;
    }
    internal static string SelfTest(){
        var events=new List<string>();Action reset=()=>events.Add("global");Action<byte,int> write=(f,r)=>events.Add(f+":"+r);
        FanRequestWriter.Apply(new[]{true,false},new[]{18,30},new[]{true,true},new[]{18,18},false,reset,write);
        if(String.Join(",",events)!="2:3300")throw new Exception("Mixed mode changed the other fan");events.Clear();
        FanRequestWriter.Apply(new[]{true,false},new[]{18,5},new[]{true,false},new[]{18,30},false,reset,write);
        if(String.Join(",",events)!="2:550")throw new Exception("Low edit triggered global state");events.Clear();
        FanRequestWriter.Apply(new[]{true,false},new[]{18,0},new[]{true,false},new[]{18,5},false,reset,write);
        if(String.Join(",",events)!="2:0")throw new Exception("Zero must only release the floor");events.Clear();
        FanRequestWriter.Apply(new[]{true,true},new[]{18,0},new[]{true,false},new[]{18,0},false,reset,write);
        if(events.Count!=0)throw new Exception("Equivalent request rewrote hardware");
        FanRequestWriter.Apply(new[]{true,false},new[]{18,5},new[]{true,false},new[]{18,5},true,reset,write);
        if(String.Join(",",events)!="global,1:0,2:550")throw new Exception("Explicit transition did not restore both requests");
        var feedback=new FanFeedback();feedback.Observe(false,15,3000,0);feedback.Observe(false,15,3000,1);feedback.Observe(false,15,3000,2);
        if(feedback.Text!="확인 중")throw new Exception("Premature speed confirmation");feedback.Observe(false,15,3000,6);
        if(feedback.Text!="요청보다 높음"||feedback.Attention)throw new Exception("3000 RPM must not confirm 1650 RPM or imply a fault");
        feedback.Observe(false,47,5173,7);feedback.Observe(false,47,5173,12);feedback.Observe(false,47,5173,13);
        if(feedback.Text!="요청 부근")throw new Exception("Near-request observation failed");
        feedback.Observe(false,100,6000,14);feedback.Observe(false,100,6000,19);feedback.Observe(false,100,6000,20);
        if(feedback.Text!="요청보다 낮음")throw new Exception("Unreachable maximum misrepresented");
        feedback.Observe(true,100,6000,21);if(feedback.Text!="")throw new Exception("Automatic mode shows request status");
        feedback.Observe(false,0,3000,22);if(feedback.Text!="")throw new Exception("Zero falsely promises stopping");
        feedback.Observe(false,1,0,23);feedback.Observe(false,1,0,28);feedback.Observe(false,1,0,29);
        if(feedback.Text!="요청보다 낮음"||!feedback.Attention)throw new Exception("Stopped fan must not confirm a positive request");
        return "PASS: mixed-mode isolation, low/zero edits without global state, explicit transition restore, settling and observed-RPM feedback. No hardware calls.";
    }
}
