using System.Globalization;

namespace HaxWings;

// The sliding sections only carry air loads over their exposed span.
internal readonly record struct Section(double Span,double Chord,double Offset,double Sweep,double Area,double Center,double Quarter);
internal static class FlightMath
{
    // Accelerations per supported share of the aircraft. Limit tire grip by
    // the current normal load and never drive a wheel through zero speed.
    public static (double Support,double Side,double Longitudinal) Contact(double compression,double scale,
        double sink,double travel,double lateral,bool brake,double dt){
        if(compression<=0||dt<=0)return default;
        double load=Math.Clamp(300*compression/scale-23*sink/Math.Sqrt(scale),0,55);
        double side=Math.Clamp(-lateral/dt,-.86*load,.86*load);
        double cap=(brake?.68:.012)*load;
        return (load,side,Math.Clamp(-travel/dt,-cap,cap));
    }
    public static Section Panel(bool large,bool swept,int side,int stage,double stroke,bool mini=false){
        double chord=large?2.5:mini?1:1.5;
        if(stage==0)return new(.5,chord,0,0,0,0,0);
        double t=Math.Clamp(stroke,0,1);
        double length=chord*(.756-(swept?.49:.09)*stage/(large?12:mini?4:8));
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
    public static float Radius(bool large,int stage)=>(large?7:4)*(stage==0?.24f:stage==1?.6f:1);
    public static double Drag(double density,double speed,bool large,double inflation){
        double radius=(large?7:4)*Math.Clamp(inflation,0,1);
        return .5*Math.Max(0,density)*speed*speed*1.42*Math.PI*radius*radius;
    }
    public static float Advance(float value,float target,float dt,float duration)=>
        value+Math.Clamp(target-value,-dt/duration,dt/duration);
}

internal sealed record DeviceState(float Stroke,int Action,int Altitude,int Mode,bool Legacy=false,int LengthPercent=100)
{
    const string Marker="|HaxWings2=",Old="|HaxWings1=";
    static int Find(string name)=>Math.Max(name.LastIndexOf(Marker,StringComparison.Ordinal),name.LastIndexOf(Old,StringComparison.Ordinal));
    internal string Encode()=>(Legacy?Old:Marker)+FormattableString.Invariant($"{Stroke:R},{Action},{Altitude},{Mode}")+(LengthPercent==100?"":","+LengthPercent.ToString(CultureInfo.InvariantCulture));
    internal static string Strip(string name){
        int i=Find(name);
        return i<0?name:name[..i];
    }
    internal static DeviceState? Read(string? name){
        if(name==null)return null;
        int i=Find(name);
        if(i<0 || name.Length-i>70)return null;
        var p=name[(i+Marker.Length)..].Split(',');
        int length=100;
        if(p.Length is not (4 or 5) || (p.Length==5 && (!int.TryParse(p[4],out length)||length is <0 or >100)) || !float.TryParse(p[0],NumberStyles.Float,CultureInfo.InvariantCulture,out float f)||
            !float.IsFinite(f)||Math.Abs(f)>1||!int.TryParse(p[1],out int a)||a is <-1 or >1||
            !int.TryParse(p[2],out int h)||h is <0 or >5000||!int.TryParse(p[3],out int m)||m is <0 or >6)return null;
        return new(f,a,h,m,name.AsSpan(i).StartsWith(Old,StringComparison.Ordinal),length);
    }
}
