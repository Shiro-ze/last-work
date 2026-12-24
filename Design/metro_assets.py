import bpy, math, random
from pathlib import Path
from mathutils import Vector
root=Path(r'D:\unity\111\last work')
asset=root/'Assets/EvacuationSim/Resources/Metro'
b=bpy
# Only run inside the dedicated, unsaved instance.
if b.data.filepath and not b.data.filepath.endswith('HangzhouKit.blend'): raise RuntimeError('Use a new session')
b.ops.object.select_all(action='SELECT')
b.ops.object.delete(use_global=False)
colors={'Ink':'192d3d','Silver':'859eae','Ceramic':'e7eee8','Seat':'3c8992','Jade':'00aaa3','Lamp':'faf8e2','Gold':'f7b640','Bark':'755841','Leaf':'31806a','Lightleaf':'78af63','Roof':'417083','Wood':'c18251'}
mats={}
for n,h in colors.items():
 m=b.data.materials.get(n) or b.data.materials.new(n)
 m.diffuse_color=tuple((v/255)**2.2 for v in bytes.fromhex(h))+(1,)
 m.use_nodes=True
 bs=next(node for node in m.node_tree.nodes if node.type=='BSDF_PRINCIPLED')
 bs.inputs['Base Color'].default_value=m.diffuse_color
 bs.inputs['Metallic'].default_value=.48 if n in ('Silver','Roof') else .05
 bs.inputs['Roughness'].default_value=.33 if n in ('Silver','Ceramic','Seat') else .68
 mats[n]=m
parts=[]
def shape(mat,dim,rot=0,bevel=0):
 o=b.context.object
 o.dimensions=dim
 b.ops.object.transform_apply(location=False,rotation=False,scale=True)
 o.rotation_euler[0]=rot
 o.data.materials.append(mats[mat])
 if bevel:
  mod=o.modifiers.new('radius','BEVEL')
  mod.width=bevel
  mod.segments=3
  b.ops.object.modifier_apply(modifier=mod.name)
 parts.append(o)
def box(m,x,y,z,a,d,h,r=0,v=0):
 b.ops.mesh.primitive_cube_add(size=1,location=(x,y,z))
 shape(m,(a,d,h),r,v)
def finish(n,x):
 b.ops.object.select_all(action='DESELECT')
 for o in parts:o.select_set(True)
 b.context.view_layer.objects.active=parts[0]
 b.ops.object.join()
 obj=b.context.object
 b.context.scene.cursor.location=(0,0,0)
 b.ops.object.origin_set(type='ORIGIN_CURSOR')
 obj.name=n
 b.ops.object.transform_apply(location=False,rotation=True,scale=True)
 b.ops.export_scene.fbx(filepath=str(asset/(n+'.fbx')), use_selection=True,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_anim=False)
 print(n,len(obj.data.polygons))
 obj.location.x=x
 parts.clear()
# Perforated steel three-seat station bench
for x in (-.76,.76):
 box('Ink',x,0,.04,.15,.64,.08,v=.025)
 box('Silver',x,0,.23,.085,.12,.4,v=.02)
box('Ink',0,0,.39,2.36,.22,.09,v=.02)
for x in (-.75,0,.75):
 box('Seat',x,-.02,.49,.71,.62,.115,v=.05)
 box('Seat',x,.27,.76,.71,.115,.59,-.16,.045)
 for k in range(-2,3):box('Ink',x+.087*k,.241,.99,.045,.01,.032,-.16,.003)
for x in (-1.13,-.38,.38,1.13):
 box('Silver',x,.09,.57,.045,.054,.35,v=.016)
 box('Silver',x,-.035,.73,.052,.42,.05,v=.02)
finish('MetroSeat',-10)
# Wayfinding mast
box('Ink',0,0,.08,1.04,.56,.16,v=.038)
box('Silver',0,0,1.54,.85,.25,2.88,v=.062)
for sign in (-1,1):
 box('Ink',0,sign*.13,1.63,.79,.03,2.55)
 box('Jade',0,sign*.16,2.55,.73,.034,.62)
 for k in range(5):
  z=2.05-k*.30
  box('Lamp',-.23,sign*.16,z,.08,.028,.08)
  box('Silver',.08,sign*.16,z,.40,.028,.034)
  if k<4:box('Gold',-.23,sign*.16,z-.15,.021,.028,.22)
box('Lamp',0,0,2.99,.81,.22,.055)
finish('Pylon',-6)
# Steel umbrella canopy with wooden soffit and inset light strips
for x in (-4.94,4.94):
 for y in (-5,0,5):
  box('Silver',x,y,2.13,.19,.23,4.26,v=.035)
  box('Ink',x,y,.34,.32,.38,.68,v=.045)
 box('Ink',x,0,4.26,.33,12.8,.45,v=.04)
box('Roof',0,0,4.65,10.65,13.35,.3,v=.12)
box('Ceramic',0,0,4.44,10.33,13.24,.18,v=.06)
for i in range(-10,11):
 box('Lamp' if abs(i) in (4,9) else 'Wood',i*.45,0,4.27,.26,13,.18,v=.035)
for i in range(-4,5): box('Silver',i*1.15,0,4.82,.045,13,.055)
finish('Pavilion',1)
# Tree with a wooden planter and concrete lip
box('Ink',0,0,.14,1.82,1.82,.28,v=.08)
for z in [.27,.39,.51]:box('Wood',0,0,z,1.96,1.96,.095,v=.025)
box('Ceramic',0,0,.62,2,2,.135,v=.046)
box('Leaf',0,0,.72,1.76,1.76,.12,v=.042)
b.ops.mesh.primitive_cylinder_add(vertices=10,location=(0,0,1.97))
shape('Bark',(.27,.27,2.64))
random.seed(33)
for k in range(12):
 t=k*math.pi*2/7
 r=1.05 if k<7 else .55
 b.ops.mesh.primitive_ico_sphere_add(subdivisions=2,location=(r*math.cos(t),r*math.sin(t),3.34+random.random()*.56+(k>=7)*1.12))
 shape('Leaf' if k<7 else 'Lightleaf',(random.uniform(1.9,2.55),2.25,2.24),k)
finish('Garden',10)
# Recessed linear luminaire
box('Ink',0,0,.13,1.26,6.9,.26,v=.055)
for x in (-.48,.48):
 box('Lamp',x,0,-.015,.19,6.76,.06,v=.026)
for i in range(-3,4):box('Silver',i*.1,0,-.015,.044,6.8,.06)
finish('Linear',14)
b.ops.wm.save_as_mainfile(filepath=str(root/'Design/HangzhouKit.blend'))

