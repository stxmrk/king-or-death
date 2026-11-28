"""Art for the Stone Ford level via kie.ai GPT Image 2: references, terrain textures and the front views
that tools/model_gen.py turns into 3D models.

    python tools/level_art.py              # every missing file
    python tools/level_art.py terrain/     # only jobs whose name starts with this prefix
    python tools/level_art.py --force ref/ # regenerate

Outputs:
    ref/*      -> Docs/Art/StoneFord/       style sheet, map overview (references for people, not imported)
    frontier/* -> Docs/Art/Frontier/        map overview of the first level (chapter I)
    views/*    -> tools/.art_src/views/     one object per image on flat grey, input for model_gen.py
    terrain/*  -> Assets/_Game/Art/Terrain/ seamless 1024 px terrain layers (equalised, edge-blended)
    ui/*       -> Assets/_Game/Art/UI/      scenario and briefing art, same style as the menu

Style decided with the user: stylized hand-painted like classic fantasy RTS, dark fantasy palette.
Key: KIE_API_KEY or the pulsar key file (see art_gen.py). Never printed.
"""
import json
import os
import sys
import time
import urllib.request

import numpy as np
from PIL import Image, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from art_gen import API, STYLE, call  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = {
    "ref/": os.path.join(ROOT, "Docs", "Art", "StoneFord"),
    "frontier/": os.path.join(ROOT, "Docs", "Art", "Frontier"),
    "views/": os.path.join(ROOT, "tools", ".art_src", "views"),
    "terrain/": os.path.join(ROOT, "Assets", "_Game", "Art", "Terrain"),
    "ui/": os.path.join(ROOT, "Assets", "_Game", "Art", "UI"),
}

ASSET = (
    "Stylized hand-painted 3D game asset for an original fantasy real-time strategy game, in the spirit of classic "
    "2000s fantasy RTS art: chunky readable silhouette, slightly exaggerated proportions, bold shapes, hand-painted "
    "textures with soft painted light, dark fantasy palette of weathered grey stone, dark timber and moss. "
    "Single object centered, three-quarter front view from slightly above, the whole object visible with margin, "
    "isolated on a plain flat light grey background, no ground plane, no cast shadow, no text, no letters. "
)
CROWN = "Crown faction: teal cloth and banners with gold trim. "
ASHEN = "Ashen faction: charred black timber, ash-grey cloth, rust-red banners, iron spikes. "
# Characters are posed for automatic rigging (tools/blender_rig.py): straight front view, A-pose, hands and weapons
# clear of the body, so a sword never fuses with a leg when the skin is weighed.
UNIT = (
    "Full-body game character in an A-pose for rigging, straight front view at eye level: standing upright, legs "
    "apart, both arms held straight and spread down-outward at about 45 degrees, hands well clear of the hips, any "
    "weapon held in the hand pointing down and outward away from the legs. "
)
CHARACTER = ASSET.replace("three-quarter front view from slightly above", "straight front view")
TERRAIN = (
    "Seamless tileable hand-painted ground texture for a fantasy RTS terrain, seen straight from above, perfectly "
    "flat even lighting, no perspective, no horizon, no vignette, no objects casting shadows, stylized painterly "
    "brush strokes in the spirit of classic fantasy RTS terrain tiles, medium detail readable from a high camera, "
    "no text. Subject: "
)

JOBS = {
    # references
    "ref/style_sheet.png": ("16:9", "Concept art sheet for an original stylized hand-painted fantasy RTS about city "
                            "building and battles: a lineup of medieval buildings (grey stone keep, timber cottages, "
                            "storehouse, barracks, watchtower, farm with a barn), small units (worker, swordsman, archer, "
                            "ash-cloaked raider, grey wolf) and four terrain swatches, consistent chunky hand-painted "
                            "style, teal and gold heraldry against rust-red enemies, on aged parchment, no text."),
    "ref/map_overview.png": ("1:1", "Top-down hand-painted map illustration of an original fantasy RTS level: a winding "
                             "river crossing the square map from north to south, a shallow stone ford in the middle where a "
                             "ruined walled town stands on the west bank, golden wheat fields and a road west of the town, "
                             "dark pine forests in the north-west and south-west, rocky grey hills with a quarry in the "
                             "north, an ash-grey enemy war camp with red banners in the east beyond the river, a wolf den "
                             "in a south-east forest, painterly, seen straight from above, no text, no labels."),
    # scenario art in the menu's key-art style
    "ui/scenario_stoneford.png": ("16:9", STYLE + "A ruined stone river town at a shallow ford at dawn: broken walls being "
                                  "rebuilt with fresh timber scaffolds, a teal and gold banner raised on the keep, workers "
                                  "and swordsmen at the water, smoke of an enemy war camp on the far bank."),
    # terrain layers
    "terrain/grass.png": ("1:1", TERRAIN + "lush green meadow grass with small clover patches, cool green tones."),
    "terrain/meadow.png": ("1:1", TERRAIN + "dry golden-green meadow grass with tiny wild flowers, warm tones."),
    "terrain/dirt.png": ("1:1", TERRAIN + "packed brown earth with small pebbles and sparse grass tufts."),
    "terrain/road.png": ("1:1", TERRAIN + "worn cobblestone road of irregular grey stones with earth between them."),
    "terrain/rock.png": ("1:1", TERRAIN + "grey granite cliff rock with cracks and a little moss, chunky painted planes."),
    "terrain/sand.png": ("1:1", TERRAIN + "wet riverbank sand and small rounded pebbles, ochre and grey."),
    "terrain/forest.png": ("1:1", TERRAIN + "dark forest floor of pine needles, moss and fallen leaves."),
    "terrain/field.png": ("1:1", TERRAIN + "ploughed farm field, parallel furrows of dark tilled soil with young green shoots."),
    "terrain/flowers.png": ("1:1", TERRAIN + "fresh spring meadow grass dotted with tiny white and pale blue wildflowers, soft green tones."),
    # chapter I: the first frontier
    "frontier/map_overview.png": ("1:1", "Top-down hand-painted map illustration of an original fantasy RTS level, a green "
                                  "frontier valley in spring: a clear river runs from north to south east of the centre, "
                                  "crossed by one arched stone bridge in the middle; on the west bank a grey stone keep "
                                  "with a timber palisade, cottages, a well, golden fields and a road; a dense pine forest "
                                  "with a small wooden outpost and a flag in the north-west; rocky grey hills with stone "
                                  "outcrops in the south-west; on the east bank a second wooden outpost held by ash-grey "
                                  "raiders with red banners and their tents beyond it; a dark wood with a wolf den in the "
                                  "north-east; ancient ruins with a broken statue of a king in the south-east; low hills "
                                  "round the edge, painterly, seen straight from above, no text, no labels."),
    "terrain/water.png": ("1:1", TERRAIN + "clear river water surface with soft painted ripples and light reflections, teal and blue."),
}

VIEWS = {
    # Crown buildings
    "keep": CROWN + "A sturdy square grey stone keep with four corner turrets, crenellations, a timber gatehouse and teal banners.",
    "house": CROWN + "A small cosy timber-framed cottage with a stone base, a steep thatched roof and a chimney.",
    "storehouse": CROWN + "A timber storehouse with a stone base, wide open doors, crates and sacks stacked in front, small teal pennant.",
    "barracks": CROWN + "A long timber and stone barracks hall with a weapon rack and a training dummy at the door, teal banner.",
    "tower": CROWN + "A tall slender wooden watchtower on a stone base with a roofed lookout platform and a teal pennant.",
    "farm": CROWN + "A small wooden barn with a hay loft, a cart wheel and stacked hay bales beside it.",
    "lumbermill": CROWN + "A small open-sided timber lumber camp with a log pile, a sawhorse and an axe in a stump.",
    "quarry": CROWN + "A stone mason's yard with a wooden crane, cut stone blocks and a small shed.",
    # Ashen
    "ashen_hall": ASHEN + "A large brutal war tent hall of hides on charred timber poles, a skull-less iron totem and red banners.",
    "ashen_tower": ASHEN + "A crude spiked palisade watch post of charred logs with a red banner.",
    # neutral and nature
    "stone_deposit": "A large rocky outcrop of pale grey stone with a few cut blocks and chisel marks, ready to be quarried.",
    "berry_bush": "A round berry bush heavy with red berries.",
    "pine": "A tall stylized pine tree with chunky layered dark green foliage and a thick brown trunk.",
    "oak": "A broad stylized oak tree with a round chunky canopy of green leaves and a twisted trunk.",
    "boulder": "A cluster of three mossy grey boulders.",
    "ruin_wall": "A broken section of an old grey stone town wall with a collapsed arch and ivy.",
    "wolf_den": "A dark cave mouth in a mossy rock mound with gnawed bones and scratched earth in front.",
    "stone_bridge": "A short arched grey stone bridge with low parapets, seen from the side and slightly above.",
    "wagon": CROWN + "A covered supply wagon with a teal canvas top and big wooden wheels, no horse.",
    # units
    "worker": UNIT + CROWN + "A sturdy peasant worker in linen and a leather apron, holding a woodcutter's axe.",
    "swordsman": UNIT + CROWN + "A royal swordsman in a steel kettle helmet, mail and a teal tabard, round shield and sword.",
    "archer": UNIT + CROWN + "A royal archer in a teal hood and gambeson holding a longbow, quiver on the back.",
    "ashen_raider": UNIT + ASHEN + "A grim raider in a dark iron helmet, ash-grey cloak and rust-red tabard, with an axe.",
    "wolf": "A stylized grey forest wolf standing on all fours, side three-quarter view, amber eyes.",
    # chapter I props
    "banner_pole": "A tall plain wooden flagpole set in a small cairn of grey stones, a short crossbar at the top, no flag, no cloth.",
    "pennant": "A long swallow-tailed hanging cloth banner on a short wooden crossbar, plain undyed off-white linen with a thin gold border, no emblem, seen from the front.",
    "palisade": "A straight section of a frontier palisade wall of sharpened upright logs lashed together, five logs wide, seen from the front.",
    "campfire": "A campfire of burning logs inside a ring of stones with a small iron pot on a tripod.",
    "tent": CROWN + "A small canvas army tent with teal and white stripes and a little pennant on the top.",
    "ashen_tent": ASHEN + "A crude scout tent of patched grey hides stretched over charred poles, a red rag tied to the top.",
    "haystack": "A round golden haystack with a wooden pitchfork leaning against it.",
    "well": "A round village well of grey stones with a small wooden shingle roof, a winch and a bucket.",
    "crates": "A stack of wooden crates, two barrels and a few grain sacks.",
    "fence": "A straight section of a rustic wooden split-rail fence, three posts long, seen from the front.",
    "signpost": "A wooden crossroads signpost with three blank arrow-shaped boards, no writing.",
    "log_pile": "A neat stack of cut pine logs beside a chopping block with an axe stuck in it.",
    "king_statue": "An ancient weathered stone statue of a crowned king with a sword on a cracked pedestal, moss and ivy, one arm broken off.",
    "dead_tree": "A dead twisted leafless tree with grey bark and gnarled branches.",
    "wheat": "A small patch of ripe golden wheat, a square bed of dense standing stalks.",
}
for name, subject in VIEWS.items():
    JOBS["views/" + name + ".png"] = ("1:1", (CHARACTER if subject.startswith(UNIT) else ASSET) + subject)


def seamless(path: str, size: int = 1024) -> None:
    """Flatten large lighting gradients, then blend the edges with a half-offset copy so the tile wraps."""
    im = Image.open(path).convert("RGB").resize((size, size), Image.LANCZOS)
    low = np.asarray(im.filter(ImageFilter.GaussianBlur(size / 10))).astype(float)
    a = np.asarray(im).astype(float)
    a = np.clip(a - low + low.mean(axis=(0, 1)), 0, 255)
    shifted = np.roll(np.roll(a, size // 2, 0), size // 2, 1)
    ramp = 1 - np.abs(np.linspace(-1, 1, size))  # 0 at the edges, 1 in the middle
    w = np.clip(np.minimum(ramp[None, :], ramp[:, None]) * 4, 0, 1)[..., None]
    Image.fromarray((a * w + shifted * (1 - w)).astype(np.uint8)).save(path)


# Colour, brightness per terrain layer: the raw renders are brighter and more saturated than the muted
# dark-fantasy palette of the map reference (Docs/Art/StoneFord/map_overview.png).
GRADE = {"grass": (.55, .78), "meadow": (.55, .8), "flowers": (.55, .78), "water": (.6, .72), "forest": (.85, .9), "field": (.8, .9),
         "dirt": (.8, .9), "sand": (.75, .9), "road": (.85, .95), "rock": (.85, .95)}


def grade(path: str) -> None:
    from PIL import ImageEnhance
    sat, bright = GRADE.get(os.path.splitext(os.path.basename(path))[0], (1, 1))
    im = ImageEnhance.Color(Image.open(path).convert("RGB")).enhance(sat)
    ImageEnhance.Brightness(im).enhance(bright).save(path)


def target(name: str) -> str:
    prefix = name.split("/")[0] + "/"
    return os.path.join(OUT[prefix], name[len(prefix):])


def main() -> None:
    force = "--force" in sys.argv
    prefix = next((a for a in sys.argv[1:] if not a.startswith("--")), "")
    pending = {}
    for name, (ratio, prompt) in JOBS.items():
        if name.startswith(prefix) and (force or not os.path.exists(target(name))):
            big = name.startswith(("ref/", "ui/"))
            body = {"model": "gpt-image-2-text-to-image",
                    "input": {"prompt": prompt, "aspect_ratio": ratio, "resolution": "2K" if big else "1K"}}
            pending[call("POST", API + "/createTask", body)["taskId"]] = name
            time.sleep(1)
    print(len(pending), "jobs", flush=True)
    deadline = time.time() + 1500
    while pending and time.time() < deadline:
        time.sleep(6)
        for tid, name in list(pending.items()):
            try:
                info = call("GET", f"{API}/recordInfo?taskId={tid}")
            except Exception as e:  # a flaky poll is retried next round
                print("poll", name, e, flush=True)
                continue
            if info.get("state") == "success":
                path = target(name)
                os.makedirs(os.path.dirname(path), exist_ok=True)
                urllib.request.urlretrieve(json.loads(info["resultJson"])["resultUrls"][0], path)
                if name.startswith("terrain/"):
                    seamless(path)
                    grade(path)
                print("ok", name, info.get("creditsConsumed", "?"), "cr", flush=True)
                del pending[tid]
            elif info.get("state") == "fail":
                print("FAIL", name, info.get("failCode"), info.get("failMsg"), flush=True)
                del pending[tid]
    for name in pending.values():
        print("TIMEOUT", name)


if __name__ == "__main__":
    if "--grade" in sys.argv:  # re-grade the terrain layers already on disk
        for f in os.listdir(OUT["terrain/"]):
            if f.endswith(".png"):
                grade(os.path.join(OUT["terrain/"], f))
    else:
        main()
