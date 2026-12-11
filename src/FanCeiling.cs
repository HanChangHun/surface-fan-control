using System;
using System.IO;

// Pure arithmetic for the hash-pinned Surface fan model. This class performs
// no transport calls and does not establish that firmware obeys a ceiling.
internal sealed class FanCeiling {
    internal const int LowestRequest = 3300;
    internal const int HighestRequest = 7500;
    internal const float StopRequest = 3.0f;
    readonly double a,b,c;

    internal FanCeiling(byte[] configuration) {
        if(configuration==null||configuration.Length!=38)
            throw new InvalidDataException("팬 상한 모델의 구성 길이가 다릅니다.");
        int minimum=BitConverter.ToUInt16(configuration,4),maximum=BitConverter.ToUInt16(configuration,6);
        if(minimum!=3000||maximum!=11000||HighestRequest>maximum)
            throw new InvalidDataException("검증한 팬 RPM 구성과 다릅니다.");
        a=BitConverter.ToSingle(configuration,34);
        b=BitConverter.ToSingle(configuration,26);
        c=BitConverter.ToSingle(configuration,30);
        if(!Finite(a)||!Finite(b)||!Finite(c)||a<=0||b>=0||c<=0)
            throw new InvalidDataException("팬 상한 모델의 계수가 올바르지 않습니다.");
        double vertex=-b/(2*a),minimumModel=a*vertex*vertex+b*vertex+c;
        if(!Finite(vertex)||vertex<5||vertex>80||!Finite(minimumModel)||minimumModel<=0||minimumModel>LowestRequest)
            throw new InvalidDataException("요청 범위를 표현할 수 없는 팬 상한 모델입니다.");
        // Both endpoints must be on the increasing branch and within the
        // conservatively bounded acoustic input domain used by this model.
        Inverse(LowestRequest);
        Inverse(HighestRequest);
    }

    static bool Finite(double value){return !Double.IsNaN(value)&&!Double.IsInfinity(value);}

    internal static int RequestRpm(int rpm) {
        if(rpm<0||rpm>HighestRequest)throw new ArgumentOutOfRangeException("rpm");
        return rpm;
    }

    // The positive acoustic model cannot represent lower ceilings. Fan 2 can
    // instead use the existing stop request, which is deliberately NOT a claim
    // that a nonzero low target will be maintained. Fan 1 rejects this branch
    // at the dispatch boundary before any write.
    internal static bool RequiresStop(int rpm) {
        return RequestRpm(rpm)<LowestRequest;
    }

    internal float AcousticForRpm(int rpm) {
        if(RequiresStop(rpm))return StopRequest;
        return Inverse(rpm);
    }

    float Inverse(int rpm) {
        double discriminant=b*b-4*a*(c-rpm);
        if(!Finite(discriminant)||discriminant<0)throw new InvalidDataException("RPM 상한의 역함수를 계산할 수 없습니다.");
        double acoustic=(-b+Math.Sqrt(discriminant))/(2*a);
        if(!Finite(acoustic)||acoustic<5||acoustic>80||2*a*acoustic+b<=0)
            throw new InvalidDataException("RPM 상한이 검증한 모델 범위를 벗어납니다.");
        float result=(float)acoustic;
        if(!Finite(result)||Math.Abs(EstimatedCeiling(result)-rpm)>2)
            throw new InvalidDataException("RPM 상한 계산 오차가 허용 범위를 벗어납니다.");
        return result;
    }

    internal float EstimatedCeiling(float acoustic) {
        if(!Finite(acoustic)||acoustic<0||acoustic>80)throw new ArgumentOutOfRangeException("acoustic");
        // A near-zero command releases the override; it does NOT request zero
        // RPM. A positive input below five models a separate off-like branch,
        // StopRequest uses that separate zero-target branch. Physical stop
        // observation and thermal override remain separate from request readback.
        if(acoustic<0.1f)throw new ArgumentException("0은 상한 해제 명령이며 RPM 목표가 아닙니다.","acoustic");
        if(acoustic<5)return 0;
        double rpm=a*acoustic*acoustic+b*acoustic+c;
        if(!Finite(rpm)||rpm<0||rpm>UInt16.MaxValue)throw new InvalidDataException("팬 상한 모델 결과가 올바르지 않습니다.");
        return (float)rpm;
    }

    static byte[] TestConfiguration(float aa,float bb,float cc) {
        var bytes=new byte[38];
        Array.Copy(BitConverter.GetBytes((ushort)3000),0,bytes,4,2);
        Array.Copy(BitConverter.GetBytes((ushort)11000),0,bytes,6,2);
        Array.Copy(BitConverter.GetBytes(aa),0,bytes,34,4);
        Array.Copy(BitConverter.GetBytes(bb),0,bytes,26,4);
        Array.Copy(BitConverter.GetBytes(cc),0,bytes,30,4);
        return bytes;
    }

    internal static string PureSelfTest() {
        var one=new FanCeiling(TestConfiguration(5.0229f,-152.690002f,4381.5f));
        var two=new FanCeiling(TestConfiguration(4.4829f,-132.070007f,4221.8999f));
        foreach(int rpm in new[]{0,500,1000,3299,3300,4000,7500})
            if(RequestRpm(rpm)!=rpm)throw new Exception("Entered RPM was remapped");
        foreach(var model in new[]{one,two}){
            float previous=0;
            for(int rpm=LowestRequest;rpm<=HighestRequest;rpm+=100){
                float acoustic=model.AcousticForRpm(rpm);
                if(RequiresStop(rpm)||acoustic<=previous||Math.Abs(model.EstimatedCeiling(acoustic)-rpm)>2)
                    throw new Exception("Direct RPM ceiling monotonicity or round trip failed");
                if(FanProtocol.IsReleasedAcousticProfile(acoustic))throw new Exception("Manual request collides with released profile");
                previous=acoustic;
            }
            foreach(int rpm in new[]{0,1,500,1000,3200,3299})
                if(!RequiresStop(rpm)||model.AcousticForRpm(rpm)!=StopRequest||model.EstimatedCeiling(model.AcousticForRpm(rpm))!=0)
                    throw new Exception("Low ceiling was not explicitly mapped to the stop-request branch");
            if(model.AcousticForRpm(3300)==StopRequest||model.EstimatedCeiling(StopRequest)!=0)
                throw new Exception("Stop and lowest positive ceiling were confused");
        }
        int rejected=0;
        Action<Action> reject=delegate(Action test){try{test();}catch(ArgumentException){rejected++;}catch(InvalidDataException){rejected++;}catch(NotSupportedException){rejected++;}};
        reject(()=>RequestRpm(-1));reject(()=>RequestRpm(7501));
        reject(()=>one.EstimatedCeiling(0));reject(()=>one.EstimatedCeiling(Single.NaN));reject(()=>one.EstimatedCeiling(Single.PositiveInfinity));
        reject(()=>new FanCeiling(null));reject(()=>new FanCeiling(new byte[37]));
        reject(()=>new FanCeiling(TestConfiguration(Single.NaN,-132.07f,4221.9f)));
        reject(()=>new FanCeiling(TestConfiguration(0,-132.07f,4221.9f)));
        reject(()=>new FanCeiling(TestConfiguration(4.4829f,-132.07f,9000)));
        var incompatible=TestConfiguration(4.4829f,-132.07f,4221.9f);incompatible[6]=0;
        reject(()=>new FanCeiling(incompatible));
        if(rejected!=11)throw new Exception("Ceiling invalid input checks failed: "+rejected);
        return "PASS: direct RPM inputs; both positive ceiling models3300..7500; explicit low-cap stop-request fallback including500/1000; inverse/float32 round trips; invalid configurations; stop3 distinct from release0. Pure arithmetic; no hardware calls.";
    }
}
