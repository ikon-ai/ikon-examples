"""Makes a finished errand into the one that a new visitor sees being run.

    python3 scripts/keep-sample.py <room>

The room is the part after ?room= in the errand's address. Run it in the app's folder. It needs the IKON tool, signed in.
Options after the room go to the tool as they are. Read the file before you publish it: it is shown to everybody.
"""

import hashlib
import json
import os
import subprocess
import sys

FILE = "app/Ikon.App.Errand/sample.json"


def main() -> None:
    if len(sys.argv) < 2:
        sys.exit(__doc__)

    room, *options = sys.argv[1:]
    folder = hashlib.sha256(room.encode()).hexdigest()[:24]
    subprocess.run(["ikon", "file", "download", f"errands/{folder}/errand.json", "--output", FILE, "--overwrite", *options], check=True, stdout=subprocess.DEVNULL)

    with open(FILE, encoding="utf-8") as file:
        errand = json.load(file)

    # Nothing about who sent it, and nothing that only a running errand needs
    errand.update(Owner="", ShareId="", Jobs=[], Earlier=None)

    with open(FILE, "w", encoding="utf-8") as file:
        json.dump(errand, file, ensure_ascii=False, indent=1)
        file.write("\n")

    print(f"{FILE}: {errand['Wish']}")


if __name__ == "__main__":
    main()
