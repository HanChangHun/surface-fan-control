using System;
using System.Collections.Generic;

// Dispatch semantics only. The controller owns the validated device mapping:
// Auto releases a ceiling; manual zero requests a stop. These are distinct.
internal static class FanCeilingWriter {
    internal static void Apply(bool[] modes,int[] values,bool[] previousModes,int[] previousValues,Action<byte,int,bool> write) {
        if(modes==null||values==null||previousModes==null||previousValues==null||modes.Length!=2||values.Length!=2||previousModes.Length!=2||previousValues.Length!=2)
            throw new ArgumentException("Two fans required");
        if(write==null)throw new ArgumentNullException("write");
        // Validate the entire request before issuing either callback.
        for(int i=0;i<2;i++){FanCeiling.RequestRpm(values[i]);FanCeiling.RequestRpm(previousValues[i]);}
        for(byte fan=1;fan<=2;fan++) {
            int i=fan-1;
            if(modes[i]!=previousModes[i]||(!modes[i]&&values[i]!=previousValues[i]))write(fan,values[i],modes[i]);
        }
    }
}

internal sealed class FanFeedback {
    const double SettlingSeconds=35;
    bool initialized,automatic;int percent,candidate=-1,samples;double changedAt,lastAt;
    internal string Text="";internal bool Attention;
    internal void Reset(){initialized=false;candidate=-1;samples=0;Text="확인 중";Attention=false;}
    internal void Observe(bool auto,int value,int rpm,double seconds) {
        int request=FanCeiling.RequestRpm(value);
        if(rpm<0)throw new ArgumentOutOfRangeException("rpm");
        if(Double.IsNaN(seconds)||Double.IsInfinity(seconds)||seconds<0)throw new ArgumentOutOfRangeException("seconds");
        if(!initialized||automatic!=auto||percent!=value||seconds<lastAt){initialized=true;automatic=auto;percent=value;changedAt=seconds;candidate=-1;samples=0;}
        lastAt=seconds;Attention=false;
        if(auto){Text="";return;}
        int tolerance=Math.Max(200,(int)(request*.08));
        // Zero is a firmware cache response. A stopped sibling can stop the
        // shared sampling timer, so zero must never confirm a physical stop
        // or that a positive ceiling has actually been met.
        int relation=rpm==0?2:(value==0?1:(rpm<=request+tolerance?0:1));
        if(candidate==relation)samples++;else{candidate=relation;samples=1;}
        if(seconds-changedAt<SettlingSeconds||samples<3){Text="확인 중";return;}
        Text=relation==2?"0 RPM 응답":(value==0?"회전 응답":(relation==0?"상한 이내":"상한 초과"));
        Attention=relation==1;
    }
    internal static string SelfTest(){
        var events=new List<string>();Action<byte,int,bool> write=(fan,value,auto)=>events.Add(fan+":"+value+":"+(auto?"auto":"manual"));
        FanCeilingWriter.Apply(new[]{true,false},new[]{18,30},new[]{true,true},new[]{18,18},write);
        if(String.Join(",",events)!="2:30:manual")throw new Exception("Mixed mode changed the other fan");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{80,1},new[]{true,false},new[]{18,30},write);
        if(String.Join(",",events)!="2:1:manual")throw new Exception("Low edit changed the automatic fan");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{80,0},new[]{true,false},new[]{80,1},write);
        if(String.Join(",",events)!="2:0:manual")throw new Exception("Zero did not remain a manual stop request");events.Clear();
        FanCeilingWriter.Apply(new[]{true,true},new[]{80,0},new[]{true,false},new[]{80,0},write);
        if(String.Join(",",events)!="2:0:auto")throw new Exception("Auto was confused with manual zero");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{80,0},new[]{true,true},new[]{80,0},write);
        if(String.Join(",",events)!="2:0:manual")throw new Exception("Auto-to-stop transition was omitted");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{18,0},new[]{true,false},new[]{80,0},write);
        if(events.Count!=0)throw new Exception("Unchanged request rewrote hardware");
        bool rejected=false;
        try{FanCeilingWriter.Apply(new[]{false,false},new[]{20,101},new[]{true,true},new[]{18,18},write);}catch(ArgumentOutOfRangeException){rejected=true;}
        if(!rejected||events.Count!=0)throw new Exception("Invalid second request partially dispatched");

        var feedback=new FanFeedback();
        feedback.Observe(false,1,3000,0);feedback.Observe(false,1,3000,1);feedback.Observe(false,1,3000,34.9);
        if(feedback.Text!="확인 중"||feedback.Attention)throw new Exception("Ceiling was confirmed before settling");
        feedback.Observe(false,1,3000,35);
        if(feedback.Text!="상한 이내"||feedback.Attention)throw new Exception("RPM below a ceiling was treated as a fault");
        feedback.Observe(false,100,0,36);feedback.Observe(false,100,0,71);
        if(feedback.Text!="확인 중")throw new Exception("A changed request reused old samples");
        feedback.Observe(false,100,0,72);
        if(feedback.Text!="0 RPM 응답"||feedback.Attention)throw new Exception("Zero cache falsely confirmed a positive ceiling");
        feedback.Observe(false,1,4400,73);feedback.Observe(false,1,4400,108);feedback.Observe(false,1,4400,109);
        if(feedback.Text!="상한 초과"||!feedback.Attention)throw new Exception("Unmet ceiling was not flagged");
        feedback.Observe(false,0,3000,110);feedback.Observe(false,0,3000,145);feedback.Observe(false,0,3000,146);
        if(feedback.Text!="회전 응답"||!feedback.Attention)throw new Exception("A nonzero response falsely confirmed a stop");
        feedback.Observe(false,0,0,147);feedback.Observe(false,0,0,148);
        if(feedback.Text!="확인 중")throw new Exception("Stop observation used rotating samples");
        feedback.Observe(false,0,0,149);
        if(feedback.Text!="0 RPM 응답"||feedback.Attention)throw new Exception("Zero cache falsely confirmed physical stopping");
        feedback.Observe(false,0,1,149.1);feedback.Observe(false,0,1,149.2);
        if(feedback.Text!="확인 중")throw new Exception("Nonzero readings reused zero response samples");
        feedback.Observe(false,0,1,149.3);
        if(feedback.Text!="회전 응답"||!feedback.Attention)throw new Exception("Nonzero response after zero was not flagged");
        feedback.Observe(true,0,3000,150);
        if(feedback.Text!=""||feedback.Attention)throw new Exception("Automatic mode shows manual status");
        feedback.Observe(false,0,0,151);feedback.Observe(false,0,0,152);feedback.Observe(false,0,0,153);
        if(feedback.Text!="확인 중")throw new Exception("A mode change did not reset settling");
        feedback.Reset();
        if(feedback.Text!="확인 중"||feedback.Attention)throw new Exception("Explicit observation reset failed");
        return "PASS: independent ceiling dispatch, manual zero distinct from Auto, unchanged fan isolation, validation before dispatch, 35-second settling and three-sample ceiling/stop feedback. No hardware calls.";
    }
}
