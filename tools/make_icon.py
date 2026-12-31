from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "src" / "CaptureSMX" / "Assets"
ASSETS.mkdir(parents=True, exist_ok=True)

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# rounded tile
m = 72
d.rounded_rectangle((m, m, S - m, S - m), radius=210, fill=(11, 18, 32, 255), outline=(43, 72, 110, 255), width=14)
# soft top highlight
hi = Image.new("RGBA", (S, S), (0, 0, 0, 0))
hd = ImageDraw.Draw(hi)
hd.ellipse((60, -260, S - 60, 560), fill=(87, 169, 255, 26))
hi = hi.filter(ImageFilter.GaussianBlur(70))
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((m, m, S - m, S - m), radius=210, fill=255)
img = Image.composite(Image.alpha_composite(img, hi), img, mask)
d = ImageDraw.Draw(img)

# viewfinder corners
c = (87, 169, 255, 255)
w = 44
l = 190
x0, y0, x1, y1 = 250, 250, S - 250, S - 250
r = 44
for (cx, cy, dx, dy) in [(x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)]:
    d.line([(cx, cy), (cx + dx * l, cy)], fill=c, width=w)
    d.line([(cx, cy), (cx, cy + dy * l)], fill=c, width=w)

# lens ring
cx, cy = S // 2, S // 2
d.ellipse((cx - 168, cy - 168, cx + 168, cy + 168), fill=(18, 32, 54, 255), outline=(87, 169, 255, 255), width=32)
d.ellipse((cx - 104, cy - 104, cx + 104, cy + 104), fill=(9, 15, 27, 255), outline=(154, 206, 255, 255), width=22)
# record dot
d.ellipse((cx - 57, cy - 57, cx + 57, cy + 57), fill=(255, 84, 84, 255))
# lens glint
gl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gd = ImageDraw.Draw(gl)
gd.ellipse((cx - 118, cy - 128, cx - 46, cy - 70), fill=(255, 255, 255, 150))
gl = gl.filter(ImageFilter.GaussianBlur(8))
img = Image.alpha_composite(img, gl)

# save png and ico
img.resize((256, 256), Image.LANCZOS).save(ASSETS / "capturesmx.png")
img.save(ASSETS / "capturesmx.ico", format="ICO", sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])
print(ASSETS / "capturesmx.ico")
