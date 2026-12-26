using Keen.VRage.Library.Mathematics;
namespace HaxWings.Game;

internal sealed partial record Device(string Name,bool Large,Guid Composition,Guid Client,Guid[] Models,bool Mini=false)
{
    static readonly Vector3 Origin=new(.125f,.125f,.125f);
    public bool Chute=>Name=="Chute";
    public bool Glider=>Name.StartsWith("Glide",StringComparison.Ordinal)||Swept;
    public bool Swept=>Name.StartsWith("Delta",StringComparison.Ordinal);
    public int Side=>Name.EndsWith("L",StringComparison.Ordinal)?-1:1;
    public int Sections=>Glider?Models.Length-3:0; // sections, blade, shutter, housing
    public Guid Housing=>Models[^1];
    public bool Shutter(int i)=>Glider&&i>=2*Sections;
    const float DoorPhase=.18f;
    // Outboard skin edge minus the 250 mm half-case. The shutters and the
    // first 12 mm of internal panel travel do not contribute to exposed span.
    public int SpanMm=>Glider?Sections*426-12:0;
    public float LengthMetres(float t)=>MathF.Round(Math.Max(0,Sections*426*Extension(t)-12))/1000f;
    public float StrokeAt(int mm)=>mm<=0?0:mm>=SpanMm?1:
        DoorPhase+(1-DoorPhase)*(mm+12)/(Sections*426);
    public float Destination(WingLimits limits,float stroke,int order){
        float lo=StrokeAt(limits.MinMm),hi=StrokeAt(limits.MaxMm);
        return order>0?hi:order<0?lo:Math.Clamp(stroke,lo,hi);
    }
    public float Extension(float t)=>Glider?Math.Clamp((t-DoorPhase)/(1-DoorPhase),0,1):t;
    public int Parts=>Gear?Wheels+LegParts+Doors:Glider?2*Sections+2:1;
    public Guid Model(int i)=>Models[Gear?GearModel(i):Shutter(i)?Sections+1:Glider?Math.Min(i,Sections):i];
    public string Size=>Large?"large":Mini?"small":"medium";
    public Canopy CanopySpec=>Large?Canopy.Large:Mini?Canopy.Small:Canopy.Medium;
    // AABB bounds are inclusive. Collapse only the hatch-normal axis to
    // the single adjacent layer, preserving the entire rotated door footprint.
    internal static (Vector3I Min,Vector3I Max) HatchLayer(Vector3I lo,Vector3I hi,Vector3I up){
        if(up.X!=0)lo.X=hi.X=up.X>0?hi.X+1:lo.X-1;
        if(up.Y!=0)lo.Y=hi.Y=up.Y>0?hi.Y+1:lo.Y-1;
        if(up.Z!=0)lo.Z=hi.Z=up.Z>0?hi.Z+1:lo.Z-1;
        return (lo,hi);
    }
    internal static Quaternion CanopyRotation(Vector3 n,float inflation){
        // The reefed canopy launches along local +Y. Blend into the slipstream
        // while filling, keeping the lines on the exposed side of the hatch.
        if(inflation<=.4f)return Quaternion.Identity;
        if(n.Y<.52f){
            float horizontal=MathF.Sqrt(n.X*n.X+n.Z*n.Z);
            if(horizontal<.001f)return Quaternion.Identity;
            float radial=MathF.Sqrt(1-.52f*.52f)/horizontal;
            n=new(n.X*radial,.52f,n.Z*radial);
        }
        float scale=MathF.Sqrt(2*(1+Math.Clamp(n.Y,-1,1)));
        var trailing=new Quaternion(n.Z/scale,0,-n.X/scale,scale*.5f);
        float t=Math.Clamp((inflation-.4f)/.4f,0,1);
        return Quaternion.Slerp(Quaternion.Identity,trailing,t*t*(3-2*t));
    }
    public string? Mate=>Name switch{
        "GlideL" or "GlideR" or "DeltaL" or "DeltaR" or "TipL" or "TipR" or "SweepL" or "SweepR"
            =>Name[..^1]+(Side<0?"R":"L"),
        "RakeMainGear" or "SideMainGear"=>Name.Replace("Main","Left"),
        "RakeLeftGear" or "SideLeftGear"=>Name.Replace("Left","Main"),
        _=>null
    };
    public float Chord=>Glider?(Large?4:Mini?1.5f:2.5f):Name=="Tail"?(Large?2:1):Large?4:Mini?1:2;
    public float BladeDepth=>Chord*(Glider?.177f:Name.StartsWith("Sweep",StringComparison.Ordinal)?.16f:.23f);
    public float BladeSpan=>Glider?.422f:(Mini?1:Name=="Tail"?(Large?4:2):Large?5:2.5f)-.006f;
    public int NoseSegments=>BladeDepth>.4f?6:10;
    // SE2 stores (Pitch, Yaw, RollRight - RollLeft) in ControlData, already
    // in grid space. CockpitInputHandler negates all three for the gyro target.
    public static float PilotMix(Vector3 torque,Vector3 raw,int mode,Quaternion? reference=null){
        var command=-raw;
        if(mode is >=1 and <=3&&reference is {} cockpit){
            var inverse=Quaternion.Conjugate(cockpit);
            command=Vector3.Transform(command,inverse);
            torque=Vector3.Transform(torque,inverse);
        }
        return Mix(torque,command,mode);
    }
    public static float Mix(Vector3 torque,Vector3 command,int mode){
        if(mode==4)return 0;
        float norm=Math.Max(.3f,torque.Length());
        float input=mode switch{
            1=>command.X*torque.X,2=>command.Z*torque.Z,3=>command.Y*torque.Y,
            _=>Vector3.Dot(command,torque)};
        float trim=mode==5?.4363323f:mode==6?.9090256f:0;
        return Math.Clamp(trim+input/norm,-1f,1f);
    }
    public float Hinge=>Glider?Chord*(.37f-.177f*.5f):Chord*.5f-BladeDepth;
    public float SurfaceLimit(float stroke){
        if(!Glider)return .48f;
        float span=LengthMetres(stroke);
        if(span==0)return 0;
        return .48f*Math.Min(span/.25f,1);
    }
    public float BladeTurn(int stage,float stroke,float turn){
        if(!Glider)return turn;
        // The innermost blade overlaps the case by 10 mm even at full span.
        // Keep the whole stack within the aperture while nested. Once the
        // 422 mm blades separate on 426 mm centers the others can turn freely.
        float clear=MathF.Asin(MathF.Min(1,.15f/BladeDepth));
        float free=stage==1?0:Math.Clamp((Extension(stroke)*.426f-.422f)/.004f,0,1);
        float limited=Math.Clamp(turn,-clear,clear);
        return limited+(turn-limited)*free;
    }
    public Vector3 ControlTorque(Vector3 position,Quaternion orientation,Vector3 com,float stroke){
        float x=Glider?Side*(.25f+LengthMetres(stroke)*.5f):0;
        var arm=position+Vector3.Transform(new Vector3(.125f+x,.125f,.125f+Hinge+BladeDepth*.25f),orientation)-com;
        return Vector3.Cross(arm,Vector3.Transform(Vector3.UnitY,orientation));
    }
    public double BladeArea(int stage,float t){
        t=Extension(t);
        double outboard=(stage*.426+.025)*t+.422*.5-.25;
        return BladeDepth*Math.Clamp(Math.Min(outboard,.426*t),0,.422);
    }
    public Section Panel(int stage,float t)=>FlightMath.Panel(Large,Swept,Side,stage,Extension(t),Mini);
    public (Vector3 Offset,Quaternion Rotation) Pose(int i,float t,float steering=0,float compression=0){
        if(Gear)return GearPose(i,t,steering,compression);
        if(Shutter(i)){
            int sign=i==2*Sections?1:-1;
            var pivot=new Vector3(Side*.245f,sign*.2095f,0);
            var rotation=Roll(sign*Side*Math.Clamp(t/DoorPhase,0,1)*MathF.PI*.5f);
            var center=Vector3.Transform(new Vector3(0,-sign*.1045f,0),rotation);
            return (Origin+pivot+center,sign>0?rotation:rotation*Roll(MathF.PI));
        }
        if(i<Sections){
            var s=Panel(i+1,t);
            return (Origin+new Vector3((float)s.Offset,0,(float)s.Sweep),Quaternion.Identity);
        }
        steering=BladeTurn(i-Sections+1,t,steering);
        t=Extension(t);
        float x=Glider?Side*((i-Sections+1)*.426f+.025f)*t:0;
        var q=Quaternion.CreateFromAxisAngle(Vector3.UnitX,steering);
        // Layer the nested skins in their housing to avoid coplanar faces.
        float layer=Glider?(i-Sections-(Sections-1)*.5f)*.0025f*(1-t):0;
        return (Origin+new Vector3(x,layer,Hinge)+Vector3.Transform(new Vector3(0,0,BladeDepth*.5f),q),q);
    }
    // Closed placement uses the whole case. Once mounted, five walls leave
    // the deployment face open for the two independently hinged shutters.
    public IEnumerable<Vector3[]> CaseWalls(){
        Vector3[] Wall(float x,float y,float z,float width,float height,float depth){
            var center=Origin+new Vector3(x,y,z);
            return (from a in new[]{-1,1} from b in new[]{-1,1} from c in new[]{-1,1}
                select center+new Vector3(width*a,height*b,depth*c)*.5f).ToArray();
        }
        foreach(int sign in new[]{-1,1}){
            yield return Wall(0,sign*.232f,0,.5f,.036f,Chord);
            yield return Wall(0,0,sign*(Chord*.5f-.018f),.48f,.428f,.036f);
        }
        yield return Wall(-Side*.245f,0,0,.01f,.428f,Chord);
    }
    public IEnumerable<Vector3> Hull(int i){
        if(Gear){
            foreach(var point in GearHull(i))yield return point;
            yield break;
        }
        if(Shutter(i)){
            foreach(float x in new[]{-.005f,.005f})
                foreach(float y in new[]{-.1045f,.1045f})
                    foreach(float z in new[]{Chord*.5f-.04f,.04f-Chord*.5f})yield return new(x,y,z);
            yield break;
        }
        if(i>=Sections){
            float r=Glider?.038f:.069f;
            foreach(float sign in new[]{-1f,1f}){
                float x=sign*BladeSpan*.5f;
                yield return new(x,.006f,BladeDepth*.5f);
                yield return new(x,-.006f,BladeDepth*.5f);
                for(int k=NoseSegments;k>=0;k--){
                    float a=k*MathF.PI/NoseSegments;
                    yield return new(x,r*MathF.Cos(a),-BladeDepth*.5f-r*MathF.Sin(a));
                }
            }
            yield break;
        }
        var p=Panel(i+1,0);
        float span=(float)p.Span;
        float chord=(float)p.Chord;
        float height=.72f-.46f*(i+1)/Sections;
        foreach(int sign in new[]{-1,1})
            foreach(var (u,h) in new[]{(0f,.038f),(.035f,.136f),(.13f,.202f),(.24f,.239f),(.53f,.239f),(1f,.039f/height)})
                foreach(int face in new[]{-1,1})
                    yield return new(sign*span*.5f,h*height*face,chord*(u-.5f));
    }
    public int Obstruction(float from,float to,Func<int,float,bool> clear,int minimumSteps=1){
        // The fold now finishes before the final telescoping stage.
        float reach=Gear?Scale*(FixedGear?.9f:Raked?18f:7f):Glider?(Sections*.426f+.025f)/(1-DoorPhase):BladeDepth;
        int steps=Math.Max(minimumSteps,(int)MathF.Ceiling(MathF.Abs(to-from)*reach/.025f));
        if(Gear){
            // The last fifth of a retractable gear cycle covers the entire
            // telescope stroke. Bound sweep spacing at the peak eased speed.
            float span=FixedGear?MathF.Abs(to-from):
                MathF.Abs(Math.Max(to,Deployed)-Math.Max(from,Deployed))/(1-Deployed);
            steps=Math.Max(steps,(int)MathF.Ceiling(span*1.5f*Travel*Scale/.025f));
        }
        for(int s=1;s<=steps;s++)
            for(int i=0;i<Parts;i++)
                if(!clear(i,from+(to-from)*s/steps))return i;
        return -1;
    }
}
