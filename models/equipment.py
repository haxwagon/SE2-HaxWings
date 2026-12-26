"""Flight hardware and matching SDK and simulation identifiers."""
from definitions import asset,uid,doc,designs,wing_tiers,glider_sizes
import json
from pathlib import Path
here=Path(__file__).parent
chute_sizes={'Small':(.5,.5),'Medium':(.5,1.5),'Large':(1.5,1.5)}
def hardware():
    for family,title,desc in [
        ('GlideL','Telescoping glider wing L','Straight telescoping lift panel, extends left.'),
        ('GlideR','Telescoping glider wing R','Straight telescoping lift panel, extends right.'),
        ('DeltaL','Telescoping swept glider L','Tapered telescoping panel, extends left and aft.'),
        ('DeltaR','Telescoping swept glider R','Tapered telescoping panel, extends right and aft.'),
        ('Chute','Parachute hatch','Full drag on deployment. In dense air allow 160, 300 or 500 t per Small, Medium or Large canopy. Feed supplies through the base or any side. Keep the hatch clear.'),
        *[(path+'MainGear',label+' landing gear',desc+' Optional steering up to 55°.')
          for path,label,desc in [('Fixed','Fixed','Always down. Lower and raise adjust strut reach.'),('Down','Vertical','Folds down from an underside bay. Set the deployed wheel direction from −180° to +180°.'),('Rake','45°','Sloped doors. The strut angles 30° out from vertical, then extends.'),('Side','Side','Folds down 30° out from vertical, then extends.')]]]:
        handed=family.startswith(('Rake','Side'))
        for size in (('Small','Medium','Large') if family=='Chute' else ('Small','Large','Mini') if family.endswith('Gear') else wing_tiers):
            yield family+size,family,title+(' R' if handed else ''),desc,size
            if handed:
                left=family.replace('Main','Left')
                yield left+size,left,title+' L',desc,size

def generate_hardware(base,texts,write_def):
    for key,label in zip(('Extend','Pause','Retract','Open','Cut','Auto','Level','Half','Full'),
            ('Extend wing','Pause wing','Retract wing','Deploy parachute','Cut and repack','Automatic control','Neutral','Flaps 12°','Flaps 25°')):
        texts['HaxWings_Action'+key]=label
    def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
    rows=[]
    texts.update(HaxWings_ActionSteer='Steering on',HaxWings_ActionStraight='Steering off',HaxWings_ActionLower='Lower gear',HaxWings_ActionRaise='Raise gear',HaxWings_ActionBrake='Toggle wheel brake',HaxWings_ActionStop='Stop gear')
    fixed={k:(span,chord,ratio,side) for k,f,title,size,span,chord,ratio,side in designs()}
    wings=[(k,f,title+' wing','Integrated trailing edge. Point the yellow arrows forward.',size) for k,f,title,size,*_ in designs()]
    # Keep the old composition IDs loadable without duplicating any meshes or build groups.
    legacy=[(k.replace('MainGear','NoseGear'),f.replace('MainGear','NoseGear'),title,info,size)
            for k,f,title,info,size in hardware() if f.endswith('MainGear') and size!='Mini']
    for i,(key,family,title,info,size) in enumerate(wings+list(hardware())+legacy):
        hidden='NoseGear' in family
        source=key.replace('NoseGear','MainGear')
        asset(key)
        name='HaxWings_'+key
        gear=family.endswith('Gear')
        retract=gear and not family.startswith('Fixed')
        group='Landing' if gear else 'Equipment' if family=='Chute' else 'Wings' if key in fixed else 'Deployables'
        kind=family+'Small/'+family+'Small_Kind.def'
        first=dict(Wings='StraightSmall',Landing='FixedMainGearSmall',Equipment='ChuteSmall',Deployables='GlideLSmall')[group]
        groupPath=first+'/'+group+'.def'
        if key==first:
            texts['HaxWings'+group]='HaxWings · '+dict(Wings='Atmospheric wings',Equipment='Parachutes',Landing='Landing gear',Deployables='Telescoping wings')[group]
            write_def(groupPath,'Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockGroupDefinitionObjectBuilder',
                Name='HaxWings'+group,Order=119+['Wings','Deployables','Equipment','Landing'].index(group),Subcategories=[{'Key':uid(group),'Value':'5d392093-ea09-4c07-bfee-de369bb5399f'}],BlockKinds=[])
        label='HaxWings · '+title
        tier=size if family=='Chute' else {'Small':'Medium','Large':'Large','Mini':'Small'}[size] if gear else wing_tiers[size]
        large=tier=='Large'
        mini=tier=='Small'
        texts[name]=label+' · '+tier
        if size=='Small':
            texts[name+'Kind']=label
            texts[name+'Info']=info+' Press R for size.'
            write_def(kind,'Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder',
                Name=name+'Kind',Description=name+'Info',OrderingPriority=i+1-int(gear),BlockGroups=[] if hidden else [{'Key':uid(key+'/Group'),'Value':uid(groupPath)}])
        chute=family=='Chute'
        prefix='FabricationBay' if chute else 'BayDoor'
        path=here/'templates'/prefix
        files={f.stem[len(prefix)+1:]:read(f) for f in path.glob('*.partialdef')}
        if chute:
            files['Inventory']=read(path/(prefix+'_Inventory.def'))
            texts[name+'InventoryName']=texts[name]+' · Repack supply'
        def file(part):return f'{key}/{key}_{part}.'+('def' if part=='Inventory' else 'partialdef')
        refs={}
        for part,value in files.items():
            data=value['$Value']
            m=data.get('Manipulator',data)
            refs[m['Guid']]=uid(file(part))
        for part,value in files.items():
            data=value['$Value']
            m=data.get('Manipulator',data)
            if part=='Block':
                m['UIData']['Name']=name
                m.update(BlockKind=uid(kind),PlacerDefinition=uid(('Mini' if mini and family!='Chute' else tier)+'Placement.def'))
                m['UIData']['Icon']='{G}'+uid(f'{source}/{source}_Icon.png')
                m['ConsumedResource']['Amount']=1
                m['PCU']=30
                if gear:
                    m['MountPointGeneratorSettings']['Directions']='Up, Forward, Backward, Left'+(', Right' if family.startswith(('Fixed','Down')) else '')+(', Down' if family.startswith('Side') else '')
                    if 'LeftGear' in family:m['MountPointGeneratorSettings']['Directions']=m['MountPointGeneratorSettings']['Directions'].replace('Left','Right')
                if group=='Deployables':
                    m['MountPointGeneratorSettings']['Directions']='Up, Down, Forward, Backward, '+('Right' if family.endswith('L') else 'Left')
            if part=='Inventory':
                m.update(MaxStacks=1,MaxMass=500,InventoryName=name+'InventoryName',WhitelistedItems=['824e331b-a798-479e-9276-5d35dc02df35'])
            if part=='Model':
                model='{G}'+uid(f'{source}/Geometry/{source}.model')
                m.update(Model=model,BuildProgressModels=[{'Key':uid(key+'/full'),'Value':{'BuildRatioLowerBound':0,'Model':model,'PartChanges':{'_data':[]}}}])
                d=m['Dummies']
                use=d['Changed'][0]['Value']
                use.update(Name='FlightPanel',Scale=dict(X=.28,Y=.24,Z=.05))
                use['Transform']['Transform']['Position'].update(X=.125,Y=.37,Z=.125 if key not in fixed else .125-.12*fixed[key][1])
                if gear:use['Transform']['Transform']['Position'].update(Y=.125+(.5 if family.startswith('Rake') else .25)*(2 if large else 1)-.01)
                ports=[use]
                if chute:
                    w,depth=chute_sizes[size]
                    # Preserve the existing base socket ID. Each template
                    # supplies the outward orientation for one mounting face.
                    sockets={e['Value']['Name']:e['Value'] for e in d['Changed']}
                    for face,template,x,y,z in [
                        ('','ConveyorBeamAPit',0,-.25,0),
                        ('Left','Conveyor-1',-w/2,0,0),('Right','Conveyor1',w/2,0,0),
                        ('Front','ConveyorBeamAEnd',0,0,-depth/2),('Back','ConveyorBeamBEnd',0,0,depth/2)]:
                        port=sockets[template]
                        port.update(Name='Conveyor'+face)
                        port['Transform']['Transform']['Position'].update(X=.125+x,Y=.125+y,Z=.125+z)
                        ports.append(port)
                d.update(Keys=[uid(key+'/'+p['Name']) for p in ports],Changed=[dict(Kind='Insert',Index=j,Value=p) for j,p in enumerate(ports)])
            raw=json.dumps(value).replace('HaxBayDoors_'+prefix,name)
            for a,b in refs.items():raw=raw.replace(a,b)
            asset(file(part),json.loads(raw))
        if gear:
            names=['Tire','HeavyLeg' if large else 'Leg','Oleo','Bogie' if large else 'Truck','Yoke','Stay','Scissors']
            if family.startswith(('Side','Rake')):names+=['Carrier' if family.startswith('Rake') else 'SideCarrier']
            names+=['Sleeve','MiddleTube','InnerTube']
            if retract:names+=['SlopeDoor' if family.startswith('Rake') else 'SideDoor' if family.startswith('Side') else 'Door']
            parts='RakeMainGear' if family.startswith('Rake') else 'DownMainGear'
            models=[uid(parts+size+'/Geometry/'+p+'.model') for p in names]
        else:
            segments=0 if chute else glider_sizes[size][1]
            names=['Reefed','Filling','Canopy'] if chute else ['Blade'] if key in fixed else [f'Section{n:02}' for n in range(1,segments+1)]+['Blade','Shutter','Housing']
            models=[uid(key+'/Geometry/'+p+'.model') for p in names]
        ids=','.join(f'new("{j}")' for j in models)
        rows.append(f'        [new("{uid(file("Block"))}")]=new("{family}",{str(large).lower()},new("{uid(file("ServerComposition"))}"),new("{uid(file("ClientComposition"))}"),[{ids}],{str(mini).lower()}),')
    (here.parent/'Plugin/Game/Hardware.cs').write_text('// Generated by models/equipment.py\nnamespace HaxWings.Game;\ninternal static class Hardware {\n    internal static readonly Dictionary<Guid,Device> All=new(){\n'+'\n'.join(rows)+'\n    };\n}\n')
