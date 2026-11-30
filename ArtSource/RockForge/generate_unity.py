# SPDX-License-Identifier: GPL-3.0-or-later
# Unity export adapter for the user-supplied GREENSHIFT Rock Forge 0.2.1.
import sys,json,math,traceback
from pathlib import Path
from types import SimpleNamespace
import bpy,bmesh,numpy as np
sys.path.insert(0,str(Path(__file__).parent/'Vendor'))
from greenshift_rock_forge import rockgen,baker

def main():
    args=sys.argv[sys.argv.index('--')+1:];cfg=json.loads(Path(args[args.index('--config')+1]).read_text(encoding='utf-8-sig'))
    out=Path(cfg['output']).resolve();out.mkdir(parents=True,exist_ok=True)
    models=out/'Models';textures=out/'Textures';models.mkdir(exist_ok=True);textures.mkdir(exist_ok=True)
    bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
    entries=[]
    for i in range(int(cfg.get('count',6))):
        style=cfg.get('shape','MIXED');style=['BOULDER','SLAB','FORMATION'][i%3] if style=='MIXED' else style
        budget=int(cfg.get('triangles',2400));size=float(cfg.get('size',3.5))
        name=f"SM_RF_{cfg.get('seed',329)}_{i:02d}"
        p=SimpleNamespace(size_class='CUSTOM',size_min=size*.7,size_max=size*1.15,tri_budget=budget,count=1,start_index=i,prefix=f"SM_RF_{cfg.get('seed',329)}",seed=int(cfg.get('seed',329)),shape=style,cuts=int(cfg.get('cuts',6)),softness=float(cfg.get('softness',.045)),warp=.1,strata=float(cfg.get('strata',.55)),groove=.35,palette=cfg.get('palette','GREY_BLUE'),moss=float(cfg.get('moss',.4)),edge_wear=.6)
        low=rockgen.generate_batch(p)[0];high=bpy.data.objects[low['gs_high']]
        # Keep the exact generator silhouette; weld duplicate vertices and remove degenerate faces before UV bake.
        bm=bmesh.new();bm.from_mesh(low.data);bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=1e-6);bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=1e-7);bmesh.ops.triangulate(bm,faces=list(bm.faces));bm.to_mesh(low.data);bm.free();low.data.update();rockgen.unwrap(low)
        result=baker.bake_rock(low,high,str(textures),int(cfg.get('resolution',1024)),.06,12,4)
        # Unity URP smoothness: alpha=1-roughness, metallic=0. Keep source roughness and OpenGL normal intact.
        rg=bpy.data.images[f'T_{low.name}_R'];pixels=np.empty(len(rg.pixels),dtype=np.float32);rg.pixels.foreach_get(pixels);pixels=pixels.reshape(-1,4)
        packed=np.zeros_like(pixels);packed[:,3]=1-pixels[:,0]
        image=bpy.data.images.new(f'T_{low.name}_MS',width=rg.size[0],height=rg.size[1],alpha=True);image.colorspace_settings.name='Non-Color';image.pixels.foreach_set(packed.ravel());image.filepath_raw=str(textures/f'T_{low.name}_MS.png');image.file_format='PNG';image.save()
        lods=[low]
        for level,ratio in [(1,.42),(2,.12)]:
            ob=rockgen.make_low(low,f'{low.name}_LOD{level}',max(60,int(budget*ratio)));bpy.context.scene.collection.objects.link(ob);ob.data.materials.clear();ob.data.materials.append(low.data.materials[0]);lods.append(ob)
        low.name=f'{name}_LOD0'
        for ob in lods:
            ob.location=(0,0,0)
            # Origin rests on the bottom, centered in X/Y. LODs use the same origin and size.
        base=min(v.co.z for v in low.data.vertices)
        for ob in lods:
            for v in ob.data.vertices:v.co.z-=base
        for ob in bpy.context.selected_objects:ob.select_set(False)
        for ob in lods:ob.select_set(True)
        bpy.context.view_layer.objects.active=low
        bpy.ops.export_scene.fbx(filepath=str(models/f'{name}.fbx'),use_selection=True,object_types={'MESH'},use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=True,add_leaf_bones=False,bake_anim=False,path_mode='STRIP',axis_forward='-Z',axis_up='Y',apply_unit_scale=True)
        tri=[rockgen.count_tris(ob.data) for ob in lods]
        bad=sum(1 for ob in lods for v in ob.data.vertices if not all(math.isfinite(c) for c in v.co))
        assert not bad and tri[0]<=budget*1.1 and tri[0]>tri[1]>tri[2],(tri,budget)
        entries.append({'name':name,'shape':style,'triangles':tri,'size':[float(v) for v in low.dimensions],'bake':result['reports'],'normalConvention':'OpenGL','pivot':'base center','seed':p.seed,'uv':len(low.data.uv_layers),'finite':bad==0})
        high.hide_set(True);high.hide_render=True
        for ob in lods:ob.hide_set(True)
        print('ROCK_FORGE_ASSET '+json.dumps(entries[-1]),flush=True)
    source=Path(cfg['sourceBlend']);source.parent.mkdir(parents=True,exist_ok=True);bpy.ops.wm.save_as_mainfile(filepath=str(source))
    (out/'manifest.json').write_text(json.dumps({'schema':1,'generator':'GREENSHIFT Rock Forge 0.2.1','config':cfg,'rocks':entries},indent=2),encoding='utf-8')
    print('ROCK_FORGE_COMPLETE',flush=True)

if __name__=='__main__':
    try:main()
    except Exception:traceback.print_exc();sys.exit(1)
