import bpy,json,sys,array,hashlib,time,math
from pathlib import Path
r=Path(__file__).parent
fixture=json.loads((r/'STRAIGHT_STROKE_INPUT.json').read_text()); tag=sys.argv[-1];w,h=fixture['size'];scene=bpy.context.scene
# Blender mask coords are isotropic; convert flipped source UV to Blender's max-dimension square, centered canvas (see pinned source).
for ob in list(scene.objects):
 if ob.type!='CAMERA':bpy.data.objects.remove(ob,do_unlink=True)
scene.render.engine='CYCLES';scene.cycles.samples=1; scene.cycles.device='CPU';scene.render.resolution_x=w;scene.render.resolution_y=h;scene.render.resolution_percentage=100;scene.render.film_transparent=True
scene.render.image_settings.file_format='OPEN_EXR';scene.render.image_settings.color_depth='32';scene.render.image_settings.color_mode='RGBA';scene.render.filepath=str(r/(tag+'.exr')); m=bpy.data.masks.new('synthetic straight reference');l=m.layers.new(name='unfilled feather spline');l.alpha=1.0 if 'unit' in tag else .5;l.falloff='LINEAR';s=l.splines.new();s.use_cyclic=False;s.use_fill=False;s.weight_interpolation='LINEAR'; pts=fixture['mask']['Strokes'][0]['Points'];s.points.add(len(pts)-1)
for i,(a,p) in enumerate(zip(pts,s.points)):
 x=a['X'];y=(1-a['Y'])*h/w+(1-h/w)/2
 if 'offaxis' in tag:y+=.11*h/w
 p.co=(x,y);p.handle_left_type='VECTOR';p.handle_right_type='VECTOR';p.weight=51.2/w
nt=bpy.data.node_groups.new('validation','CompositorNodeTree');scene.compositing_node_group=nt;nt.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor');out=nt.nodes.new('NodeGroupOutput');mn=nt.nodes.new('CompositorNodeMask');mn.mask=m if 'empty' not in tag else None;nt.links.new(mn.outputs['Mask'],out.inputs['Image']);print('Rendering',tag,len(s.points),flush=True);bpy.ops.render.render(write_still=True);im=bpy.data.images.load(scene.render.filepath,check_existing=False);b=array.array('f',[0])*len(im.pixels);im.pixels.foreach_get(b);print('read back',im.size[:],im.colorspace_settings.name, min(b[::4]),max(b[::4]),flush=True); vals=b[::4]; ordered=array.array('f'); assert all(b[i]==b[i+1]==b[i+2] and b[i+3]==1.0 for i in range(0,len(b),4)), 'unexpected RGB conversion or alpha';
for j in reversed(range(h)):ordered.extend(vals[j*w:(j+1)*w]);
raw=r/(tag+'.f32');raw.write_bytes(ordered.tobytes()); idx=[i for i,v in enumerate(ordered) if v>.001];coords={str((x,y)):ordered[y*w+x] for x,y in [(288,319),(288,357),(288,385),(288,249),(288,236),(288,390) ]};print('bbox',([min(i%w for i in idx),min(i//w for i in idx),max(i%w for i in idx),max(i//w for i in idx)]if idx else []),'samples',coords,'hash',hashlib.sha256(raw.read_bytes()).hexdigest())

