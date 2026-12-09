"""Simulated NOWT HUD layout: where each panel lands on a given screen, before and after the
HUD canvas rework (PR #1). Panel boxes use the designed sizes and the anchors in the code;
contents are not drawn. This is arithmetic, not a game screenshot."""
import math, sys

REF_W, REF_H = 1920.0, 1080.0

# name, design rect on the 1920x1080 board (x, y, w, h, y down), old anchor, new anchor
FD_W, FD_H = 2 * 156 + 8, 48 + 8 + 32
PANELS = [
    ("Flight data", (32, 32, FD_W, FD_H), (0, 1), (0, 1)),
    ("Funds", (1387, 20, 190, 136), (0, 1), (0.5, 1)),
    ("Missile radar", (1920 - 73 - 220, 16, 220, 260), (1, 0), (1, 1)),
    ("Capacitor", (1616.5, 285, 240, 46.5), (0, 1), (1, 1)),
    ("Kill feed", (1087, 496, 420, 110), (0, 1), (0.5, 0.5)),
    ("Gear", (216, 894, 128, 62), (0, 1), (0, 0)),
    ("Nozzle", (381, 894, 128, 62), (0, 1), (0, 0)),
    ("Weapons", (32, 970, 520, 78), (0, 0), (0, 0)),
    ("Minimap", (1920 - 32 - 300, 1080 - 32 - 340, 300, 340), (1, 0), (1, 0)),
]

def old_canvas(w, h):
    # CanvasScaler ScaleWithScreenSize, MatchWidthOrHeight 0.5 (log-space blend), as in NOWT 0.25
    s = 2 ** ((math.log2(w / REF_W) + math.log2(h / REF_H)) / 2)
    return s, w / s, h / s, 0.0, w / s

def new_canvas(w, h, hud_scale=1.0, max_aspect=0.0):
    # HudLayoutMath.ScaleFactor / AreaWidth
    s = min(w / REF_W, h / REF_H) * hud_scale
    cw, ch = w / s, h / s
    aw = cw if max_aspect <= 0 else min(cw, ch * max(max_aspect, REF_W / REF_H))
    return s, cw, ch, (cw - aw) / 2, aw

def place(rect, anchor, ch, area_left, aw):
    x, y, w, h = rect
    ax, ay = anchor
    left = area_left + ax * aw + (x - ax * REF_W)
    top = (1 - ay) * ch + (y - (1 - ay) * REF_H)
    return left, top, w, h

def layout(w, h, new, **kw):
    s, cw, ch, al, aw = new_canvas(w, h, **kw) if new else old_canvas(w, h)
    out = []
    for name, rect, a_old, a_new in PANELS:
        l, t, pw, ph = place(rect, a_new if new else a_old, ch, al, aw)
        out.append((name, l * s, t * s, pw * s, ph * s))
    return out, (al * s, aw * s)

def overlaps(boxes):
    hits = set()
    for i in range(len(boxes)):
        for j in range(i + 1, len(boxes)):
            a, b = boxes[i], boxes[j]
            if a[1] < b[1] + b[3] and b[1] < a[1] + a[3] and a[2] < b[2] + b[4] and b[2] < a[2] + a[4]:
                hits.add(a[0]); hits.add(b[0])
    return hits

def svg(w, h, boxes, area, title, disp_h=230):
    k = disp_h / h
    W, H = w * k, disp_h
    over = overlaps(boxes)
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{W:.0f}" height="{H + 26:.0f}" viewBox="0 -26 {W:.1f} {H + 26:.1f}">',
             f'<text x="0" y="-9" font-size="13" font-family="sans-serif" fill="#ddd">{title}</text>',
             f'<rect x="0" y="0" width="{W:.1f}" height="{H:.1f}" fill="#2b3440" stroke="#8a96a3"/>']
    cid = f"c{abs(hash(title)) % 10**8}"
    parts.append(f'<clipPath id="{cid}"><rect x="0" y="0" width="{W:.1f}" height="{H:.1f}"/></clipPath><g clip-path="url(#{cid})">')
    al, aw = area
    if aw < w - 1:
        parts.append(f'<rect x="{al*k:.1f}" y="0" width="{aw*k:.1f}" height="{H:.1f}" fill="none" stroke="#6fa8dc" stroke-dasharray="4 3"/>')
    parts.append(f'<circle cx="{W/2:.1f}" cy="{H/2:.1f}" r="4" fill="none" stroke="#fff"/>')
    for name, x, y, bw, bh in boxes:
        off = x < -0.5 or y < -0.5 or x + bw > w + 0.5 or y + bh > h + 0.5
        col = "#e06666" if off or name in over else "#f6b26b"
        parts.append(f'<rect x="{x*k:.1f}" y="{y*k:.1f}" width="{bw*k:.1f}" height="{bh*k:.1f}" fill="{col}" fill-opacity="0.35" stroke="{col}"/>')
        parts.append(f'<text x="{x*k+3:.1f}" y="{y*k+11:.1f}" font-size="9.5" font-family="sans-serif" fill="#fff">{name}</text>')
    parts.append("</g></svg>")
    return "".join(parts), [b[0] for b in boxes if b[1] < -0.5 or b[2] < -0.5 or b[1] + b[3] > w + 0.5 or b[2] + b[4] > h + 0.5], sorted(over)
