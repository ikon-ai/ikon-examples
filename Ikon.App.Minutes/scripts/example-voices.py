"""Makes the voices of the example call in public/example and writes their lengths into private/example/call.json.

Run it in the app's folder after a line of the example has changed: python3 scripts/example-voices.py [line numbers].
It needs ffmpeg and a signed-in IKON tool, and costs a few hundredths of a credit.
"""

import json
import pathlib
import re
import subprocess
import sys
import tempfile

TOOL = "ikon"
MODEL = "ElevenFlash25"
VOICES = {"Maja": "Charlotte", "Theo": "Liam", "Ravi": "George", "": "Matilda"}

app = pathlib.Path(__file__).resolve().parent.parent
script = app / "private/example/call.json"
text = script.read_text()
call = json.loads(text)
wanted = {int(number) for number in sys.argv[1:]} or set(range(1, len(call["steps"]) + 1))

with tempfile.TemporaryDirectory() as folder:
    for number, step in enumerate(call["steps"], 1):
        if number not in wanted:
            continue

        name = f"{number:02}"
        subprocess.run([TOOL, "ai", "speech", "generate", step["say"], "--voice", VOICES[step.get("who", "")], "--model", MODEL, "--language", "en", "--dest-dir", folder, "--name", name], check=True, capture_output=True, cwd=app)
        sound = next(pathlib.Path(folder).glob(f"{name}*.wav"))
        file = app / f"public/example/{name}.mp3"
        # Without the silence at both ends, so that the people answer each other as quickly as people do
        trim = "silenceremove=start_periods=1:start_threshold=-45dB,areverse,silenceremove=start_periods=1:start_threshold=-45dB,areverse,loudnorm=I=-18:TP=-2"
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", str(sound), "-af", trim, "-ac", "1", "-b:a", "64k", str(file)], check=True)
        length = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(file)], check=True, capture_output=True, text=True).stdout
        step["seconds"] = round(float(length), 2)

lengths = iter(call["steps"])
script.write_text(re.sub(r'(?<="seconds": )[\d.]+', lambda _: str(next(lengths)["seconds"]), text))
