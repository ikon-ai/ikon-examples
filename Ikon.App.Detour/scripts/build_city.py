# /// script
# requires-python = ">=3.11"
# dependencies = ["numpy", "scipy", "shapely>=2", "pyproj", "tifffile"]
# ///
"""Builds the city people ride in, the centre of Helsinki, from open data.

    uv run scripts/build_city.py            # from the app folder; downloads are cached in scratch/city-cache

Writes, in metres east and north of the area's south-west corner (ETRS-GK25, EPSG:3879):

  public/city/city.json     buildings, street surfaces, water, greenery, trams, trees, lamps and street names
  public/city/ground.bin    ground height in centimetres, int16 little-endian, row 0 at the south edge
  private/places.json       the places a clue can lead to, and how far it is to ride between them

scripts/places.json lists the places and says what each looks like. For another city, change the four
corners and that list, and replace the Helsinki layers: OpenStreetMap covers any city.
"""

import json
import math
import re
import subprocess
import sys
import time
import urllib.parse
from pathlib import Path

import numpy as np
import shapely
from pyproj import Transformer
from scipy import ndimage, sparse
from scipy.sparse import csgraph
from shapely.geometry import LineString, MultiPolygon, Point, Polygon, box, shape
from shapely.ops import unary_union

APP = Path(__file__).resolve().parents[1]
CACHE = APP / "scratch" / "city-cache"
UA = "city-ride-builder/1.0"

# Kamppi, Hakaniemi, Katajanokka and Kaivopuisto lie inside
E0, N0, E1, N1 = 25495900, 6671200, 25498800, 6674300
W, H = E1 - E0, N1 - N0
CELL = 8          # ground heights, metres between them
RIDE_CELL = 2     # grid on which the script checks where a bicycle can go
EDGE = 70         # riders are turned back this far from the edge of the data
UNIT = 0.25       # coordinates in city.json are whole numbers of this many metres
START = (25497560, 6672745)  # a place that is certainly rideable, by the south end of Sofiankatu

to_gk = Transformer.from_crs("EPSG:4326", "EPSG:3879", always_xy=True)
to_wgs = Transformer.from_crs("EPSG:3879", "EPSG:4326", always_xy=True)
AREA = box(0, 0, W, H)

COBBLES = {"Noppakivi", "Nupukivi", "Mukulakivi", "Graniittikivi", "Luonnonkivi", "Nupukivi - korotettu", "Betonikivi"}


def fetch(url, name, data=None):
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / name
    for attempt in range(4):
        if path.exists() and path.stat().st_size > 0:
            return path.read_bytes()
        cmd = ["curl", "-sS", "-f", "-m", "300", "-A", UA, "-o", str(path)] + (["--data-binary", "@-"] if data else [])
        r = subprocess.run(cmd + [url], input=data, capture_output=True)
        if r.returncode != 0:
            print(f"  {name}: {r.stderr.decode().strip()}, retrying", file=sys.stderr)
            path.unlink(missing_ok=True)
            time.sleep(5 * (attempt + 1))
    raise RuntimeError(f"Could not fetch {name}")


# ---------- sources ----------

def heights():
    out = np.full((H // CELL + 1, W // CELL + 1), np.nan, np.float32)
    import io
    import tifffile
    for e in range(E0, E1 + CELL, 1000):
        for n in range(N0, N1 + CELL, 1000):
            q = urllib.parse.urlencode([
                ("service", "WCS"), ("version", "2.0.1"), ("request", "GetCoverage"),
                ("coverageId", "avoindata__Korkeusmalli_2021_1m"), ("format", "image/tiff"),
                ("subset", f"E({e},{e + 1000})"), ("subset", f"N({n},{n + 1000})"), ("scaleFactor", str(1 / CELL)),
            ])
            a = tifffile.imread(io.BytesIO(fetch("https://kartta.hel.fi/ws/geoserver/avoindata/wcs?" + q, f"dem_{CELL}_{e}_{n}.tif"))).astype(np.float32)[::-1]
            r0, c0 = (n - N0) // CELL, (e - E0) // CELL
            h, w = min(a.shape[0], out.shape[0] - r0), min(a.shape[1], out.shape[1] - c0)
            if h > 0 and w > 0:
                out[r0:r0 + h, c0:c0 + w] = a[:h, :w]
    out[(out < -5) | (out > 200)] = np.nan
    return out


def layer(name):
    q = urllib.parse.urlencode({"service": "WFS", "version": "2.0.0", "request": "GetFeature", "typeNames": f"avoindata:{name}",
                                "outputFormat": "application/json", "srsName": "EPSG:3879", "bbox": f"{E0},{N0},{E1},{N1},EPSG:3879", "count": "40000"})
    found = []
    for f in json.loads(fetch("https://kartta.hel.fi/ws/geoserver/avoindata/wfs?" + q, f"{name}.json"))["features"]:
        if f.get("geometry"):
            g = shapely.transform(shapely.force_2d(shape(f["geometry"])), lambda c: c - np.array([E0, N0])).buffer(0)
            if not g.is_empty:
                found.append((g, f["properties"]))
    print(f"  {name}: {len(found)}")
    return found


def osm():
    lon0, lat0 = to_wgs.transform(E0, N0)
    lon1, lat1 = to_wgs.transform(E1, N1)
    q = f"""[out:json][timeout:180][bbox:{lat0:.4f},{lon0:.4f},{lat1:.4f},{lon1:.4f}];
(way["building"];relation["building"];way["highway"];relation["highway"="pedestrian"];way["railway"="tram"];
 way["natural"~"^(water|wood|scrub)$"];relation["natural"~"^(water|wood)$"];way["leisure"~"^(park|garden)$"];relation["leisure"~"^(park|garden)$"];
 way["landuse"="grass"];relation["landuse"="grass"];nwr["place"="square"];node["natural"="tree"];way["man_made"~"^(pier|breakwater)$"];
 nwr["tourism"]["name"];nwr["historic"]["name"];nwr["amenity"]["name"];nwr["leisure"]["name"];way["bridge"]["name"];);
out geom;"""
    return json.loads(fetch("https://overpass-api.de/api/interpreter", "osm.json", urllib.parse.urlencode({"data": q}).encode()))["elements"]


def line_of(points):
    return [(x - E0, y - N0) for x, y in (to_gk.transform(p["lon"], p["lat"]) for p in points)]


def polygon_of(el):
    def poly(points):
        return Polygon(line_of(points)).buffer(0)
    if el["type"] == "way" and len(el.get("geometry", [])) >= 4:
        return poly(el["geometry"])
    if el["type"] == "relation":
        # A big outline comes as several lines, which have to be joined first
        def join(role):
            lines = [LineString(line_of(m["geometry"])) for m in el.get("members", []) if m.get("role") == role and len(m.get("geometry") or []) >= 2]
            return unary_union([p for p in shapely.get_parts(shapely.polygonize(lines))]) if lines else Polygon()
        g = join("outer").difference(join("inner"))
        return None if g.is_empty else g
    return None


def center_of(el):
    if el["type"] == "node":
        return Point(line_of([el])[0])
    g = polygon_of(el)
    if g is not None and not g.is_empty:
        return g.representative_point() if not g.contains(g.centroid) else g.centroid
    points = [p for m in el.get("members", []) for p in (m.get("geometry") or [])] or el.get("geometry") or []
    return LineString(line_of(points)).centroid if len(points) > 1 else None


# ---------- shapes ----------

def rings_of(g, simplify, smallest):
    """Every polygon as [outline, hole, ...], each ring as whole units, the first point and then the steps from it."""
    out = []
    for p in shapely.get_parts(g.simplify(simplify)):
        if isinstance(p, Polygon) and p.area >= smallest:
            out.append([steps(r.coords[:-1]) for r in [p.exterior, *[i for i in p.interiors if Polygon(i).area >= smallest / 2]]])
    return out


def steps(points):
    flat, px, py = [], 0, 0
    for x, y in points:
        qx, qy = round(x / UNIT), round(y / UNIT)
        if flat and qx == px and qy == py:
            continue
        flat += [qx - px, qy - py]
        px, py = qx, qy
    return flat


def inset_ring(points, d):
    """Moves every corner inwards, so that each side ends up d from where it was."""
    n, out = len(points), []
    for i in range(n):
        ax, ay = points[i - 1]
        bx, by = points[i]
        cx, cy = points[(i + 1) % n]
        l1, l2 = math.hypot(bx - ax, by - ay), math.hypot(cx - bx, cy - by)
        n1, n2 = (-(by - ay) / l1, (bx - ax) / l1), (-(cy - by) / l2, (cx - bx) / l2)
        k = 1 + n1[0] * n2[0] + n1[1] * n2[1]
        if k < 0.25:
            return None
        out.append((bx + (n1[0] + n2[0]) * d / k, by + (n1[1] + n2[1]) * d / k))
    return out


def roof_inset(p):
    """How far a sloping roof can rise inwards before its sides meet."""
    p = shapely.orient_polygons(p)
    for d in (6, 5, 4, 3, 2, 1.25):
        rings = [inset_ring(r.coords[:-1], d) for r in (p.exterior, *p.interiors)]
        if any(r is None for r in rings):
            continue
        q = Polygon(rings[0], rings[1:])
        if q.is_valid and q.area > 4 and p.buffer(0.05).contains(q) and Polygon(rings[0]).exterior.is_ccw and p.exterior.distance(q) > d * 0.8:
            return d
    return 0


def number(value):
    try:
        return float(str(value).split(";")[0].replace("m", "").strip())
    except ValueError:
        return None


# Buildings the app has a model of its own for (frontend-node/src/lib/detour/landmarks.ts), by their OSM id.
# With True, the ordinary building stays and the model is added to it
LANDMARKS = {
    1542850662: ("cathedral", False), 15242921: ("uspenski", False), 122595198: ("station", True), 123632058: ("stjohns", False),
    89533459: ("parliament", True), 596937289: ("oodi", False), 123814071: ("markethall", False),
}
LANDMARK_NAMES = {"Kampin kappeli": "chapel", "SkyWheel Helsinki": "wheel", "Suomen kansallismuseo": "museum", "Kansallismuseo": "museum",
                  "Ursan tähtitorni": "ursa", "Finlandia-talo": "finlandia"}


def landmark(el):
    """The model for a building, whether the building stays, and where the model goes: middle, turn, length and depth."""
    model, stays = LANDMARKS.get(el["id"], (LANDMARK_NAMES.get(el.get("tags", {}).get("name")), False))
    g = polygon_of(el) if model else None
    if g is None:
        return None
    r = list(g.minimum_rotated_rectangle.exterior.coords)
    sides = sorted(((math.hypot(b[0] - a[0], b[1] - a[1]), math.atan2(b[1] - a[1], b[0] - a[0])) for a, b in ((r[0], r[1]), (r[1], r[2]))), reverse=True)
    c = g.minimum_rotated_rectangle.centroid
    turn = (sides[0][1] + math.pi / 2) % math.pi - math.pi / 2
    return {"model": model, "stays": stays, "x": round(c.x, 1), "y": round(c.y, 1), "turn": round(turn, 3), "long": round(sides[0][0], 1), "deep": round(sides[1][0], 1)}


def buildings(elements, registry):
    tree = shapely.STRtree([g for g, _ in registry])
    found = []
    for el in elements:
        t = el.get("tags", {})
        if t.get("building", "no") in ("no", "entrance") or t.get("location") == "underground" or (number(t.get("layer", 0)) or 0) < 0:
            continue
        g = polygon_of(el)
        if g is None or g.area < 14 or not AREA.contains(g.centroid):
            continue
        kind = t["building"]
        if kind in ("roof", "canopy", "carport"):
            continue
        g = g.simplify(0.4)
        levels = number(t.get("building:levels"))
        near = [registry[i][1] for i in tree.query(g) if registry[i][0].intersection(g).area > 0.4 * min(g.area, registry[i][0].area)]
        if levels is None:
            floors = [p.get("i_kerrlkm") for p in near if p.get("i_kerrlkm")]
            levels = max(floors) if floors else None
        high = number(t.get("height"))
        if high is None:
            high = levels * 3.4 + 1.6 if levels else 3.5 if g.area < 90 or kind in ("garage", "shed", "kiosk", "toilets") else 9 if g.area < 260 else 17
        # A landmark's own model stands there instead, but nobody rides through it
        own = landmark(el)
        found.append((0 if own and not own["stays"] else high, el["id"], g))

    # Some houses are mapped twice or stand inside another; two walls in one place would flicker, so the higher one keeps it
    out, shapes = [], []
    for high, id, g in sorted(found, key=lambda f: (f[0] > 0, -f[0], f[1])):
        for other in [s for s in shapes if s.intersects(g) and s.intersection(g).area > 1]:
            g = shapely.make_valid(g.difference(other.buffer(0.02, join_style="mitre")))
        for p in shapely.get_parts(shapely.get_parts(g)):
            if isinstance(p, Polygon) and p.buffer(-0.7).area > 5 and p.area >= 14:
                p = shapely.orient_polygons(p.simplify(0.1))
                shapes.append(p)
                out.append([round(high * 10), round(roof_inset(p) * 4) if high > 5 else 0, id % 9973, *[steps(r.coords[:-1]) for r in (p.exterior, *p.interiors)]])
    print(f"  {len(out)} buildings, {sum(1 for b in out if b[1])} with sloping roofs")
    return out, shapes


def tram_routes(elements):
    """Follows the tracks from where they enter the area to where they leave it, always the straightest way."""
    ways = [line_of(e["geometry"]) for e in elements if e.get("tags", {}).get("railway") == "tram" and e.get("tags", {}).get("service") is None and "geometry" in e]
    key = lambda p: (round(p[0]), round(p[1]))
    begin, ends = {}, set()
    for w in ways:
        begin.setdefault(key(w[0]), []).append(w)
        ends.add(key(w[-1]))
    routes = []
    for w in ways:
        if key(w[0]) in ends:
            continue
        route, used, at = list(w), {id(w)}, w
        while True:
            a, b = at[-2], at[-1]
            h = math.atan2(b[1] - a[1], b[0] - a[0])
            nexts = [n for n in begin.get(key(at[-1]), []) if id(n) not in used]
            if not nexts:
                break
            at = min(nexts, key=lambda n: abs((math.atan2(n[1][1] - n[0][1], n[1][0] - n[0][0]) - h + math.pi) % (2 * math.pi) - math.pi))
            used.add(id(at))
            route += at[1:]
        line = LineString(route)
        if line.length > 900:
            routes.append(line)
    routes.sort(key=lambda r: -r.length)
    kept = []
    for r in routes:
        if all(r.buffer(6).intersection(k).length < 0.7 * r.length for k in kept):
            kept.append(r)
    print(f"  {len(kept)} tram routes: {[round(r.length) for r in kept[:10]]}")
    return kept[:8], ways


# ---------- where a bicycle can go ----------

def raster(g, cell):
    """Which cells of a grid have their middle inside a shape."""
    rows, cols = H // cell, W // cell
    mask = np.zeros((rows, cols), bool)
    for p in shapely.get_parts(g):
        if p.is_empty:
            continue
        shapely.prepare(p)
        x0, y0, x1, y1 = p.bounds
        c0, c1 = max(0, int(x0 / cell)), min(cols, int(x1 / cell) + 1)
        r0, r1 = max(0, int(y0 / cell)), min(rows, int(y1 / cell) + 1)
        if c1 > c0 and r1 > r0:
            X, Y = np.meshgrid((np.arange(c0, c1) + 0.5) * cell, (np.arange(r0, r1) + 0.5) * cell)
            mask[r0:r1, c0:c1] |= shapely.contains_xy(p, X, Y)
    return mask


def ride_distances(free, spots):
    """Metres to ride between every two spots, over the cells that are free."""
    index = -np.ones(free.shape, int)
    index[free] = np.arange(free.sum())
    rows, cols, cost = [], [], []
    for dr, dc in ((0, 1), (1, 0), (1, 1), (1, -1)):
        a = index[: free.shape[0] - dr, max(0, -dc): free.shape[1] - max(0, dc)]
        b = index[dr:, max(0, dc): free.shape[1] + min(0, dc)]
        both = (a >= 0) & (b >= 0)
        rows.append(a[both]); cols.append(b[both]); cost.append(np.full(both.sum(), math.hypot(dr, dc) * RIDE_CELL))
    n = int(free.sum())
    graph = sparse.csr_matrix((np.concatenate(cost), (np.concatenate(rows), np.concatenate(cols))), (n, n))
    at = [index[r, c] for r, c in spots]
    return csgraph.dijkstra(graph, directed=False, indices=at)[:, at]


def main():
    elements = osm()
    tagged = lambda **want: [e for e in elements if all(e.get("tags", {}).get(k) in v for k, v in want.items())]

    print("Water")
    sea = unary_union([g for g, _ in layer("Maavesi_merialue")]).intersection(AREA)
    lakes = [polygon_of(e) for e in tagged(natural=("water",))]
    piers = [LineString(line_of(e["geometry"])).buffer(1.6) if e["geometry"][0] != e["geometry"][-1] else polygon_of(e) for e in tagged(man_made=("pier", "breakwater")) if "geometry" in e]
    water = unary_union([sea, *[g for g in lakes if g is not None]])

    print("Streets")
    drive = layer("YLRE_Katu_ja_viherosat_ajorata_alue")
    walk = layer("YLRE_Katu_ja_viherosat_kevytliikenne_alue")
    is_bridge = lambda p: p["paatyyppi"] == "Silta"
    bridges = unary_union([g.buffer(0.6) for g, p in [*drive, *walk] if is_bridge(p)])
    bridge_ways = [LineString(line_of(e["geometry"])).buffer(3) for e in elements if "geometry" in e and e.get("tags", {}).get("bridge") and e.get("tags", {}).get("highway") and len(e["geometry"]) > 1]
    bridges = unary_union([bridges, *bridge_ways])
    water = water.difference(unary_union([bridges, *[g for g in piers if g is not None]]).buffer(0.2))
    islands = unary_union([g for g, p in drive if p["alatyyppi"].startswith("Koroke")])
    road = unary_union([g for g, p in drive if not p["alatyyppi"].startswith("Koroke")]).buffer(0.15).difference(islands)
    cobble = unary_union([g for g, p in [*drive, *walk] if p["materiaali"] in COBBLES]).buffer(0.1)
    cycle = unary_union([g for g, p in walk if "yörä" in p["alatyyppi"] or "yöräily" in p["alatyyppi"]]).buffer(0.1).difference(road)
    path = unary_union([g for g, _ in walk])
    stairs = unary_union([g for g, p in walk if "ortaat" in p["alatyyppi"]])

    print("Buildings")
    houses, shapes = buildings(elements, layer("Rakennukset_alue_rekisteritiedot"))
    built = unary_union(shapes)

    green = unary_union([g for g in (polygon_of(e) for e in [*tagged(leisure=("park", "garden")), *tagged(landuse=("grass",)), *tagged(natural=("wood", "scrub"))]) if g is not None])
    green = green.difference(unary_union([path.buffer(0.2), road, built, water])).buffer(-0.3).buffer(0.3).intersection(AREA)

    print("Ground")
    dem = heights()
    gy, gx = np.meshgrid(np.arange(dem.shape[0]) * CELL, np.arange(dem.shape[1]) * CELL, indexing="ij")
    wet = shapely.contains_xy(water.union(bridges.intersection(sea.buffer(1))), gx, gy) | np.isnan(dem)
    # The ground keeps its height out over the water, where the page cuts it off, so a quay ends in a straight wall
    _, (nr, nc) = ndimage.distance_transform_edt(wet, return_indices=True)
    dem = dem[nr, nc]
    soft = ndimage.gaussian_filter(dem, 0.6)
    dem = np.maximum(np.where(wet, ndimage.gaussian_filter(dem, 1.6), soft), 0.9)
    print(f"  {dem.shape[1]} x {dem.shape[0]} heights, {dem.min():.1f} .. {dem.max():.1f} m")

    print("Places")
    room = box(EDGE, EDGE, W - EDGE, H - EDGE)
    free = raster(room.difference(unary_union([built.buffer(0.7), water.buffer(0.7)])), RIDE_CELL)
    parts, _ = ndimage.label(free)
    home = parts[int((START[1] - N0) / RIDE_CELL), int((START[0] - E0) / RIDE_CELL)]
    assert home, "the start is not rideable"
    free = parts == home
    fr, fc = np.nonzero(free)
    by_name = {}
    for e in elements:
        name = e.get("tags", {}).get("name")
        if name:
            by_name.setdefault(name, []).append(e)
    places, spots, missing = [], [], []
    for p in json.loads((APP / "scripts" / "places.json").read_text()):
        found = [e for n in p["osm"] for e in by_name.get(n, [])]
        found = [(e, center_of(e)) for e in found if p["kind"] == "bridge" or "place" in e["tags"] or "building" in e["tags"] or not {"public_transport", "highway"} & e["tags"].keys()]
        # The largest outline is the place itself, and the others with its name are things in it
        found = sorted([f for f in found if f[1] is not None and room.contains(f[1])], key=lambda f: -(polygon_of(f[0]) or Polygon()).area if f[0]["type"] != "node" else 0)
        if not found and "at" not in p:
            missing.append(p["osm"][0])
            continue
        if "at" in p:
            # The side of a big building that people know, rather than its middle: metres east, north, and across
            c, size = Point(p["at"][:2]), p["at"][2] / 2
        else:
            el, c = found[0]
            g = polygon_of(el) if el["type"] != "node" else None
            size = math.sqrt(g.area / math.pi) if g is not None else 0
        if p["kind"] in ("park", "island", "harbour"):
            size = min(size, 70)
        i = np.argmin((fr * RIDE_CELL - c.y) ** 2 + (fc * RIDE_CELL - c.x) ** 2)
        away = math.hypot(fr[i] * RIDE_CELL - c.y, fc[i] * RIDE_CELL - c.x)
        near = [o["name"] for o in places if math.hypot(o["x"] - c.x, o["y"] - c.y) < 25]
        if near:
            missing.append(f"{p['name']} (same spot as {near[0]})")
            continue
        places.append({"id": re.sub(r"[^a-z]+", "-", p["name"].lower()).strip("-"), "name": p["name"], "kind": p["kind"], "look": p["look"], "x": round(c.x), "y": round(c.y),
                       "reach": round(max(22, min(size + 14, 80), away + 14)), "nearSea": bool(sea.distance(c) < 120)})
        spots.append((fr[i], fc[i]))
    if missing:
        print(f"  not used: {', '.join(missing)}")
    far = ride_distances(free, spots)
    assert np.isfinite(far).all()
    (APP / "private" / "places.json").write_text(json.dumps({"places": places, "ride": [[round(v) for v in row] for row in far]}, ensure_ascii=False, separators=(",", ":")))
    print(f"  {len(places)} places, at most {far.max():.0f} m apart")

    print("Streets' names, trams, trees and lamps")
    trams, tracks = tram_routes(elements)
    keep = {"primary", "secondary", "tertiary", "residential", "unclassified", "living_street", "pedestrian"}
    named = [e for e in elements if e.get("tags", {}).get("highway") in keep and "geometry" in e and e["tags"].get("name")]
    names = sorted({e["tags"]["name"] for e in named})
    streets = [[names.index(e["tags"]["name"]), *steps(LineString(line_of(e["geometry"])).simplify(1).coords)] for e in named]
    crossings = [LineString(line_of(e["geometry"])).intersection(road) for e in tagged(footway=("crossing",)) if "geometry" in e]
    crossings = [c for g in crossings for c in shapely.get_parts(g) if isinstance(c, LineString) and 3 < c.length < 30]
    lines = [LineString(line_of(e["geometry"])) for e in elements if e.get("tags", {}).get("highway") in ("primary", "secondary", "tertiary") and "geometry" in e and e["tags"].get("oneway") != "yes" and not e["tags"].get("tunnel")]

    solid = built.buffer(0.4)
    shapely.prepare(solid)
    shapely.prepare(road)
    shapely.prepare(water)
    trees = [Point(line_of([e])[0]) for e in tagged(natural=("tree",))]
    trees = [t for t in trees if AREA.contains(t) and not solid.contains(t) and not water.contains(t) and not road.contains(t)]
    lamps = []
    for e in named:
        line = LineString(line_of(e["geometry"]))
        for k, d in enumerate(np.arange(12, line.length, 34)):
            a, b = line.interpolate(d), line.interpolate(d + 0.5)
            h = math.hypot(b.x - a.x, b.y - a.y) or 1
            side = 1 if (k + e["id"]) % 2 else -1
            for off in np.arange(2.5, 14, 0.75):
                p = Point(a.x - (b.y - a.y) / h * off * side, a.y + (b.x - a.x) / h * off * side)
                if not road.contains(p):
                    if off < 13 and not solid.contains(p) and not water.contains(p) and all(p.distance(o) > 16 for o in lamps[-60:]):
                        lamps.append(p)
                    break
    lamps = [p for i, p in enumerate(lamps) if all(p.distance(o) > 14 for o in lamps[:i])]
    flat = lambda points: [v for p in points for v in (round(p.x / UNIT), round(p.y / UNIT))]

    seawall = water.simplify(0.4)
    city = {
        "size": [W, H], "unit": UNIT, "edge": EDGE,
        "ground": {"cell": CELL, "cols": dem.shape[1], "rows": dem.shape[0]},
        "sources": ["© OpenStreetMap contributors, ODbL", "City of Helsinki: street areas, ground heights, building register and water areas, CC BY 4.0"],
        "buildings": houses,
        "road": rings_of(road, 0.35, 6), "cobble": rings_of(cobble, 0.5, 10), "cycle": rings_of(cycle, 0.4, 6),
        "green": rings_of(green, 0.7, 14), "stairs": rings_of(stairs, 0.4, 6),
        "water": rings_of(seawall, 0.4, 30), "bridges": rings_of(bridges.intersection(sea.buffer(3)), 0.4, 20),
        "names": names, "streets": streets,
        "trams": [steps(r.simplify(0.25).coords) for r in trams],
        "tracks": [steps(LineString(t).simplify(0.2).coords) for t in tracks],
        "crossings": [steps([c.coords[0], c.coords[-1]]) for c in crossings],
        "lines": [steps(l.simplify(0.5).coords) for l in lines],
        "trees": flat(trees), "lamps": flat(lamps),
        "landmarks": [m for m in map(landmark, elements) if m],
        "signs": [{k: p[k] for k in ("id", "name", "kind", "x", "y")} for p in places],
    }
    out = APP / "public" / "city"
    out.mkdir(parents=True, exist_ok=True)
    (out / "city.json").write_text(json.dumps(city, ensure_ascii=False, separators=(",", ":")))
    np.round(dem * 100).astype("<i2").tofile(out / "ground.bin")
    import gzip
    for k, v in city.items():
        print(f"    {k}: {len(json.dumps(v)) / 1000:.0f} kB")
    raw = (out / "city.json").read_bytes()
    print(f"  city.json {len(raw) / 1e6:.2f} MB ({len(gzip.compress(raw)) / 1e6:.2f} MB compressed), {len(trees)} trees, {len(lamps)} lamps, {len(crossings)} crossings")


if __name__ == "__main__":
    main()
