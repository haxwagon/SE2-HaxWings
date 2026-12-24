namespace HaxWings;

// SI units. Positive forward speed follows the nose. Positive climb is flow relative
// to the wing's own upper normal, so a pitched-up wing has negative climb.
internal static class Airfoil
{
    internal static (double Forward,double Up) Force(double density,double area,bool symmetric,double forward,double climb)
    {
        double speed2=forward*forward+climb*climb;
        if(!(density>0 && area>0 && speed2>.001) || !double.IsFinite(density+area+speed2))return default;
        double alpha=Math.Atan2(-climb,forward);
        double angle=Math.Abs(alpha);
        double attached=Math.Clamp((.52-angle)/.28,0,1);
        attached=attached*attached*(3-2*attached);
        double linear=Math.Clamp((symmetric?0:.22)+4.65*alpha,-1.28,1.35);
        double cl=attached*linear+(1-attached)*.72*Math.Sin(2*alpha);
        double cd=.024+.054*cl*cl+(1-attached)*(1.2*Math.Pow(Math.Sin(alpha),2)+.06);
        double scale=.5*density*area*Math.Sqrt(speed2);
        return (scale*(-cl*climb-cd*forward),scale*(cl*forward-cd*climb));
    }
}
