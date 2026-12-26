"""Draws FileLeap/app.ico, docs/icon-256.png and the pictures for Android (needs rsvg-convert and Pillow)."""
import io, os, subprocess
from PIL import Image
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

def svg(small=False):
    # a page that leaps, with speed trails; no background
    lines = "" if small else '<path d="M-30 14H30M-30 42H12" stroke="#fff" stroke-width="13"/>'
    trail = 22 if small else 16
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="8 14 232 232"><defs>
<linearGradient id="a" x1="0" y1="0" x2="1" y2="1"><stop stop-color="#22d3ee"/><stop offset="1" stop-color="#2563eb"/></linearGradient>
<linearGradient id="t" gradientUnits="userSpaceOnUse" x1="16" y1="0" x2="112" y2="0"><stop stop-color="#22d3ee"/><stop offset="1" stop-color="#2f8df0"/></linearGradient></defs>
<g fill="none" stroke-linecap="round"><g transform="translate(158,112) rotate(14)">
<path stroke="none" fill="url(#a)" d="M-40-78H20L60-38V60Q60 78 42 78H-42Q-60 78-60 60V-60Q-60-78-42-78Z"/>
<path stroke="none" fill="#fff" fill-opacity=".6" d="M20-78V-48Q20-38 30-38H60Z"/>{lines}</g>
<g stroke="url(#t)" stroke-width="{trail}"><path d="M28 150H72"/><path d="M18 186H92" opacity=".75"/><path d="M52 222H112" opacity=".5"/></g></g></svg>'''

def render(size):
    png = subprocess.run(["rsvg-convert", "-w", str(size), "-h", str(size)], input=svg(size <= 24).encode(), capture_output=True, check=True).stdout
    return Image.open(io.BytesIO(png)).convert("RGBA")

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
imgs = [render(s) for s in sizes]
imgs[-1].save(os.path.join(ROOT, "FileLeap", "app.ico"), format="ICO", sizes=[(s, s) for s in sizes], append_images=imgs[:-1])
imgs[-1].save(os.path.join(ROOT, "docs", "icon-256.png"))
