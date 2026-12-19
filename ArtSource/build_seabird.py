"""Single-colour planar gull silhouette with two independent wing hinges."""
import bpy, os
from mathutils import Vector
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
root = os.getcwd()
material = bpy.data.materials.new('PaleGrey')
material.diffuse_color = (.83, .84, .82, 1)
def plane(name, points, origin):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(x, y, 0) for x, y in points], [], [tuple(range(len(points)))])
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)
    bpy.context.scene.cursor.location = Vector(origin)
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
plane('GullBody', [(-.035,.66),(-.08,.43),(-.10,.10),(-.06,-.28),
    (-.15,-.53),(0,-.43),(.15,-.53),(.06,-.28),(.10,.10),(.08,.43),(.035,.66)], (0,0,0))
for sign, name in [(-1,'WingLeft'), (1,'WingRight')]:
    points = [(sign*x,y) for x,y in [(.06,.15),(.40,.22),(.73,.12),
        (1.15,-.22),(1.04,-.28),(.67,-.08),(.38,-.06),(.06,-.18)]]
    if sign > 0: points.reverse()
    plane(name, points, (sign*.07,.02,0))
bpy.context.scene.cursor.location = (0,0,0)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(root,'ArtSource','Seabird.blend'))
bpy.ops.export_scene.fbx(filepath=os.path.join(root,'Assets','Resources','AmbientBirds','Seabird.fbx'),
    use_selection=False, axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_anim=False, add_leaf_bones=False)
print('PLANAR_SEABIRD_COMPLETE')
