#!/usr/bin/env python3
"""Makes private/voices: one small sound file for every ready line in Rules/Lines.cs, in the voice that Rules/Cast.cs gives the person.

A line keeps its file until its words, its voice or how the voice sounds change. Needs the IKON tool, signed in, and ffmpeg.
Run it from the app's folder: python3 scripts/voices.py [path to the ikon tool] [more flags for it]
"""
import concurrent.futures, hashlib, json, pathlib, re, subprocess, sys, tempfile

app = pathlib.Path(__file__).resolve().parent.parent
rules = next(app.glob("app/*/Rules"))
tool = sys.argv[1] if len(sys.argv) > 1 else "ikon"
out = app / "private" / "voices"
made = json.loads((out / "made.json").read_text()) if (out / "made.json").exists() else {}

lines = (rules / "Lines.cs").read_text()
cast = (rules / "Cast.cs").read_text()
people = {name.lower(): (voice, how) for name, voice, how in re.findall(r'new\(\w+, "(\w+)", \d+,.*?"(\w+)", "([^"]+)", \d+,\s*new\("#', cast, re.S)}
words = {f"{who.lower()}.{topic}": text for who, topic, text in re.findall(r'new\(Cast\.(\w+), "(\w+)", Need\.\w+, "([^"]+)"', lines)}
words |= dict(re.findall(r'\["(\w+\.\w+)"\] = "([^"]+)"', lines))


def make(key):
    voice, how = people[key.split(".")[0]]
    mark = hashlib.sha256(f"{voice}|{how}|{words[key]}".encode()).hexdigest()[:16]
    target = out / f"{key}.ogg"

    if made.get(key) == mark and target.exists():
        return key, mark

    with tempfile.TemporaryDirectory() as folder:
        subprocess.run([tool, "ai", "speech", "generate", words[key], "--model", "Gemini38FlashLiteTts", "--voice", voice, "--instructions", how, "--dest-dir", folder, "--name", "line", *sys.argv[2:]], check=True, cwd=app, capture_output=True)
        source = next(pathlib.Path(folder).glob("line*"))
        # Every voice equally loud, without the silence before the first word
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", source, "-af", "silenceremove=start_periods=1:start_threshold=-45dB,loudnorm=I=-18:TP=-2", "-ac", "1", "-ar", "48000", "-c:a", "libopus", "-b:a", "32k", target], check=True)

    print(key)
    return key, mark


with concurrent.futures.ThreadPoolExecutor(4) as pool:
    made = dict(pool.map(make, words))

for old in out.glob("*.ogg"):
    if old.stem not in made:
        old.unlink()

(out / "made.json").write_text(json.dumps(made, indent=2, sort_keys=True) + "\n")
print(f"{len(made)} lines")
