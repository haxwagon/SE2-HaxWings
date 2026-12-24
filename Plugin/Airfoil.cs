namespace HaxWings;

// SI units. Positive forward speed follows the nose. Positive climb is flow relative
// to the wing's own upper normal, so a pitched-up wing has negative climb.
internal static class Airfoil
{
    // Size the least powerful medium pair for 5 t at 100 km/h, 8 degrees,
    // density .87 and 1 g, with the cockpit recovery margin. Apply the same
    // scale to lift and drag on exposed airfoils to retain their glide ratio.
    internal const double GameForceScale=27;
    const double CamberedClAtZero=.34;
    // Passive low-speed camber for short SE2 runways. Blend continuously with
    // local flow, never throttle or world-up. The fourth-power taper leaves
    // the cruise curve nearly unchanged. The stall blend below still applies.
    internal static double CamberGain(double speed2,double alpha)
    {
        double x=speed2/(30*30);
        double u=Math.Clamp(1+alpha/.175,0,1);
        return .94*u*u*(3-2*u)/(1+x*x);
    }
    internal readonly record struct SectionLoad(double Speed,double PressureArea,double Lift,double ProfileDrag);

    // Unscaled SI loads. Use only the velocity in the chord/normal plane.
    internal static SectionLoad Section(double density,double area,bool symmetric,double forward,double climb)
    {
        double speed2=forward*forward+climb*climb;
        if(!(density>0 && area>0 && speed2>.001) || !double.IsFinite(density+area+speed2))return default;
        double alpha=Math.Atan2(-climb,forward);
        double attached=Math.Clamp((.52-Math.Abs(alpha))/.28,0,1);
        attached=attached*attached*(3-2*attached);
        double gain=symmetric?0:CamberGain(speed2,alpha);
        double linear=Math.Clamp((symmetric?0:CamberedClAtZero)+gain+4.65*alpha,-1.28,1.35+gain*.8);
        double cl=attached*linear+(1-attached)*.72*Math.Sin(2*alpha);
        // Include the exposed hinges, seams and support hardware of a block
        // aircraft. This term also acts in a zero-lift, power-off coast.
        double profile=.032+(1-attached)*(1.2*climb*climb/speed2+.06);
        double qS=.5*density*speed2*area;
        return new(Math.Sqrt(speed2),qS,qS*cl,qS*profile);
    }

    // CDi = CL² / (π e AR). Use the geometric area, before gameplay scaling.
    internal static double Induced(double cl,double span,double area)
    {
        if(!(area>0 && span>0))return 0;
        const double efficiency=.82;
        // Lifting-line theory breaks down at the tiny spans of opening cassettes.
        double aspect=Math.Max(1,span*span/area);
        double induced=cl*cl/(Math.PI*efficiency*aspect);
        // At equal supported weight the 27x gameplay scale lets a fast
        // aircraft fly at tiny CL, making the ordinary CL² cost very small.
        // Restore some of that cost, smoothly bounded to +0.05 CD so a
        // high-incidence takeoff or flare does not get the full multiplier.
        return induced+5*induced/(1+100*induced);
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
