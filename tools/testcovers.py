"""Made-up cover pictures for the test library, so the app can be judged with real-looking art. Needs Pillow."""
import io, math, random
from PIL import Image, ImageDraw, ImageFilter, ImageChops

N = 440; K = 2; W = N * K

def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))
def mix(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))
def grad(stops, horizontal=False):
    im = Image.new("RGB", (1, 256)); cs = [rgb(s) for s in stops]
    for y in range(256):
        p = y / 255 * (len(cs) - 1); i = min(int(p), len(cs) - 2); im.putpixel((0, y), mix(cs[i], cs[i + 1], p - i))
    im = im.resize((W, W), Image.BICUBIC)
    return im.rotate(90) if horizontal else im
def finish(im, rnd, grain=10):
    im = im.resize((N, N), Image.LANCZOS)
    noise = Image.effect_noise((N, N), grain * 2).convert("L")
    im = Image.blend(im, ImageChops.overlay(im, Image.merge("RGB", [noise] * 3)), 0.55)
    b = io.BytesIO(); im.save(b, "JPEG", quality=86); return b.getvalue()

def sun(stops, disc, rnd, cy=0.55, r=0.24, ridges=()):
    im = grad(stops); d = ImageDraw.Draw(im)
    g = Image.new("L", (W, W)); ImageDraw.Draw(g).ellipse([W * (.5 - r * 1.5), W * (cy - r * 1.5), W * (.5 + r * 1.5), W * (cy + r * 1.5)], fill=110)
    im.paste(Image.new("RGB", (W, W), rgb(disc)), (0, 0), g.filter(ImageFilter.GaussianBlur(W * .08)))
    d = ImageDraw.Draw(im); d.ellipse([W * (.5 - r), W * (cy - r), W * (.5 + r), W * (cy + r)], fill=rgb(disc))
    for i, c in enumerate(ridges):
        base = W * (cy + .1 + .11 * i); ph = rnd.random() * 9
        pts = [(x, base + math.sin(x / W * (5 + i) + ph) * W * .035 + math.sin(x / W * (17 + 4 * i) + ph) * W * .012) for x in range(0, W + 9, 8)]
        d.polygon(pts + [(W, W), (0, W)], fill=rgb(c))
    return im
def lines(bg, fg, rnd):
    im = Image.new("RGB", (W, W), rgb(bg)); d = ImageDraw.Draw(im)
    for i in range(34):
        y = W * (.2 + i * .019); pts = []
        for x in range(int(W * .17), int(W * .83), 6):
            u = (x / W - .5) / .17; a = math.exp(-u * u) * W * .075
            pts.append((x, y - a * abs(math.sin(x * .021 + i * 1.7) * .6 + math.sin(x * .047 + i * 2.9) * .4)))
        d.polygon(pts + [(pts[-1][0], y + 9), (pts[0][0], y + 9)], fill=rgb(bg)); d.line(pts, fill=rgb(fg), width=4)
    return im
def arcs(bg, cols, rnd):
    im = Image.new("RGB", (W, W), rgb(bg)); d = ImageDraw.Draw(im)
    for i, c in enumerate(cols):
        r = W * (.98 - i * .98 / len(cols)); d.ellipse([W * .1 - r, W * 1.02 - r, W * .1 + r, W * 1.02 + r], fill=rgb(c))
    return im
def blocks(cols, rnd, n=5):
    im = Image.new("RGB", (W, W)); d = ImageDraw.Draw(im); s = W / n
    for y in range(n):
        for x in range(n):
            c, k = rgb(rnd.choice(cols)), rgb(rnd.choice(cols)); b = [x * s, y * s, x * s + s, y * s + s]; d.rectangle(b, fill=c); q = rnd.randrange(4)
            o = [(0, 0), (1, 0), (0, 1), (1, 1)][q]; cx, cy = (x + o[0]) * s, (y + o[1]) * s
            tile = Image.new("L", (int(s) + 1, int(s) + 1)); ImageDraw.Draw(tile).ellipse([cx - s - b[0], cy - s - b[1], cx + s - b[0], cy + s - b[1]], fill=255)
            im.paste(Image.new("RGB", tile.size, k), (int(b[0]), int(b[1])), tile)
    return im
def blobs(bg, cols, rnd, blur=.09):
    im = Image.new("RGB", (W, W), rgb(bg))
    for c in cols * 2:
        m = Image.new("L", (W, W)); r = W * rnd.uniform(.16, .34); x, y = rnd.uniform(.1, .9) * W, rnd.uniform(.1, .9) * W
        ImageDraw.Draw(m).ellipse([x - r, y - r * .8, x + r, y + r * .8], fill=235); im.paste(Image.new("RGB", (W, W), rgb(c)), (0, 0), m.filter(ImageFilter.GaussianBlur(W * blur)))
    return im
def waves(cols, rnd):
    im = Image.new("RGB", (W, W), rgb(cols[0])); d = ImageDraw.Draw(im)
    for i in range(1, 15):
        c = rgb(cols[i % len(cols)]); y0 = W * (i / 15)
        d.polygon([(x, y0 + math.sin(x / W * 6.3 + i * .42) * W * (.045 + .02 * math.sin(i))) for x in range(0, W + 9, 8)] + [(W, W), (0, W)], fill=c)
    return im

def cover(album):
    rnd = random.Random(album); f = {
        "Moon Safari": lambda: sun(["#0F3B57", "#3D8AA0", "#F1C9A0"], "#FBE9C6", rnd, .5, .17, ["#2B6377", "#1B4558", "#0E2A3A"]),
        "Black Sands": lambda: sun(["#D9825B", "#EDB98A", "#F3DCC0"], "#F8EFE0", rnd, .42, .13, ["#8A5142", "#552F31", "#2A181D"]),
        "Awake": lambda: sun(["#F26B4E", "#F4A259", "#F8D79B"], "#FFF3D6", rnd, .5, .27),
        "Currents": lambda: waves(["#4B1F6F", "#8E3B8C", "#D9578F", "#2C1450"], rnd),
        "In Rainbows": lambda: blobs("#14090F", ["#D8432F", "#F0A02B", "#2D6FA8", "#7B2C6E"], rnd),
        "Mezzanine": lambda: arcs("#D8D5CE", ["#1B1B1D", "#CFCBC2", "#2A2A2D", "#B9B4AA", "#0F0F10"], rnd),
        "Discovery": lambda: blobs("#0A0B1E", ["#D13FA0", "#4650E0", "#F2B544", "#2FB6C8"], rnd, .05),
        "Random Access Memories": lambda: arcs("#0D0D10", ["#17171C", "#C99A3C", "#101014", "#E3C27A", "#0A0A0C"], rnd),
        "Dummy": lambda: sun(["#0B2230", "#12465A", "#1D7285"], "#9ED7D4", rnd, .45, .2, ["#0E3644", "#071C26"]),
        "Con Todo El Mundo": lambda: blocks(["#E2683C", "#F3C065", "#2F7F79", "#F6E9D2", "#7E2F3E"], rnd, 4),
        "Music Has the Right to Children": lambda: waves(["#79B7B0", "#A9D3C5", "#4D8F96", "#D9E6CC"], rnd),
        "The Dark Side of the Moon": lambda: lines("#0A0A0B", "#E8E8EA", rnd),
        "Sound of Silver": lambda: blocks(["#DADDE0", "#9AA3AB", "#F4F5F5", "#50585F"], rnd, 3),
        "Homogenic": lambda: arcs("#C9CDD6", ["#A03046", "#E3B7B0", "#6C1F35", "#EFD9CF", "#B9566A"], rnd),
        "Rumours": lambda: sun(["#E9DFC9", "#E2D0AE", "#CBB083"], "#8C3F2B", rnd, .5, .2),
        "Untrue": lambda: lines("#101E2A", "#7FA6BD", rnd),
    }.get(album)
    return finish(f(), rnd) if f else None
