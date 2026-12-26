using Keen.VRage.Library.Mathematics;

namespace HaxWings.Game;

// Screen-space strokes in pixels. Project directions, never world positions,
// so chase camera distance and the distance from the planet don't shift cues.
internal sealed class FlightHud
{
    internal enum Ink { Pitch, Horizon, Aircraft }
    internal readonly record struct Line(Vector2 A,Vector2 B,Ink Color);
    internal readonly List<Line> Lines=new(320);

    internal Vector2? Nose;
    internal bool HasLadder;
    Vector2 origin,right,down;
    Ink ink;
    Vector2 Point(float x,float y)=>origin+x*right+y*down;
    void Stroke(float x,float y,float u,float v)=>Lines.Add(new(Point(x,y),Point(u,v),ink));

    // Compact stroked digits rotate with the ladder without font lookups.
    static readonly byte[] digits=[63,6,91,79,102,109,125,7,127,111];
    void Digit(int number,float x,float y){
        int bits=digits[number];
        if((bits&1)!=0)Stroke(x,y-6,x+7,y-6);
        if((bits&2)!=0)Stroke(x+7,y-6,x+7,y);
        if((bits&4)!=0)Stroke(x+7,y,x+7,y+6);
        if((bits&8)!=0)Stroke(x,y+6,x+7,y+6);
        if((bits&16)!=0)Stroke(x,y,x,y+6);
        if((bits&32)!=0)Stroke(x,y-6,x,y);
        if((bits&64)!=0)Stroke(x,y,x+7,y);
    }
    void Label(int degrees,float x){
        if(degrees<0)Stroke(x-10,0,x-4,0);
        int value=Math.Abs(degrees);
        if(value>=10)Digit(value/10,x,0);
        Digit(value%10,value>=10?x+11:x,0);
    }
    internal void Build(int width,int height,MatrixD vp,Vector3D localUp,
        Vector3D forward,Vector3D cockpitUp){
        Lines.Clear();
        Nose=null;
        HasLadder=false;
        if(width<100 || height<100)return;
        float k=Math.Clamp(height/1080f,.8f,2f);
        Vector4D Project(Vector3D v)=>Vector4D.Transform(new Vector4D(v.X,v.Y,v.Z,0),vp);
        Vector2 Pixel(Vector4D v)=>new((float)((1+v.X/v.W)*width*.5),(float)((1-v.Y/v.W)*height*.5));
        // Project the local tangent too, so a banked or off-axis camera
        // rotates the strokes with the direction they represent.
        bool SetFrame(Vector4D v,Vector4D axis){
            var tangent=new Vector2((float)((axis.X*v.W-v.X*axis.W)*width),
                (float)((v.Y*axis.W-axis.Y*v.W)*height));
            if(!(tangent.LengthSquared()>.001f))return false;
            origin=Pixel(v);
            right=Vector2.Normalize(tangent)*k;
            down=new Vector2(-right.Y,right.X);
            return true;
        }
        var nose=Project(forward);
        if(nose.W>.001){
            var pos=Pixel(nose);
            if(pos.X>48*k && pos.X<width-48*k && pos.Y>18*k && pos.Y<height-18*k &&
                SetFrame(nose,Project(Vector3D.Cross(forward,cockpitUp)))){
                Nose=pos;
                ink=Ink.Aircraft;
                for(int s=-1;s<=1;s+=2){
                    Stroke(s*44,0,s*26,0);
                    Stroke(s*26,0,s*17,9);
                    Stroke(s*17,9,s*7,0);
                }
                Stroke(-1,0,1,0);
            }
        }
        // Hold the aircraft's azimuth as pitch varies. The zero-degree
        // direction and its tangent both lie in the planet's level plane.
        // Both views use the same small window around the projected nose.
        if(Nose is not {} focus || !(localUp.LengthSquared()>1e-8))return;
        localUp/=localUp.Length();
        double vertical=Vector3D.Dot(forward,localUp);
        var level=forward-vertical*localUp;
        double horizontal=level.Length();
        if(!(horizontal>1e-6))return;
        level/=horizontal;
        var lateral=Project(Vector3D.Cross(level,localUp));
        double pitch=Math.Atan2(vertical,horizontal)*180/Math.PI;
        int nearest=5*(int)Math.Round(pitch/5);
        float radius=height*.105f;
        for(int angle=Math.Max(-85,nearest-5);angle<=Math.Min(85,nearest+5);angle+=5){
            var (sin,cos)=Math.SinCos(angle*(Math.PI/180));
            var rung=Project(level*cos+localUp*sin);
            if(!(rung.W>.001) || !SetFrame(rung,lateral) ||
               (origin-focus).LengthSquared()>radius*radius)continue;
            HasLadder=true;
            bool major=angle%10==0;
            ink=angle==0?Ink.Horizon:Ink.Pitch;
            const float inner=51;
            float outer=angle==0?115:major?86:70;
            for(int side=-1;side<=1;side+=2){
                if(angle>=0)Stroke(side*inner,0,side*outer,0);
                else for(float x=inner;x<outer;x+=16)
                    Stroke(side*x,0,side*Math.Min(x+10,outer),0);
                if(angle!=0)Stroke(side*outer,0,side*outer,Math.Sign(angle)*(major?8:5));
                if(side>0 && angle==10*(int)Math.Round(pitch/10))
                    Label(angle,outer+(angle<0?21:12));
            }
        }
    }
}
