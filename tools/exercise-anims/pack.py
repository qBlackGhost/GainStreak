"""Pack exercise GIFs into the app's pose sheets (needs ffmpeg and cwebp, no Python packages).

  pack.py DIR [DIR ...]    every <slug>-dark.gif / <slug>-light.gif in the folders, where <slug> is the name of a
                           built-in exercise, becomes src/GymApp.App/Assets/ExerciseAnimations/<id>-<theme>.webp

A sheet holds the GIF's first 16 frames (the poses; the way back reuses them) as a 4 x 4 grid of 480 px squares.
After adding an exercise, add its id to GymApp.Core/ExerciseAnimations.cs.
"""
import pathlib, re, subprocess, sys, tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "src/GymApp.App/Assets/ExerciseAnimations"
seed = (ROOT / "src/GymApp.Data/AppDbContext.cs").read_text()
ids = {n.lower().replace(" ", "-").replace("'", ""): int(i) for i, n in re.findall(r'E\((\d+), "([^"]+)", MuscleGroup', seed)}

OUT.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory() as tmp:
    png = pathlib.Path(tmp) / "sheet.png"
    for folder in sys.argv[1:]:
        for gif in sorted(pathlib.Path(folder).glob("*.gif")):
            slug, theme = gif.stem.rsplit("-", 1)
            if slug not in ids:
                sys.exit(f"{gif.name}: no built-in exercise is called that")
            subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", str(gif.resolve()),
                            "-vf", r"select=lt(n\,16),scale=480:480:flags=lanczos,tile=4x4", "-frames:v", "1", str(png)],
                           check=True)
            subprocess.run(["cwebp", "-quiet", "-q", "80", str(png), "-o", str(OUT / f"{ids[slug]}-{theme}.webp")], check=True)
            print(gif.name, "->", ids[slug], theme)
