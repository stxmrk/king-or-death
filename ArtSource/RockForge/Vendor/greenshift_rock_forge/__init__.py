import traceback
from pathlib import Path

import bpy
from bpy.props import (BoolProperty, EnumProperty, FloatProperty, FloatVectorProperty,
                       IntProperty, PointerProperty, StringProperty)
from bpy.types import Operator, Panel, PropertyGroup

from . import checks, rockgen, baker, exporter

ADDON_VERSION = "0.2.1"


class GSRockProps(PropertyGroup):
    project_dir: StringProperty(name="Проект Unreal", subtype="DIR_PATH", default="C:\\GREENSHIFT\\")
    export_subdir: StringProperty(name="Папка экспорта", default="ArtSource/Export/Rocks")
    ue_path: StringProperty(name="Путь в Content", default="/Game/Art/Rocks")

    prefix: StringProperty(name="Префикс", default="SM_Rock")
    start_index: IntProperty(name="Первый индекс", default=1, min=1, max=999)
    count: IntProperty(name="Количество", default=6, min=1, max=64)
    seed: IntProperty(name="Seed", default=1, min=0, max=100000)
    size_class: EnumProperty(
        name="Класс",
        items=[("SMALL", "Мелкий (0.15–0.5 м, 200 tris)", ""),
               ("MEDIUM", "Средний (0.5–1.2 м, 600 tris)", ""),
               ("LARGE", "Крупный (1.5–4 м, 3000 tris)", ""),
               ("CUSTOM", "Свой", "")],
        default="MEDIUM")
    size_min: FloatProperty(name="Размер от, м", default=0.3, min=0.02, unit="LENGTH")
    size_max: FloatProperty(name="Размер до, м", default=1.0, min=0.02, unit="LENGTH")
    tri_budget: IntProperty(name="Бюджет tris", default=400, min=12, max=20000)

    shape: EnumProperty(
        name="Форма",
        items=[("MIXED", "Микс (валуны + плиты)", ""),
               ("BOULDER", "Валун", "Массивный скруглённый камень"),
               ("SLAB", "Плита", "Вертикальная плита со слоями"),
               ("FORMATION", "Формация", "Группа плит + низкая плита + камешек в одном ассете (для крупных)")],
        default="MIXED")
    cuts: IntProperty(name="Грани", default=5, min=0, max=12, description="Число крупных плоскостей")
    softness: FloatProperty(name="Скругление", default=0.035, min=0.005, max=0.2,
                            description="Меньше — резче рёбра, больше — мягче «галька»")
    warp: FloatProperty(name="Неровность силуэта", default=0.10, min=0.0, max=0.3)
    strata: FloatProperty(name="Слои", default=0.0, min=0.0, max=1.5,
                          description="Ступени-слои. У плит и формаций минимум 0.5")
    groove: FloatProperty(name="Борозды и сколы", default=0.3, min=0.0, max=1.5)

    palette: EnumProperty(
        name="Палитра",
        items=[("GREY_BLUE", "Серо-голубой (как референс)", ""),
               ("SANDSTONE", "Песчаник", ""),
               ("BASALT", "Тёмный базальт", ""),
               ("VIOLET", "Фиолетовый (чужая планета)", ""),
               ("CUSTOM", "Свои цвета", "")],
        default="GREY_BLUE")
    col_shadow: FloatVectorProperty(name="Тень", subtype="COLOR", size=3, min=0, max=1, default=(0.05, 0.07, 0.11))
    col_mid: FloatVectorProperty(name="Середина", subtype="COLOR", size=3, min=0, max=1, default=(0.16, 0.21, 0.27))
    col_light: FloatVectorProperty(name="Свет", subtype="COLOR", size=3, min=0, max=1, default=(0.42, 0.48, 0.50))
    moss: FloatProperty(name="Мох сверху", default=0.5, min=0.0, max=1.0,
                        description="Мох на верхних гранях по нормали: цвет и объём (рельеф запекается в карту нормалей). 0 — без мха")
    edge_wear: FloatProperty(name="Светлые рёбра / тёмные впадины", default=0.6, min=0.0, max=1.0)

    resolution: EnumProperty(name="Текстуры",
                             items=[("512", "512", ""), ("1024", "1024", ""), ("2048", "2048", "")],
                             default="1024")
    extrusion_factor: FloatProperty(name="Cage extrusion (доля размера)", default=0.06, min=0.005, max=0.3)
    margin: IntProperty(name="Margin, px", default=16, min=0, max=64)
    samples: IntProperty(name="Samples", default=4, min=1, max=64)
    flip_green: BoolProperty(name="Flip Green в Unreal", default=True,
                             description="Blender пишет OpenGL-нормали, Unreal ждёт DirectX. Проверьте визуально")


def _root(p):
    return Path(bpy.path.abspath(p.project_dir)) / p.export_subdir


class GSROCK_OT_generate(Operator):
    bl_idname = "gs_rock.generate"
    bl_label = "Сгенерировать камни"

    def execute(self, context):
        p = context.scene.gs_rock
        try:
            made = rockgen.generate_batch(p)
        except Exception as e:
            traceback.print_exc()
            self.report({"ERROR"}, str(e))
            return {"CANCELLED"}
        self.report({"INFO"}, f"Создано камней: {len(made)}")
        return {"FINISHED"}


class GSROCK_OT_clear(Operator):
    bl_idname = "gs_rock.clear"
    bl_label = "Очистить сгенерированное"

    def execute(self, context):
        n = rockgen.clear_generated()
        self.report({"INFO"}, f"Удалено объектов: {n}")
        return {"FINISHED"}


class GSROCK_OT_validate(Operator):
    bl_idname = "gs_rock.validate"
    bl_label = "Проверить"

    def execute(self, context):
        coll = bpy.data.collections.get(rockgen.COLL_LOW)
        lows = [o for o in coll.objects if o.get("gs_rock_forge")] if coll else []
        if not lows:
            self.report({"WARNING"}, "Нет сгенерированных камней")
            return {"CANCELLED"}
        errors = 0
        for o in lows:
            for sev, msg in checks.validate_asset(rockgen.asset_info(o)):
                self.report({"ERROR" if sev == "error" else "WARNING"}, msg)
                errors += sev == "error"
        if not errors:
            self.report({"INFO"}, "Проверка пройдена")
        return {"FINISHED"} if not errors else {"CANCELLED"}


class GSROCK_OT_bake_export(Operator):
    bl_idname = "gs_rock.bake_export"
    bl_label = "Запечь и экспортировать"

    def execute(self, context):
        p = context.scene.gs_rock
        coll = bpy.data.collections.get(rockgen.COLL_LOW)
        lows = [o for o in coll.objects if o.get("gs_rock_forge")] if coll else []
        if not lows:
            self.report({"ERROR"}, "Сначала сгенерируйте камни")
            return {"CANCELLED"}

        root = _root(p)
        fbx_dir, tex_dir = root / "FBX", root / "Textures"
        try:
            fbx_dir.mkdir(parents=True, exist_ok=True)
            tex_dir.mkdir(parents=True, exist_ok=True)
        except OSError as e:
            self.report({"ERROR"}, f"Не удалось создать папки: {e}")
            return {"CANCELLED"}

        entries, failed = [], []
        for low in lows:
            high = bpy.data.objects.get(low.get("gs_high", ""))
            issues = checks.validate_asset(rockgen.asset_info(low))
            errs = [m for s, m in issues if s == "error"]
            if high is None:
                errs.append(f"{low.name}: потерян high-poly источник")
            if errs:
                failed.append((low.name, "; ".join(errs)))
                continue
            try:
                res = baker.bake_rock(low, high, str(tex_dir), int(p.resolution),
                                      p.extrusion_factor, p.margin, p.samples)
                fbx_path = fbx_dir / f"{low.name}.fbx"
                exporter.export_fbx(low, fbx_path)
                entries.append(exporter.rock_entry(low, res, fbx_path, root))
                high.hide_set(True)  # после bake high-poly больше не нужен на виду
            except Exception as e:
                traceback.print_exc()
                failed.append((low.name, str(e)))

        if entries:
            exporter.write_manifest(root, entries, p.ue_path, p.flip_green, ADDON_VERSION)
            exporter.copy_unreal_script(root)
        for name, why in failed:
            self.report({"ERROR"}, f"{name}: {why}")
        self.report({"INFO"}, f"Экспортировано: {len(entries)}, с ошибками: {len(failed)}. Папка: {root}")
        return {"FINISHED"} if entries else {"CANCELLED"}


class GSROCK_PT_panel(Panel):
    bl_label = "Rock Forge"
    bl_idname = "GSROCK_PT_panel"
    bl_space_type = "VIEW_3D"
    bl_region_type = "UI"
    bl_category = "GREENSHIFT"

    def draw(self, context):
        p = context.scene.gs_rock
        lay = self.layout

        box = lay.box()
        box.label(text="Генерация")
        box.prop(p, "prefix")
        row = box.row()
        row.prop(p, "count")
        row.prop(p, "start_index")
        box.prop(p, "seed")
        box.prop(p, "size_class")
        if p.size_class == "CUSTOM":
            box.prop(p, "size_min")
            box.prop(p, "size_max")
            box.prop(p, "tri_budget")
        box.prop(p, "shape")
        box.prop(p, "cuts")
        box.prop(p, "softness")
        box.prop(p, "warp")
        box.prop(p, "strata")
        box.prop(p, "groove")
        box.prop(p, "palette")
        if p.palette == "CUSTOM":
            row = box.row()
            row.prop(p, "col_shadow")
            row.prop(p, "col_mid")
            row.prop(p, "col_light")
        box.prop(p, "moss")
        box.prop(p, "edge_wear")
        row = box.row()
        row.operator("gs_rock.generate", icon="MESH_ICOSPHERE")
        row.operator("gs_rock.clear", icon="TRASH")
        box.operator("gs_rock.validate", icon="CHECKMARK")

        box = lay.box()
        box.label(text="Bake и экспорт")
        box.prop(p, "resolution")
        box.prop(p, "extrusion_factor")
        box.prop(p, "margin")
        box.prop(p, "samples")
        box.prop(p, "flip_green")
        box.prop(p, "project_dir")
        box.prop(p, "export_subdir")
        box.prop(p, "ue_path")
        box.operator("gs_rock.bake_export", icon="EXPORT")


classes = (GSRockProps, GSROCK_OT_generate, GSROCK_OT_clear, GSROCK_OT_validate,
           GSROCK_OT_bake_export, GSROCK_PT_panel)


def register():
    for c in classes:
        bpy.utils.register_class(c)
    bpy.types.Scene.gs_rock = PointerProperty(type=GSRockProps)


def unregister():
    del bpy.types.Scene.gs_rock
    for c in reversed(classes):
        bpy.utils.unregister_class(c)
