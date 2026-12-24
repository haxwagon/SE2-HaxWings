import bpy,sys,math
from math import pi
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).parent))
import sdk
from definitions import designs
from math import sin,cos,tan,pi
W,G,D,Y,C,L='PaintedMetalColorable','PaintedMetalGrey','PaintedMetalDarker','PaintedMetalYellow','BrushedMetal','EmissiveWhite'
colors={"Rubber":(.032,.089,.28),W:(.74,.8,.84),G:(.16,.23,.3),D:(.028,.076,.19),Y:(1,.54,.02),C:(.49,.57,.62),L:(.44,.95,1)}
def icon(path,parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    for name,color in colors.items():
        mat=bpy.data.materials.new(name);mat.use_nodes=True
        mat.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(*color,1)
    pts=[]
    for (v,f,m),x,z,y,t in parts:
        pts2=[(u*cos(t)-d*sin(t)+x,u*sin(t)+d*cos(t)-z,h+y) for u,d,h in v]
        pts.extend(pts2)
        mesh=bpy.data.meshes.new('Array');mesh.from_pydata(pts2,[],f);mesh.update()
        ob=bpy.data.objects.new('Array',mesh);scene.collection.objects.link(ob)
        for name in colors:mesh.materials.append(bpy.data.materials[name])
        for tri,mat in zip(mesh.polygons,m):tri.material_index=list(colors).index(mat)
    scene.render.engine='CYCLES';scene.cycles.samples=3;scene.world=bpy.data.worlds.new('Studio')
    scene.world.color=(.6,.65,.72);scene.render.film_transparent=True
    scene.render.resolution_x=scene.render.resolution_y=200;scene.render.resolution_percentage=100
    bpy.ops.object.light_add(type='SUN');bpy.context.object.data.energy=3
    bpy.ops.object.camera_add();cam=scene.camera=bpy.context.object;cam.data.type='ORTHO'
    cam.rotation_euler=(1.73,0,1.08) if 'Gear' in path.name else (.91,0,.61)
    rot=cam.rotation_euler.to_matrix()
    bounds=list(zip(*(rot.transposed()@Vector(p) for p in pts)))
    center=Vector([(min(a)+max(a))/2 for a in bounds])
    cam.location=rot@(center+Vector((0,0,20)))
    cam.data.ortho_scale=1.08*max(max(a)-min(a) for a in bounds[:2])
    scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True);sdk.metadata(path)

# Local +X spans the wing, -Z leads and +Y is the upper skin.
def build(key,span,chord,ratio,side,lod,lip=None):
    vertices=[];faces=[];slots=[]
    def point(x,y,z):return (x+.125,-z-.125,y+.125)
    def tri(a,b,c,mat):
        faces.append((a,b,c));slots.append(mat)
    def plan(u,t):
        taper=max(.028,2*ratio-1)
        factor=1-(1-taper)*(u if side==1 else 1-u)
        return (span*(u-.5),chord*(.5-factor*(1-t)))
    # Rolled nose, shallow spar and a thin trailing edge. All profiles are convex.
    sections=[(0,-.038),(.035,-.136),(.13,-.202),(.24,-.239),(.53,-.239),
              (.998,-.038),(.998,.038),(.53,.239),(.24,.239),(.13,.202),(.035,.136),(0,.038)]
    sections=[(t,-h) for t,h in sections]
    if lip:
        sections=[(1,lip if h>0 else -lip) if t>.99 else (t,h) for t,h in sections]
    if lod==2:sections=[sections[i] for i in (0,3,4,5,6,7,8,11)]
    hull=[]
    for u in (0,1):
        for t,h in sections:
            x,z=plan(u,t)
            hull.append((x,h,z));vertices.append(point(x,h,z))
    n=len(sections)
    for i in range(1,n-1):
        tri(0,i+1,i,D);tri(n,n+i,n+i+1,D)
    for i,(t,h) in enumerate(sections):
        j=(i+1)%n
        if lip and t==1 and sections[j][0]==1 and lod!=2:
            # Recess for the round hinge nose. Leave the upper and lower skins
            # continuous right up to a narrow seam on both faces.
            left,right=i,n+i
            radius=.042 if key.startswith('Section') else .073
            for k in range(1,13):
                a=pi*k/12
                if k<12:
                    l=len(vertices);r=l+1
                    for x in (-span*.5,span*.5):
                        vertices.append(point(x,lip*cos(a),chord*.5-radius*sin(a)))
                else:l,r=j,n+j
                tri(left,l,r,D);tri(left,r,right,D)
                left,right=l,r
            continue
        mat=C if t==sections[j][0] else D if max(t,sections[j][0])<.05 else W
        tri(i,j,n+j,mat);tri(i,n+j,n+i,mat)
    if lod==2:return (vertices,faces,[W]*len(faces)),[([.125]*3,hull)]
    def patch(mat,uv,y):
        first=len(vertices)
        for u,t in uv:
            x,z=plan(u,t)
            vertices.append(point(x,y,z))
        for i in range(1,len(uv)-1):
            a,b,c=first,first+i,first+i+1
            tri(a,c,b,mat) if y>0 else tri(a,b,c,mat)
    def panel(mat,l,r,front,back,y):
        patch(mat,[(l,front),(r,front),(r,back),(l,back)],y)
    for sign in (1,-1):
        # Inlaid spar cap, root fasteners, chevrons and a contrasting tip band.
        panel(D,.007,.993,.256,.514,sign*.24)
        panel(C,.012,.988,.271,.286,sign*.241)
        bays=6 if span>=4 else 3 if span>1 else 2
        for i in range(bays):
            step=.96/bays
            l=.02+i*step;r=l+step-.009
            panel(W,l,r,.299,.5,sign*.241)
            if lod==0:
                for x in (l+.014,r-.014):
                    for t in (.32,.478):
                        panel(D,x-.005,x+.005,t-.009,t+.009,sign*.242)
        if sign>0:
            for z in (.307,.391):
                patch(Y,[(.42,z+.047),(.5,z),(.5,z+.029),(.42,z+.076)],.244)
                patch(Y,[(.5,z),(.58,z+.047),(.58,z+.076),(.5,z+.029)],.244)
        if lod<2:
            for x in (.11,.82):
                panel(D,x,x+.067,.329,.471,sign*.242)
                for k in range(4):
                    panel(C,x+.005,x+.062,.342+k*.032,.354+k*.032,sign*.243)
            for x in (.05,.928):
                panel(Y,x,x+.022,.300,.5,sign*.2425)
    return (vertices,faces,slots),[([.125]*3,hull)]

# Keep the original leading edge and trim the rear spar to a straight hinge.
def export_surface(folder,name,span,chord,height,z,ratio=1,side=0,static=False):
    levels=[]
    for lod in ((0,1,2) if name=='TailHeavy' else (0,2)):
        (v,f,m),[(_,hull)]=build(name,span,chord,ratio,side,lod,.07)
        if lod==1:m=[W if color==C else color for color in m]
        q=.125 if static else 0
        levels.append(([(x-.125+q,y+.125-z-q,(a-.125)*height+q) for x,y,a in v],f,m))
        if not lod:bounds=[(x,y*height,b+z) for x,y,b in hull]
    sdk.build(folder,name,levels,[([q]*3,bounds)])
    return levels[0]

def surface(folder,span,depth,radius):
    # Coordinates are relative to the center of the rotating wedge.
    # The half-round leading edge turns in the spar recess.
    levels=[]
    # The SDK assigns the broad, low-density wedges a single 32-triangle LOD.
    single=depth>.4
    for n in ((6,) if single else (10,4)):
        ring=[(-radius*sin(k*pi/n),radius*cos(k*pi/n)) for k in range(n+1)]
        ring.extend([(depth,-.006),(depth,.006)])
        ring.reverse()
        verts=[(x,h,z-depth*.5) for x in (-span*.5,span*.5) for z,h in ring]
        faces=[];mats=[]
        count=len(ring)
        def tri(a,b,c,mat):
            faces.append((a,b,c));mats.append(mat)
        for j in range(1,count-1):
            tri(0,j+1,j,C);tri(count,count+j,count+j+1,C)
        for i in range(count):
            j=(i+1)%count
            color=W if i in (1,count-1) else G
            tri(i,j,j+count,color);tri(i,j+count,i+count,color)
        if not levels:hull=verts
        levels.append(([(x,-z,y) for x,y,z in verts],faces,mats if n>=10 else [W]*len(mats)))
    sdk.build(folder,'Blade',levels,[([0,0,0],hull)])
    return levels[0]

for key,family,title,size,span,chord,ratio,side in designs():
    if '--hardware' in sys.argv or '--gear' in sys.argv:break
    if '--tail' in sys.argv and family!='Tail':continue
    if '--mini' in sys.argv or ('--heavy' in sys.argv and size!='Heavy'):continue
    folder=sdk.assets/key/'Geometry'
    folder.mkdir(exist_ok=True);sdk.metadata(folder)
    depth=chord*(.16 if ratio==.5 else .23)
    body=chord-depth-.003
    taper=max(.19,(chord*(2*ratio-1)-depth-.003)/body)
    height=1
    mesh=export_surface(folder,key,span,body,height,(body-chord)*.5,(taper+1)/2,side,True)
    blade=surface(folder,span-.006,depth,.069*height)
    icon(folder.parent/(key+'_Icon.png'),[(mesh,-.125,-.125,-.125,0),(blade,0,(chord-depth)*.5,0,0)])

from flight_models import export
if '--tail' not in sys.argv:export(build,icon,surface)
