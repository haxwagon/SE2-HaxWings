"""Local part meshes use the same origins as the moving collision hulls."""
from equipment import hardware,chute_sizes
from definitions import glider_sizes
from math import pi,sin,cos
import sdk
W,G,D,Y,C,L='PaintedMetalColorable','PaintedMetalGrey','PaintedMetalDarker','PaintedMetalYellow','BrushedMetal','EmissiveWhite'
def box_hull(w,h,d):
    return [(x*w,y*h,z*d) for y in (-.5,.5) for x,z in ((-.5,-.5),(-.5,.5),(.5,.5),(.5,-.5))]

def case_builder(lod,origin=.125):
    v=[];t=[];m=[]
    def box(col,x,y,z,w,h,d,cut=.006):
        b=len(v)
        a=w/2;c=d/2
        r=min(a*.45,c*.45,cut)
        ring=[(-a+r,-c),(a-r,-c),(a,-c+r),(a,c-r),(a-r,c),(-a+r,c),(-a,c-r),(-a,-c+r)]
        if lod or cut==0 or min(w,d)<.016:ring=[(-a,-c),(a,-c),(a,c),(-a,c)]
        n=len(ring)
        for k in (-1,1):
            for u,l in ring:v.append((origin+x+u,-origin-z-l,origin+y+k*h/2))
        def tri(i,j,k):t.append((b+i,b+j,b+k));m.append(col)
        for i in range(1,n-1):tri(0,i,i+1);tri(n,n+i+1,n+i)
        for i in range(n):
            j=(i+1)%n
            tri(i,n+i,n+j);tri(i,n+j,j)
    return (v,t,m),box

def hatch(width,depth,lod):
    (v,t,m),box=case_builder(lod)
    inset=0 if lod==2 else .046
    box(G,0,-.021,0,width-inset,.408,depth-inset,.034)
    if lod==2:
        box(W,0,.215,0,width*.96,.066,depth*.96)
        return (v,t,[W]*len(m))
    for s in (-1,1):
        box(W,s*width*.245,.204,0,width*.477,.06,depth*.96,.046)
        box(C,s*width*.434,.238,0,.06,.012,depth*.63)
        for k in (-1,1):
            box(D,s*width*.434,.239,k*depth*.246,.06,.018,depth*.099)
            box(Y,s*width*.34,.237,k*depth*.36,.08,.006,depth*.13)
            if not lod:
                for j in range(4):box(D,s*width*.235,.237,k*depth*(.31+j*.032),.102,.006,.011)
        if not lod or depth>.5:box(D,s*.028,.237,0,.042,.007,.296)
        box(Y,s*.032,.243,0,.024,.005,.24)
        box(L,s*width*.14,.237,0,.034,.006,.073)
        if not lod:
            # Recessed handle, retaining screws and paired latches on each lid.
            for k in (-1,1):
                box(G,s*width*.26,.236,k*depth*.168,width*.248,.004,width*.125,.016)
                box(D,s*width*.26,.239,k*depth*.168,width*.203,.003,width*.078,.009)
                box(C,s*width*.26,.243,k*depth*.168,width*.145,.006,width*.034)
                for j in (-1,1):
                    box(C,s*width*.36,.242,k*depth*.36+j*.029,.012,.004,.012,.004)
                box(Y,s*width*.419,.244,k*depth*.153,.021,.008,.041)
            for j in range(5):
                box(D,s*width*.292,.237,width*.028*(j-2),width*.112,.005,width*.013,.002)
    # A recessed gate and chamfered rim at each side connection.
    for nx,nz in [(-1,0),(1,0),(0,-1),(0,1)]:
        plane=(width if nx else depth)/2
        def point(u,y,d):
            v.append((.125+nx*(plane+d)+nz*u,-.125-nz*(plane+d)+nx*u,.125+y))
        def tri(i,j,k,col):
            t.append((i,j,k));m.append(col)
        rings=[(.199,-.024,G),(.19,0,W),(.172,0,Y),(.158,-.009,D),(.126,-.009,C),(.117,-.016,D)]
        if lod:rings=[(.19,0,Y),(.153,0,Y)]
        for row,(radius,d,col) in enumerate(rings):
            n=len(v)
            a=radius*.77
            for u,y in [(-a,-radius),(a,-radius),(radius,-a),(radius,a),(a,radius),(-a,radius),(-radius,a),(-radius,-a)]:
                point(u,y,d)
            if row:
                for i in range(8):
                    p=n+i;q=n+(i+1)%8
                    tri(p-8,q-8,q,col);tri(p-8,q,p,col)
        for i in range(1,7):tri(n,n+i,n+i+1,D)
        if not lod:
            for side in (-1,1):
                n=len(v)
                for u,y in [(-.01,-.095),(.01,-.095),(.01,.095),(-.01,.095)]:
                    point(u+side*.032,y,-.014)
                tri(n,n+1,n+2,Y);tri(n,n+2,n+3,Y)
    for size,y,mat in ((.5,-.228,C),(.47,-.234,D),(.438,-.24,Y),(.382,-.244,G)):
        box(mat,0,y,0,size,.008,size,.055)
    for s in (-1,1):
        box(D,s*.091,-.248,0,.17,.003,.326,.029)
        box(Y,s*.033,-.249,0,.034,.002,.249)
    return (v,t,m)

def canopy(r,lod):
    v=[];t=[];m=[]
    n=(32 if r<1 else 64,16 if r<1 else 32,16,12,8)[lod]
    bands=(10,2 if r<1.5 else 3 if r<2 else 5,4,2,1)[lod]
    def face(a,b,c,col):
        t.append((a,b,c));m.append(col)
    # Canopy axis is local +Y. A vent at the crown stabilizes the cup.
    for j in range(bands+1):
        p=.08+(pi/2-.08)*j/bands
        for i in range(n):
            a=2*pi*i/n
            d=r*sin(p)*(1+.026*(i%2) if n>=32 else 1)
            v.append((d*cos(a),-d*sin(a),r*(1.95+.72*cos(p))))
    for j in range(bands):
        for i in range(n):
            a=j*n+i;b=j*n+(i+1)%n
            col=Y if (i*16//n)%4==0 else W if (i*16//n)%2 else G
            if j==bands-1 and bands>=4:col=D
            face(a,b+n,a+n,col);face(a,b,b+n,col)
    inner=len(v)
    v.extend((x*1.002,y*1.002,z+.014) for x,y,z in v[:inner])
    for (a,b,c),col in list(zip(t,m)):face(a+inner,c+inner,b+inner,col)
    if lod<3:
        for i in range(16):
            a=2*pi*i/16
            b=len(v)
            for y,d in ((.24,.11),(1.95*r,r)):
                for k in range(3):
                    q=2*pi*k/3
                    v.append((d*cos(a)+.014*cos(q),-d*sin(a)+.014*sin(q),y))
            for k in range(3):
                p=b+k;q=b+(k+1)%3
                face(p,p+3,q+3,C);face(p,q+3,q,C)
    return v,t,([W]*len(m) if lod==4 else m)

def cassette(folder,key,d,side):
    walls=[(0,y,0,.5,.036,d) for y in (-.232,.232)]
    walls+=[(0,0,z,.48,.428,.036) for z in (-d/2+.018,d/2-.018)]
    walls+=[(-side*.245,0,0,.01,.428,d)]
    def body(lod):
        mesh,box=case_builder(lod)
        for x,y,z,w,h,length in walls:
            box(G,x,y*.975,z,w,h-.011 if y else h,length,0)
        for sign in (-1,1):
            box(W,0,sign*.242,0,.488,.008,d-.012,.024)
            if lod:continue
            # Inset service panels, guide rails, direction arrow and hinge knuckles.
            for i in (-1,1):
                box(D,i*.201,sign*.246,0,.026,.0025,d-.08)
                box(C,i*.201,sign*.2475,0,.012,.002,d-.13)
                for j in (-1,1):
                    z=j*(d/2-.106)
                    box(D,i*.14,sign*.247,z,.034,.003,.034,.012)
                    box(C,i*.14,sign*.249,z,.016,.0015,.016,.006)
            for j in (-1,1):
                box(G,0,sign*.246,j*d*.221,.316,.004,d*.32,.035)
                box(W,0,sign*.248,j*d*.221,.298,.003,d*.32-.018,.03)
            box(D,0,sign*.246,0,.3,.004,.127,.023)
            box(C,-side*.033,sign*.248,0,.166,.003,.024)
            # Point outboard, parallel to the deployment axis.
            base=len(mesh[0])
            for k in (-1,1):
                for u,r in ((.045,-.048),(.128,0),(.045,.048)):
                    mesh[0].append((.125+side*u,-.125-side*sign*r,.125+sign*(.249+k*.0008)))
            for a,b,c in ((0,1,2),(3,5,4),(0,3,4),(0,4,1),(1,4,5),(1,5,2),(2,5,3),(2,3,0)):
                mesh[1].append((base+a,base+c,base+b));mesh[2].append(Y)
            for j in (-1,1):
                box(D,side*.247,sign*.226,j*(d/2-.137),.004,.023,.154)
                box(C,side*.249,sign*.226,j*(d/2-.137),.0018,.013,.109)
        return mesh
    def door(lod,compact=False):
        mesh,box=case_builder(lod,0)
        if lod:
            box(W,0,0,0,.01,.209,d-.08,0)
            return mesh
        if compact:
            # Keep the small moving shutter under 32 triangles including the marker.
            box(W,0,.005,0,.0094,.199,d-.08)
            box(Y,0,-.0995,0,.01,.01,d-.08)
        else:
            box(G,0,0,0,.006,.209,d-.08)
        for j in (-1,1):
            if not compact:box(W,j*.00355,.005,0,.0023,.187,d-.094)
            if not compact:box(Y,j*.0037,-.0995,0,.0026,.01,d-.08)
            # The seam is the shaft. Each leaf carries one half of the head.
            # Blender +Y points forward (SE2 -Z), independent of wing handedness.
            v,f,m=mesh
            n=len(v)
            v.extend([(j*.005,.145,-.0945),(j*.005,-.080,.018),(j*.005,-.006,-.0945)])
            f.append((n,n+1,n+2) if j>0 else (n,n+2,n+1))
            m.append(Y)
            if compact:continue
            for k in (-1,1):
                box(D,j*.0045,.071,k*(d/2-.105),.00094,.022,.077)
        return mesh
    def assembly(case,shutter,angle):
        v,f,m=[l.copy() for l in case]
        for j in (-1,1):
            a=j*side*angle
            n=len(v)
            for x,z,y in shutter[0]:
                # Roll the lower leaf around the forward axis, just as in Device.Pose.
                x*=j
                dy=j*(y-.1045)
                v.append((.125+side*.245+cos(a)*x-sin(a)*dy,-.125+z,.125+j*.2095+sin(a)*x+cos(a)*dy))
            f.extend((n+a,n+b,n+c) for a,b,c in shutter[1]);m.extend(shutter[2])
        return v,f,m
    cases=[body(i) for i in (0,1)]
    shutters=[door(i) for i in (0,1)]
    sealed=[assembly(c,s,0) for c,s in zip(cases,shutters)]
    far,box=case_builder(2)
    box(W,0,0,0,.5,.5,d)
    sealed.append(far)
    # The placed closed box must occupy exact 25 cm cells. Thin separate walls
    # make poor snap surfaces. Switch to the open shell for live physics.
    sdk.build(folder,key,sealed,[([.125]*3,box_hull(.5,.5,d))])
    # Fold the four outer edges into a recess for the distant open case.
    v=[]; f=[]
    for x,h,length in ((-.25,.25,d/2),(.25,.25,d/2),(.25,.214,d/2-.036),(-.24,.214,d/2-.036)):
        for y,z in ((-h,-length),(h,-length),(h,length),(-h,length)):
            v.append((.125+side*x,-.125-z,.125+y))
    for i in range(12):
        j=i//4*4+(i+1)%4
        f.extend([(i,j,j+4),(i,j+4,i+4)])
    f.extend([(0,2,1),(0,3,2),(12,13,14),(12,14,15)])
    if side<0:f=[(a,c,b) for a,b,c in f]
    cases.append((v,f,[W]*len(f)))
    sdk.build(folder,'Housing',cases,[([.125+x,.125+y,.125+z],box_hull(w,h,l)) for x,y,z,w,h,l in walls])
    if d<2:shutters=[door(0,True)]
    sdk.build(folder,'Shutter',shutters,[([0]*3,box_hull(.01,.209,d-.08))])
    return assembly(cases[0],shutters[0],pi/2)

def export(build,icon,surface):
    for key,kind,title,info,size in hardware():
        import sys
        if '--mini' in sys.argv and size!='Mini':continue
        if '--heavy' in sys.argv and size!='Heavy':continue
        if '--airfoils' in sys.argv and kind.endswith('Gear'):continue
        if '--gear' in sys.argv and not kind.endswith('Gear'):continue
        if '--large-only' in sys.argv and size!='Large':continue
        if '--gliders' in sys.argv and not kind.startswith(('Glide','Delta')):continue
        if '--chute' in sys.argv and kind!='Chute':continue
        large=size=='Large'
        if '--surfaces' in sys.argv and kind.endswith('Gear'):continue
        folder=sdk.assets/key/'Geometry'
        folder.mkdir(exist_ok=True);sdk.metadata(folder)
        def foil(name,w,d,h,center=None,ratio=1,side=0):
            levels=[]
            for lod in ((0,1,2) if name=='Section07' and size=='Small' and kind.startswith('Delta') else (0,2)):
                (v,f,m),[(_,hull)]=build(name,w,d,ratio,side,lod,.039/h if name.startswith("Section") else None)
                if lod==1:m=[W if color==C else color for color in m]
                x,y,z=center or (0,0,0)
                levels.append(([(a-.125+x,b+.125-z,(c-.125)*h+y) for a,b,c in v],f,m))
                if lod==0:corners=[(a,b*h,c) for a,b,c in hull]
            sdk.build(folder,name,levels,[(list(center or (0,0,0)),corners)])
            return levels[0]
        if kind.endswith('Gear'):
            from wheels import gear
            gear(folder,key,kind,large,icon)
            continue
        if kind=='Chute':
            w,depth=chute_sizes[size]
            main=hatch(w,depth,0)
            sdk.build(folder,key,[main,hatch(w,depth,1),hatch(w,depth,2)],[([.125]*3,box_hull(w,.5,depth))])
            radius=7 if large else 5.5 if size=='Medium' else 4
            for name,factor in [('Reefed',.24),('Filling',.6),('Canopy',1.)]:
                # Fabric is visual only. The server checks the cells touching
                # the hatch face before launch.
                sdk.build(folder,name,[canopy(radius*factor,i) for i in (0,1,4)],
                    [([0,1.95*radius*factor,0],box_hull(radius*factor*1.38,.02,radius*factor*1.38))])
            parts=[(main,-.125,-.125,-.125,0)]
        else:
            # Nested sections share a straight aft hinge. The swept variant
            # progressively shortens the leading edge toward the wing tip.
            d,count=glider_sizes[size]
            s=-1 if kind.endswith('L') else 1
            delta=kind.startswith('Delta')
            main=cassette(folder,key,d,s)
            parts=[(main,-.125,-.125,-.125,0)]
            blade=surface(folder,.422,d*.177,.038)
            for j in range(1,count+1):
                length=d*(.756-(.49 if delta else .09)*j/count)
                aft=d*.2815-.003
                height=.72-.46*j/count
                panel=foil(f'Section{j:02}',.476,length,height)
                parts.append((panel,s*j*.426,aft-length*.5,0,0))
                parts.append((blade,s*(j*.426+.025),d*.37,0,0))
        icon(folder.parent/(key+'_Icon.png'),parts)
