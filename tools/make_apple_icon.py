"""Draws the app icons for the Mac and iPhone apps, from the same picture as make_icon.py. Run it from the repository's folder."""
import json
import os
import runpy
import sys
import tempfile
from PIL import Image, ImageDraw

N = 1024
sys.argv = ["make_icon.py", tempfile.mkdtemp()]
drawn = runpy.run_path(os.path.join(os.path.dirname(__file__), "make_icon.py"))
picture, lerp = drawn["m"], drawn["lerp"]   # a square with round corners

# The same gradient without round corners, with the picture on it.
row = [[lerp((124, 92, 255), (34, 193, 238), (x * 0.55 + y * 0.45) / N) for x in range(N)] for y in range(N)]
square = Image.new("RGB", (N, N))
square.putdata([p for line in row for p in line])
square = Image.alpha_composite(square.convert("RGBA"), picture)
mask = Image.new("L", (N, N), 0)
ImageDraw.Draw(mask).rounded_rectangle((40, 40, N - 40, N - 40), radius=215, fill=255)
master = Image.new("RGBA", (N, N), (0, 0, 0, 0))
master.paste(square, (0, 0), mask)


def save(folder, images):
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, "Contents.json"), "w") as f:
        json.dump({"images": images, "info": {"author": "xcode", "version": 1}}, f, indent=2)
        f.write("\n")


def catalog(path):
    save(path, [])
    with open(os.path.join(path, "Contents.json"), "w") as f:
        f.write('{\n  "info": { "author": "xcode", "version": 1 }\n}\n')
    return os.path.join(path, "AppIcon.appiconset")


# Mac: Apple's grid leaves a margin around the shape.
mac = catalog("apple/Mac/Assets.xcassets")
os.makedirs(mac, exist_ok=True)
canvas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
shape = master.crop((40, 40, 984, 984)).resize((824, 824), Image.LANCZOS)
canvas.alpha_composite(shape, (100, 100))
images = []
for size in (16, 32, 128, 256, 512):
    for scale in (1, 2):
        px = size * scale
        canvas.resize((px, px), Image.LANCZOS).save(os.path.join(mac, f"icon_{px}.png"))
        images.append({"idiom": "mac", "size": f"{size}x{size}", "scale": f"{scale}x", "filename": f"icon_{px}.png"})
save(mac, images)

# iPhone: a full square without see-through parts; iOS rounds the corners.
phone = catalog("apple/iPhone/Assets.xcassets")
os.makedirs(phone, exist_ok=True)
square.convert("RGB").save(os.path.join(phone, "icon_1024.png"))
save(phone, [{"idiom": "universal", "platform": "ios", "size": "1024x1024", "filename": "icon_1024.png"}])
print("ok")
