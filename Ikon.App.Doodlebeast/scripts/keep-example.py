"""Makes a creature from the app into one of those that walk about in a meadow nobody has drawn in yet: it replaces the example of the same name, or adds one.

    python3 scripts/keep-example.py <creature id> <name> [options of "ikon file download"]

The creature's id is the part after ?beast= in the address of its page. Run this script in the app's folder, with the IKON tool installed and signed in.
The examples enter the meadow in the order of their names, so begin a name with a number: 1-owl.
"""

import json
import os
import subprocess
import sys

IKON = os.environ.get("IKON", "ikon")


def fetch(path: str, to: str, *options: str) -> None:
    subprocess.run([IKON, "file", "download", path, "--output", to, "--overwrite", *options], check=True, stdout=subprocess.DEVNULL)


def main() -> None:
    if len(sys.argv) < 3:
        sys.exit(__doc__)

    beast_id, name, *options = sys.argv[1:]
    private = f"private/examples/{name}.json"
    os.makedirs("public/examples", exist_ok=True)
    os.makedirs("private/examples", exist_ok=True)
    fetch(f"beasts/{beast_id}.json", private, *options)
    fetch(f"beasts/{beast_id}/cut.png", f"public/examples/{name}.png", "--public", *options)

    with open(private, encoding="utf-8") as file:
        beast = json.load(file)

    # An example belongs to nobody, and its id is its name, which no drawn creature can have
    beast.update({"Id": name, "Owner": "", "Picture": f"examples/{name}.png", "Url": "", "PartsUrl": ""})

    if beast["Parts"]:
        fetch(f"beasts/{beast_id}/parts.png", f"public/examples/{name}-parts.png", "--public", *options)
        beast["Parts"] = f"examples/{name}-parts.png"

    beast["Rig"]["Refused"] = []

    with open(private, "w", encoding="utf-8") as file:
        json.dump(beast, file, ensure_ascii=False, indent=1)
        file.write("\n")

    print(f"Kept {beast['Nature']['Name']} as {private}")


if __name__ == "__main__":
    main()
