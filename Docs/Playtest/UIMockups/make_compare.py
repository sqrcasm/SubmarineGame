"""Pass C fidelity check (C6): one comparison page per screen, BEFORE (the old UI) | MOCKUP (HTML) | UNITY (after),
at 1280x720, 1920x1080, 2560x1440 and 21:9 2560x1080. Writes compare/<screen>.html; render_compare.sh turns them into
Docs/Playtest/Screenshots/ui_compare/<screen>.jpg. Run with any Python 3 (Blender's bundled one works).
"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "compare")
SIZES = ["1280x720", "1920x1080", "2560x1440", "2560x1080"]

# screen key: (title, before capture prefix or None, mockup page or None, after capture prefix, note)
SCREENS = [
    ("s1_onfoot", "S1 On foot: reticle and tag", "ui_hud_prompt", "s1_onfoot", "ui_hud_prompt",
     "The money, hands and keycap prompt are gone: one dot and a label-tape tag beside the pump."),
    ("s2_terminal", "S2 Terminal: camera on the CRT", "ui_terminal_fuel", "s2_terminal", "ui_terminal_fuel",
     "The glass box becomes the pump's own CRT: the camera eases onto it, VT323 text mode, keys 1-4."),
    ("s3_receipt", "S3 Terminal: receipt printed", None, "s3_receipt", "ui_terminal_fuel_receipt",
     "A sale answers on the CRT status line and feeds a thermal slip from the printer beside it."),
    ("s4_helm", "S4 Helm: the dashboard is the HUD", "ui_helm", "s4_helm", "ui_helm",
     "No screen panel at the helm: the dash CRT carries the launch check and the controls, the lamps the state."),
    ("s5_pause", "S5 Pause: stamped plate", "ui_pause", "s5_pause", "ui_pause",
     "Real pause in solo play; one iron plate, Barlow Condensed, no teal outline buttons."),
    ("s6_settings", "S6 Settings: comfort", None, "s6_settings", "ui_settings",
     "Five tabs (comfort, controls, audio, display, assist) on the same plate, keyboard and pad driven."),
    ("s7_assist", "S7 Assist HUD on", "ui_helm", "s7_assist", "ui_assist_helm",
     "Accessibility mirror, off by default: one strip with hull, fuel, depth and the current alarm."),
    ("terminal_workshop", "Workshop terminal", "ui_terminal_workshop", None, "ui_terminal_workshop",
     "Same text-mode machine for every service point (no separate mockup; it follows S2)."),
]

CSS = """
body { margin: 0; background: #0B0F10; color: #D9D2C1; font-family: 'Barlow Condensed', sans-serif; }
@font-face { font-family: 'Barlow Condensed'; src: url('../../../../Assets/UI/Fonts/BarlowCondensed-SemiBold.ttf'); }
h1 { font-size: 34px; margin: 18px 24px 2px; letter-spacing: 0.04em; }
p.note { font-size: 20px; margin: 0 24px 14px; color: #8A8272; }
.row { display: flex; align-items: flex-start; gap: 12px; margin: 0 24px 16px; }
.size { width: 92px; font-size: 22px; padding-top: 6px; color: #E0A030; }
figure { margin: 0; width: 540px; }
figure img { width: 540px; display: block; border: 1px solid #1A1614; }
figure .none { width: 540px; height: 304px; display: flex; align-items: center; justify-content: center; background: #1A1614; color: #8A8272; font-size: 20px; }
figure .none.wide { height: 231px; }
figcaption { font-size: 18px; color: #8A8272; margin-top: 3px; letter-spacing: 0.06em; }
"""


def figure(src, caption, wide):
    if src is None:
        return f'<figure><div class="none{" wide" if wide else ""}">NOT IN THIS COLUMN</div><figcaption>{caption}</figcaption></figure>'
    return f'<figure><img src="{src}" alt=""><figcaption>{caption}</figcaption></figure>'


def main():
    os.makedirs(OUT, exist_ok=True)
    for key, title, before, mockup, after, note in SCREENS:
        rows = []
        for size in SIZES:
            wide = size == "2560x1080"
            b = f"../../Screenshots/before/{before}_{size}.jpg" if before else None
            m = f"../renders/{mockup}_{size}.jpg" if mockup else None
            a = f"../../Screenshots/after/{after}_{size}.jpg"
            rows.append(f'<div class="row"><div class="size">{size.replace("x", "×")}</div>'
                        + figure(b, "BEFORE (PHASE A)", wide) + figure(m, "MOCKUP (HTML)", wide) + figure(a, "UNITY (PASS C)", wide)
                        + "</div>")
        html = (f'<!doctype html><html><head><meta charset="utf-8"><title>{title}</title><style>{CSS}</style></head><body>'
                f"<h1>{title}</h1><p class=\"note\">{note}</p>" + "".join(rows) + "</body></html>")
        with open(os.path.join(OUT, key + ".html"), "w", encoding="utf-8") as f:
            f.write(html)
    print("pages", len(SCREENS))


main()
