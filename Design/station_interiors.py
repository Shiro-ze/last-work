"""Blender source for station-specific architectural parts. Run in a new background session."""
import bpy as b,math
from pathlib import Path
from mathutils import Vector
root=Path(__file__).resolve().parents[1]
assets=root/'work/Realism/FBX'
assets.mkdir(parents=True,exist_ok=True)
if b.data.filepath or not b.app.background:raise RuntimeError("Run with factory startup in background")
b.ops.object.select_all(action='SELECT');b.ops.object.delete(use_global=False)
colors={'Basalt':'222b32','Enamel':'f6f4ec','Gasket':'101a21','Silver':'a8b4bc','Glass':'77b7cc','Amber':'ffbd28','Mint':'25e9a2','Signal':'ff4b38','Lamp':'fffcf0','Pewter':'667782','Display':'103747','Trim':'327c81','Rubber':'344046','Blue':'37b4db','Ground':'4d555a'}
M={}
for n,h in colors.items():
 m=b.data.materials.new('HZ_'+n)
 m.diffuse_color=tuple((c/255)**2.2 for c in bytes.fromhex(h))+(.36 if n=='Glass' else 1,)
 m.use_nodes=True
 bs=next(t for t in m.node_tree.nodes if t.type=='BSDF_PRINCIPLED')
 bs.inputs['Base Color'].default_value=m.diffuse_color
 bs.inputs['Alpha'].default_value=m.diffuse_color[3]
 bs.inputs['Roughness'].default_value=.18 if n in ('Glass','Enamel','Silver') else .38
 bs.inputs['Metallic'].default_value=.6 if n in ('Pewter','Silver') else .04
 M[n]=m
parts=[]
def box(m,x,y,z,w,d,h,r=0,a=0):
 b.ops.mesh.primitive_cube_add(size=1,location=(x,y,z))
 o=b.context.object;o.dimensions=(w,d,h)
 b.ops.object.transform_apply(location=False,rotation=False,scale=True)
 if r>0:
  mod=o.modifiers.new('Millimetre fillet','BEVEL');mod.width=min(r,min(w,d,h)*.46);mod.segments=3
  b.ops.object.modifier_apply(modifier=mod.name)
 o.rotation_euler.x=a;o.data.materials.append(M[m]);parts.append(o)
def beam(m,p,q,w,h):
 p,q=Vector(p),Vector(q);mid=(p+q)*.5;v=q-p
 box(m,*mid,w,v.length,h,.005,math.atan2(v.z,v.y))
def surf(m,pts):
 me=b.data.meshes.new('Laminated')
 me.from_pydata(pts,[],[[0,1,2,3]]);me.update()
 o=b.data.objects.new('Pane',me);b.context.collection.objects.link(o);me.materials.append(M[m]);parts.append(o)
def save(n,offset):
 b.ops.object.select_all(action='DESELECT')
 for p in parts:p.select_set(True)
 b.context.view_layer.objects.active=parts[0];b.ops.object.join()
 o=b.context.object;o.name=n
 b.context.scene.cursor.location=(0,0,0)
 b.ops.object.origin_set(type='ORIGIN_CURSOR')
 b.ops.object.transform_apply(location=False,rotation=True,scale=True)
 b.ops.export_scene.fbx(filepath=str(assets/(n+'.fbx')),use_selection=True,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_anim=False)
 print('MODEL',n,len(o.data.polygons),tuple(round(v,3)for v in o.dimensions));o.location.x=offset;parts.clear()
# Glass shed on a stone upstand. The high end faces out to the plaza.
W=4.94
for side in (-1,1):
 x=side*W
 box('Pewter',x,0,.32,.245,12.62,.64,.025)
 box('Basalt',x,0,.654,.29,12.64,.08,.018)
 for j in range(9):box('Enamel',x,1.4*(j-4),.338,.253,1.38,.54,.01)
 beam('Basalt',(x,-6.28,1.85),(x,6.27,4.52),.20,.21)
 beam('Silver',(x,-6.28,1.96),(x,6.27,4.63),.215,.033)
 for j in range(8):
  t=j/7;y=-6.26+t*12.52;h=1.85+t*2.67; btm=-6.26+t*11.55
  beam('Basalt',(x,btm,.63),(x,y,h),.147,.132)
  if j:
   surf('Glass',[(x,btm-11.55/7,.65),(x,btm,.65),(x,y,h),(x,y-12.52/7,h-2.67/7)])
  if side>0:
   box('Basalt',0,y,h,W*2+.065,.132,.155,.008,math.atan2(2.67,12.52))
   if j:
    surf('Glass',[(-W,y,h+.025),(W,y,h+.025),(W,y-12.52/7,h-2.67/7+.025),(-W,y-12.52/7,h-2.67/7+.025)])
for x in (-3.28,-1.64,0,1.64,3.28):
 beam('Pewter',(x,-6.25,1.85),(x,6.25,4.52),.075,.11)
 if abs(x)>3:beam('Lamp',(x,-6.19,1.78),(x,6.18,4.42),.08,.035)
for i in range(-3,4):
 x=i*1.64
 box('Basalt',x,-6.24,.942,.105,.14,1.84,.01)
 if i<3:surf('Glass',[(x,-6.24,.25),(x+1.64,-6.24,.25),(x+1.64,-6.24,1.85),(x,-6.24,1.85)])
box('Basalt',0,-6.24,.20,9.88,.18,.4,.009)
save('GlassEntrance',0)
# Counter on the existing 4.2 m by 1 m base with two transaction windows.
box('Basalt',0,0,.09,4.15,.96,.18,.035)
box('Pewter',0,0,.59,4.18,.97,.96,.034)
for i in range(-2,3):
 for s in (-1,1):box('Enamel',i*.833,s*.49,.603,.824,.035,.933,.012)
box('Basalt',0,0,1.076,4.28,1.06,.066,.019)
box('Silver',0,0,1.137,4.36,1.16,.073,.03)
for x in (-2.015,0,2.015):
 for s in (-1,1): box('Pewter',x,s*.427,1.752,.045,.044,1.18,.007)
for x in (-2.02,2.02):
 box('Glass',x,0,1.75,.016,.827,1.168)
for x in (-1,1):
 for s in (-1,1):
  box('Glass',x,s*.427,1.83,1.977,.02,.982)
  box('Silver',x,s*.427,1.338,1.977,.056,.026,.004)
  box('Trim',x,s*.439,1.448,1.96,.005,.025)
 box('Basalt',x,.025,1.197,.355,.25,.037,.016)
 box('Pewter',x,.025,1.30,.059,.06,.224,.008)
 box('Basalt',x,.02,1.50,.54,.075,.34,.02,-.08)
 box('Display',x,-.02,1.50,.495,.009,.299,.002,-.08)
 for j in range(3):box('Blue',x,-.03,1.59-j*.055,.36,.01,.012)
box('Lamp',0,0,2.233,4.03,.84,.05,.012)
box('Basalt',0,0,2.45,4.34,1.125,.427,.034)
box('Silver',0,0,2.274,4.345,1.13,.02,.006)
for x in (-1.76,1.76):
 for y in (-.29,.29):box('Silver',x,y,3.42,.047,.047,1.56)
save('CustomerDesk',10)
# Baggage inspection with a conveyor, hanging rubber flaps and operator status LEDs.
box('Rubber',0,0,.084,1.395,.67,.165,.023)
box('Enamel',0,0,.35,1.49,.708,.558,.035)
box('Pewter',0,0,.66,1.5,1.10,.122,.012)
box('Rubber',0,0,.715,1.20,1.09,.063,.01)
for x in (-.66,.66):
 box('Enamel',x,0,1.165,.256,.702,1.028,.04)
 box('Silver',x,0,.752,.127,1.095,.067,.015)
box('Enamel',0,0,1.632,1.558,.712,.232,.046)
box('Rubber',0,0,1.14,1.08,.635,.757,.021)
for i in range(-6,7):box('Gasket',i*.080,0,1.161,.071,.66,.755,.005)
for s in (-1,1):
 for r in range(4):box('Pewter',0,s*(.383+r*.047),.746,1.15,.028,.015,.004)
 for k,m in enumerate(['Signal','Amber','Mint']):box(m,(k-1)*.089,s*.362,1.65,.051,.023,.051,.009)
 for j in range(4):box('Basalt',.657,s*.354,.886+.045*j,.134,.021,.019,.004)
 box('Amber',-.658,s*.355,1.41,.13,.02,.10,.004)
save('SecurityTunnel',14)
# One continuous bi-directional fare cabinet replaces two short opposing blocks.
box('Basalt',0,0,.092,.30,2,.18,.025)
box('Silver',0,0,.566,.35,2.075,.936,.074)
box('Basalt',0,0,1.025,.357,2.046,.136,.054)
box('Pewter',0,0,1.081,.331,1.45,.041,.016)
for s in (-1,1):
 box('Display',0,s*.836,1.114,.287,.365,.047,.012,-s*.068)
 box('Mint',0,s*.946,1.135,.215,.029,.011)
 for side in (-1,1):
  box('Pewter',side*.174,.416*s,.558,.012,.72,.735,.004)
  box('Trim',side*.18,.416*s,.847,.01,.724,.034)
 box('Gasket',0,s*1.04,.765,.205,.018,.278,.007)
 for side in (-1,1):
  box('Mint',side*.035,s*1.053,.77,.095,.012,.024)
  parts[-1].rotation_euler.y=side*.64
 box('Silver',0,s*.68,1.124,.163,.032,.022,.004)
save('FareReader',16)
# Stainless steel platform information monolith. The map is assigned in Unity.
box('Pewter',0,0,.072,1.59,.19,.144,.014)
box('Enamel',0,0,.355,1.51,.132,.53,.01)
box('Basalt',0,0,1.548,1.602,.139,1.92,.018)
for side in (-1,1):
 box('Enamel',0,side*.075,1.566,1.506,.014,1.80)
 box('Trim',0,side*.085,2.18,1.50,.009,.044)
 box('Basalt',0,side*.085,.79,1.33,.01,.02)
 box('Lamp',0,side*.085,2.421,1.50,.01,.029)
save('Wayfinder',18)
b.context.scene.cursor.location=(0,0,0)
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=str(root/'Design/StationInteriors.blend'))
