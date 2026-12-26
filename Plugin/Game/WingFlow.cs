using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;

namespace HaxWings.Game;

// Accumulate forces about one center, then limit the combined response.
internal struct AirStep
{
    RigidBodyData delta;
    Vector3D impulse,moment;
    internal Vector3D Lift;
    internal double Drag;
    internal int Steps;
    double canopyRate;
    internal void Tow(in RigidBodyMassProperties mass,in WorldTransform pose,Vector3D center,
        Vector3D at,Vector3D velocity,Canopy canopy,double density,double inflation,double dt){
        double speed=velocity.Length();
        if(!(speed>0))return;
        double rate=canopy.Drag(density,speed,inflation)*dt/speed;
        canopyRate+=rate;
        Push(mass,pose,center,at,-velocity*rate);
    }
    internal void AddCanopies(in AirStep tow,double kg){
        if(!(tow.canopyRate>0))return;
        // Limit the combined impulse smoothly to the available momentum.
        // Preserve each hatch's share of the torque, including on subgrids.
        double ratio=tow.canopyRate/kg;
        double factor=1/Math.Sqrt(1+ratio*ratio);
        impulse+=tow.impulse*factor;
        moment+=tow.moment*factor;
        delta.LinearVelocity+=tow.delta.LinearVelocity*(float)factor;
        delta.AngularVelocity+=tow.delta.AngularVelocity*(float)factor;
    }
    internal void Push(in RigidBodyMassProperties mass,in WorldTransform pose,Vector3D center,Vector3D at,Vector3D change)
    {
        double n=change.LengthSquared();
        if(!(n>1e-12)||!double.IsFinite(n))return;
        impulse+=change;
        moment+=Vector3D.Cross(at-center,change);
        if(mass.InvMass>0)delta.ApplyImpulseAt(mass,pose,at,(Vector3)change);
    }
    internal bool Apply(WingFlow wings,in RigidBodyMassProperties mass,in WorldTransform pose,
        Vector3D center,Vector3D airspeed,double dt,ref RigidBodyData body,out (double Linear,double Angular) scale)
    {
        // Hold the block geometry fixed for one engine tick. A long lever
        // arm can reverse the angular rate within that tick. Resample the
        // velocity at each panel before applying the next fraction of load.
        int count=wings.Substeps(mass,dt);
        Steps=count;
        scale=(1,1);
        bool changed=false;
        var start=body.LinearVelocity;
        var other=this;
        if(count>1){
            // Gear and canopy impulses already contain the entire frame dt.
            other.impulse/=count;
            other.moment/=count;
            other.delta.LinearVelocity/=count;
            other.delta.AngularVelocity/=count;
        }
        for(int i=0;i<count;i++){
            var flow=airspeed+(Vector3D)(body.LinearVelocity-start);
            if(i>0)wings.Resample(flow,(Vector3D)body.AngularVelocity);
            var slice=other;
            if(!slice.Integrate(wings,mass,pose,center,flow,dt/count,ref body,out var factor))break;
            changed=true;
            scale=(Math.Min(scale.Linear,factor.Linear),Math.Min(scale.Angular,factor.Angular));
            Lift+=slice.Lift*(factor.Linear/count);
            Drag+=slice.Drag*(factor.Linear/count);
        }
        return changed;
    }
    bool Integrate(WingFlow wings,in RigidBodyMassProperties mass,in WorldTransform pose,
        Vector3D center,Vector3D airspeed,double dt,ref RigidBodyData body,out (double Linear,double Angular) scale)
    {
        scale=default;
        for(int i=0;i<wings.Count;i++){
            var load=wings[i];
            Lift+=load.Lift;
            Drag+=load.Drag.Length();
            Push(mass,pose,center,load.At,load.Force*dt);
        }
        if(impulse.LengthSquared()==0 && moment.LengthSquared()==0)return false;
        if(wings.Assembly is {} assembly){
            delta.LinearVelocity=(Vector3)(impulse/assembly.Kg);
            delta.AngularVelocity=(Vector3)assembly.AngularChange(moment);
        }
        scale=WingFlow.Scales(airspeed,(Vector3D)body.AngularVelocity,impulse,moment,
            (Vector3D)delta.LinearVelocity,(Vector3D)delta.AngularVelocity,dt);
        if(!(scale.Linear>0 && scale.Angular>0))return false;
        body.LinearVelocity+=delta.LinearVelocity*(float)scale.Linear;
        body.AngularVelocity+=delta.AngularVelocity*(float)scale.Angular;
        return true;
    }
}

// Reused by one server fleet, one aircraft at a time. Airflow at each quarter
// chord includes rigid-body rotation. No engine, cockpit or gravity inputs.
internal sealed class WingFlow
{
    readonly record struct Station(int Nose,int Up,int Height,int ChordPosition);
    readonly record struct Strip(Station Row,Vector3D At,Vector3D Lift,Vector3D ProfileDrag,Vector3D Pressure,double LocalCl,Vector3D LiftAxis,double Speed);
    internal readonly record struct Load(Vector3D At,Vector3D Lift,Vector3D Drag)
    {
        public Vector3D Force=>Lift+Drag;
    }
    struct Planform
    {
        public double Min,Max,Area,Width;
        public readonly double InducedCoefficient(double cl){
            double span=Max-Min;
            // Smoothly limit the contribution of empty space between panels.
            if(span>Width)span=Width*(2-Width/span);
            return Airfoil.Induced(cl,span,Area);
        }
    }
    readonly List<Strip> strips=new();
    readonly record struct Mount(RelativeTransform Pose,Profile Profile,Device Spec,float Stroke,float Deflection,int Member);
    readonly List<Mount> mounts=new();
    readonly Dictionary<Station,Planform> rows=new();
    Vector3D linear,angular,center;
    WorldTransform grid;
    double density;
    internal Airframe? Assembly {get;private set;}
    internal double Area {get;private set;}
    double pressureArea;
    internal double EffectiveSpeed=>Area>0 ? Math.Sqrt(2*pressureArea/(density*Area)) : 0;
    double slipSquared,forwardSum,mainArea;
    internal double SideSpeed=>mainArea>0?Math.Sqrt(slipSquared/mainArea):0;
    internal double ForwardSpeed=>mainArea>0?forwardSum/mainArea:0;
    internal int Count=>strips.Count;
    internal void Begin(WorldTransform pose,Vector3D com,Vector3D velocity,Vector3D spin,Vector3D wind,double rho,Airframe? assembly=null)
    {
        mounts.Clear();
        grid=pose;
        center=com;
        density=rho;
        Assembly=assembly;
        Reset(velocity-wind,spin);
    }
    void Reset(Vector3D velocity,Vector3D spin){
        strips.Clear();
        rows.Clear();
        Area=pressureArea=slipSquared=forwardSum=mainArea=0;
        linear=velocity;
        angular=spin;
    }
    internal void Resample(Vector3D velocity,Vector3D spin){
        Reset(velocity,spin);
        foreach(var m in mounts)Evaluate(m.Pose,m.Profile,m.Spec,m.Stroke,m.Deflection,m.Member);
    }
    internal int Substeps(in RigidBodyMassProperties mass,double dt){
        // Estimate the normal-velocity change per unit perturbation using
        // dL/dw and effective inverse mass at the center of pressure. Sum
        // contributions to bound the stiffest mode, including a distant tail.
        double response=0;
        foreach(var part in strips){
            double qArea=part.Pressure.Length();
            if(!(qArea>0))continue;
            var lever=part.At-center;
            var arm=Vector3D.Cross(lever,part.LiftAxis);
            double inv;
            if(Assembly is {} combined)inv=1/combined.Kg+Vector3D.Dot(arm,combined.AngularChange(arm));
            else{
                var local=WorldTransform.TransformDirectionInv(arm,grid);
                var inertiaArm=Vector3D.Transform((Vector3D)local,mass.InvInertiaMajorAxisRotation);
                inv=mass.InvMass+Vector3D.Dot(inertiaArm*mass.InvInertiaTensor,inertiaArm);
            }
            response+=qArea*inv/Math.Max(1,part.Speed);
        }
        return Math.Clamp((int)Math.Ceiling(response*Airfoil.GameForceScale*5*dt/.75),1,8);
    }
    internal Vector3D Speed(Vector3D point,int member=0)=>linear+Vector3D.Cross(angular,point-center)+
        (Assembly?.RelativeFlow(member,point)??Vector3D.Zero);
    // Express hinged panels in the load-bearing grid's frame. Recompute
    // every tick so folding, sweep and incidence follow the actual joint.
    internal static RelativeTransform OnAirframe(WorldTransform panel,WorldTransform airframe) =>
        new((Vector3)WorldTransform.TransformInv(panel.Position,airframe),
            Quaternion.Conjugate(airframe.Orientation)*panel.Orientation);
    internal Load this[int i] {
        get{
            var part=strips[i];
            double induced=rows[part.Row].InducedCoefficient(part.LocalCl);
            return new(part.At,part.Lift*Airfoil.GameForceScale,
                (part.ProfileDrag+induced*part.Pressure)*Airfoil.GameForceScale);
        }
    }
    // Group coplanar panels at the
    // same fore/aft station so span is measured across the assembled wing,
    // not across one telescoping strip. Bound the allowance for fuselage gaps.
    static int Axis(Vector3 v){
        static int Quantize(float x)=>(int)Math.Round(x*256)+256;
        return Quantize(v.X)|(Quantize(v.Y)<<10)|(Quantize(v.Z)<<20);
    }
    internal void Add(RelativeTransform mount,Profile profile,Device spec,float stroke,float deflection,int member=0)
    {
        if(!(density>0) || spec.Gear || spec.Chute)return;
        mounts.Add(new(mount,profile,spec,stroke,deflection,member));
        Evaluate(mount,profile,spec,stroke,deflection,member);
    }
    void Evaluate(RelativeTransform mount,Profile profile,Device spec,float stroke,float deflection,int member){
        var pose=mount*grid;
        var front=WorldTransform.TransformDirection(new Vector3D(0,0,-1),pose);
        var normal=WorldTransform.TransformDirection(new Vector3D(0,1,0),pose);
        var spanAxis=Vector3D.Cross(front,normal);
        var localCenter=mount.Position+Vector3.Transform(new Vector3(.125f,.125f,.125f),mount.Orientation);
        var localUp=Vector3.Transform(Vector3.UnitY,mount.Orientation);
        var localFront=Vector3.Transform(-Vector3.UnitZ,mount.Orientation);
        var lateral=Vector3.Dot(localCenter,Vector3.Cross(localFront,localUp));
        var key=new Station(Axis(localFront),Axis(localUp),
            (int)Math.Round(8*Vector3.Dot(localCenter,localUp)),
            (int)Math.Round(8*Vector3.Dot(localCenter,localFront)));
        rows.TryGetValue(key,out var row);
        int first=strips.Count;
        double startArea=Area;
        double sectionLift=0,sectionPressure=0;

        void Panel(double area,double width,double x,double z,bool symmetric,
            double angle=0,double y=0,double? spanCenter=null)
        {
            if(!(area>0))return;
            var at=WorldTransform.Transform(new Vector3D(.125+x,.125+y,.125+z),pose);
            var speed=Speed(at,member);
            var (sin,cos)=Math.SinCos(angle);
            var nose=front*cos+normal*sin;
            var up=normal*cos-front*sin;
            double u=Vector3D.Dot(speed,nose), v=Vector3D.Dot(speed,up);
            var load=Airfoil.Section(density,area,symmetric,u,v);
            var direction=load.Speed>0?(nose*u+up*v)/load.Speed:Vector3D.Zero;
            var liftAxis=load.Speed>0?(up*u-nose*v)/load.Speed:Vector3D.Zero;
            var lift=liftAxis*load.Lift;
            double slip=Vector3D.Dot(speed,spanAxis);
            var skin=spanAxis*(-.5*density*area*.006*slip*Math.Abs(slip));
            // Only the exposed blade pays this pressure penalty. Opposite
            // ailerons both produce drag even when their net lift is zero.
            double hingeDrag=.65*sin*sin*load.PressureArea;
            strips.Add(new(key,at,lift,skin-direction*(load.ProfileDrag+hingeDrag),-direction*load.PressureArea,0,liftAxis,speed.Length()));
            if(width>0){
                double mid=lateral+(spanCenter??x);
                row.Min=row.Width==0?mid-width/2:Math.Min(row.Min,mid-width/2);
                row.Max=row.Width==0?mid+width/2:Math.Max(row.Max,mid+width/2);
                row.Width+=width;
            }
            row.Area+=area;
            sectionPressure+=load.PressureArea;
            sectionLift+=load.Lift;
            pressureArea+=load.PressureArea;
            Area+=area;
        }
        void Blade(double area,double x,int stage=1){
            double offset=spec.BladeDepth*.25;
            double turn=spec.BladeTurn(stage,stroke,deflection);
            Panel(area,0,x,spec.Hinge+offset*Math.Cos(turn),true,.65*turn,-offset*Math.Sin(turn));
            // A flap and its airfoil share a chord. Combine their loads before
            // squaring CL, but don't cancel opposite loads across the span.
            double cl=sectionPressure>0?sectionLift/sectionPressure:0;
            for(;first<strips.Count;first++)strips[first]=strips[first] with {LocalCl=cl};
            sectionLift=sectionPressure=0;
        }
        if(spec.Glider){
            double extension=spec.Extension(stroke);
            for(int j=1;j<=spec.Sections;j++){
                var part=spec.Panel(j,stroke);
                Panel(part.Area,part.Area/part.Chord,part.Center,part.Quarter,false);
                double area=spec.BladeArea(j,stroke);
                double tip=(j*.426+.025)*extension+.211;
                Blade(area,spec.Side*(tip-area/spec.BladeDepth*.5),j);
            }
        }else{
            Panel(profile.Area,spec.BladeSpan+.006,profile.X,profile.Z,profile.Symmetric,spanCenter:0);
            Blade(spec.BladeDepth*spec.BladeSpan,0);
        }
        if(row.Area>0)rows[key]=row;
        if(Area>startArea&&!profile.Symmetric){
            // Passive lateral resistance at the trailing edge. React to the
            // velocity there, including yaw rate. Aft surfaces weathercock,
            // forward surfaces can destabilize. Never convert slip to lift.
            double area=Area-startArea;
            var edge=WorldTransform.Transform(new Vector3D(.125,.125,.125+spec.Hinge+spec.BladeDepth),pose);
            var local=Speed(edge,member);
            double lateralSpeed=Vector3D.Dot(local,spanAxis),forwardSpeed=Vector3D.Dot(local,front);
            slipSquared+=area*lateralSpeed*lateralSpeed;
            forwardSum+=area*forwardSpeed;
            mainArea+=area;
            double crossFlow=.30*Math.Abs(forwardSpeed)+.045*Math.Abs(lateralSpeed);
            var resistance=spanAxis*(-.5*density*area*crossFlow*lateralSpeed);
            if(resistance.LengthSquared()>1e-12)strips.Add(new(key,edge,default,resistance,default,0,default,0));
        }
    }

    // Clamp torque separately. Keep discrete work in the moving air frame
    // non-positive even if clipping a large torque would otherwise add energy.
    internal static (double Linear,double Angular) Scales(Vector3D v,Vector3D omega,Vector3D impulse,
        Vector3D torqueImpulse,Vector3D dv,Vector3D dw,double dt)
    {
        if(!(dt>0))return default;
        // A soft limit keeps ordinary forces effectively linear and avoids
        // an abrupt change of slope as the physics safety limit is reached.
        static double Limit(double x){
            double y=x*x;
            y*=y;
            y*=y;
            return 1/Math.Sqrt(Math.Sqrt(Math.Sqrt(Math.Sqrt(1+y*y))));
        }
        double a=Limit(dv.Length()/(100*dt));
        double b=Limit(dw.Length()/(15*dt));
        double w=Vector3D.Dot(v,impulse),r=Vector3D.Dot(omega,torqueImpulse);
        if(a*w+b*r>0)a=b=Math.Min(a,b);
        double loss=-(a*w+b*r);
        double second=.5*(a*a*Vector3D.Dot(impulse,dv)+b*b*Vector3D.Dot(torqueImpulse,dw));
        if(!double.IsFinite(loss+second) || loss<0)return default;
        double safety=second>0 ? Limit(second/Math.Max(loss,1e-300)) : 1;
        return (a*safety,b*safety);
    }
}
