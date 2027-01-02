"""Makes a campaign from the app into one of the examples that a new visitor sees.

    python3 scripts/keep-example.py <room> <name>

The room is the part after ?room= in the campaign's address. Run this script in the app's folder, with the IKON tool installed and signed in.
The examples are shown in the order of their names, so begin a name with a number: 1-jelly.
"""

import json
import os
import subprocess
import sys


def fetch(path: str, to: str, *options: str) -> None:
    subprocess.run(["ikon", "file", "download", path, "--output", to, "--overwrite", *options], check=True, stdout=subprocess.DEVNULL)


def main() -> None:
    if len(sys.argv) < 3:
        sys.exit(__doc__)

    room, name, *options = sys.argv[1:]
    private = f"private/examples/{name}.json"
    public = f"public/examples/{name}"
    os.makedirs(public, exist_ok=True)
    os.makedirs("private/examples", exist_ok=True)
    fetch(f"projects/{room}.json", private, *options)

    with open(private, encoding="utf-8") as file:
        project = json.load(file)

    steps = project["History"]
    campaign = steps["Steps"][steps["At"]]["Campaign"]

    def keep(picture: dict | None) -> None:
        if picture:
            file = os.path.basename(picture["Path"])
            fetch(picture["Path"], f"{public}/{file}", "--public", *options)
            picture["Path"] = f"examples/{name}/{file}"
            picture["Url"] = f"/examples/{name}/{file}"

    keep(campaign["Product"]["Photo"])
    keep(campaign["Product"]["Cutout"])
    scenes = [project["Scenes"][id] for id in campaign["Scenes"].values()]

    for scene in scenes:
        scene["Large"] = None
        keep(scene["Small"])

    with open(private, "w", encoding="utf-8") as file:
        json.dump({"Id": name, "Campaign": campaign, "Scenes": scenes}, file, ensure_ascii=False, indent=2)


main()
