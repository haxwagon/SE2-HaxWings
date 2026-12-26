using System.Globalization;

namespace HaxWings;

// The sliding sections only carry air loads over their exposed span.
internal readonly record struct Section(double Span,double Chord,double Offset,double Sweep,double Area,double Center,double Quarter);
internal static class FlightMath
{
    public static bool Project(double speedSquared,double x,double y,double w,int width,int height,
        out (double X,double Y,bool Edge) point){
        point=default;
        if(!(speedSquared>=1 && w>1e-6) || !double.IsFinite(x+y+w+speedSquared) || width<100 || height<100)return false;
        double dx=.5*width*x/w,dy=-.5*height*y/w;
        double edge=Math.Max(Math.Abs(dx)/(.46*width),Math.Abs(dy)/(.43*height));
        double scale=Math.Max(1,edge);
        point=(.5*width+dx/scale,.5*height+dy/scale,edge>1);
        return double.IsFinite(point.X+point.Y);
    }
    // Accelerations per supported share of the aircraft. Limit tire grip by
    // the current normal load and never drive a wheel through zero speed.
    public static (double Support,double Side,double Longitudinal) Contact(double compression,double scale,
        double sink,double travel,double lateral,bool brake,double dt){
        if(compression<=0||dt<=0)return default;
        double stroke=compression/scale;
        // Soft taxi spring followed by a progressive bump stop. Support a
        // heavily loaded nose or main leg without a sudden hard contact.
        double bump=Math.Max(0,stroke-.035);
        double load=Math.Clamp(300*stroke+13000*bump*bump-25*sink/Math.Sqrt(scale),0,85);
        double side=Math.Clamp(-lateral/dt,-.86*load,.86*load);
        double cap=(brake?.68:.012)*load;
        return (load,side,Math.Clamp(-travel/dt,-cap,cap));
    }
    public static double TireDepth(double radius,double halfWidth,double across,double height,double upDot){
        if(!(upDot>=.56) || !double.IsFinite(across+height+upDot))return 0;
        double side=Math.Clamp(Math.Abs(across),0,1);
        double support=radius*Math.Sqrt(1-side*side)+halfWidth*side;
        return Math.Max(0,(support-height)/upDot);
    }
    public static float Shock(float previous,float depth,float dt)=>
        Math.Clamp(Math.Max(depth,previous-1.65f*dt),0,.09f);
    public static Section Panel(bool large,bool swept,int side,int stage,double stroke,bool mini=false){
        double chord=large?4:mini?1.5:2.5;
        if(stage==0)return new(.5,chord,0,0,0,0,0);
        double t=Math.Clamp(stroke,0,1);
        double length=chord*(.756-(swept?.49:.09)*stage/(large?20:mini?8:12));
        double sweep=chord*.2815-.003-length*.5;
        double travel=.426*t;
        double exposed=Math.Clamp(stage*travel-.012,0,travel);
        double offset=side*stage*travel;
        double center=offset+side*(.238-exposed*.5);
        return new(.476,length,offset,sweep,length*exposed,center,sweep-length*.25);
    }
    public static bool Deploy(int altitude,double height,double descent,double speed,double density)=>
        altitude>0 && height>=0 && height<=altitude && descent>1 && speed>2 && density>.001;
    public static int Stage(float t)=>t<.4f?0:t<.8f?1:2;
    public static float Advance(float value,float target,float dt,float duration)=>
        value+Math.Clamp(target-value,-dt/duration,dt/duration);
}

// Equal drag per square metre at every size.
internal readonly record struct Canopy(float Radius,float Seconds,int Cost)
{
    public static readonly Canopy Small=new(4,1.3f,4);
    public static readonly Canopy Medium=new(5.5f,1.65f,8);
    public static readonly Canopy Large=new(7,2,12);
    const double DragScale=640;
    public double Drag(double density,double speed,double inflation){
        double r=Radius*Math.Clamp(inflation,0,1);
        return .5*Math.Max(0,density)*speed*speed*1.42*Math.PI*r*r*DragScale;
    }
}

// The current pack is in use while open, even with unlimited replacement packs.
internal readonly record struct ChuteStatus(bool Packed,bool Armed,bool Open,bool Blocked)
{
    internal bool PackAvailable=>Packed && !Open;
    internal bool ManualReady=>PackAvailable && !Blocked;
    internal bool AutoReady=>ManualReady && Armed;
}

// Value 3 was unused by the retired manual brake presets (0,1,2,4,5,6).
internal readonly record struct AutoChute(int Height,bool Armed)
{
    public const int ArmedCode=3;
    public AutoChute Command(int order)=>order switch {
        10=>default,
        >=10050 and <=15000=>new(order-10000,false),
        3=>new(Height,false),
        _=>this
    };
    public AutoChute Sample(double clearance)=>Height>0 && double.IsFinite(clearance) && clearance>Height
        ? new(Height,true) : this;
    public bool Deploy(double clearance,double descent,double speed,double density)=>
        Armed && FlightMath.Deploy(Height,clearance,descent,speed,density);
}

internal readonly record struct WingLimits(int MinMm,int MaxMm)
{
    internal WingLimits Edit(int lower,int upper,int capacity){
        int lo=lower<0?MinMm:Math.Clamp(lower,0,capacity);
        int hi=upper<0?MaxMm:Math.Clamp(upper,0,capacity);
        if(lo>hi){
            if(lower<0)hi=lo;
            else lo=hi;
        }
        return new(lo,hi);
    }
}

internal sealed record DeviceState(float Stroke,int Action,int Altitude,int Mode,bool Legacy=false,int LengthPercent=100,
    WingLimits? Limits=null,int GearVersion=0,int ForwardDegrees=0,float WheelYaw=0)
{
    const string Marker="|HaxWings4=",Extended="|HaxWings3=",Previous="|HaxWings2=",Old="|HaxWings1=";
    static int Find(string name)=>Math.Max(
        Math.Max(name.LastIndexOf(Marker,StringComparison.Ordinal),name.LastIndexOf(Extended,StringComparison.Ordinal)),
        Math.Max(name.LastIndexOf(Previous,StringComparison.Ordinal),name.LastIndexOf(Old,StringComparison.Ordinal)));
    internal string Encode()=>(Legacy?Old:GearVersion==4?Marker:GearVersion==3?Extended:Previous)+FormattableString.Invariant($"{Stroke:R},{Action},{Altitude},{Mode}")+
        (GearVersion==4?FormattableString.Invariant($",{LengthPercent},{ForwardDegrees},{WheelYaw:R}"):
        Limits is {} range?FormattableString.Invariant($",{LengthPercent},{range.MinMm},{range.MaxMm}"):
        LengthPercent==100?"":","+LengthPercent.ToString(CultureInfo.InvariantCulture));
    internal static string Strip(string name){
        int i=Find(name);
        return i<0?name:name[..i];
    }
    internal static DeviceState? Read(string? name){
        if(name==null)return null;
        int i=Find(name);
        if(i<0 || name.Length-i>70)return null;
        var p=name[(i+Marker.Length)..].Split(',');
        int version=name.AsSpan(i).StartsWith(Marker,StringComparison.Ordinal)?4:
            name.AsSpan(i).StartsWith(Extended,StringComparison.Ordinal)?3:0;
        int length=100,angle=0;
        float yaw=0;
        if(version==4){
            if(p.Length!=7 || !int.TryParse(p[5],NumberStyles.Integer,CultureInfo.InvariantCulture,out angle) ||
                angle is <-180 or >180 || !float.TryParse(p[6],NumberStyles.Float,CultureInfo.InvariantCulture,out yaw) ||
                !float.IsFinite(yaw) || Math.Abs(yaw)>MathF.PI+1)return null;
        }else if(p.Length is not (4 or 5 or 7))return null;
        WingLimits? limits=null;
        if(version!=4 && p.Length==7){
            if(!int.TryParse(p[5],out int lo)||!int.TryParse(p[6],out int hi)||lo<0||lo>hi||hi>100000)return null;
            limits=new(lo,hi);
        }
        if((p.Length>=5 && (!int.TryParse(p[4],out length)||length is <0 or >100)) || !float.TryParse(p[0],NumberStyles.Float,CultureInfo.InvariantCulture,out float f)||
            !float.IsFinite(f)||Math.Abs(f)>1||!int.TryParse(p[1],out int a)||a is <-1 or >1||
            !int.TryParse(p[2],out int h)||h is <0 or >5000||!int.TryParse(p[3],out int m)||m is <0 or >6)return null;
        return new(f,a,h,m,name.AsSpan(i).StartsWith(Old,StringComparison.Ordinal),length,limits,version,angle,yaw);
    }
}
