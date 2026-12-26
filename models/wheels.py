"""Wheel wells, hinged stays, machined rims and segmented tread."""
from math import cos,sin,pi
from flight_models import W,G,D,Y,C,L,box_hull
import sdk

# Half length, normal radius, heavy radius and full travel in leg coordinates.
tubes={'Sleeve':(.32,.055,.066,.375),'MiddleTube':(.31,.051,.060,.82),'InnerTube':(.30,.046,.054,1.21)}

def raw_mesh(part,kind,scale,lod):
    v=[];f=[];m=[]
    origin=.125 if part=='Box' else 0
    def vertex(x,y,z):
        v.append((origin+scale*x,-origin-scale*z,origin+scale*y))
    def tri(a,b,c,color):
        f.append((a,b,c));m.append(color)
    def box(c,x,y,z,w,h,d,theta=0):
        n=len(v)
        for i,j,k in box_hull(w,h,d):
            vertex(x+i,y+j*cos(theta)-k*sin(theta),z+j*sin(theta)+k*cos(theta))
        for a,b,e in [(0,2,1),(0,3,2),(4,5,6),(4,6,7)]:
            tri(a+n,b+n,e+n,c)
        for a in range(4):
            b=(a+1)%4
            tri(n+a,n+b,n+4+b,c);tri(n+a,n+b+4,n+a+4,c)
    def lathe(profile,segments,alongX=True,y=0,z=0):
        for j,(ax,r,col) in enumerate(profile):
            n=len(v)
            for i in range(segments):
                a=i*2*pi/segments
                if alongX:vertex(ax,y+r*cos(a),z+r*sin(a))
                else:vertex(r*sin(a),ax,r*cos(a))
            if j:
                for i in range(segments):
                    a=n+i;b=n+(i+1)%segments
                    tri(a-segments,b-segments,b,col);tri(a-segments,b,a,col)
        for i in range(1,segments-1):
            k=n-(len(profile)-1)*segments
            tri(k,k+i+1,k+i,profile[0][2]);tri(n,n+i,n+i+1,profile[-1][2])
    rake=kind.startswith('Rake')
    side=kind.startswith('Side')
    fixed=kind.startswith('Fixed')
    if part=='Box':
        if fixed:
            box(W,0,.215,0,.5,.07,.5)
            box(G,0,.137,0,.305,.09,.412)
            if lod!=2:
                for k in (-1,1):
                    box(C,k*.132,.081,0,.039,.038,.365)
                    box(Y,k*.132,.061,.101,.029,.005,.109)
        elif rake:
            # The two triangular end caps follow the sloped hull plane.
            for k in ([-1,1] if lod!=2 else [0]):
                n=len(v)
                for z in ((-.75,.75) if k==0 else (-.018,.018)):
                    for x,y in [(-.5,-.5),(.5,.5),(-.5,.5)]:vertex(x,y,k*.732+z)
                for a,b,c in [(0,2,1),(3,4,5),(0,1,4),(0,4,3),(1,2,5),(1,5,4),(2,0,3),(2,3,5)]:tri(n+a,n+b,n+c,W)
            if lod!=2:
                box(W,-.018,.482,0,.964,.036,1.428)
                box(G,-.479,0,0,.03,.93,1.428)
        elif lod==2:box(W,0,0,0,.5,.5,1.5)
        else:
            box(W,0,.232,0,.5,.036,1.5)
            box(W,-.229,-.016,0,.03,.46,1.49)
            if side:box(G,.018,-.232,0,.464,.036,1.5)
            else:box(W,.229,-.016,0,.03,.46,1.49)
            for k in (-1,1):box(G,0,-.002,k*.733,.43,.427,.034)
        if not fixed and lod!=2:
            x,y=(-.094,.08) if rake else (.165,0) if side else (0,0)
            roof=.464 if rake else .214
            # Cast roof brackets for the trunnion or the two swing-arm pivots.
            for z in (-.658,-.433) if side else (-.69,-.465) if rake else (-.582,-.357):
                box(G,x,(roof+y+.058)/2,z,.092,roof-y-.047,.078)
                box(C,x,y+.07,z,.078,.055,.07)
                box(Y,x,y+.103,z,.094,.014,.081)
            for k in (-1,1):
                box(D,-.07 if rake else 0,roof-.005,k*.535,.275,.012,.236)
                for j in (() if lod else (-1,1)):
                    box(C,-.071+(j*.095 if rake else j*.067),roof-.016,k*.535,.021,.013,.188)
            if not lod:
                # Inset ventilation and fasteners on the inboard cheek.
                x=-.494 if rake else -.244
                for z in (-.446,0,.446):
                    box(D,x-.001,0,z,.003,.312,.414)
                    box(W,x-.003,0,z,.002,.289,.39)
                    for k in (-1,1):
                        for j in (-1,1):box(C,x-.0045,.108*k,z+.161*j,.002,.021,.021)
                for j in range(6):box(G,x-.0045,0,.38+j*.028,.002,.159,.013)
                box(Y,x-.0045,0,-.447,.002,.202,.022)
                if not (side or rake):
                    for z in (-.343,.343):
                        box(D,.245,0,z,.003,.335,.646)
                        box(W,.247,0,z,.002,.312,.615)
                        box(Y,.2485,.12,z,.002,.014,.395)
                        for i in range(5):box(G,.2485,-.052,z+.16+i*.023,.002,.1,.013)
    elif part in ('Door','SideDoor','SlopeDoor'):
        w,h,d=leaf(part)
        box(W,0,0,0,w,.021,d)
        if lod!=2:
            box(D,0,.013,0,w-.024,.007,d-.026)
            box(G,0,.0175,0,w-.043,.004,d-.05)
            for k in (-1,1):
                box(C,0,.022,k*(d*.5-.071),w-.02,.009,.027)
                box(D,0,-.0114,k*(d*.5-.042),w-.055,.002,.011)
                box(Y,0,-.012,k*(d*.5-.063),min(.105,w*.45),.003,.012)
                for j in (-1,1):
                    box(G,j*(w*.5-.031),-.012,k*(d*.5-.027),.014,.003,.013)
    elif part in tubes:
        # Paintable end cap, seal bands and a machined sliding tube inside the casting.
        h,normal,heavy,_=tubes[part]
        r=heavy if scale==2 else normal
        if lod:lathe([(-h,r,W),(h,r,W)],12 if lod==1 else 8,False)
        else:
            lathe([(-h,r*.84,C),(-h+.009,r,D),(-h+.017,r,W),(-h+.047,r,W),
                   (-h+.051,r*.99,Y),(-h+.061,r*.99,Y),(-h+.065,r*.91,D),
                   (-h+.076,r*.9,C),(h-.035,r*.9,C),(h-.026,r,D),(h,r,W)],14,False)
    elif part in ('Leg','HeavyLeg','Oleo'):
        outer=part!='Oleo'
        r=.093 if part=='HeavyLeg' else .073 if outer else .042
        length=.51 if outer else .376
        h=length/2
        if lod==2:lathe([(-h,r,W),(h,r,W)],8,False)
        elif outer:
            lathe([(-h,r*.94,C),(-h+.018,r,D),(-h+.029,r,Y),(-h+.046,r,C),(-h+.05,r*.8,C),
                    (.085,r*.8,W),(.096,r,W),(.124,r,G),(.14,r*.81,G),(.232,r*.81,W),(h,r*.76,C)],(8 if rake else 10) if lod else 20,False)
            for k in (-1,1):
                box(C,k*(r*.79),-.046,0,.018,.295,.026)
                if not lod:
                    box(D,k*(r*.82),-.126,.026,.012,.162,.012)
                    box(G,k*(r*.82),-.17,.026,.02,.026,.074)
            lathe([(-.12,.034,C),(-.092,.049,D),(.092,.049,W),(.12,.034,C)],10 if lod else 20,True,h-.018,0)
        else:
            lathe([(-h,.049,W),(-h+.055,.049,W),(-h+.068,.04,D),(.155,.04,C),(.16,.044,D),(h,.044,C)],10 if lod else 24,False)
            box(G,0,-.119,.044,.056,.037,.046)
    elif part in ('Stay','Scissors','Carrier','SideCarrier','Yoke'):
        w,length,d=linksize(part)
        if lod==2:box(W,0,0,0,w,length,d)
        elif part=='Yoke':
            box(G,0,.041,0,.152,.033,.288)
            for k in (-1,1):
                box(W,k*.104,0,0,.036,.111,.292)
                for z in (-.1125,.1125):
                    box(C,k*.104,-.034,z,.047,.081,.064)
            lathe([(-.126,.024,C),(.126,.024,W)],12,True,-.043,.1125)
        else:
            r=d*.5
            for k in (-1,1):
                box(W,k*w*.33,0,0,.23*w,length,.78*r)
                box(C,k*w*.33,0,-.4*r,.185*w,length*.68,.2*r)
                lathe([(-w*.5,r*.67,G),(-w*.38,r,C),(w*.38,r,W),(w*.5,r*.67,G)],10 if lod else 16,True,k*length*.5,0)
            box(G,0,0,0,.74*w,.22*length,r*.43)
    elif part=='Tire':
        R=.158 if scale==2 else .175
        if lod==3:lathe([(-.039,R*.84,D),(-.026,R,'Rubber'),(.026,R,'Rubber'),(.039,R*.84,W)],12)
        elif lod==2:lathe([(-.038,R,W),(.038,R,W)],8)
        else:
            profile=[(-.046,.032,W),(-.039,.049,C),(-.032,.065,G),(-.035,.081,C),(-.04,.091,D),
                (-.044,R*.76,'Rubber'),(-.036,R*.93,'Rubber'),(-.026,R,'Rubber')]
            if not lod:
                for i in (-.015,0,.015):
                    profile.extend([(i-.002,R,'Rubber'),(i,R-.006,D),(i+.002,R,'Rubber')])
            profile.extend([(.026,R,'Rubber'),(.036,R*.93,'Rubber'),(.044,R*.76,'Rubber'),(.04,.091,'Rubber'),
                (.035,.081,C),(.032,.065,C),(.039,.049,G),(.046,.032,W)])
            if lod:profile=profile[::2]+[profile[-1]]
            lathe(profile,14 if lod else 36)
            if not lod:
                for j in range(10):
                    a=j*pi/5
                    for k in (-1,1):
                        box(C,k*.038,.059*cos(a),.059*sin(a),.01,.012,.01,a)
                        if j==0:box(Y,k*.044,.107,0,.004,.022,.009)
    elif part in ('Truck','Bogie'):
        bogie=part=='Bogie'
        if scale<1:
            if lod==2:
                box(W,0,.095,0,.168,.25,.056)
                return v,f,m
            # Fork straddles a single tire. The crosspiece sits above the tread.
            for k in (-1,1):
                box(W,k*.064,.096,0,.024,.221,.051)
                box(C,k*.064,.102,.026,.018,.156,.008)
            box(W,0,.202,0,.152,.036,.056)
            lathe([(-.084,.024,C),(-.075,.031,D),(.075,.031,W),(.084,.024,C)],8 if lod else 18)
            return v,f,[W]*len(m) if lod==2 else m
        if lod==2:
            box(W,0,0,0,.19,.1,.4 if bogie else .11)
            return v,f,m
        for z in ((-.184,.184) if bogie else (0,)):
            lathe([(-.095,.03,C),(-.075,.05,G),(-.052,.046,C),(.052,.046,W),(.075,.05,C),(.095,.03,G)],8 if lod else 20,True,0,z)
            if not lod:
                for k in (-1,1):box(D,k*.052,.028,z,.018,.06,.064)
        box(W,0,.015,0,.086,.073,.388 if bogie else .108)
        if bogie and lod<2:
            box(D,0,.056,0,.061,.013,.322)
            for k in (-1,1):box(Y,k*.044,.018,0,.004,.015,.272)
    if part in ('Leg','HeavyLeg','Oleo','Door','SideDoor','SlopeDoor'):
        m=[W if a==G else a for a in m]
    if part=='Tire':
        m=[{Y:W,G:D if not lod else W,C:C if not lod else W}.get(c,c) for c in m]
    return v,f,[W]*len(m) if lod==2 else m

def ratios(part,kind,S):
    if part=='Tire':return 1,1,1
    if S<1 and part=='Oleo':return .8,.62,.8
    if part in tubes and kind.startswith('Rake'):
        k=.75 if S<1 else .5
        return k,1,k
    if kind.startswith('Rake'):
        k=.75 if S<1 else .5
        if part in ('Box','SlopeDoor'):return k,k,1
        if part in ('Truck','Bogie'):return k,k,1
        if part in ('Leg','HeavyLeg'):return k,.60/.51,k
        if part=='Oleo':return k,.45/.376,k
        if part in ('Stay','Scissors'):return k,1,k
        return k,k,k
    if S<1 and part=='Box':return 1.5,1.5,1.5 if kind.startswith('Fixed') else 1
    if S<1 and part in ('SideDoor','Door'):return 1.5,1,1
    return 1,1,1

def mesh(part,kind,scale,lod):
    v,f,m=raw_mesh(part,kind,scale,lod)
    if part=='Bogie' and kind.startswith('Rake'):m=[W if color==Y else color for color in m]
    a,b,c=ratios(part,kind,scale)
    q=.125 if part=='Box' else 0
    if part=='Box' and 'Left' in kind:
        a=-a
        f=[(i,k,j) for i,j,k in f]
    return [(q+(x-q)*a,-q+(z+q)*c,q+(y-q)*b) for x,z,y in v],f,m

def leaf(part):
    return {'Door':(.21,.035,1.416),'SideDoor':(.421,.035,.708),'SlopeDoor':(.319,.035,1.416)}[part]

def linksize(part):
    return {'SideCarrier':(.056,.2661,.057),'Carrier':(.056,.2361,.057),'Scissors':(.063,.154,.038),'Stay':(.046,.185,.046),'Yoke':(.254,.147,.296)}[part]

def gear(folder,key,kind,large,icon):
    from mathutils import Vector,Quaternion
    from math import sqrt
    mini=key.endswith('Mini')
    S=2 if large else 2/3 if mini else 1
    rake=kind.startswith('Rake')
    fixed=kind.startswith('Fixed')
    side=kind.startswith('Side')
    bogie=large
    def col(p,w,h,d):
        return ([.125+a*S for a in p],box_hull(w*S,h*S,d*S))
    if fixed:blocks=[col((0,.215,0),.5,.07,.5),col((0,.13,0),.31,.1,.412)]
    elif rake:
        blocks=[col((-.018,.482,0),.964,.036,1.428),col((-.482,0,0),.036,.93,1.428)]
        for k in (-1,1):
            blocks.append(([.125,.125,.125+S*k*.732],[(S*x,S*y,S*z) for z in (-.018,.018) for x,y in [(-.5,-.5),(.5,.5),(-.5,.5)]]))
    else:
        blocks=[col((0,.232,0),.5,.036,1.5),col((-.232,-.016,0),.036,.46,1.49)]
        blocks.append(col((.018,-.232,0),.464,.036,1.5) if side else col((.232,-.016,0),.036,.46,1.49))
        blocks.extend(col((0,-.002,k*.733),.43,.427,.034) for k in (-1,1))
    def levels(name):
        if name=='Tire':return (0,1,3,2) if large else (0,1,2)
        if name=='Bogie' and rake:return (0,2)
        if name=='InnerTube' and large and not rake:return (0,1,2)
        if name=='Box' and mini and not fixed:return (0,1,2)
        return (0,1,2) if (large and name in ('Bogie','Leg','HeavyLeg') or name=='Box' and (large and not fixed or kind.startswith('Down'))) else (0,2)
    a,b,c=ratios('Box',kind,S)
    hand=-1 if 'Left' in kind else 1
    def scaled(p,hull):
        pts=[(x*a*hand,y*b,z*c) for x,y,z in hull]
        if hand<0:
            n=len(pts)//2
            pts=pts[:n][::-1]+pts[n:][::-1]
        return ([.125+(v-.125)*q for v,q in zip(p,(a*hand,b,c))],pts)
    blocks=[scaled(p,h) for p,h in blocks]
    main=mesh('Box',kind,S,0)
    sdk.build(folder,key,[mesh('Box',kind,S,k) for k in levels('Box')],blocks)
    if kind in ('DownMainGear','RakeMainGear'):
        names=['Tire','HeavyLeg' if large else 'Leg','Oleo','Bogie' if large else 'Truck','Yoke','Stay','Scissors','Carrier','SideCarrier','Door','SideDoor','SlopeDoor']
        if rake:names=names[:8]+['SlopeDoor']
        elif mini:names.remove('Carrier');names.remove('SlopeDoor')
        names.extend(tubes)
        for name in names:
            dims={'Truck':(.19,.1,.11),'Bogie':(.19,.1,.4),'Leg':(.146,.51,.146),'HeavyLeg':(.186,.51,.186),'Oleo':(.098,.376,.098)}
            if mini:dims['Truck']=(.168,.25,.056)
            if name in tubes:
                half,normal,heavy,_=tubes[name]
                r=S*(heavy if large else normal)
                hull=[(r*cos(i*pi/10),y*S,r*sin(i*pi/10)) for k in (-1,1)
                      for y in [k*half] for i in range(20)]
            elif name=='Tire':
                r=S*(.146 if large else .163)
                hull=[(x*S,r*cos(i*pi/10),r*sin(i*pi/10)) for x in (-.042,.042) for i in range(20)]
            else:
                size=dims[name] if name in dims else leaf(name) if name.endswith('Door') else linksize(name)
                hull=box_hull(*(S*u for u in size))
            a,b,c=ratios(name,kind,S)
            hull=[(a*x,b*(y+(.095*S if mini and name=='Truck' else 0)),c*z) for x,y,z in hull]
            sdk.build(folder,name,[mesh(name,kind,S,i) for i in levels(name)],[([0]*3,hull)])
    parts=[(main,-.125,-.125,-.125,0)]
    def show(name,p,q=None):
        v,f,m=mesh(name,kind,S,0)
        if q:
            vv=[]
            for a,b,c in v:
                i,j,k=q@Vector((a,c,-b));vv.append((i,-k,j))
            v=vv
        parts.append(((v,f,m),p[0]*S,p[2]*S,p[1]*S,0))
    def link(name,a,b):
        show(name,(a+b)*.5,Vector((0,-1,0)).rotation_difference(b-a))
    tilt=Quaternion((0,0,1),pi/6 if side or rake else 0)
    k0=ratios('Yoke',kind,S)[0]
    x=.42 if side else .116*k0 if rake else 0
    z=0 if fixed else -.69+.108*k0 if rake else -.582
    top=Vector((x,.08*k0 if rake else 0,z))
    radius=.158 if large else .175
    length=1.33/S if mini else 2
    reach=length-(.875-radius+top.y-radius*(1-k0)*(1/cos(pi/6)-1))
    hub=top+tilt@Vector((0,-length,0))
    x,y,z=hub
    for dz in ((-.184,.184) if bogie else (0,)):
        for k in ((0,) if mini else (-1,1)):
            end=Vector((x+k*.107,y,z+dz))
            show('Tire',end)
            if rake:
                start=Vector((x-(.04 if mini else 0),y,z+dz))
                joint=(start+end)*.5+Vector((0,sqrt(.185**2-((start-end).length/2)**2),0))
                link('Stay',start,joint);link('Stay',joint,end)
    show('Bogie' if bogie else 'Truck',hub)
    show('Leg' if not bogie else 'HeavyLeg',top+tilt@Vector((0,-(.30 if rake else .255),0)),tilt)
    for name,(half,_,_,travel) in tubes.items():
        show(name,top+tilt@Vector((0,-.034-half-travel,0)),tilt)
    show('Oleo',hub+tilt@Vector((0,.201*k0+.11656 if mini else .225 if rake else .188,0)),tilt)
    show('Yoke',top+tilt@Vector((0,.043*k0,.1125*k0)),tilt)
    for k in (-1,1):
        a=top+tilt@Vector((k*.094*k0,.013*k0,.225*k0));b=top+tilt@Vector((k*.094*k0,-.28,0))
        mid=(a+b)*.5+Vector((0,-.008,.01))
        link('Stay',a,mid);link('Stay',mid,b)
        if side or rake:
            p=top+Vector((0,0,(.1125+k*.1125)*k0))
            link('SideCarrier' if side else 'Carrier',p-Vector((.255,0,.076) if side else (.21,0,.108))*k0,p)
    a=top+tilt@Vector((0,-(.39 if mini else .43)-reach,.054*k0));b=hub+tilt@Vector((0,.20*k0 if mini else .065,.054*k0))
    mid=(a+b)*.5+Vector((0,0,sqrt(.154**2-((a-b).length/2)**2)))
    link('Scissors',a,mid);link('Scissors',mid,b)
    if not fixed:
        for k in (-1,1):
            if rake:
                a=k*2.01
                q=Quaternion((0,0,1),pi/4)
                elbow=Quaternion((0,0,1),a)
                hinge=Vector((k*.65,.023,0))
                p=hinge+elbow@Vector((-k*.162,0,0))
                show('SlopeDoor',q@p*k0,Quaternion((0,0,1),pi/4+a))
                mid=hinge+elbow@Vector((-k*.324,0,0))
                angle=a-k*2.94
                show('SlopeDoor',q@(mid+Quaternion((0,0,1),angle)@Vector((-k*.162,0,0)))*k0,Quaternion((0,0,1),pi/4+angle))
            elif side:
                a=pi/2
                r=.232*(1.5 if mini else 1)
                show('SlopeDoor' if rake else 'SideDoor',(r*sin(a),-r*cos(a),k*.712),Quaternion((0,0,1),a)@Quaternion((1,0,0),-k*pi/2))
            else:show('Door',Vector((.214*k,-.337,0))*(1.5 if mini else 1),Quaternion((0,0,1),k*pi/2))
    if hand<0:
        for j,((verts,faces,mats),x,z,y,r) in enumerate(parts[1:],1):
            parts[j]=(( [(-u,v,w) for u,v,w in verts],[(a,c,b) for a,b,c in faces],mats),-x,z,y,r)
    icon(folder.parent/(key+'_Icon.png'),parts)
