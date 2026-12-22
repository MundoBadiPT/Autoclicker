"""Draws the Autoclicker app icon and writes app.ico (BMP frames, PNG from 64 up) and app.png."""
import io
import struct
import sys
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1] if len(sys.argv) > 1 else "."
N = 1024


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def make_master():
    c1, c2 = (202, 138, 4), (250, 214, 110)  # Royal's gold, like Theme.Accents
    ink = (46, 18, 78)
    # diagonal gradient
    grad = Image.new("RGB", (N, N))
    px = grad.load()
    for y in range(N):
        for x in range(N):
            t = (x * 0.55 + y * 0.45) / N
            px[x, y] = lerp(c1, c2, min(1.0, max(0.0, t)))
    mask = Image.new("L", (N, N), 0)
    ImageDraw.Draw(mask).rounded_rectangle((40, 40, N - 40, N - 40), radius=230, fill=255)
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    img.paste(grad, (0, 0), mask)

    # cursor arrow
    grid = [(0, 0), (0, 17), (4, 13), (7.2, 20), (9.6, 19), (6.6, 12.2), (12, 12.2)]
    k = 27
    tx, ty = 378, 262
    arrow = [(tx + x * k, ty + y * k) for x, y in grid]

    shadow = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).polygon([(x + 18, y + 26) for x, y in arrow], fill=(255, 255, 255, 90))
    shadow = shadow.filter(ImageFilter.GaussianBlur(22))
    img = Image.alpha_composite(img, shadow)

    d = ImageDraw.Draw(img)
    # click ripples around the tip
    for r, w, a in ((120, 30, 235), (196, 30, 150)):
        d.arc((tx - r, ty - r, tx + r, ty + r), start=185, end=265, fill=(*ink, a), width=w)
    d.polygon(arrow, fill=(*ink, 255))
    return img


def bmp_frame(im):
    w, h = im.size
    im = im.convert("RGBA")
    header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    rows = []
    data = im.tobytes("raw", "BGRA")
    stride = w * 4
    for y in range(h - 1, -1, -1):
        rows.append(data[y * stride:(y + 1) * stride])
    mask_stride = ((w + 31) // 32) * 4
    mask = b"\x00" * (mask_stride * h)
    return header + b"".join(rows) + mask


def write_ico(master, path):
    sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
    frames = []
    for s in sizes:
        im = master.resize((s, s), Image.LANCZOS)
        if s >= 64:
            buf = io.BytesIO()
            im.save(buf, "PNG", optimize=True)
            frames.append((s, buf.getvalue()))
        else:
            frames.append((s, bmp_frame(im)))
    out = struct.pack("<HHH", 0, 1, len(frames))
    offset = 6 + 16 * len(frames)
    entries, blobs = b"", b""
    for s, blob in frames:
        dim = 0 if s >= 256 else s
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(blob), offset)
        blobs += blob
        offset += len(blob)
    with open(path, "wb") as f:
        f.write(out + entries + blobs)


m = make_master()
write_ico(m, f"{OUT}/app.ico")
m.resize((256, 256), Image.LANCZOS).save(f"{OUT}/app.png")
m.resize((512, 512), Image.LANCZOS).save(f"{OUT}/icon_preview.png")
print("ok")
