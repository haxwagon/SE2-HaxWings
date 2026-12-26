"""Validate generated models, gear assemblies and server bindings after an SDK build."""
from pathlib import Path
import json,sys,struct,math
root=Path(__file__).resolve().parents[1]
mod=root/'Mod/HaxWings/Assets'
content=Path(sys.argv[1])/'Content'
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def value(p):return read(p)['$Value']
text=read(mod/'HaxWings.loc-texts')
ids=set()
groups={}
profiles=(root/'Plugin/Game/Profiles.cs').read_text()
devices=(root/'Plugin/Game/Hardware.cs').read_text()
def hull(f):
    file=f.with_name(f.stem+'_collision.gltf')
    doc=read(file)
    data=file.with_suffix('.bin').read_bytes()
    assert len(doc['nodes'])==1 and len(data)==doc['buffers'][0]['byteLength']
    view=doc['bufferViews'][0]
    return list(struct.iter_unpack('<fff',data[view['byteOffset']:view['byteOffset']+view['byteLength']]))
models=0
for folder in sorted(x for x in mod.iterdir() if x.is_dir()):
    key=folder.name
    mini=key.endswith("Mini")
    def get(part):return value(content/key/(key+'_'+part+'.def'))
    b=get('Block')
    assert b['Guid'] not in ids
    ids.add(b['Guid'])
    assert b['UIData']['Name'] in text
    groups.setdefault(b['BlockKind'],set()).add(b['PlacerDefinition'])
    server=get('ServerComposition')
    client=get('ClientComposition')
    for comp in server,client:assert b['Guid'] in str(comp),key
    assert all(x in devices for x in (b['Guid'],server['Guid'],client['Guid']))
    if 'NoseGear' in key:
        canonical=key.replace('NoseGear','MainGear')
        assert not (folder/'Geometry').exists()
        assert get('Model')['Model']==value(content/canonical/(canonical+'_Model.def'))['Model']
        if key.endswith('Small'):assert not get('Kind')['BlockGroups']
        continue
    if 'Gear' in key:
        count=2 if key.startswith('Fixed') else 4 if key.startswith('Rake') else 5
        assert len(read(folder/'Geometry'/(key+'_collision.gltf'))['nodes'])==count
    elif not key.startswith('Chute'):
        assert not mini,('retired wing is still installed',key)
        tier='Large' if key.endswith('Heavy') else 'Medium' if key.endswith('Large') else 'Small'
        assert text[b['UIData']['Name']].endswith(' · '+tier),key
        placement='Mini' if tier=='Small' else tier
        assert b['PlacerDefinition']==value(mod/(placement+'Placement.def'))['Guid'],key
        assert (folder/(key+'_Icon.png')).read_bytes().startswith(b'\x89PNG'),key
        assert b['UIData']['Icon']=='{G}'+value(folder/(key+'_Icon.png.meta'))['AssetID'],key
        assert (folder/'Geometry/Blade.model').is_file()
        if key.startswith(('Glide','Delta')):
            segments={'Large':20,'Medium':12,'Small':8}[tier]
            assert len(list((folder/'Geometry').glob('Section*.model')))==segments
            shell=read(folder/'Geometry'/(key+'_collision.gltf'))
            assert len(shell['nodes'])==1 and shell['nodes'][0]['translation']==[.125]*3
            assert len(read(folder/'Geometry/Housing_collision.gltf')['nodes'])==5
            side=-1 if key.startswith(('GlideL','DeltaL')) else 1
            faces=set(b['MountPointGeneratorSettings']['Directions'].split(', '))
            required={'Up','Down','Forward','Backward','Right' if side<0 else 'Left'}
            assert faces==required
            # Check the colliders reach every 25 cm cell centre on all five mounting faces.
            spans=[]
            for n in shell['nodes']:
                a=shell['accessors'][2*n['mesh']]
                spans.append([(t-.125+l,t-.125+h) for t,l,h in zip(n['translation'],a['min'],a['max'])])
            length={'Large':4,'Medium':2.5,'Small':1.5}[tier]
            for axis,sign in [(0,-side),(1,-1),(1,1),(2,-1),(2,1)]:
                dims=[.5,.5,length]
                cells=[[sign*d/2] if j==axis else [-d/2+.125+.25*i for i in range(int(4*d))] for j,d in enumerate(dims)]
                import itertools
                for point in itertools.product(*cells):
                    assert any(all(lo-1e-6<=x<=hi+1e-6 for (lo,hi),x in zip(box,point)) for box in spans), (key,point)
            for part in ['Housing','Shutter']:assert (folder/'Geometry'/(part+'.model')).is_file()
            assert value(folder/'Geometry'/'Housing.model')['CollisionShapesAsset']!=value(folder/'Geometry'/(key+'.model'))['CollisionShapesAsset']
        else:assert b['Guid'] in profiles
    if key.startswith('Chute'):
        assert get('Inventory')['Guid'] in str(server)
        w,h,d={'ChuteSmall':(.5,.5,.5),'ChuteMedium':(.5,.5,1.5),'ChuteLarge':(1.5,.5,1.5)}[key]
        shell=folder/'Geometry'/(key+'.model')
        assert read(shell.with_name(key+'_collision.gltf'))['nodes'][0]['translation']==[.125]*3
        assert set(hull(shell))=={(x*w,y*h,z*d) for x in (-.5,.5) for y in (-.5,.5) for z in (-.5,.5)}
        expected={'Conveyor':(0,-1,0),'ConveyorLeft':(-1,0,0),'ConveyorRight':(1,0,0),
                  'ConveyorFront':(0,0,-1),'ConveyorBack':(0,0,1)}
        ports=[e['Value'] for e in get('Model')['Dummies']['Changed'] if e['Value']['Name'].startswith('Conveyor')]
        assert len(ports)==5 and {p['Name'] for p in ports}==set(expected),key
        for p in ports:
            assert p['Type']=='29d45e5b-2ddf-4ba5-9031-885260550947' and p['Scale']==dict(X=.5,Y=.5,Z=.05)
            transform=p['Transform']['Transform']
            normal=expected[p['Name']]
            assert transform['Position']=={k:.125+a*s/2 for k,a,s in zip('XYZ',normal,(w,h,d))}
            x,y,z,q=(transform['Orientation'][k] for k in 'XYZW')
            facing=(-2*(x*z+q*y),2*(q*x-y*z),2*(x*x+y*y)-1)
            assert math.dist(facing,normal)<1e-6,(key,p['Name'],facing)
    for model in (folder/'Geometry').glob('*.model'):
        models+=1
        spec=value(model)
        guid=value(Path(str(model)+'.meta'))['AssetID']
        if model.stem==key:assert guid in get('Model')['Model']
        elif key.startswith('DownMainGear') and not mini and model.stem in ('Carrier','SlopeDoor'):
            continue # Original slope parts are retained as assets for older packages.
        else:assert guid in devices,model
        assert (content/key/'Geometry'/(model.stem+'.vrm')).is_file()
        assert any(m['MaterialName']=='PaintedMetalColorable' for m in spec['MaterialAssignments'])
        assert len(spec['GeometryAssets'])==len(list(model.parent.glob(model.stem+'*.fbx')))
        if model.stem==key and ('Gear' in key or key.startswith(('Glide','Delta'))):continue
        if model.stem=='Housing':continue
        v=hull(model)
        if model.stem=='Shutter':
            assert 'PaintedMetalYellow' in spec['GeometryAssets'][0]['UsedMaterials'],model
            for axis,half in enumerate((.005,.1045,{'Large':2,'Medium':1.25,'Small':.75}[tier]-.04)):
                assert all(abs(abs(p[axis])-half)<.00001 for p in v)
        if model.stem=='Tire':
            scale=2 if 'Large' in key else 2/3 if mini else 1
            assert len(v)==40 and all(abs(math.hypot(y,z)-(.146 if 'Large' in key else .163)*scale)<1e-5 and abs(abs(x)-.042*scale)<1e-5 for x,y,z in v)
            if key.startswith('Rake'):
                assert v==hull(mod/key.replace('Rake','Down')/'Geometry/Tire.model'),key
        if model.stem in ('Sleeve','MiddleTube','InnerTube'):
            scale=2 if 'Large' in key else 2/3 if mini else 1
            half,r,heavy={'Sleeve':(.32,.055,.066),'MiddleTube':(.31,.051,.060),'InnerTube':(.30,.046,.054)}[model.stem]
            radius=(heavy if scale==2 else r)*scale*((.75 if mini else .5) if key.startswith('Rake') else 1)
            assert len(v)==40 and all(abs(abs(y)-half*scale)<1e-5 and abs(math.hypot(x,z)-radius)<1e-5 for x,y,z in v)
        assert all(math.isfinite(x) for p in v for x in p)
        if model.stem=='Blade' or model.stem.startswith('Section'):
            glide=key.startswith(('Delta','Glide'))
            tail=key.startswith('Tail')
            chord=({'Large':4,'Medium':2.5,'Small':1.5} if glide else
                   {'Large':2,'Medium':1,'Small':1} if tail else {'Large':4,'Medium':2,'Small':1})[tier]
            if model.stem=='Blade':
                span=.422 if glide else ({'Large':4,'Medium':2,'Small':1} if tail else {'Large':5,'Medium':2.5,'Small':1})[tier]-.006
                radius=.038 if glide else .069
                length=chord*(.177 if glide else .16 if key.startswith('Sweep') else .23)
                assert len(v)==(18 if length>.4 else 26)
                for x,y,z in v:
                    assert abs(abs(x)-span*.5)<1e-5
                    assert (abs(z-length*.5)<1e-5 and abs(abs(y)-.006)<1e-5) or abs(math.hypot(z+length*.5,y)-radius)<1e-5
                continue
            else:
                assert len(v)==24
                ratio=int(model.stem[-2:])/segments
                span=.476
                height=.72-.46*ratio
                length=chord*(.756-(.49 if key.startswith('Delta') else .09)*ratio)
            for x,y,z in v:
                taper=1
                assert abs(abs(x)-span*.5)<1e-5
                assert any(abs(abs(y)-h*height)<1e-5 and abs(z-length*(.5-taper*(1-u)))<1e-5 for u,h in
                           [(0,.038),(.035,.136),(.13,.202),(.24,.239),(.53,.239),(1,.039/height)]),model
assert len(ids)==59 and len(groups)==21 and sorted(map(len,groups.values()))==[2]*4+[3]*17
print(f'PASS {len(ids)} blocks, 17 three-size designs including parachutes and 8 legacy IDs, {models} models and matching moving hulls')
