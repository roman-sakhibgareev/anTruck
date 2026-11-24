import bpy, math, os
from mathutils import Vector
# Rebuild only this task's existing collection.
col=bpy.data.collections.get('MI26_RESCUE')
if col:
    for o in list(col.objects): bpy.data.objects.remove(o,do_unlink=True)
else:
    col=bpy.data.collections.new('MI26_RESCUE'); bpy.context.scene.collection.children.link(col)
root=bpy.data.objects.new('Mi26Rescue',None); col.objects.link(root)
def material(name,c,rough=.65,metal=0):
    m=bpy.data.materials.get(name) or bpy.data.materials.new(name); m.diffuse_color=(*c,1); m.use_nodes=True
    p=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'); p.inputs['Base Color'].default_value=(*c,1); p.inputs['Roughness'].default_value=rough; p.inputs['Metallic'].default_value=metal
    return m
olive=material('Mi26_Olive',(.23,.28,.14)); underside=material('Mi26_Belly',(.29,.35,.32)); dark=material('Mi26_Rubber',(.025,.03,.027)); glass=material('Mi26_Glass',(.035,.14,.19),.18,.35); steel=material('Mi26_Metal',(.31,.34,.3),.36,.55); yellow=material('Mi26_Tip',(.7,.59,.22)); red=material('Mi26_Red',(.6,.07,.04)); cream=material('Mi26_Stencils',(.72,.7,.52))
def mesh(name,v,f,mat,parent=root):
    me=bpy.data.meshes.new(name); me.from_pydata(v,[],f); me.update(); o=bpy.data.objects.new(name,me); col.objects.link(o); o.parent=parent; me.materials.append(mat); return o
def empty(n,p,parent=root):
    o=bpy.data.objects.new(n,None); col.objects.link(o); o.parent=parent; o.location=p; return o
def adopt(o,n,m,parent=root):
    o.name=n
    for c in list(o.users_collection):c.objects.unlink(o)
    col.objects.link(o); o.parent=parent; o.data.materials.append(m); return o
def box(n,p,s,m,parent=root):
    x,y,z=[q*.5 for q in s]; v=[(a*x,b*y,c*z) for a,b,c in [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
    o=mesh(n,v,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],m,parent); o.location=p; return o
def rod(n,a,b,r,m,parent=root,r2=None):
    d=Vector(b)-Vector(a); bpy.ops.mesh.primitive_cone_add(vertices=16,radius1=r,radius2=r if r2 is None else r2,depth=d.length,location=(Vector(a)+Vector(b))/2); o=adopt(bpy.context.object,n,m,parent); o.rotation_euler=d.to_track_quat('Z','Y').to_euler(); return o
def loft(n,rings,m,N=24):
    v=[]
    for y,w,bot,top in rings:
        for i in range(N):
            a=2*math.pi*i/N; x=w*math.cos(a); z=(top+bot)/2+(top-bot)/2*math.sin(a); v.append((x,y,z))
    f=[tuple(range(N-1,-1,-1))]
    for j in range(len(rings)-1):
        for i in range(N):f.append((j*N+i,j*N+(i+1)%N,(j+1)*N+(i+1)%N,(j+1)*N+i))
    f.append(tuple((len(rings)-1)*N+i for i in range(N)))
    o=mesh(n,v,f,m); o.data.materials.append(underside)
    for p in o.data.polygons:
        p.use_smooth=True
        if p.center.z<1.9:p.material_index=1
    return o
# Blunt multi-pane cockpit, long parallel cargo cabin, upswept aft ramp.
loft('Mi26_Fuselage',[(-12,.5,2.25,3.3),(-11.55,1.65,1.6,4.3),(-10.5,2.65,1.25,5.15),(-8.5,3.1,1.15,5.8),(-6,3.2,1.1,6.25),(3.8,3.2,1.1,6.25),(6.6,2.8,1.55,6.1),(8.8,1.55,3.6,5.8),(10,.8,4.6,5.8)],olive)
loft('TailBoom',[(6.5,1.2,4.7,6.5),(11,.8,5.4,7.2),(17,.45,6.8,8),(21.2,.25,7.6,8.5)],olive,16)
# Glazing planes run along the shaped nose, rather than a floating blue sphere.
for side in [-1,1]:
    s=side
    pane=[(.13*s,-11.73,3.55),(1.42*s,-11.28,3.6),(1.94*s,-10.5,4.75),(.13*s,-10.83,4.95)]
    mesh('Windshield_Front',pane,[(0,1,2,3)],glass)
    mesh('Windshield_Corner',[(1.52*s,-11.23,3.61),(2.5*s,-10.5,3.5),(2.83*s,-9.25,4.65),(2.02*s,-10.45,4.8)],[(0,1,2,3)],glass)
    mesh('Cockpit_SideWindow',[(2.68*s,-10.2,3.45),(3.02*s,-8.8,3.5),(3.03*s,-8.3,4.8),(2.87*s,-9.15,4.85)],[(0,1,2,3)],glass)
    rod('WindshieldFrame',(.07*s,-11.78,3.5),(.07*s,-10.86,5),.055,olive)
    rod('Wiper',(.38*s,-11.67,3.64),(.95*s,-11.25,4.35),.025,dark)
# Long twin D-136 engine fairings, dark circular intakes and exhausts.
for x in [-1.45,1.45]:
    o=loft('EngineNacelle',[(-7.4,.65,5.6,6.85),(-6.6,.95,5.6,7.45),(-3,.92,5.8,7.55),(1,.7,5.9,7.1),(2.5,.56,5.8,6.8)],olive,16); o.location.x=x
    rod('EngineIntakeRim',(x,-7.45,6.38),(x,-7.6,6.38),.59,steel)
    rod('EngineIntake',(x,-7.61,6.38),(x,-7.66,6.38),.49,dark)
    for i in [-.25,0,.25]:rod('IntakeGrille',(x+i,-7.68,6.0),(x+i,-7.68,6.76),.022,steel)
    rod('EngineExhaust',(x,1.7,6.5),(x,3.15,6.5),.5,steel)
    rod('ExhaustDark',(x,3.16,6.5),(x,3.2,6.5),.42,dark)
loft('GearboxFairing',[(-4,1.05,6.1,7.3),(-1.4,1.35,6,7.55),(1.4,1,6,7.1),(3,.5,6,6.5)],olive,16)
# Fuselage portholes, door, rear loading ramp edges.
for side in [-1,1]:
    for y in [-5.4,-3.1,-.8,1.5,3.8]:
        rod('PortholeRim',(side*3.13,y,4.1),(side*3.25,y,4.1),.34,steel)
        rod('PortholeGlass',(side*3.25,y,4.1),(side*3.27,y,4.1),.27,glass)
    x=side*3.16
    for a,b in [((x,-7.5,2),(x,-7.5,4.8)),((x,-7.5,4.8),(x,-6.3,4.8)),((x,-6.3,4.8),(x,-6.3,2)),((x,-6.3,2),(x,-7.5,2))]:rod('CrewDoorSeam',a,b,.025,dark)
    rod('DoorHandle',(x*1.01,-6.5,3),(x*1.01,-6.5,3.3),.035,steel)
    box('CrewStep',(side*3.4,-6.9,1.7),(.7,1.1,.12),steel)
    rod('RampSeam',(side*2.8,6.6,1.6),(side*1.55,8.85,3.65),.045,dark)
# Tricycle gear: nose pair and heavy side twin main wheels, sponson fairings.
for side in [-1,1]:
    box('MainGearFairing',(side*3,3.4,2.15),(1.5,3.7,.85),olive)
    rod('MainGearStrut',(side*3,3.4,2.4),(side*4.05,3.8,.8),.18,steel)
    rod('MainGearBrace',(side*2.7,2.5,2.5),(side*4.05,3.8,.8),.12,steel)
    for y in [3.25,4.4]:
        rod('MainTyre',(side*3.8,y,.75),(side*4.35,y,.75),.75,dark)
        rod('WheelHub',(side*4.36,y,.75),(side*4.38,y,.75),.32,steel)
rod('NoseGear',(0,-9,2),(0,-9,.55),.16,steel)
for x in [-.37,.37]:rod('NoseTyre',(x-.17,-9,.52),(x+.17,-9,.52),.52,dark)
# Swept vertical fin and horizontal stabilizer.
mesh('TailFin',[(-.16,17.2,7),(-.16,20.9,7.8),(-.16,21.9,12.8),(-.16,19.8,12.3),(.16,17.2,7),(.16,20.9,7.8),(.16,21.9,12.8),(.16,19.8,12.3)],[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],olive)
mesh('TailStabilizer',[(-5,15,7.15),(5,15,7.15),(4.5,17.1,7.15),(-4.5,17.1,7.15),(-5,15,7.35),(5,15,7.35),(4.5,17.1,7.35),(-4.5,17.1,7.35)],[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],olive)
# Rotor geometry defined directly in pivot-local coordinates; no transform-apply placement errors.
main=empty('MainRotor',(0,-2.1,8.55))
rod('RotorMast',(0,-2.1,7.05),(0,-2.1,8.55),.24,steel)
rod('Swashplate',(0,-2.1,7.7),(0,-2.1,7.95),.68,steel)
rod('MainHub',(0,0,-.1),(0,0,.18),.63,steel,parent=main)
for i in range(8):
    a=i*math.tau/8
    # Tapered single radial blade: root .9m, tip16m. Yellow tip is a small separate section.
    b=mesh('MainBlade_%02d'%i,[(.95,-.16,0),(2.4,-.36,.06),(14.9,-.38,-.22),(16,-.1,-.36),(16,.24,-.34),(2.4,.37,.08),(.95,.16,0)],[(0,1,2,3,4,5,6)],dark,main); b.rotation_euler.z=a
    tip=mesh('BladeTip_%02d'%i,[(15.5,-.24,-.29),(16,-.1,-.36),(16,.24,-.34),(15.5,.25,-.29)],[(0,1,2,3)],yellow,main); tip.rotation_euler.z=a
    rod('BladeGrip',(math.cos(a)*.5,math.sin(a)*.5,0),(math.cos(a)*1.6,math.sin(a)*1.6,.02),.13,steel,parent=main)
tail=empty('TailRotor',(0.72,20.3,10.4))
rod('TailHub',(-.3,0,0),(.25,0,0),.24,steel,parent=tail)
for i in range(5):
    a=i*math.tau/5
    # All vertices local in YZ; pivot rotates about X.
    b=mesh('TailBlade_%02d'%i,[(.08,.3,-.1),(.08,2.9,-.2),(.08,3.15,.1),(.08,3.1,.3),(.08,.3,.15)],[(0,1,2,3,4)],dark,tail); b.rotation_euler.x=a
    t=mesh('TailTip_%02d'%i,[(.09,2.8,-.17),(.09,3.15,.1),(.09,3.1,.3),(.09,2.8,.28)],[(0,1,2,3)],yellow,tail); t.rotation_euler.x=a
for i,(x,y) in enumerate([(-1.5,-2.5),(1.5,-2.5),(-1.5,2.5),(1.5,2.5)]):empty('Sling_%d'%i,(x,y,1.25))
rod('NosePitot',(.8,-11.2,2.6),(.8,-13,2.55),.035,steel)
rod('Antenna',(0,5.2,6),(0,5.5,7.5),.035,steel)
print('Mi26 refined: %d objects, eight radial blades in hub-local XY, five tail blades in hub-local YZ.'%len(col.objects))
# Surface-conforming cockpit glazing and two-sided blade thickness.
for k in range(1,11,2):
    pts=[Vector(loftpoint) for loftpoint in []]
    h=bpy.data.objects['Mi26_Fuselage']
    ids=[24+k,24+(k+2)%24,48+(k+2)%24,48+k]
    pts=[h.data.vertices[j].co.copy() for j in ids]; center=sum(pts,Vector())/4
    pts=[center+(p-center)*.92+Vector((p.x*.01,-.035,.025)) for p in pts]
    mesh('NoseGlazing_%02d'%k,pts,[(0,1,2,3)],glass)
import bmesh
for o in col.objects:
    if o.type!='MESH':continue
    bm=bmesh.new(); bm.from_mesh(o.data); bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(o.data); bm.free()
    if any(o.name.startswith(n) for n in ['MainBlade','TailBlade','BladeTip','TailTip','NoseGlazing','Windshield','Cockpit_SideWindow']):
        mod=o.modifiers.new('SurfaceThickness','SOLIDIFY'); mod.thickness=.055 if 'Blade' in o.name else .015
print('Recalculated outward normals; rotors have thickness and glazing conforms to hull.')
