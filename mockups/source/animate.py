"""Makes ../08-slide.gif. Needs Pillow, and CHROME set to a Chrome, Edge or Chromium program."""
import os, pathlib, subprocess, tempfile
from PIL import Image
here = pathlib.Path(__file__).resolve().parent
steps, frames = 8, []
with tempfile.TemporaryDirectory() as folder:
    for i in range(steps + 1):
        out = f"{folder}/{i}.png"
        subprocess.run([os.environ["CHROME"], "--headless", "--disable-gpu", "--hide-scrollbars", "--window-size=1280,800",
                        f"--screenshot={out}", f"{(here / 'mockup.html').as_uri()}?shot=power&at={i / steps}"], check=True, capture_output=True)
        frames.append(Image.open(out).convert("RGB"))
palette = Image.new("RGB", (1280, 1600))
palette.paste(frames[0], (0, 0)); palette.paste(frames[-1], (0, 800))
palette = palette.quantize(256)
order = list(range(steps + 1)) + list(range(steps - 1, 0, -1))
times = [1200] + [40] * (steps - 1) + [2600] + [40] * (steps - 1)
shots = [frames[i].quantize(palette=palette) for i in order]
shots[0].save(here.parent / "08-slide.gif", save_all=True, append_images=shots[1:], duration=times, loop=0)
frames[3].save(os.environ["CHECK"]) if "CHECK" in os.environ else None
