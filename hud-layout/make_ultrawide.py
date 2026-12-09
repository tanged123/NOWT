import sys; sys.path.insert(0, sys.argv[1])
from layout_sim import layout, svg
screens = [("16:9 (1920x1080)", 1920, 1080), ("16:10 (1920x1200)", 1920, 1200),
           ("21:9 (3440x1440)", 3440, 1440), ("32:9 (5120x1440)", 5120, 1440)]
rows, report = [], []
for label, w, h in screens:
    cells = []
    for new in (False, True):
        boxes, area = layout(w, h, new)
        s, off, over = svg(w, h, boxes, area, f"{'After' if new else 'Before'}: {label}")
        note = f"Off screen: {', '.join(off)}" if off else "All panels on screen"
        cells.append(f'<div>{s}<div style="font-size:12px;color:{'#e06666' if off else '#93c47d'}">{note}</div></div>')
        report.append(f"{label:20} {'after ' if new else 'before'}  off-screen: {', '.join(off) or '-'}   overlapping: {', '.join(over) or '-'}")
    rows.append(f'<div class="row">{cells[0]}{cells[1]}</div>')
boxes, area = layout(5120, 1440, True, max_aspect=2.3889)
s, off, over = svg(5120, 1440, boxes, area, "After, Limit HUD Width on (21.5:9): 32:9 (5120x1440)")
rows.append(f'<div class="row"><div>{s}<div style="font-size:12px;color:#93c47d">All panels inside the limited area</div></div></div>')
html = f"""<html><body style="background:#161b22;color:#ddd;font-family:sans-serif;margin:16px;width:max-content">
<h3 style="margin:0 0 4px">NOWT HUD panel placement, before and after the HUD canvas rework</h3>
<div style="font-size:12px;color:#aaa;margin-bottom:10px">Simulated from the anchors and CanvasScaler maths in the code, not a game screenshot. Boxes are panels at their designed size; red = off screen or overlapping another panel; circle = screen centre; dashed = limited HUD area.</div>
<style>.row{{display:flex;gap:24px;margin:34px 0 14px}}</style>{''.join(rows)}</body></html>"""
open(sys.argv[2], "w").write(html)
print("\n".join(report))
