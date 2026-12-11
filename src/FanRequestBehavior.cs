using System;
using System.Collections.Generic;

// Dispatch semantics only. The controller owns the validated device mapping:
// Auto releases a ceiling; fan 2's low-cap fallback requests a stop. These are
// distinct. A low cap does not request or promise sustained low-speed rotation.
internal static class FanCeilingWriter {
    internal static void Apply(bool[] modes,int[] values,bool[] previousModes,int[] previousValues,Action<byte,int,bool> write) {
        if(modes==null||values==null||previousModes==null||previousValues==null||modes.Length!=2||values.Length!=2||previousModes.Length!=2||previousValues.Length!=2)
            throw new ArgumentException("Two fans required");
        if(write==null)throw new ArgumentNullException("write");
        // Validate the entire request before issuing either callback.
        for(int i=0;i<2;i++){
            FanCeiling.RequestRpm(values[i]);FanCeiling.RequestRpm(previousValues[i]);
            if(i==0&&!modes[i]&&FanCeiling.RequiresStop(values[i]))
                throw new NotSupportedException("팬 1의 상한은 3,300 RPM 이상만 지원합니다.");
        }
        for(byte fan=1;fan<=2;fan++) {
            int i=fan-1;
            if(modes[i]!=previousModes[i]||(!modes[i]&&values[i]!=previousValues[i]))write(fan,values[i],modes[i]);
        }
    }
}

internal sealed class FanFeedback {
    const double SettlingSeconds=35;
    bool initialized,automatic;int requestedRpm,candidate=-1,samples;double changedAt,lastAt;
    internal string Text="";internal bool Attention;
    internal void Reset(){initialized=false;candidate=-1;samples=0;Text="확인 중";Attention=false;}
    internal void Observe(bool auto,int value,int rpm,double seconds) {
        int request=FanCeiling.RequestRpm(value);
        if(rpm<0)throw new ArgumentOutOfRangeException("rpm");
        if(Double.IsNaN(seconds)||Double.IsInfinity(seconds)||seconds<0)throw new ArgumentOutOfRangeException("seconds");
        if(!initialized||automatic!=auto||requestedRpm!=value||seconds<lastAt){initialized=true;automatic=auto;requestedRpm=value;changedAt=seconds;candidate=-1;samples=0;}
        lastAt=seconds;Attention=false;
        if(auto){Text="";return;}
        bool stopRequest=FanCeiling.RequiresStop(request);
        // Zero is a firmware cache response. A stopped sibling can stop the
        // shared sampling timer, so zero must never confirm a physical stop
        // or that a positive ceiling has actually been met.
        // Do not call a reading above the user's ceiling "within" it. The
        // wording describes the response only, not proof of fresh regulation.
        int relation=rpm==0?2:(stopRequest?1:(rpm<=request?0:1));
        if(candidate==relation)samples++;else{candidate=relation;samples=1;}
        if(seconds-changedAt<SettlingSeconds||samples<3){Text="확인 중";return;}
        Text=relation==2?"0 RPM 응답":(stopRequest?"회전 응답":(relation==0?"설정 이하 응답":"상한 초과 응답"));
        Attention=relation==1;
    }
    internal static string SelfTest(){
        var events=new List<string>();Action<byte,int,bool> write=(fan,value,auto)=>events.Add(fan+":"+value+":"+(auto?"auto":"manual"));
        FanCeilingWriter.Apply(new[]{true,false},new[]{4000,4400},new[]{true,true},new[]{4000,1000},write);
        if(String.Join(",",events)!="2:4400:manual")throw new Exception("Mixed mode changed the other fan");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{7000,1000},new[]{true,false},new[]{4000,4400},write);
        if(String.Join(",",events)!="2:1000:manual")throw new Exception("Low cap changed the automatic fan or was remapped");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{7000,500},new[]{true,false},new[]{7000,1000},write);
        if(String.Join(",",events)!="2:500:manual")throw new Exception("500 RPM cap was confused with automatic mode");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{7000,0},new[]{true,false},new[]{7000,500},write);
        if(String.Join(",",events)!="2:0:manual")throw new Exception("Zero did not remain a manual stop request");events.Clear();
        FanCeilingWriter.Apply(new[]{true,true},new[]{7000,0},new[]{true,false},new[]{7000,0},write);
        if(String.Join(",",events)!="2:0:auto")throw new Exception("Auto was confused with manual zero");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{7000,1000},new[]{true,true},new[]{7000,1000},write);
        if(String.Join(",",events)!="2:1000:manual")throw new Exception("Auto-to-low-cap transition was omitted");events.Clear();
        FanCeilingWriter.Apply(new[]{true,false},new[]{4000,1000},new[]{true,false},new[]{7000,1000},write);
        if(events.Count!=0)throw new Exception("Unchanged request rewrote hardware");
        int rejected=0;
        foreach(int invalid in new[]{-1,7501}){
            try{FanCeilingWriter.Apply(new[]{false,false},new[]{4000,invalid},new[]{true,true},new[]{4000,1000},write);}catch(ArgumentOutOfRangeException){rejected++;}
            if(events.Count!=0)throw new Exception("Invalid second request partially dispatched");
        }
        foreach(int invalidForFanOne in new[]{0,500,1000,3299}){
            try{FanCeilingWriter.Apply(new[]{false,false},new[]{invalidForFanOne,4400},new[]{true,true},new[]{4000,1000},write);}catch(NotSupportedException){rejected++;}
            if(events.Count!=0)throw new Exception("Unsupported fan 1 low cap partially dispatched");
        }
        if(rejected!=6)throw new Exception("Ceiling validation did not reject every unsupported request");
        FanCeilingWriter.Apply(new[]{false,false},new[]{3300,1000},new[]{true,false},new[]{4000,1000},write);
        if(String.Join(",",events)!="1:3300:manual")throw new Exception("Lowest supported fan 1 cap was rejected or changed fan 2");events.Clear();

        var feedback=new FanFeedback();
        feedback.Observe(false,4000,3000,0);feedback.Observe(false,4000,3000,1);feedback.Observe(false,4000,3000,34.9);
        if(feedback.Text!="확인 중"||feedback.Attention)throw new Exception("Ceiling was confirmed before settling");
        feedback.Observe(false,4000,3000,35);
        if(feedback.Text!="설정 이하 응답"||feedback.Attention)throw new Exception("RPM below a ceiling was treated as a fault");
        feedback.Observe(false,4000,4001,36);feedback.Observe(false,4000,4001,37);feedback.Observe(false,4000,4001,38);
        if(feedback.Text!="상한 초과 응답"||!feedback.Attention)throw new Exception("Reading above the exact maximum was called within the ceiling");
        feedback.Observe(false,7500,0,39);feedback.Observe(false,7500,0,74);
        if(feedback.Text!="확인 중")throw new Exception("A changed request reused old samples");
        feedback.Observe(false,7500,0,75);
        if(feedback.Text!="0 RPM 응답"||feedback.Attention)throw new Exception("Zero cache falsely confirmed a positive ceiling");
        feedback.Observe(false,1000,500,76);feedback.Observe(false,1000,500,111);feedback.Observe(false,1000,500,112);
        if(feedback.Text!="회전 응답"||!feedback.Attention)throw new Exception("A low-cap stop fallback falsely confirmed sustained low RPM");
        feedback.Observe(false,1000,0,113);feedback.Observe(false,1000,0,114);
        if(feedback.Text!="확인 중")throw new Exception("Stop observation used rotating samples");
        feedback.Observe(false,1000,0,115);
        if(feedback.Text!="0 RPM 응답"||feedback.Attention)throw new Exception("Zero cache falsely confirmed physical stopping");
        feedback.Observe(false,1000,1,115.1);feedback.Observe(false,1000,1,115.2);
        if(feedback.Text!="확인 중")throw new Exception("Nonzero readings reused zero response samples");
        feedback.Observe(false,1000,1,115.3);
        if(feedback.Text!="회전 응답"||!feedback.Attention)throw new Exception("Nonzero response after zero was not flagged");
        feedback.Observe(false,500,0,116);feedback.Observe(false,500,0,151);feedback.Observe(false,500,0,152);
        if(feedback.Text!="0 RPM 응답"||feedback.Attention)throw new Exception("500 RPM cap falsely confirmed physical stopping");
        feedback.Observe(true,500,3000,153);
        if(feedback.Text!=""||feedback.Attention)throw new Exception("Automatic mode shows manual status");
        feedback.Observe(false,0,0,154);feedback.Observe(false,0,0,155);feedback.Observe(false,0,0,156);
        if(feedback.Text!="확인 중")throw new Exception("A mode change did not reset settling");
        feedback.Reset();
        if(feedback.Text!="확인 중"||feedback.Attention)throw new Exception("Explicit observation reset failed");
        return "PASS: direct RPM ceiling dispatch, fan 2 low-cap stop fallback distinct from Auto, unsupported fan 1 lows rejected before dispatch, unchanged fan isolation, strict reported ceiling comparison, zero never proves stopping, 35-second settling and three-sample feedback. No hardware calls.";
    }
}
