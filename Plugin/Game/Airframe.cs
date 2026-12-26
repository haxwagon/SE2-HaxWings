using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Physics.Data;

namespace HaxWings.Game;

// Project onto the common rigid motion for aerodynamic impulses only. A
// hinge/piston's existing relative motion is retained in both flow and output.
internal sealed class Airframe
{
    internal readonly record struct Part(WorldTransform Pose,Vector3D Center,
        RigidBodyMassProperties Mass,RigidBodyData Body,Vector3D Wind)
    {
        public double Kg=>1d/Mass.InvMass;
        public Vector3D Momentum(Vector3D spin){
            var axes=Pose.Orientation*Mass.InertiaMajorAxisRotation;
            var local=Vector3D.Transform(spin,Quaternion.Conjugate(axes));
            return Vector3D.Transform(local/(Vector3D)Mass.InvInertiaTensor,axes);
        }
    }
    readonly List<Part> parts=new();
    internal Part this[int index]=>parts[index];
    internal Vector3D Center,Velocity,Spin,Wind;
    internal double Kg;
    Vector3D inverseX,inverseY,inverseZ;
    internal void Clear()=>parts.Clear();
    internal void Add(WorldTransform pose,RigidBodyMassProperties mass,RigidBodyData body,Vector3D wind)=>
        parts.Add(new(pose,WorldTransform.Transform(mass.CenterOfMass,pose),mass,body,wind));

    internal bool Resolve(){
        Center=Velocity=Spin=Wind=default;
        Kg=0;
        foreach(var p in parts){
            Kg+=p.Kg;
            Center+=p.Center*p.Kg;
            Velocity+=(Vector3D)p.Body.LinearVelocity*p.Kg;
            Wind+=p.Wind*p.Kg;
        }
        if(!(Kg>0 && double.IsFinite(Kg)))return false;
        Center/=Kg;
        Velocity/=Kg;
        Wind/=Kg;
        if(parts.Count==1){
            Spin=(Vector3D)parts[0].Body.AngularVelocity;
            return true;
        }
        Vector3D x=default,y=default,z=default,momentum=default;
        foreach(var p in parts){
            var r=p.Center-Center;
            // Parallel-axis theorem, in world axes about the shared center.
            Vector3D Column(Vector3D axis)=>p.Momentum(axis)+
                Vector3D.Cross(r,Vector3D.Cross(axis,r))*p.Kg;
            x+=Column(Vector3D.UnitX);
            y+=Column(Vector3D.UnitY);
            z+=Column(Vector3D.UnitZ);
            momentum+=p.Momentum((Vector3D)p.Body.AngularVelocity)+
                Vector3D.Cross(r,((Vector3D)p.Body.LinearVelocity-Velocity)*p.Kg);
        }
        double det=Vector3D.Dot(x,Vector3D.Cross(y,z));
        if(!(det>0 && double.IsFinite(det)))return false;
        inverseX=Vector3D.Cross(y,z)/det;
        inverseY=Vector3D.Cross(z,x)/det;
        inverseZ=Vector3D.Cross(x,y)/det;
        Spin=AngularChange(momentum);
        return double.IsFinite(Spin.LengthSquared());
    }
    internal Vector3D AngularChange(Vector3D torque)=>new(Vector3D.Dot(inverseX,torque),
        Vector3D.Dot(inverseY,torque),Vector3D.Dot(inverseZ,torque));
    internal Vector3D RelativeFlow(int i,Vector3D point){
        var p=parts[i];
        return (Vector3D)p.Body.LinearVelocity-Velocity+Wind-p.Wind+
            Vector3D.Cross((Vector3D)p.Body.AngularVelocity,point-p.Center)-Vector3D.Cross(Spin,point-Center);
    }
    internal RigidBodyData Apply(int i,Vector3D dv,Vector3D dw){
        var p=parts[i];
        var body=p.Body;
        body.LinearVelocity+=(Vector3)(dv+Vector3D.Cross(dw,p.Center-Center));
        body.AngularVelocity+=(Vector3)dw;
        return body;
    }
}
