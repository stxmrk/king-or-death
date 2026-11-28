"""3D models from the object views of tools/level_art.py via the Ranvik API (https://api.ranvik.ru, paid in RUB),
then made game-ready in Blender (tools/blender_fbx.py) as FBX with embedded textures for Unity.

    python tools/model_gen.py house pine            # listed views, model per the PLAN below
    python tools/model_gen.py --all                 # every view without a model yet
    python tools/model_gen.py house --model trellis # override the generator
    python tools/model_gen.py --fbx-only house      # re-run Blender on the raw GLB, no API call

Generators: trellis (trellis-2, ~3-10 RUB) for everything, as the user asked to keep models cheap; tripo
(tripo-v3-1-0, ~40-53 RUB, the most faithful colours in pulsar) only with --model tripo for a piece trellis spoils.
Raw GLBs stay in tools/.models_raw/, FBX go to Assets/_Game/Art/Models/.
Key: RANVIK_API_KEY or the pulsar key file; never printed.
"""
import base64
import concurrent.futures
import io
import json
import os
import subprocess
import sys
import time
import urllib.request

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VIEWS = os.path.join(ROOT, "tools", ".art_src", "views")
RAW = os.path.join(ROOT, "tools", ".models_raw")
OUT = os.path.join(ROOT, "Assets", "_Game", "Art", "Models")
API = "https://api.ranvik.ru"
KEY_FILE = r"F:\LocalProjectsLLM\pulsar\tools\voices\.ranvik_key"
BLENDER = r"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"

# view -> (generator, triangle budget, texture px)
PLAN = {
    # TRELLIS gives ~58k triangles; collapsing below ~12k shreds roofs, so buildings keep more
    "keep": ("trellis", 18000, 1024), "house": ("trellis", 12000, 1024), "storehouse": ("trellis", 12000, 1024),
    "barracks": ("trellis", 14000, 1024), "tower": ("trellis", 9000, 1024), "farm": ("trellis", 12000, 1024),
    "lumbermill": ("trellis", 12000, 1024), "quarry": ("trellis", 12000, 1024), "ashen_hall": ("trellis", 14000, 1024),
    "ashen_tower": ("trellis", 9000, 1024), "stone_bridge": ("trellis", 8000, 1024), "wagon": ("trellis", 8000, 1024),
    "worker": ("trellis", 8000, 1024), "swordsman": ("trellis", 8000, 1024), "archer": ("trellis", 8000, 1024),
    "ashen_raider": ("trellis", 8000, 1024), "wolf": ("trellis", 7000, 1024),
    "pine": ("trellis", 3000, 512), "oak": ("trellis", 3500, 512), "boulder": ("trellis", 2500, 512),
    "berry_bush": ("trellis", 2500, 512), "stone_deposit": ("trellis", 5000, 1024),
    "ruin_wall": ("trellis", 6000, 1024), "wolf_den": ("trellis", 6000, 1024),
    # chapter I props: small on screen, so light
    "banner_pole": ("trellis", 2500, 512), "pennant": ("trellis", 2000, 512), "palisade": ("trellis", 4000, 1024),
    "campfire": ("trellis", 3000, 512), "tent": ("trellis", 4000, 1024), "ashen_tent": ("trellis", 4000, 1024),
    "haystack": ("trellis", 2500, 512), "well": ("trellis", 4000, 1024), "crates": ("trellis", 3500, 1024),
    "fence": ("trellis", 2500, 512), "signpost": ("trellis", 2000, 512), "log_pile": ("trellis", 3000, 512),
    "king_statue": ("trellis", 6000, 1024), "dead_tree": ("trellis", 3000, 512), "wheat": ("trellis", 3000, 512),
}


def key() -> str:
    k = os.environ.get("RANVIK_API_KEY", "").strip()
    if not k and os.path.exists(KEY_FILE):
        k = open(KEY_FILE, encoding="utf-8").read().strip()
    if not k:
        sys.exit("No Ranvik key: set RANVIK_API_KEY")
    return k


def ranvik(method: str, path: str, body=None) -> dict:
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(API + path, data=data, method=method)
    req.add_header("Authorization", "Bearer " + key())
    req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            return json.loads(r.read())
    except urllib.error.HTTPError as e:
        raise RuntimeError(f"Ranvik {e.code}: {e.read().decode('utf-8', 'replace')[:400]}") from None


def b64(path: str) -> str:
    buf = io.BytesIO()
    Image.open(path).convert("RGB").resize((1024, 1024), Image.LANCZOS).save(buf, "PNG")
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def generate(name: str, model: str) -> str:
    image = b64(os.path.join(VIEWS, name + ".png"))
    if model == "tripo":
        body = {"model": "tripo-v3-1-0", "outputType": "URL", "outputFormat": "GLB", "numberResults": 1,
                "inputs": {"images": [image]}, "settings": {"texture": True, "pbr": True}}
    else:
        body = {"model": "trellis-2", "outputType": "URL", "outputFormat": "GLB", "numberResults": 1,
                "inputs": {"image": image},
                "settings": {"resolution": 1024, "decimationTarget": 60000, "remesh": True, "textureSize": 1024}}
    tid = ranvik("POST", "/v1/object3d/generations", body)["id"]
    print(f"{name}: task {tid} ({body['model']})", flush=True)
    deadline = time.time() + 1800
    while time.time() < deadline:
        time.sleep(10)
        try:
            info = ranvik("GET", f"/v1/tasks/{tid}")
        except Exception as e:  # a flaky poll is retried
            print(name, "poll", e, flush=True)
            continue
        status = info.get("status")
        if status == "completed":
            os.makedirs(RAW, exist_ok=True)
            path = os.path.join(RAW, f"{name}_{model}.glb")
            urllib.request.urlretrieve(info["data"][0]["url"], path)
            cost = {k: v for k, v in info.items() if "cost" in k or "price" in k}
            print(f"{name}: downloaded {os.path.getsize(path) // 1024} KB {json.dumps(cost)}", flush=True)
            return path
        if status in ("failed", "canceled"):
            raise RuntimeError(f"{name}: {status} {info.get('error')}")
    raise RuntimeError(f"{name}: timed out (task {tid})")


def fbx(name: str, raw: str, tris: int, tex: int) -> None:
    os.makedirs(OUT, exist_ok=True)
    dst = os.path.join(OUT, name + ".fbx")
    run = subprocess.run([BLENDER, "-b", "--python", os.path.join(ROOT, "tools", "blender_fbx.py"), "--",
                          raw, dst, "--tris", str(tris), "--tex", str(tex)], capture_output=True, text=True)
    line = next((l for l in run.stdout.splitlines() if l.startswith("MODEL ")), None)
    if run.returncode or not line:
        raise RuntimeError(f"{name}: blender failed\n{run.stdout[-1500:]}\n{run.stderr[-1500:]}")
    print(line, flush=True)
    # Blender writes the texture as PNG; JPEG keeps the repository small (Unity compresses on import anyway)
    png = dst[:-4] + ".png"
    if os.path.exists(png):
        Image.open(png).convert("RGB").save(dst[:-4] + ".jpg", quality=90)
        os.remove(png)


# Humanoids get a free skeleton and clips (tools/blender_rig.py); their views are drawn in an A-pose for it.
RIG = {"worker": "worker", "swordsman": "melee", "archer": "archer", "ashen_raider": "melee"}


def rig(name: str) -> None:
    dst = os.path.join(OUT, name + ".fbx")
    run = subprocess.run([BLENDER, "-b", "--python", os.path.join(ROOT, "tools", "blender_rig.py"), "--",
                          dst, dst, "--kind", RIG[name]], capture_output=True, text=True)
    lines = [l for l in run.stdout.splitlines() if l.startswith(("RIG", "SHELL"))]
    if run.returncode or not any(l.startswith("RIGGED") for l in lines):
        raise RuntimeError(f"{name}: rigging failed\n{run.stdout[-1500:]}\n{run.stderr[-1500:]}")
    print("\n".join(lines), flush=True)


def job(name: str, model: str, fbx_only: bool) -> None:
    plan_model, tris, tex = PLAN.get(name, ("trellis", 5000, 1024))
    model = model or plan_model
    raw = os.path.join(RAW, f"{name}_{model}.glb")
    if not fbx_only:
        raw = generate(name, model)
    fbx(name, raw, tris, tex)
    if name in RIG:
        rig(name)


def main() -> None:
    args = sys.argv[1:]
    model = args[args.index("--model") + 1] if "--model" in args else None
    names = [a for a in args if not a.startswith("--") and a != model]
    if "--all" in args:
        names = [n for n in PLAN if not os.path.exists(os.path.join(OUT, n + ".fbx"))]
    fbx_only = "--fbx-only" in args
    with concurrent.futures.ThreadPoolExecutor(6) as pool:
        futures = {pool.submit(job, n, model, fbx_only): n for n in names}
        for f in concurrent.futures.as_completed(futures):
            try:
                f.result()
            except Exception as e:
                print("FAIL", futures[f], e, flush=True)


if __name__ == "__main__":
    main()
