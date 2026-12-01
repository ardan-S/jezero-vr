"""Record the README GIF, the showcase video and the stills from the Windows build.

    python scripts/media/make_media.py --exe <JezeroVR.exe> --work <scratch dir> [--only hero,views,video]

Each shot is a list of camera keyframes. The app's capture mode
(-jezero-capture, see unity/Assets/Jezero/Runtime/CaptureDirector.cs) renders
it frame by frame at a fixed rate, waiting for terrain detail to load. This script
then builds:

    docs/media/hero.webp         README hero animation (animated WebP)
    docs/media/views.png         the four views side by side
    docs/media/social.png        1280 x 640 GitHub social preview
    <work>/jezero-vr.mp4         1080p showcase video (not committed; copy to builds/media/ and run scripts/web/Publish-WebViewer.ps1)

ffmpeg comes from $FFMPEG, the imageio-ffmpeg package, or PATH. Fonts are Segoe UI
(Windows). The media show derived CC BY-NC-SA 4.0 imagery: keep the credit.
"""
import argparse
import json
import os
import shutil
import subprocess
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2]
MEDIA = ROOT / "docs" / "media"

# Site positions (metres east, north of the site centre), from ExplorerSession.cs.
LANDING = (61.9, -1203.3)
DELTA = (-2600.0, 1500.0)
FAN = (-3636.6, 2964.4)
HOGWALLOW = (-2459.9, -373.7)


def key(t, yaw, pitch, distance, focus=(0, 0), mode=0, labels=False, model_yaw=0):
    """yaw/pitch in degrees (yaw 0 looks north), distance in metres from the 0.525 m model."""
    return {"t": t, "yaw": yaw, "pitch": pitch, "distance": distance, "focusEast": focus[0],
            "focusNorth": focus[1], "modelYaw": model_yaw, "mode": mode, "labels": labels}


SHOTS = {
    # 12 s loop: lean in towards the delta, step through the views, pull back out.
    "hero": {"duration": 12, "keys": [
        key(0, -28, 44, .64),
        key(3.6, 8, 34, .27, DELTA),
        key(4.6, 12, 33, .26, DELTA, mode=1),
        key(6.0, 16, 33, .26, DELTA, mode=2),
        key(7.4, 20, 33, .26, DELTA, mode=3),
        key(8.8, 24, 34, .27, DELTA, mode=0),
        key(12, -28, 44, .64),
    ]},
    # The same pose in each view.
    "views": {"duration": 4, "fps": 1, "format": "png", "keys": [
        key(0, 8, 46, .72, (600, -700), mode=0),
        key(1, 8, 46, .72, (600, -700), mode=1),
        key(2, 8, 46, .72, (600, -700), mode=2),
        key(3, 8, 46, .72, (600, -700), mode=3),
        key(4, 8, 46, .72, (600, -700), mode=3),
    ]},
    # About 70 s, in sections matched by CAPTIONS below.
    "video": {"duration": 70, "keys": [
        key(0, -40, 52, .72),
        key(10, 30, 40, .60),                                   # establishing orbit
        key(20, 62, 28, .17, DELTA),                            # lean in to the delta
        # Labels are sized for reading in a headset, so name shots stand further back.
        key(22, 66, 36, .46, (-2800, 900), labels=True),
        key(30, 108, 36, .48, (-2000, 600), labels=True),       # across the fan, names on
        key(31, 100, 38, .45, (-1500, 300)),                    # pull back for the views
        key(34.5, 92, 38, .45, (-1500, 300), mode=1),
        key(38, 84, 38, .45, (-1500, 300), mode=2),
        key(41.5, 76, 38, .45, (-1500, 300), mode=3),
        key(45, 68, 38, .45, (-1500, 300), mode=0),
        # Perseverance, seen from the south so the delta's pins stay in the distance.
        key(46, 40, 36, .42, LANDING, labels=True),
        key(56, 0, 32, .30, LANDING, labels=True),
        key(57, -4, 30, .24, LANDING),
        key(66, 40, 50, .95, model_yaw=120),                    # spin the model, pull out
        key(70, 50, 52, 1.0, model_yaw=135),
    ]},
}

CAPTIONS = [  # (start, end, text) in seconds of the captured video
    (0.6, 9.4, "Jezero Crater, Mars: 11 km of real HiRISE terrain on a virtual table"),
    (10.6, 19.4, "Lean in and the detail sharpens: the ancient river delta"),
    (20.6, 29.6, "Hold a trigger to show place names"),
    (31.0, 44.6, "Four views of one surface: colour, monochrome, elevation and slope"),
    (46.4, 55.6, "Perseverance's landing site and its drive up to sol 997"),
    (57.0, 69.0, "Spin it, resize it, walk around it"),
]
VIEW_NAMES = ["Colour", "Monochrome", "Elevation", "Slope"]
VIEW_NOTES = ["HiRISE + HRSC colour", "HiRISE orthomosaic", "−2652 to −2346 m", "0–45°"]
ACCENT = (224, 134, 79)
CREDIT = "HiRISE: NASA/JPL/UArizona/USGS · Colour: ESA/NASA/DLR/JPL/USGS/FUB/S.Walter, CC BY-NC-SA 4.0"


def font(size, weight="regular"):
    names = {"regular": "segoeui.ttf", "semibold": "seguisb.ttf", "bold": "segoeuib.ttf"}
    try:
        return ImageFont.truetype(str(Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts" / names[weight]), size)
    except OSError:
        return ImageFont.load_default(size)


def ffmpeg():
    if os.environ.get("FFMPEG"):
        return os.environ["FFMPEG"]
    try:
        import imageio_ffmpeg
        return imageio_ffmpeg.get_ffmpeg_exe()
    except ImportError:
        found = shutil.which("ffmpeg")
        if not found:
            raise SystemExit("ffmpeg not found: set FFMPEG or pip install imageio-ffmpeg")
        return found


def capture(exe, work, name):
    shot = {"width": 1920, "height": 1080, "fps": 30, "supersample": 2, "quality": 93, "format": "jpg"}
    shot.update(SHOTS[name])
    frames = work / name
    if frames.exists():
        shutil.rmtree(frames)
    script = work / f"{name}.json"
    script.write_text(json.dumps(shot, indent=1), encoding="utf-8")
    print(f"Capturing {name} ({shot['duration']} s)…")
    subprocess.run([str(exe), "-jezero-capture", str(script), str(frames), "-screen-fullscreen", "0",
                    "-screen-width", "1280", "-screen-height", "720", "-logFile", str(work / f"{name}.log")],
                   check=True)
    count = len(list(frames.glob("frame_*")))
    expected = max(1, round(shot["duration"] * shot["fps"]))
    if count != expected:
        raise SystemExit(f"{name}: {count} frames, expected {expected}; see {work / (name + '.log')}")
    return frames


def chip(draw, xy, text, size=30, pad=(16, 8)):
    f = font(size, "semibold")
    box = draw.textbbox((0, 0), text, font=f)
    w, h = box[2] - box[0] + 2 * pad[0], box[3] - box[1] + 2 * pad[1]
    x, y = xy
    draw.rounded_rectangle((x, y, x + w, y + h), radius=h // 2, fill=(20, 16, 15, 200))
    draw.text((x + pad[0] - box[0], y + pad[1] - box[1]), text, font=f, fill=(245, 238, 232))
    return w, h


def make_hero(frames, out):
    # Animated WebP: a moving camera defeats GIF's 256-colour frame diffs, and WebP is
    # about half the size at better quality. GitHub and browsers animate it.
    MEDIA.mkdir(parents=True, exist_ok=True)
    subprocess.run([ffmpeg(), "-y", "-loglevel", "error", "-framerate", "30", "-i", str(frames / "frame_%05d.jpg"),
                    "-vf", "fps=20,scale=960:-1:flags=lanczos", "-c:v", "libwebp_anim", "-quality", "70",
                    "-compression_level", "6", "-loop", "0", str(out)], check=True)
    print(f"{out}: {out.stat().st_size / 1e6:.1f} MB")


def make_views(frames):
    tiles = [Image.open(frames / f"frame_{i:05d}.png").convert("RGB").resize((960, 540), Image.Resampling.LANCZOS) for i in range(4)]
    sheet = Image.new("RGB", (1920 + 12, 1080 + 12), (15, 13, 14))
    for i, tile in enumerate(tiles):
        x, y = (i % 2) * 972, (i // 2) * 552
        layer = Image.new("RGBA", tile.size)
        draw = ImageDraw.Draw(layer)
        w, h = chip(draw, (20, 20), f"{i + 1}  {VIEW_NAMES[i]}")
        note = font(22)
        draw.text((24, 28 + h), VIEW_NOTES[i], font=note, fill=(245, 238, 232), stroke_width=3, stroke_fill=(0, 0, 0))
        sheet.paste(Image.alpha_composite(tile.convert("RGBA"), layer).convert("RGB"), (x, y))
    sheet.save(MEDIA / "views.png", optimize=True)
    print(f"{MEDIA / 'views.png'}: {(MEDIA / 'views.png').stat().st_size / 1e6:.1f} MB")
    return tiles[0]


def make_social(frames):
    # 2:1, with the title on a dark band at the left.
    # The model sits mid-frame in the capture; move it to the right of the card.
    frame = Image.open(frames / "frame_00000.png").convert("RGB").resize((1400, 788), Image.Resampling.LANCZOS)
    base = Image.new("RGB", (1280, 640), frame.getpixel((4, 4)))
    base.paste(frame, (300, -60))
    shade = Image.linear_gradient("L").rotate(90).resize(base.size)  # dark on the left
    shade = shade.point(lambda v: int(235 * (1 - v / 255) ** 1.6))
    dark = Image.new("RGB", base.size, (12, 10, 11))
    image = Image.composite(dark, base, shade)
    draw = ImageDraw.Draw(image)
    draw.text((64, 170), "Jezero VR", font=font(96, "bold"), fill=(248, 242, 236))
    draw.text((68, 290), "Jezero Crater, Mars, as a tabletop\nyou can lean into", font=font(38), fill=(232, 220, 210), spacing=8)
    draw.text((68, 400), "Real HiRISE terrain · Quest 3 · Web viewer", font=font(28, "semibold"), fill=ACCENT)
    draw.text((68, 590), "ESA/NASA/DLR/JPL/USGS/FUB/S.Walter · CC BY-NC-SA 4.0", font=font(18), fill=(170, 160, 152))
    image.save(MEDIA / "social.png", optimize=True)
    print(f"{MEDIA / 'social.png'} written")


def card(lines, size=(1920, 1080)):
    image = Image.new("RGB", size, (15, 13, 14))
    glow = Image.new("RGB", size, (0, 0, 0))
    ImageDraw.Draw(glow).ellipse((560, 140, 1360, 940), fill=(70, 34, 20))
    image = Image.blend(image, glow.filter(ImageFilter.GaussianBlur(160)), .55)
    draw = ImageDraw.Draw(image)
    y = 540 - sum(f.size + gap for _, f, _, gap in lines) // 2
    for text, f, colour, gap in lines:
        box = draw.textbbox((0, 0), text, font=f)
        draw.text(((size[0] - (box[2] - box[0])) // 2 - box[0], y), text, font=f, fill=colour)
        y += f.size + gap
    return image


def make_video(frames, work):
    out = work / "video_frames"
    if out.exists():
        shutil.rmtree(out)
    out.mkdir()
    fps, index = 30, 0

    def emit(image):
        nonlocal index
        image.save(out / f"v_{index:05d}.jpg", quality=94)
        index += 1

    title = card([("Jezero VR", font(140, "bold"), (248, 242, 236), 30),
                  ("Jezero Crater, Mars, as a tabletop you can lean into", font(46), (232, 220, 210), 40),
                  ("Developed for Imperial College London's RSM175 public event", font(32, "semibold"), ACCENT, 0)])
    end = card([("Jezero VR", font(110, "bold"), (248, 242, 236), 30),
                ("Windows PC VR · Quest 3 · Web viewer", font(42, "semibold"), ACCENT, 30),
                ("github.com/ardan-S/jezero-vr", font(46), (232, 220, 210), 70),
                ("Recorded in the app's desktop mode. Heights exaggerated ×3.", font(26), (170, 160, 152), 12),
                (CREDIT, font(24), (170, 160, 152), 0)])
    captured = sorted(frames.glob("frame_*.jpg"))
    first = Image.open(captured[0]).convert("RGB")
    for i in range(int(3.5 * fps)):
        emit(title)
    for i in range(fps):  # cross-fade into the footage
        emit(Image.blend(title, first, i / fps))
    f = font(40, "semibold")
    for n, path in enumerate(captured):
        t = n / fps
        image = Image.open(path).convert("RGB")
        for start, stop, text in CAPTIONS:
            if start <= t <= stop:
                alpha = min(1, (t - start) / .5, (stop - t) / .5)
                layer = Image.new("RGBA", image.size)
                draw = ImageDraw.Draw(layer)
                box = draw.textbbox((0, 0), text, font=f)
                w, h = box[2] - box[0], box[3] - box[1]
                x, y = (1920 - w) // 2, 1080 - 120
                draw.rounded_rectangle((x - 28, y - 18, x + w + 28, y + h + 22), radius=16, fill=(15, 12, 11, int(185 * alpha)))
                draw.text((x - box[0], y - box[1]), text, font=f, fill=(248, 242, 236, int(255 * alpha)))
                image = Image.alpha_composite(image.convert("RGBA"), layer).convert("RGB")
        emit(image)
    last = Image.open(captured[-1]).convert("RGB")
    for i in range(fps):
        emit(Image.blend(last, end, i / fps))
    for i in range(5 * fps):
        emit(end)
    video = work / "jezero-vr.mp4"
    subprocess.run([ffmpeg(), "-y", "-loglevel", "error", "-framerate", str(fps), "-i", str(out / "v_%05d.jpg"),
                    "-c:v", "libx264", "-preset", "slow", "-crf", "22", "-pix_fmt", "yuv420p", "-movflags", "+faststart",
                    str(video)], check=True)
    print(f"{video}: {video.stat().st_size / 1e6:.1f} MB, {index / fps:.0f} s")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--exe", type=Path, required=True, help="JezeroVR.exe from a Windows build of the real site")
    parser.add_argument("--work", type=Path, required=True, help="scratch folder for frames (several GB)")
    parser.add_argument("--only", default="hero,views,video")
    parser.add_argument("--skip-capture", action="store_true", help="reuse frames already in --work")
    args = parser.parse_args()
    args.work.mkdir(parents=True, exist_ok=True)
    wanted = args.only.split(",")
    for name in wanted:
        frames = args.work / name if args.skip_capture else capture(args.exe, args.work, name)
        if name == "hero":
            make_hero(frames, MEDIA / "hero.webp")
        elif name == "views":
            make_views(frames)
            make_social(frames)
        elif name == "video":
            make_video(frames, args.work)


if __name__ == "__main__":
    main()
