import bpy, csv, json, numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import sys
# 在 Blender 4.2 后台模式运行。双人模型只加载到临时场景，检查后释放。
# 检查复盘文件的量化坐标，不依赖游戏工程路径。
def checkpacks(directory,output):
 scene=bpy.data.scenes.new('Mesh check V300')
 rows=[]
 try:
  for f in sorted(directory.rglob('*_mesh.json')):
   shots=json.loads(f.read_text('utf-8-sig'))['shots']
   for i,s in enumerate(shots):
    meshes=[]
    for side in ['first','second']:
     q=s[side]
     v=np.asarray(q['vertices'],dtype=float).reshape(-1,3)/10000.
     t=np.asarray(q['triangles'],dtype=np.int32).reshape(-1,3)
     m=bpy.data.meshes.new('Unity baked sample')
     m.from_pydata(v.tolist(),[],t.tolist())
     o=bpy.data.objects.new(s['a' if side=='first' else 'b'],m)
     scene.collection.objects.link(o)
     meshes.append((o,m,v,t))
    a,b=[combine([('mesh',v,t)]) for o,m,v,t in meshes]
    ov,hits=detailed(a,b)
    rows.append([f.parent.name.split('_')[0],f.stem,i,s['time'],s['zone'],s['a'],s['b'],len(s['hits']),len(hits),int(bool(hits)==bool(s['hits']))])
    for o,m,_,_ in meshes:
     bpy.data.objects.remove(o,do_unlink=True);bpy.data.meshes.remove(m)
 finally:
  bpy.data.scenes.remove(scene)
 with output.open('w',newline='',encoding='utf-8-sig') as f:
  w=csv.writer(f);w.writerow('mode record index seconds zone person1 person2 unity_pairs blender_pairs agree'.split());w.writerows(rows)
 print('blender',bpy.app.version_string,'samples',len(rows),'hits',sum(bool(r[8]) for r in rows),'agree',sum(r[-1] for r in rows),'diff',[r for r in rows if not r[-1]][:3])

def combine(sets):
 coords=[];triangles=[];components=[];count=0
 for name,v,polys in sets:
  coords.append(v);triangles.append(polys+count);components.extend([name]*len(polys));count+=len(v)
 if not count:return None
 v=np.concatenate(coords);polys=np.concatenate(triangles)
 return BVHTree.FromPolygons(v.tolist(),polys.tolist(),all_triangles=True,epsilon=0),v,polys,components
# Test a proper transverse edge/face intersection and ignore tangency or almost coplanar faces.
def pierce(xx,yy):
 a,b,c=map(Vector,xx);p,q,r=map(Vector,yy)
 e=q-p;f=r-p;n=e.cross(f)
 if n.length<1e-10:return
 n.normalize()
 for u,v in ((a,b),(a,c),(c,b)):
  s=n.dot(u-p);t=n.dot(v-p)
  if s*t>=0 or min(abs(s),abs(t))<.0002:continue
  h=u+(v-u)*(s/(s-t))
  if all((l-k).cross(h-k).dot(n)>1.e-9 for k,l in [(p,q),(q,r),(r,p)]):return h
def detailed(a,b):
 ov=a[0].overlap(b[0])
 hits=[]
 for i,j in ov:
  t=a[1][a[2][i]];u=b[1][b[2][j]]
  co=pierce(t,u) or pierce(u,t)
  if co is not None:
   hits.append([i,j,a[3][i],b[3][j],*[round(float(v),6) for v in co]])
 return ov,hits

if __name__=='__main__':
 if '--' not in sys.argv or len(sys.argv)<=sys.argv.index('--')+1:
  raise SystemExit('请在 -- 后指定演练输出目录')
 folder=Path(sys.argv[sys.argv.index('--')+1]).resolve()
 if not folder.is_dir():raise NotADirectoryError(folder)
 checkpacks(folder,folder/'mesh_check.csv')
