# Exports the cat of Blend Swap #86110 ("Rigged and animated Cat" by JonasDichelle, CC-BY 3.0) for
# the plant's mascot: run inside Blender on the original cat.blend.
#
#   blender -b cat.blend --python tools/cat_export.py -- assets/models/realistic/pets/cat.glb
#
# The glb keeps the cat, its eyes and the deforming bones, with the walk and the run of the file
# and an idle made here (standing, the tail swaying and the head looking about), all baked from the
# rig's controllers. The cat keeps the units of the file: cat.json (tools/cat_gear.py) gives the
# window its scale to metres and the height of its feet. Its fur is particle hair, which glTF does
# not carry: the body shows its painted coat. The materials of Blender 2.77 become Principled BSDFs
# with their image as the base colour (tools/cat_gear.py makes the images JPEGs).
import math
import sys

import bpy

out = sys.argv[sys.argv.index('--') + 1]
keep = {'Armature', 'Cat', 'Sphere', 'Sphere.001'}
cat = bpy.data.objects['Cat']
arm = bpy.data.objects['Armature']
for m in list(cat.modifiers):
    if m.type == 'PARTICLE_SYSTEM':
        cat.modifiers.remove(m)

# the materials
done = set()
for name in keep:
    for s in bpy.data.objects[name].material_slots:
        m = s.material
        if m is None or m.name in done or not m.use_nodes:
            continue
        done.add(m.name)
        nt = m.node_tree
        img = next((n for n in nt.nodes if n.type == 'TEX_IMAGE' and n.image is not None), None)
        out_node = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None)
        pb = nt.nodes.new('ShaderNodeBsdfPrincipled')
        pb.inputs['Roughness'].default_value = 0.8 if m.name == 'skin' else 0.25
        if img is not None:
            nt.links.new(img.outputs['Color'], pb.inputs['Base Color'])
        nt.links.new(pb.outputs['BSDF'], out_node.inputs['Surface'])

# the idle: standing at rest, the tail swaying and the head turning a little, three seconds
scene = bpy.context.scene
fps = scene.render.fps
idle = bpy.data.actions.new('Idle')
arm.animation_data_create()
arm.animation_data.action = idle
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='POSE')
for pb in arm.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.scale = (1, 1, 1)
frames = 3 * fps
for f in range(0, frames + 1, max(1, fps // 6)):
    t = f / frames
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0)
        pb.rotation_quaternion = (1, 0, 0, 0)
    tc = arm.pose.bones.get('Tail_controller')
    if tc is not None:
        tc.location = (math.sin(2 * math.pi * t) * 1.2, 0, 0)
    hc = arm.pose.bones.get('Head_controller')
    if hc is not None:
        a = math.sin(2 * math.pi * t) * 0.25
        hc.rotation_quaternion = (math.cos(a / 2), 0, 0, math.sin(a / 2))
    for pb in arm.pose.bones:
        pb.keyframe_insert('location', frame=f + 1)
        pb.keyframe_insert('rotation_quaternion', frame=f + 1)
bpy.ops.object.mode_set(mode='OBJECT')
arm.animation_data.action = None
idle.use_fake_user = True

for o in bpy.data.objects:
    o.select_set(o.name in keep)
bpy.ops.export_scene.gltf(
    filepath=out, export_format='GLB', use_selection=True,
    export_apply=True, export_animations=True, export_animation_mode='ACTIONS',
    export_force_sampling=True, export_def_bones=True, export_optimize_animation_size=False,
    export_cameras=False, export_lights=False, export_yup=True,
    export_image_format='AUTO', export_texcoords=True, export_normals=True,
)
print('exported', out)
