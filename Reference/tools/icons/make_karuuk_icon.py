# Usage: python -I Reference/tools/icons/make_karuuk_icon.py Assets/Resources/GoF2Icons Assets/Resources/GoF2Base/icons/karuuk.png.bytes <preview.png>
# (the base game's Ka'ruuk, docs/notes/mods.md "The Ka'ruuk stasis cradle"; needs Pillow)
# Stasis cradle icon: the ZMI Optistore's clamp (item_063) with its lime light strips turned Red Plasma red and Red
# Plasma's orb (item_204) set into the clamped block, glowing through its face. Writes the 180 x 88 icon and a 3x preview.
import sys, colorsys, math
from PIL import Image, ImageFilter, ImageChops

icons, out, preview = sys.argv[1], sys.argv[2], sys.argv[3]
base = Image.open(f"{icons}/item_063.png").convert("RGBA")
plasma = Image.open(f"{icons}/item_204.png").convert("RGBA")
W, H = base.size

# the clamp's lime strips (hue ~0.27, saturation ~0.85; the background's stripes are a paler teal, ~0.4 / 0.55)
px = base.load()
for y in range(H):
    for x in range(W):
        r, g, b, a = px[x, y]
        h, s, v = colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)
        if 0.16 < h < 0.37 and s > 0.38 and v > 0.2:
            nr, ng, nb = colorsys.hsv_to_rgb(0.995, s, v)
            px[x, y] = (int(nr * 255), int(ng * 255), int(nb * 255), a)

# the orb: red over grey, its alpha from how much redder than grey it is, faded out round its middle
cx, cy, R = 63, 44, 26
orb = Image.new("RGBA", (2 * R, 2 * R))
op, pp = orb.load(), plasma.load()
for y in range(2 * R):
    for x in range(2 * R):
        r, g, b, a = pp[cx - R + x, cy - R + y]
        d = math.hypot(x - R + 0.5, y - R + 0.5) / R
        fade = max(0.0, min(1.0, (1.0 - d) / 0.35))
        al = min(255, int(max(0, r - max(g, b)) * 1.7 * fade))
        op[x, y] = (min(255, r + 15), g, b, al)
orb = orb.resize((36, 36), Image.LANCZOS)
glow = orb.filter(ImageFilter.GaussianBlur(4))
at = (52, 28)   # the block's front face
# a red light on the block's face first (screen-like: the plasma inside lights the casing), then the glow and the orb
face = base.crop((at[0] - 6, at[1] - 6, at[0] + 42, at[1] + 42))
tint = Image.new("RGBA", face.size, (255, 40, 30, 0))
tint.putalpha(glow.resize(face.size).getchannel("A").point(lambda v: v // 2))
face.alpha_composite(tint)
base.paste(face, (at[0] - 6, at[1] - 6))
base.alpha_composite(glow, at)
base.alpha_composite(orb, at)
base.save(out, "PNG")
base.resize((W * 3, H * 3), Image.NEAREST).save(preview)
print("ok", base.size)
