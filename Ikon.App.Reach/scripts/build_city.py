# /// script
# requires-python = ">=3.11"
# dependencies = ["polars>=1.0", "shapely>=2", "pyproj", "numpy"]
# ///
"""Builds Reach's city, the public transport of the Helsinki region on one weekday, from open data.

    uv run scripts/build_city.py            # from the app folder; downloads are cached in scratch/city-cache

Writes public/city, which both the page and the server read:

  network.json    the day's lines, stops, stop patterns and their shapes, and the sources
  trips.bin.gz    every trip of the day: int32 trip count, then per trip int32 pattern index and, per stop
                  of the pattern, int32 arrival and departure in seconds after midnight (over 86400 past
                  midnight, as in GTFS); little-endian

and private/people.json for the server: the residents and jobs of each 250 m square, as x, y, residents, jobs
with x and y at its centre.

x and y are ETRS-TM35FIN (EPSG:3067) metres, x east and y north.
Jobs are published by postal area only. Each area's jobs are spread over its squares by floor area that is not homes.
"""

import csv
import datetime as dt
import gzip
import io
import json
import struct
import subprocess
import zipfile
from collections import defaultdict
from pathlib import Path

import numpy as np
import polars as pl
from pyproj import Transformer
from shapely import STRtree, points
from shapely.geometry import LineString, Point, shape
from shapely.ops import substring

APP = Path(__file__).resolve().parents[1]
CACHE = APP / "scratch" / "city-cache"
OUT = APP / "public" / "city"

DAY = dt.date(2027, 1, 12)  # a Tuesday in term time, inside the feed
MUNICIPALITIES = {"091": "Helsinki", "049": "Espoo", "092": "Vantaa", "235": "Kauniainen"}

GTFS_URL = "https://infopalvelut.storage.hsldev.com/gtfs/hsl.zip"
HSY_WFS = "https://kartta.hsy.fi/geoserver/wfs"
PAAVO_WFS = "https://geo.stat.fi/geoserver/postialue/wfs"

to_tm = Transformer.from_crs("EPSG:4326", "EPSG:3067", always_xy=True)
to_wgs = Transformer.from_crs("EPSG:3067", "EPSG:4326", always_xy=True)


def fetch(url: str, name: str) -> Path:
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / name
    if not path.exists() or path.stat().st_size == 0:
        print(f"  downloading {name}")
        subprocess.run(["curl", "-sSfL", "--max-time", "900", "-o", str(path), url], check=True)
    return path


def wfs(base: str, layer: str, name: str, extra: str = "") -> dict:
    url = f"{base}?service=WFS&version=2.0.0&request=GetFeature&typeName={layer}&outputFormat=json&srsName=EPSG:3067&count=50000{extra}"
    return json.loads(fetch(url, name).read_text())


def mode_of(route_type: int) -> str:
    if route_type == 0:
        return "tram"
    if route_type == 900:
        return "lightrail"
    if route_type == 1:
        return "metro"
    if route_type in (2, 100, 109):
        return "train"
    if route_type == 4:
        return "ferry"
    return "bus"


def seconds(t: str) -> int:
    h, m, s = t.split(":")
    return int(h) * 3600 + int(m) * 60 + int(s)


# ---------- the timetable ----------

def active_services(z: zipfile.ZipFile) -> set[str]:
    day = DAY.strftime("%Y%m%d")
    weekday = DAY.strftime("%A").lower()
    active = set()
    with z.open("calendar.txt") as f:
        for r in csv.DictReader(io.TextIOWrapper(f, "utf-8-sig")):
            if r[weekday] == "1" and r["start_date"] <= day <= r["end_date"]:
                active.add(r["service_id"])
    with z.open("calendar_dates.txt") as f:
        for r in csv.DictReader(io.TextIOWrapper(f, "utf-8-sig")):
            if r["date"] == day:
                (active.add if r["exception_type"] == "1" else active.discard)(r["service_id"])
    return active


def build_network() -> tuple[dict, list]:
    gtfs = fetch(GTFS_URL, "hsl.zip")
    z = zipfile.ZipFile(gtfs)
    with z.open("feed_info.txt") as f:
        feed = next(csv.DictReader(io.TextIOWrapper(f, "utf-8-sig")))

    services = active_services(z)
    trips = pl.read_csv(z.read("trips.txt"), infer_schema_length=0).filter(pl.col("service_id").is_in(list(services)))
    routes = pl.read_csv(z.read("routes.txt"), infer_schema_length=0)
    print(f"  {trips.height} trips on {DAY}")

    gtfs_dir = CACHE / "gtfs"
    if not (gtfs_dir / "stop_times.txt").exists():
        z.extractall(gtfs_dir)
    stop_times = (
        pl.scan_csv(gtfs_dir / "stop_times.txt", infer_schema_length=0)
        .rename(lambda c: c.lstrip("﻿"))
        .select("trip_id", "arrival_time", "departure_time", "stop_id", "stop_sequence")
        .filter(pl.col("trip_id").is_in(trips["trip_id"].to_list()))
        .with_columns(pl.col("stop_sequence").cast(pl.Int32))
        .sort("trip_id", "stop_sequence")
        .collect()
    )
    print(f"  {stop_times.height} stop times")

    stops_df = pl.read_csv(z.read("stops.txt"), infer_schema_length=0)
    stop_rows = {r["stop_id"]: r for r in stops_df.iter_rows(named=True)}

    route_rows = {r["route_id"]: r for r in routes.iter_rows(named=True)}
    trip_rows = {r["trip_id"]: r for r in trips.iter_rows(named=True)}

    # Group each trip's stops; a pattern is a route, direction and exact stop sequence
    by_trip: dict[str, list[tuple[str, int, int]]] = defaultdict(list)
    for trip_id, arr, dep, stop_id, _ in stop_times.iter_rows():
        by_trip[trip_id].append((stop_id, seconds(arr), seconds(dep)))

    stop_index: dict[str, int] = {}
    stops_out = []
    route_index: dict[str, int] = {}
    routes_out = []
    pattern_index: dict[tuple, int] = {}
    patterns_out = []
    pattern_shape: list[str] = []
    trips_out = []

    def stop_of(stop_id: str) -> int:
        if stop_id not in stop_index:
            r = stop_rows[stop_id]
            lon, lat = float(r["stop_lon"]), float(r["stop_lat"])
            x, y = to_tm.transform(lon, lat)
            stop_index[stop_id] = len(stops_out)
            parent = (r.get("parent_station") or "").strip()
            stops_out.append({
                "id": stop_id, "code": (r.get("stop_code") or "").strip(), "name": r["stop_name"],
                "lat": round(lat, 6), "lon": round(lon, 6), "x": round(x, 1), "y": round(y, 1),
                "parent": parent or None, "zone": (r.get("zone_id") or "").strip() or None,
            })
        return stop_index[stop_id]

    for trip_id, calls in by_trip.items():
        t = trip_rows[trip_id]
        rid = t["route_id"]
        if rid not in route_index:
            rr = route_rows[rid]
            route_index[rid] = len(routes_out)
            rtype = int(rr["route_type"])
            routes_out.append({"id": rid, "short": rr["route_short_name"], "long": rr["route_long_name"], "type": rtype, "mode": mode_of(rtype)})
        seq = tuple(stop_of(s) for s, _, _ in calls)
        key = (route_index[rid], t["direction_id"], seq)
        if key not in pattern_index:
            pattern_index[key] = len(patterns_out)
            patterns_out.append({"route": route_index[rid], "dir": int(t["direction_id"]), "headsign": t["trip_headsign"], "stops": list(seq)})
            pattern_shape.append(t["shape_id"])
        p = pattern_index[key]
        trips_out.append((p, [(a, d) for _, a, d in calls]))

    # Shapes, simplified to about 8 m, and where along its shape each pattern's stops are
    shape_pts: dict[str, list[tuple[float, float]]] = defaultdict(list)
    wanted = set(pattern_shape)
    with z.open("shapes.txt") as f:
        rows = [r for r in csv.DictReader(io.TextIOWrapper(f, "utf-8-sig")) if r["shape_id"] in wanted]
    rows.sort(key=lambda r: (r["shape_id"], int(r["shape_pt_sequence"])))
    for r in rows:
        shape_pts[r["shape_id"]].append(to_tm.transform(float(r["shape_pt_lon"]), float(r["shape_pt_lat"])))

    shapes_out = []
    shape_ids: dict[str, int] = {}
    shape_lines: list[LineString] = []
    for i, pat in enumerate(patterns_out):
        sid = pattern_shape[i]
        pts = shape_pts.get(sid)
        if not pts or len(pts) < 2:
            sid = f"stops:{i}"
            pts = [(stops_out[s]["x"], stops_out[s]["y"]) for s in pat["stops"]]
        if sid not in shape_ids:
            line = LineString(pts).simplify(8.0)
            shape_ids[sid] = len(shapes_out)
            shape_lines.append(line)
            coords = [to_wgs.transform(x, y) for x, y in line.coords]
            shapes_out.append([v for lon, lat in coords for v in (round(lon, 5), round(lat, 5))])
        line = shape_lines[shape_ids[sid]]
        dist, prev = [], 0.0
        for s in pat["stops"]:
            rest = substring(line, prev, line.length) if prev < line.length else Point(line.coords[-1])
            d = prev + (rest.project(Point(stops_out[s]["x"], stops_out[s]["y"])) if rest.geom_type == "LineString" else 0.0)
            dist.append(round(d, 1))
            prev = d
        pat["shape"] = shape_ids[sid]
        pat["dist"] = dist

    meta = {
        "day": DAY.isoformat(),
        "feedVersion": feed.get("feed_version"),
        "feedValid": [feed.get("feed_start_date"), feed.get("feed_end_date")],
        "built": dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds"),
        "counts": {"routes": len(routes_out), "stops": len(stops_out), "patterns": len(patterns_out), "trips": len(trips_out), "stopTimes": stop_times.height},
    }

    buf = io.BytesIO()
    buf.write(struct.pack("<i", len(trips_out)))
    for p, calls in trips_out:
        buf.write(struct.pack("<i", p))
        buf.write(np.array(calls, dtype="<i4").tobytes())
    (OUT / "trips.bin.gz").write_bytes(gzip.compress(buf.getvalue(), 9))

    return {"meta": meta, "routes": routes_out, "stops": stops_out, "patterns": patterns_out, "shapes": shapes_out}, trips_out


# ---------- residents and jobs ----------

def build_people() -> list:
    muni_filter = "&CQL_FILTER=" + "kunta%20IN%20(" + ",".join(f"'{m}'" for m in MUNICIPALITIES) + ")"
    paavo = wfs(PAAVO_WFS, "postialue:pno_tilasto_2024", "paavo-2024.json", muni_filter)
    population = wfs(HSY_WFS, "asuminen_ja_maankaytto:Vaestotietoruudukko_2025", "hsy-population-2025.json")
    buildings = wfs(HSY_WFS, "asuminen_ja_maankaytto:Rakennustietoruudukko_2024", "hsy-buildings-2024.json")

    zones = []
    zone_shapes = []
    for f in paavo["features"]:
        p = f["properties"]
        zones.append({"code": p["postinumeroalue"], "name": p["nimi"], "municipality": MUNICIPALITIES.get(p["kunta"], p["kunta"]),
                      "residents": max(int(p.get("he_vakiy") or 0), 0), "jobs": max(int(p.get("tp_tyopy") or 0), 0)})
        zone_shapes.append(shape(f["geometry"]))
    tree = STRtree(zone_shapes)

    # 250 m cells, keyed by their south-west corner
    cells: dict[tuple[int, int], dict] = defaultdict(lambda: {"residents": 0.0, "floor": 0.0, "zone": None})

    def corner(geom) -> tuple[int, int]:
        minx, miny, _, _ = shape(geom).bounds
        return (int(round(minx / 250.0)) * 250, int(round(miny / 250.0)) * 250)

    for f in population["features"]:
        cell = cells[corner(f["geometry"])]
        cell["residents"] += max(f["properties"].get("asukkaita") or 0, 0)
    for f in buildings["features"]:
        floor = f["properties"].get("kerala_muu") or 0
        cells[corner(f["geometry"])]["floor"] += floor if 0 < floor < 1e8 else 0

    keys = list(cells)
    centres = points([(k[0] + 125.0, k[1] + 125.0) for k in keys])
    hit_cell, hit_zone = tree.query(centres, predicate="within")
    for c, zi in zip(hit_cell, hit_zone):
        cells[keys[c]]["zone"] = int(zi)

    # Each postal area's jobs over its cells by non-residential floor area (by residents where an area has none)
    floor_by_zone = defaultdict(float)
    residents_by_zone = defaultdict(float)
    for c in cells.values():
        if c["zone"] is not None:
            floor_by_zone[c["zone"]] += c["floor"]
            residents_by_zone[c["zone"]] += c["residents"]
    for c in cells.values():
        zi = c["zone"]
        if zi is None:
            c["jobs"] = 0.0
        elif floor_by_zone[zi] > 0:
            c["jobs"] = zones[zi]["jobs"] * c["floor"] / floor_by_zone[zi]
        elif residents_by_zone[zi] > 0:
            c["jobs"] = zones[zi]["jobs"] * c["residents"] / residents_by_zone[zi]
        else:
            c["jobs"] = 0.0

    out = [[x + 125, y + 125, round(c["residents"]), round(c["jobs"])] for (x, y), c in sorted(cells.items()) if c["zone"] is not None and c["residents"] + c["jobs"] >= 1]
    print(f"  {len(out)} squares, {sum(c[2] for c in out):,} residents, {sum(c[3] for c in out):,} jobs")
    return out


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    print("timetable")
    network, _ = build_network()
    print("residents and jobs")
    people = build_people()

    today = dt.date.today().isoformat()
    network["meta"]["sources"] = [
        {"id": "hsl-gtfs", "title": "HSL timetable (GTFS)", "publisher": "Helsinki Region Transport (HSL)", "url": GTFS_URL, "licence": "CC BY 4.0",
         "retrieved": today, "version": network["meta"]["feedVersion"], "use": f"Every bus, tram, metro, train and ferry trip on {DAY.isoformat()}"},
        {"id": "hsy-population", "title": "Population grid 250 m, 2025", "publisher": "Helsinki Region Environmental Services (HSY)",
         "url": f"{HSY_WFS} (asuminen_ja_maankaytto:Vaestotietoruudukko_2025)", "licence": "CC BY 4.0", "retrieved": today, "use": "Residents of each square"},
        {"id": "hsy-buildings", "title": "Building grid 250 m, 2024", "publisher": "Helsinki Region Environmental Services (HSY)",
         "url": f"{HSY_WFS} (asuminen_ja_maankaytto:Rakennustietoruudukko_2024)", "licence": "CC BY 4.0", "retrieved": today,
         "use": "Non-residential floor area, to place each postal area's jobs inside it"},
        {"id": "paavo", "title": "Paavo: open data by postal area, 2024", "publisher": "Statistics Finland",
         "url": f"{PAAVO_WFS} (postialue:pno_tilasto_2024)", "licence": "CC BY 4.0", "retrieved": today, "use": "Jobs (tp_tyopy) and residents by postal area"},
    ]
    (OUT / "network.json").write_text(json.dumps(network, ensure_ascii=False, separators=(",", ":")))
    (APP / "private" / "people.json").write_text(json.dumps(people, separators=(",", ":")))
    for f in OUT.iterdir():
        print(f"  {f.name}: {f.stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
