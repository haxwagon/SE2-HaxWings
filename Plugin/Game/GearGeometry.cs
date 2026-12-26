using Keen.VRage.Library.Mathematics;
namespace HaxWings.Game;

internal sealed partial record Device
{
    public bool Gear=>Name.EndsWith("Gear",StringComparison.Ordinal);
    public bool FixedGear=>Name.StartsWith("Fixed",StringComparison.Ordinal);
    public bool VerticalGear=>Gear&&Name.StartsWith("Down",StringComparison.Ordinal);
    // Bits 0 and 1 store the brake and steering settings. Old nose IDs default
    // to steering enabled. A saved explicit off overrides that legacy default.
    public bool LegacyGear=>Gear&&Name.Contains("Nose",StringComparison.Ordinal);
    public bool Steers(int mode)=>(mode&2)!=0||LegacyGear&&(mode&4)==0;
    public int GearSetting(int mode,int command)=>command switch {
        30=>mode^1,31=>(mode&1)|2,32=>(mode&1)|4,33=>mode|1,34=>mode&~1,_=>mode
    };
    public bool SideGear=>Name.StartsWith("Side",StringComparison.Ordinal);
    public bool Raked=>Name.StartsWith("Rake",StringComparison.Ordinal);
    public float Scale=>Mini?2f/3:Large?2:1;
    public int Wheels=>Mini?1:Large?4:2;
    public float Hand=>Name.Contains("LeftGear",StringComparison.Ordinal)?-1:1;
    public float WidthFactor=>Raked?(Mini?.75f:.5f):1;
    public float CaseFactor=>Raked?WidthFactor:Mini?1.5f:1;
    public float TireRadius=>Scale*(Large?.158f:.175f);
    // The unpowered rigid compound has no rolling degree of freedom. Only
    // the inner hub is rigid. The tread is handled by the suspension sweep.
    public float HubRadius=>TireRadius*.64f;
    public float HalfTread=>.042f*Scale;
    public IEnumerable<Vector3> TireEnvelope(float radius){
        foreach(float side in new[]{-1f,1f})for(int k=0;k<32;k++){
            float a=k*MathF.Tau/32;
            yield return new Vector3(side*HalfTread,radius*MathF.Cos(a),radius*MathF.Sin(a));
        }
    }
    public const float SteeringLimit=.959931f;
    public float Steering(float input,float speed,int mode)=>Steers(mode)?
        Math.Clamp(input,-1,1)*SteeringLimit*Math.Clamp(7/Math.Max(7,Math.Abs(speed)),.12f,1):0;
    public bool SwingOut=>Raked||SideGear;
    public int LegParts=>(SwingOut?15:13)+(Raked?2*Wheels:0);
    public int Sleeve=>Wheels+(SwingOut?12:10);
    public int InnerTube=>Sleeve+2;
    public bool WheelLink(int i)=>Raked&&i>InnerTube&&!Door(i);
    public int Doors=>FixedGear?0:Raked?4:2;
    public bool Door(int i)=>Gear&&!FixedGear&&i>=Wheels+LegParts;
    public int GearModel(int i){
        if(i<Wheels)return 0;
        if(Door(i))return Models.Length-1;
        if(WheelLink(i))return 5;
        if(i>=Sleeve && i<=InnerTube)return Models.Length-(FixedGear?1:2)-(InnerTube-i);
        int j=i-Wheels;
        return j<4?j+1:j<8?5:j<10?6:7;
    }
    public float Opening(float t)=>Math.Clamp(t/.25f,0,1);
    public const float Deployed=.8f;
    public float MaxLength=>Mini?1.33f:Large?4f:2f;
    public float Travel=>MaxLength/Scale-RadiusToAxle;
    public float DeployedLength(int percent)=>RadiusToAxle*Scale+Travel*Scale*(percent/100f);
    public static float TubeHalf(int tube)=>.32f-.01f*tube;
    public float TubeCenter(int tube,float t)=>.034f+TubeHalf(tube)+
        Reach(t)/Travel*(tube switch {0=>.375f,1=>.82f,_=>1.21f});
    // Positive angles turn block forward (-Z) toward its right (+X).
    public float ForwardYaw(float t,int degrees)=>VerticalGear && t>=Deployed?-degrees*(MathF.PI/180):0;
    public static float YawDelta(float from,float to)=>MathF.IEEERemainder(to-from,MathF.Tau);
    public static float TurnToward(float from,float to,float dt){
        float delta=YawDelta(from,to),step=dt/.46f;
        return MathF.Abs(delta)<=step?to:MathF.IEEERemainder(from+MathF.CopySign(step,delta),MathF.Tau);
    }
    public float Stroke(float t)=>FixedGear?1:Math.Clamp((t-.25f)/(Deployed-.25f),0,1);
    // The animation is eased. Invert it so the requested percentage is physical travel.
    public float LowerLimit(int percent)=>AtReach(Math.Clamp(percent,0,100)/100f);
    float AtReach(float u){
        float t=u is 0 or 1?u:.5f-MathF.Sin(MathF.Asin(1-2*u)/3);
        return FixedGear?t:Deployed+(1-Deployed)*t;
    }
    public float Reach(float t)=>Travel*Ease(FixedGear?t:Math.Clamp((t-Deployed)/(1-Deployed),0,1));
    // Preserve the previous wheel height when a deployed ship is loaded on the ground.
    public float SavedStroke(DeviceState state){
        if(!Gear)return state.Stroke;
        if(state.Legacy)return FixedGear?0:state.Stroke<=.25f?state.Stroke:.25f+(state.Stroke-.25f)*(Deployed-.25f)/.75f;
        if(state.GearVersion>=4 || (!FixedGear && state.Stroke<=Deployed))return state.Stroke;
        return AtReach(Reach(state.Stroke)/Travel*OldTravel(state)/Travel);
    }
    static float OldTravel(DeviceState state)=>state.GearVersion==3?.60f:.375f;
    // Keep older setpoints on deployed legs to the nearest slider tick.
    // Fully stowed gear can use the new range on its next extension.
    public int SavedLength(DeviceState state)=>
        Gear && !state.Legacy && state.GearVersion<4 && (FixedGear || state.Stroke>=Deployed)
        ? (int)Math.Round(state.LengthPercent*OldTravel(state)/Travel,MidpointRounding.AwayFromZero)
        : state.LengthPercent;
    public bool AtLength(float t,int percent)=>(FixedGear||t>=Deployed)&&
        Math.Abs(Reach(t)/Travel-percent/100f)<=.00501f;
    // Move the axle up the 30 degree leg by the radius gained at the tread.
    public float RadiusToAxle=>.875f-TireRadius/Scale+(Raked?
        .08f*WidthFactor-(1-WidthFactor)*TireRadius/Scale*(1/.8660254f-1):0);
    static float Ease(float u)=>u*u*(3-2*u);
    public float Fold(float t)=>SideGear?Ease(Math.Clamp((Stroke(t)-.24f)/.76f,0,1)):
        Raked?Math.Clamp((Stroke(t)-.34f)/.66f,0,1):Stroke(t);
    // Roll the trunnion and its braces together. The truck stays level.
    Quaternion CarrierFrame(float t)=>SwingOut?Roll(Ease(Math.Clamp((Stroke(t)-(Raked?.34f:0))/.48f,0,1))*MathF.PI/6):Quaternion.Identity;
    static Quaternion Roll(float a)=>Quaternion.CreateFromAxisAngle(Vector3.UnitZ,a);
    static Quaternion Pitch(float a)=>Quaternion.CreateFromAxisAngle(Vector3.UnitX,a);
    // Outboard bays have a parallel pair of swing arms on vertical bearings.
    // First carry the horizontal assembly clear, then rotate on the trunnion.
    Vector3 Reflect(Vector3 p)=>new(Hand*p.X,p.Y,p.Z);
    public Vector3 Bearing(float t)=>Reflect(RightBearing(t));
    Vector3 RightBearing(float t){
        if(!SwingOut)return new Vector3(0,0,FixedGear?0:-.582f);
        float travel=Math.Clamp(Stroke(t)/.34f,0,1);
        if(SideGear){
            const float radius=.266085f;
            travel=Ease(travel);
            float begin=MathF.Asin(-.205f/radius);
            float angle=begin+(MathF.Atan2(.255f,.076f)-begin)*travel;
            return new Vector3(.165f+radius*MathF.Sin(angle),0,-.658f+radius*MathF.Cos(angle));
        }
        float a=(2*travel-1)*MathF.Atan2(.21f,.108f);
        float r=MathF.Sqrt(.21f*.21f+.108f*.108f);
        return new Vector3(WidthFactor*(-.094f+r*MathF.Sin(a)),.08f*WidthFactor,-.69f+WidthFactor*r*MathF.Cos(a));
    }
    Quaternion Reflect(Quaternion q)=>new(q.X,Hand*q.Y,Hand*q.Z,q.W);
    public Quaternion Leg(float t)=>Reflect(RightLeg(t));
    Quaternion RightLeg(float t)=>CarrierFrame(t)*Pitch((Fold(t)-1)*MathF.PI*.5f);
    static float Phase(float stroke,float start,float end)=>Ease(Math.Clamp((stroke-start)/(end-start),0,1));
    // Retract the axle carriage to center the longitudinal wheel rack.
    float AxleDistance(float t,float compression){
        float length=RadiusToAxle+Reach(t)-compression;
        if(!Raked)return length;
        float folded=.69f-.108f*WidthFactor;
        return folded+(length-folded)*Phase(Stroke(t),.36f,.55f);
    }
    public Vector3 Hub(float t,float compression=0)=>Origin+Scale*(Bearing(t)+
        Vector3.Transform(-Vector3.UnitY,Leg(t))*AxleDistance(t,compression));
    // The flat door has room for one row. Carry the tires through the
    // opening on their sides, stand them up, then close the gaps fore/aft
    // only after the paired tires have separated across the axle.
    (Vector3,Quaternion) Wheel(int i,float t){
        var deployed=Mini?Vector3.Zero:new Vector3((i%2==0?-1:1)*.107f,0,Large?(i<2?-.184f:.184f):0);
        if(!Raked)return (deployed,Quaternion.Identity);
        float s=Stroke(t);
        float rotate=Phase(s,.13f,.24f),spread=Phase(s,.24f,.30f),close=Phase(s,.30f,.39f);
        float pitch=Large?.324f:.364f;
        float row=(i-(Wheels-1)*.5f)*pitch;
        float depth=Mini?.078f:.056f;
        var packed=new Vector3(.304f*WidthFactor-depth,depth-.08f*WidthFactor,row);
        var clear=new Vector3(.026f,-.065f,row);
        var offset=Vector3.Lerp(packed,clear,Phase(s,0,.13f));
        offset.X+=deployed.X*spread;
        return (Vector3.Lerp(offset,deployed,close),Roll((rotate-1)*MathF.PI*.25f));
    }
    public (Vector3 Offset,Quaternion Rotation) GearPose(int i,float t,float yaw=0,float compression=0){
        // Reflect the mechanism about the case center, keeping pilot yaw in the ship frame.
        var (p,q)=RightPose(i,t,Hand*yaw,compression);
        return (Hand<0?Origin+Reflect(p-Origin):p,Reflect(q));
    }
    (Vector3 Offset,Quaternion Rotation) RightPose(int i,float t,float yaw,float compression){
        int stage=i-Wheels;
        if(Door(i)){
            int sign=(stage-LegParts)%2==0?-1:1;
            if(SideGear){
                var q=Roll(MathF.PI*.5f);
                var b=Pitch(-sign*Opening(t)*MathF.PI*.5f);
                var v=new Vector3(0,-.232f*CaseFactor,sign*.712f)+Vector3.Transform(new Vector3(0,0,-sign*.356f),b);
                return (Origin+Scale*Vector3.Transform(v,q),q*b);
            }
            var frame=Roll(Raked?MathF.PI*.25f:0);
            float angle=sign*Opening(t)*(Raked?2.01f:MathF.PI*.5f);
            var hinge=Raked?new Vector3(sign*.65f,.023f,0):new Vector3(sign*.214f,-.232f,0);
            if(Raked&&stage>=LegParts+2){
                hinge+=Vector3.Transform(Vector3.UnitX*(-sign*.324f),Roll(angle));
                angle-=sign*2.94f*Opening(t);
            }
            var swing=Roll(angle);
            var arm=Vector3.Transform(Vector3.UnitX*(-sign*(Raked?.162f:.106f)),swing);
            return (Origin+Scale*CaseFactor*Vector3.Transform(hinge+arm,frame),frame*swing);
        }
        var frameTilt=CarrierFrame(t);
        var head=RightBearing(t);
        var leg=RightLeg(t);
        float k=WidthFactor;
        var axis=Vector3.Transform(-Vector3.UnitY,leg);
        var slide=Reach(t);
        var hub=head+axis*AxleDistance(t,compression);
        var heading=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw);
        (Vector3,Quaternion) At(Vector3 p,Quaternion rot)=>(Origin+Scale*p,rot);
        if(i<Wheels){
            var (wheel,roll)=Wheel(i,t);
            return At(hub+Vector3.Transform(wheel,heading),heading*roll);
        }
        if(WheelLink(i)){
            int index=i-InnerTube-1;
            int tire=index/2;
            var (end,_)=Wheel(tire,t);
            var start=new Vector3(Mini?-.04f:0,0,Large?(tire<2?-.184f:.184f):0);
            var delta=end-start;
            // Two equal pinned stays fold above the truck on deployment.
            var across=Vector3.Cross(delta,Vector3.UnitY);
            var outward=Vector3.Normalize(Vector3.Cross(across,delta));
            var joint=(start+end)*.5f+outward*MathF.Sqrt(Math.Max(0,.185f*.185f-delta.LengthSquared()*.25f));
            if(index%2==0)end=joint;else start=joint;
            var dir=Vector3.Normalize(end-start);
            var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.Atan2(dir.X,dir.Z))*
                Pitch(-MathF.Acos(Math.Clamp(-dir.Y,-1,1)));
            return At(hub+Vector3.Transform((start+end)*.5f,heading),heading*q);
        }
        if(stage==0)return At(head+axis*(Raked?.30f:.255f),leg);
        if(i>=Sleeve && i<=InnerTube)return At(head+axis*TubeCenter(i-Sleeve,t),leg);
        if(stage==1)return At(hub-axis*(Mini?.201f*k+.11656f:Raked?.225f:.188f),leg*heading);
        if(stage==2)return At(hub,heading);
        if(stage==3)return At(head+Vector3.Transform(k*new Vector3(0,.043f,.1125f),frameTilt),frameTilt);
        if(stage>=10){
            float z=(stage-10)*.225f*k;
            var pin=new Vector3(Raked?-.094f*k:.165f,head.Y,(Raked?-.69f:-.658f)+z);
            var tip=head+Vector3.UnitZ*z;
            var r=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.Atan2(tip.X-pin.X,tip.Z-pin.Z))*Pitch(-MathF.PI*.5f);
            return At((pin+tip)*.5f,r);
        }
        // Two constant-length links. The knee is the circle intersection in
        // the plane of the hinge pins, including under suspension compression.
        Vector3 a1,a2,normal;
        float length;
        if(stage<8){
            float x=(stage<6?-.094f:.094f)*k;
            a1=head+Vector3.Transform(new Vector3(x,.013f*k,.225f*k),frameTilt);
            normal=Vector3.Transform(Vector3.UnitX,frameTilt);
            a2=head+axis*.28f+normal*x;
            length=.185f;
        }else{
            var aft=Vector3.Transform(Vector3.UnitZ,leg*heading);
            // Leave at least .02 of pin separation at full compression.
            // On small legs the former upper mount crossed the hub pin
            // during taxi, reversing the knee and its rigid collider.
            float upper=Mini?.39f:.43f;
            a1=head+axis*(upper+slide)+aft*(.054f*k);
            a2=hub-axis*(Mini?.20f*k:.065f)+aft*(.054f*k);
            normal=Vector3.Transform(Vector3.UnitX,leg*heading);
            length=.154f;
        }
        var line=a2-a1;
        // The shock pins slide on the leg axis. Its direction remains
        // defined independent of separation, steering, and extension.
        var bend=Vector3.Cross(stage<8?line:axis,normal);
        var knee=(a1+a2)*.5f+bend*(MathF.Sqrt(Math.Max(0,length*length-line.LengthSquared()*.25f))/bend.Length());
        var a=stage%2==0?a1:knee;
        var b2=stage%2==0?knee:a2;
        var plane=stage<8?frameTilt:leg*heading;
        var local=Vector3.Transform(b2-a,Quaternion.Conjugate(plane));
        var rotation=Pitch(MathF.Atan2(-local.Z,-local.Y));
        return At((a+b2)*.5f,plane*rotation);
    }
    IEnumerable<Vector3> GearHull(int i){
        if(i>=Sleeve && i<=InnerTube){
            int tube=i-Sleeve;
            float radius=WidthFactor*(tube switch {0=>Large?.066f:.055f,1=>Large?.060f:.051f,_=>Large?.054f:.046f});
            foreach(float sign in new[]{-1f,1f})for(int n=0;n<20;n++){
                float theta=n*MathF.PI/10;
                yield return Scale*new Vector3(radius*MathF.Cos(theta),sign*TubeHalf(tube),radius*MathF.Sin(theta));
            }
            yield break;
        }
        int j=GearModel(i);
        if(j<=2){
            float r=j==0?TireRadius/Scale-.012f:j==1?WidthFactor*(Large?.093f:.073f):.049f*(Mini?.8f:WidthFactor);
            float half=j==1?(Raked?.30f:.255f):Mini?.11656f:Raked?.225f:.188f;
            foreach(float side in new[]{-1f,1f})for(int k=0;k<20;k++){
                float a=k*MathF.Tau/20,u=r*MathF.Cos(a),v=r*MathF.Sin(a);
                yield return Scale*(j==0?new Vector3(side*.042f,u,v):new Vector3(u,side*half,v));
            }
            yield break;
        }
        Vector3 dims=Door(i)?Raked?new(.319f,.035f,1.416f):SideGear?new(.421f,.035f,.708f):new(.21f,.035f,1.416f):
            j switch {
                3=>Mini?new(.168f,.25f,.056f):new(.19f,.1f,Wheels==4?.4f:.11f),
                4=>new(.254f,.147f,.296f),
                5=>new(.046f,.185f,.046f),
                6=>new(.063f,.154f,.038f),
                _=>new(.056f,SideGear?.2661f:.2361f,.057f)};
        float w=Door(i)?CaseFactor:WidthFactor;
        float h=j is 5 or 6||Door(i)&&!Raked?1:WidthFactor;
        foreach(float x in new[]{-1f,1f})foreach(float y in new[]{-1f,1f})foreach(float z in new[]{-1f,1f})
            yield return Scale*new Vector3(.5f*w*x*dims.X,h*(y*dims.Y*.5f+(j==3&&Mini?.095f:0)),.5f*z*dims.Z*(Door(i)||j==3?1:WidthFactor));
    }
}
