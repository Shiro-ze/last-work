import bpy, math, random
from pathlib import Path
from mathutils import Vector
root=Path(r'D:\unity\111\last work')
asset=root/'work/Release2/Models'
asset.mkdir(parents=True,exist_ok=True)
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
# Units are metres. All items mount above the head clearance or on the blocked side of an exit.
box('Silver',0,0,0,3.72,.20,.76,v=.045)
for sign in (-1,1):
 box('Ink',0,sign*.111,0,3.67,.035,.707,v=.023)
 box('Jade',0,sign*.134,-.288,3.56,.018,.058,v=.005)
 for x in [-1.68,1.68]:
  box('Lamp',x,sign*.134,.025,.061,.017,.388,v=.008)
for x in (-1.22,1.22):
 box('Silver',x,0,.565,.053,.06,.47,v=.011)
 box('Ink',x,0,.8,.185,.15,.041,v=.012)
finish('MetroBeacon',0)
# Low warning barrier with steel feet, reflected stripes, and end lamps.
for x in (-1.98,1.98):
 box('Ink',x,0,.061,.48,.64,.115,v=.03)
 box('Silver',x,0,.62,.115,.13,1.1,v=.02)
 box('Gold',x,0,1.19,.15,.15,.13,v=.015)
for h in (.49,.91):
 box('Ink',0,0,h,4.15,.09,.22,v=.018)
 for i in range(13):
  xx=(i-6)*.31
  for side in (-1,1):
   box('Ceramic' if i%2==0 else 'Gold',xx,side*.051,h,.29,.018,.185,v=.004)
finish('MetroFence',5)
# Suspended platform luminaire with louvres.
box('Silver',0,0,0,2.5,.38,.085,v=.028)
box('Lamp',0,0,-.055,2.42,.323,.035,v=.01)
for x in (-1.03,-.62,-.21,.21,.62,1.03):
 box('Ink',x,0,-.075,.025,.32,.024,v=.003)
finish('ArcLight',9)
b.ops.wm.save_as_mainfile(filepath=str(root/'Design/TransitSignals.blend'))
