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
    public float Extension(float t)=>Glider?Math.Clamp((t-DoorPhase)/(1-DoorPhase),0,1):t;
    public int Parts=>Gear?Wheels+LegParts+Doors:Glider?2*Sections+2:1;
    public Guid Model(int i)=>Models[Gear?GearModel(i):Shutter(i)?Sections+1:Glider?Math.Min(i,Sections):i];
    public string Size=>Mini?"small":Large?"large":"medium";
    public string? Mate=>Name switch{
        "GlideL" or "GlideR" or "DeltaL" or "DeltaR" or "TipL" or "TipR" or "SweepL" or "SweepR"
            =>Name[..^1]+(Side<0?"R":"L"),
        "RakeMainGear" or "SideMainGear"=>Name.Replace("Main","Left"),
        "RakeLeftGear" or "SideLeftGear"=>Name.Replace("Left","Main"),
        _=>null
    };
    public float Chord=>Glider?(Large?2.5f:Mini?1:1.5f):Mini?.5f:Large&&Name!="Tail"?2:1;
    public float BladeDepth=>Chord*(Glider?.177f:Name.StartsWith("Sweep",StringComparison.Ordinal)?.16f:.23f);
    public float BladeSpan=>Glider?.422f:(Mini?.5f:Large?(Name=="Tail"?2:2.5f):1)-.006f;
    public int NoseSegments=>BladeDepth>.4f?6:10;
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
            return (Origin+pivot+center,sign>0?rotation:rotation*Pitch(MathF.PI));
        }
        if(i<Sections){
            var s=Panel(i+1,t);
            return (Origin+new Vector3((float)s.Offset,0,(float)s.Sweep),Quaternion.Identity);
        }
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
            float r=Glider?.038f:Mini?.0345f:.069f;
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
        float reach=Gear?Scale*(FixedGear?.6f:7f):Glider?(Sections*.426f+.025f)/(1-DoorPhase):BladeDepth;
        int steps=Math.Max(minimumSteps,(int)MathF.Ceiling(MathF.Abs(to-from)*reach/.025f));
        for(int s=1;s<=steps;s++)
            for(int i=0;i<Parts;i++)
                if(!clear(i,from+(to-from)*s/steps))return i;
        return -1;
    }
}
