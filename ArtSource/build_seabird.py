import bpy, bmesh, math, os
from mathutils import Vector
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
root=os.getcwd()
def mat(name,c):
 m=bpy.data.materials.new(name);m.diffuse_color=(*c,1);m.use_nodes=True;m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(*c,1);return m
ivory=mat('Ivory',(.82,.83,.78)); slate=mat('Slate',(.29,.36,.40)); black=mat('Charcoal',(.045,.055,.065)); bill=mat('Ochre',(.65,.44,.16))
def mesh(name,verts,faces,material):
 m=bpy.data.meshes.new(name);m.from_pydata(verts,[],faces);m.update();bm=bmesh.new();bm.from_mesh(m);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(m);bm.free();o=bpy.data.objects.new(name,m);bpy.context.collection.objects.link(o);o.data.materials.append(material)
 for f in m.polygons:f.use_smooth=True
 return o
def loft(name,sections,material,axis='Y',n=16):
 vs=[];fs=[]
 for center,rx,rz in sections:
  c=Vector(center)
  for k in range(n):
   a=2*math.pi*k/n
   off=Vector((rx*math.cos(a),0,rz*math.sin(a))) if axis=='Y' else Vector((0,rx*math.cos(a),rz*math.sin(a)))
   vs.append(tuple(c+off))
 for j in range(len(sections)-1):
  for k in range(n):a=j*n+k;b=j*n+(k+1)%n;fs.append((a,b,b+n,a+n))
 fs += [tuple(range(n-1,-1,-1)),tuple((len(sections)-1)*n+k for k in range(n))]
 return mesh(name,vs,fs,material)
body=loft('Body',[((0,y,z),rx,rz) for y,z,rx,rz in [(-.46,.03,.015,.015),(-.30,.08,.10,.10),(-.08,.11,.155,.17),(.17,.15,.12,.14),(.34,.23,.075,.09),(.46,.28,.10,.10),(.57,.27,.085,.075),(.63,.245,.055,.04)]],ivory)
parts=[body,loft('SculptedBill',[((0,y,z),rx,rz) for y,z,rx,rz in [(.59,.245,.058,.035),(.69,.235,.044,.026),(.78,.22,.007,.012),(.77,.20,.003,.004)]],bill)]
for side in [-1,1]:
 parts.append(loft('Eye', [((side*x,.49,.307),r,r) for x,r in [(.083,.003),(.095,.021),(.101,.013),(.102,.001)]] ,black,'X',12))
# Tapered feathers with curved centerline, airfoil sections, and rounded tips.
def feather(name,start,end,width,material):
 start=Vector(start);end=Vector(end);axis=(end-start).normalized();side=axis.cross(Vector((0,0,1))).normalized();up=axis.cross(side).normalized();vs=[];fs=[]
 for j in range(9):
  t=j/8; c=start.lerp(end,t)+Vector((0,0,math.sin(math.pi*t)*.025));w=width*(math.sin(math.pi*(.04+t*.94))**.6)*(1-.5*t)
  for k in range(8):
   a=math.pi*2*k/8;vs.append(tuple(c+side*(w*math.cos(a))+up*(.008*math.sin(a)*(1-.7*t))))
 for j in range(8):
  for k in range(8):a=j*8+k;b=j*8+(k+1)%8;fs.append((a,b,b+8,a+8))
 fs+=[tuple(range(7,-1,-1)),tuple(64+k for k in range(8))]
 return mesh(name,vs,fs,material)
for i in range(7):parts.append(feather('TailFeather',((i-3)*.018,-.27,.055),((i-3)*.04,-.70+abs(i-3)*.018,.015),.035,ivory))
def join(objs,name,pivot):
 bpy.ops.object.select_all(action='DESELECT')
 for o in objs:o.select_set(True)
 bpy.context.view_layer.objects.active=objs[0];bpy.ops.object.join();o=objs[0];o.name=name;bpy.context.scene.cursor.location=pivot;bpy.ops.object.origin_set(type='ORIGIN_CURSOR');return o
join(parts,'GullBody',(0,0,0))
for sign,label in [(-1,'WingLeft'),(1,'WingRight')]:
 ps=[]
 # The long swept arm and hand wing are lofted as one continuous aerofoil.
 sections=[]
 for x,y,z,w,thick in [(.11,.04,.16,.19,.045),(.28,.03,.19,.23,.035),(.48,-.02,.20,.21,.027),(.70,-.12,.16,.17,.022),(.91,-.23,.11,.12,.014),(1.13,-.38,.065,.015,.005)]:
  sections.append(((sign*x,y,z),w,thick))
 ps.append(loft('WingCoverts',sections,slate,'X',16))
 for k in range(12):
  t=k/11;x=.34+.68*t
  ps.append(feather('FlightFeather',(sign*x,-.07-.20*t,.17-.09*t),(sign*(x+.10+.12*t),-.34-.29*t,.12-.10*t),.054,black if k>6 else slate))
 for k in range(8):
  t=k/7;ps.append(feather('LesserCoverts',(sign*(.20+.65*t),.045-.18*t,.21-.07*t),(sign*(.30+.65*t),-.18-.19*t,.205-.08*t),.046,slate))
 join(ps,label,(sign*.12,.03,.16))
bpy.context.scene.cursor.location=(0,0,0)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(root,'ArtSource','Seabird.blend'))
bpy.ops.export_scene.fbx(filepath=os.path.join(root,'Assets','Resources','AmbientBirds','Seabird.fbx'),use_selection=False,axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,add_leaf_bones=False)
print('SEABIRD_MODEL_COMPLETE',sum(len(o.data.polygons) for o in bpy.data.objects if o.type=='MESH'))
