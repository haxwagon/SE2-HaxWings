namespace HaxWings;

// SI units. Positive forward speed follows the nose. Positive climb is flow relative
// to the wing's own upper normal, so a pitched-up wing has negative climb.
internal static class Airfoil
{
    // One force scale for every exposed surface. Mass enters only when
    // the resulting force and torque accelerate the connected aircraft.
    internal const double GameForceScale=18.24;
    internal readonly record struct SectionLoad(double Speed,double PressureArea,double Lift,double ProfileDrag);

    internal static SectionLoad Section(double density,double area,bool symmetric,double forward,double climb)
    {
        double speed2=forward*forward+climb*climb;
        if(!(density>0 && area>0 && speed2>0) || !double.IsFinite(density+area+speed2))return default;
        double speed=Math.Sqrt(speed2);
        double sin=-climb/speed,cos=forward/speed;
        // Smooth periodic polar. Small-angle slope is 4.65 per radian.
        // Attached lift fades into separated flow even in reverse flight.
        double x=(1-cos)/.04;
        double attached=1/(1+x*x*x);
        double cl=1.44*sin*cos+attached*((symmetric?0:.34)+3.21*sin);
        double profile=.032+.035*cl*cl+(1-attached)*(1.2*sin*sin+.06);
        double qS=.5*density*speed2*area;
        return new(speed,qS,qS*cl,qS*profile);
    }

    // Smooth finite-span correction. As the case opens, even a sliver of
    // exposed wing has finite drag per square metre. At high aspect ratio
    // this tends to the ordinary lifting-line expression.
    internal static double Induced(double cl,double span,double area)
    {
        if(!(area>0 && span>0))return 0;
        double aspect=span*span/area;
        return cl*cl/(Math.PI*.82*Math.Sqrt(1+aspect*aspect));
    }

    // Small mouse corrections should not slam the hinge from side to side.
    // Maintain the old 2 rad/s slew limit, with a 65 ms response near target.
    internal static float Servo(float current,float target,float dt){
        if(!(dt>0))return current;
        float error=target-current;
        if(Math.Abs(error)<.001f)return target;
        float step=error*(1-MathF.Exp(-dt/.065f));
        return current+Math.Clamp(step,-2*dt,2*dt);
    }

    // Single isolated strip, for the dependency-free checks.
    internal static (double Forward,double Up) Force(double density,double area,bool symmetric,double forward,double climb)
        =>Force(density,area,symmetric,forward,climb,out _);

    internal static (double Forward,double Up) Force(double density,double area,bool symmetric,double forward,double climb,
        out (double Forward,double Up) lift)
    {
        lift=default;
        var s=Section(density,area,symmetric,forward,climb);
        if(s.Speed==0)return default;
        double drag=s.ProfileDrag+s.PressureArea*Induced(s.Lift/s.PressureArea,Math.Sqrt(area),area);
        double scale=GameForceScale/s.Speed;
        lift=(-scale*s.Lift*climb,scale*s.Lift*forward);
        return (lift.Forward-scale*drag*forward,lift.Up-scale*drag*climb);
    }
}

// World-space acceleration due to lift alone, after the physics step's impulse limit.
internal readonly record struct WingSupport(double X,double Y,double Z,long SampleMs)
{
    internal bool CoversDeficit(double gx,double gy,double gz,double thrustRatio,double threshold,long nowMs)
    {
        if(nowMs<SampleMs || nowMs-SampleMs>250 || !double.IsFinite(thrustRatio) ||
           !double.IsFinite(threshold) || thrustRatio<0 || thrustRatio>=threshold)return false;
        double g2=gx*gx+gy*gy+gz*gz;
        if(!(g2>1e-10) || !double.IsFinite(g2))return false;
        double ratio=-(X*gx+Y*gy+Z*gz)/g2;
        return double.IsFinite(ratio) && ratio>0 && thrustRatio+ratio>=threshold;
    }
}
