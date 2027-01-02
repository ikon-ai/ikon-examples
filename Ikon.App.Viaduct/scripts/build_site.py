# /// script
# requires-python = ">=3.11"
# dependencies = ["numpy", "scipy", "shapely>=2", "pyproj", "tifffile"]
# ///
"""Builds the place the line is planned over, Kalasatama to Viikki in Helsinki, from open data.

    uv run scripts/build_site.py            # from the app folder; downloads are cached in scratch/site-cache

Writes, in metres east and north of the site's south-west corner (ETRS-GK25, EPSG:3879, which is
true metres here because the site sits on the projection's central meridian):

  public/site/site.json     buildings, streets, rail, water, parks, protected areas, stops and places
  public/site/terrain.bin   ground height, float32 little-endian, row 0 at the south edge
  private/ground.bin        depth to bedrock below the ground, float32, on a 20 m grid

Depth to bedrock is not open data: it is modelled from the soil map (thin by rock outcrops, deep in
clay valleys), and site.json's sources say so. For another city, change the four corners below and
replace the Helsinki layers; the streets and buildings come from OpenStreetMap, which covers any city.
"""

import json
import math
import struct
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
from pyproj import Transformer
from scipy import ndimage
from shapely import contains_xy
from shapely.geometry import LineString, MultiPolygon, Polygon, mapping, shape
from shapely.ops import unary_union

APP = Path(__file__).resolve().parents[1]
CACHE = APP / "scratch" / "site-cache"
UA = "viaduct-site-builder/1.0"

# Kalasatama metro to Latokartano, with Vanhankaupunginlahti in the middle
SOUTH, WEST, NORTH, EAST = 60.1800, 24.9500, 60.2400, 25.0500
CELL = 10.0          # terrain grid, metres
GROUND_CELL = 20.0   # bedrock grid, metres

to_gk = Transformer.from_crs("EPSG:4326", "EPSG:3879", always_xy=True)
to_wgs = Transformer.from_crs("EPSG:3879", "EPSG:4326", always_xy=True)


def fetch(url: str, name: str, data: bytes | None = None, timeout: int = 300, agent: str | None = UA) -> bytes:
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / name
    if path.exists() and path.stat().st_size > 0:
        return path.read_bytes()
    # curl, not urllib: GTK's server sends a certificate chain Python's bundle cannot complete
    import subprocess
    for attempt in range(4):
        cmd = ["curl", "-sS", "-f", "-m", str(timeout), "-o", str(path)] + (["-A", agent] if agent else [])
        if data is not None:
            cmd += ["--data-binary", "@-"]
        r = subprocess.run(cmd + [url], input=data, capture_output=True)
        if r.returncode == 0 and path.exists() and path.stat().st_size > 0:
            return path.read_bytes()
        print(f"  {name}: {r.stderr.decode().strip()}, retrying", file=sys.stderr)
        time.sleep(5 * (attempt + 1))
    raise RuntimeError(f"Could not fetch {name}")


# ---------- grid ----------

xs, ys = to_gk.transform([WEST, EAST, WEST, EAST], [SOUTH, SOUTH, NORTH, NORTH])
E0 = math.floor(min(xs) / 100) * 100
N0 = math.floor(min(ys) / 100) * 100
E1 = math.ceil(max(xs) / 100) * 100
N1 = math.ceil(max(ys) / 100) * 100
COLS = int((E1 - E0) / CELL)
ROWS = int((N1 - N0) / CELL)
LON0, LAT0 = to_wgs.transform(E0, N0)
print(f"site {E1 - E0:.0f} x {N1 - N0:.0f} m, terrain {COLS} x {ROWS}")


def local(e, n):
    return (round(e - E0, 2), round(n - N0, 2))


def local_geom(g):
    import shapely
    return shapely.transform(g, lambda c: c - np.array([E0, N0]))


# ---------- terrain ----------

def read_tiff_f32(buf: bytes):
    import io
    import tifffile
    return tifffile.imread(io.BytesIO(buf)).astype(np.float32)


def terrain():
    # Tiles of 1 km read at 10 m keep each answer small enough for the server
    out = np.zeros((ROWS, COLS), np.float32)
    tile = 1000
    for e in range(int(E0), int(E1), tile):
        for n in range(int(N0), int(N1), tile):
            ee, nn = min(e + tile, E1), min(n + tile, N1)
            q = urllib.parse.urlencode([
                ("service", "WCS"), ("version", "2.0.1"), ("request", "GetCoverage"),
                ("coverageId", "avoindata__Korkeusmalli_2021_1m"), ("format", "image/tiff"),
                ("subset", f"E({e},{ee})"), ("subset", f"N({n},{nn})"), ("scaleFactor", str(1 / CELL)),
            ])
            buf = fetch("https://kartta.hel.fi/ws/geoserver/avoindata/wcs?" + q, f"dem_{e}_{n}.tif")
            a = read_tiff_f32(buf)[::-1]  # the image's first row is its north edge
            c0, r0 = int((e - E0) / CELL), int((n - N0) / CELL)
            h, w = min(a.shape[0], ROWS - r0), min(a.shape[1], COLS - c0)
            out[r0:r0 + h, c0:c0 + w] = a[:h, :w]
    bad = ~np.isfinite(out) | (out < -50) | (out > 200)
    if bad.any():
        # The sea has no ground in the model: hold it a little under mean sea level
        out[bad] = -1.0
    print(f"  terrain {out.min():.1f} .. {out.max():.1f} m")
    return out


# ---------- OpenStreetMap ----------

def overpass():
    q = f"""[out:json][timeout:180];
(
  way["building"]({SOUTH},{WEST},{NORTH},{EAST});
  relation["building"]({SOUTH},{WEST},{NORTH},{EAST});
  way["highway"~"^(motorway|trunk|primary|secondary|tertiary|motorway_link|trunk_link|primary_link|secondary_link|residential|unclassified|service|living_street|pedestrian|cycleway|footway)$"]({SOUTH},{WEST},{NORTH},{EAST});
  way["railway"~"^(rail|subway|tram|light_rail)$"]({SOUTH},{WEST},{NORTH},{EAST});
  way["natural"="water"]({SOUTH},{WEST},{NORTH},{EAST});
  relation["natural"="water"]({SOUTH},{WEST},{NORTH},{EAST});
  way["waterway"~"^(river|stream|canal)$"]({SOUTH},{WEST},{NORTH},{EAST});
  way["leisure"~"^(park|nature_reserve)$"]({SOUTH},{WEST},{NORTH},{EAST});
  node["railway"~"^(station|halt|tram_stop)$"]({SOUTH},{WEST},{NORTH},{EAST});
  node["place"~"^(suburb|quarter|neighbourhood)$"]({SOUTH},{WEST},{NORTH},{EAST});
);
out geom;"""
    body = fetch("https://overpass-api.de/api/interpreter", "osm.json", data=urllib.parse.urlencode({"data": q}).encode())
    return json.loads(body)["elements"]


def ring(coords):
    pts = [to_gk.transform(p["lon"], p["lat"]) for p in coords]
    return [(x - E0, y - N0) for x, y in pts]


def element_polygon(el):
    if el["type"] == "way" and "geometry" in el and len(el["geometry"]) >= 4:
        try:
            p = Polygon(ring(el["geometry"]))
            return p if p.is_valid else p.buffer(0)
        except Exception:
            return None
    if el["type"] == "relation":
        outers = [Polygon(ring(m["geometry"])) for m in el.get("members", []) if m.get("role") == "outer" and len(m.get("geometry", [])) >= 4]
        inners = [Polygon(ring(m["geometry"])) for m in el.get("members", []) if m.get("role") == "inner" and len(m.get("geometry", [])) >= 4]
        if not outers:
            return None
        try:
            g = unary_union([o.buffer(0) for o in outers])
            if inners:
                g = g.difference(unary_union([i.buffer(0) for i in inners]))
            return g
        except Exception:
            return None
    return None


def coords_of(g, digits=1):
    """A polygon or multipolygon as a list of outer rings, each [[x, y], ...]."""
    polys = [g] if isinstance(g, Polygon) else list(getattr(g, "geoms", []))
    out = []
    for p in polys:
        if isinstance(p, Polygon) and not p.is_empty:
            out.append([[round(x, digits), round(y, digits)] for x, y in p.exterior.coords[:-1]])
    return out


ROAD_WIDTH = {"motorway": 24, "trunk": 20, "primary": 16, "secondary": 13, "tertiary": 11, "motorway_link": 8, "trunk_link": 8,
              "primary_link": 7, "secondary_link": 7, "residential": 8, "unclassified": 7, "service": 5, "living_street": 6,
              "pedestrian": 6, "cycleway": 3, "footway": 3}
# What a deck must clear above each, metres (Finnish practice for new crossings, with margin)
ROAD_CLEARANCE = {"motorway": 5.0, "trunk": 5.0, "primary": 5.0, "secondary": 5.0, "tertiary": 4.8, "motorway_link": 5.0,
                  "trunk_link": 5.0, "primary_link": 5.0, "secondary_link": 4.8, "residential": 4.6, "unclassified": 4.6,
                  "service": 4.6, "living_street": 4.6, "pedestrian": 3.2, "cycleway": 3.2, "footway": 3.2}


def osm_features(elements, dem):
    buildings, roads, rails, water, parks, stations, places = [], [], [], [], [], [], []
    for el in elements:
        t = el.get("tags", {})
        if "building" in t:
            g = element_polygon(el)
            if g is None or g.is_empty or g.area < 12:
                continue
            g = g.simplify(0.5)
            levels = None
            try:
                levels = float(str(t.get("building:levels", "")).split(";")[0])
            except ValueError:
                pass
            height = None
            try:
                height = float(str(t.get("height", "")).replace("m", "").strip())
            except ValueError:
                pass
            kind = t["building"]
            if height is None:
                height = (levels * 3.2 + 1.5) if levels else (3.5 if kind in ("garage", "shed", "kiosk", "hut", "roof") else 12.0)
            c = g.centroid
            buildings.append({
                "id": f"b{el['id']}", "name": t.get("name"), "kind": kind, "h": round(height, 1),
                "levels": levels, "rings": coords_of(g), "cx": round(c.x, 1), "cy": round(c.y, 1),
                "area": round(g.area), "heritage": False,
            })
        elif "highway" in t and el["type"] == "way" and "geometry" in el and t["highway"] != "footway":
            cls = t["highway"]
            pts = ring(el["geometry"])
            if len(pts) < 2:
                continue
            lanes = None
            try:
                lanes = int(str(t.get("lanes", "")).split(";")[0])
            except ValueError:
                pass
            width = max(ROAD_WIDTH.get(cls, 6), (lanes or 0) * 3.5 + 2)
            roads.append({"id": f"r{el['id']}", "name": t.get("name"), "cls": cls, "w": width, "clear": ROAD_CLEARANCE.get(cls, 4.6),
                          "bridge": t.get("bridge") == "yes", "tunnel": t.get("tunnel") in ("yes", "building_passage"),
                          "pts": [[round(x, 1), round(y, 1)] for x, y in LineString(pts).simplify(0.8).coords]})
        elif "railway" in t and el["type"] == "way" and "geometry" in el:
            pts = ring(el["geometry"])
            cls = t["railway"]
            rails.append({"id": f"t{el['id']}", "name": t.get("name"), "cls": cls,
                          "clear": 6.7 if cls == "rail" else (5.6 if cls in ("tram", "light_rail") else 5.6),
                          "bridge": t.get("bridge") == "yes", "tunnel": t.get("tunnel") == "yes",
                          "pts": [[round(x, 1), round(y, 1)] for x, y in LineString(pts).simplify(0.8).coords]})
        elif t.get("natural") == "water":
            g = element_polygon(el)
            if g is not None and not g.is_empty and g.area > 200:
                water.append({"id": f"w{el['id']}", "name": t.get("name"), "rings": coords_of(g.simplify(2.0))})
        elif "waterway" in t and el["type"] == "way" and "geometry" in el:
            pts = ring(el["geometry"])
            w = {"river": 30, "canal": 12, "stream": 3}[t["waterway"]]
            water.append({"id": f"ww{el['id']}", "name": t.get("name"), "line": [[round(x, 1), round(y, 1)] for x, y in LineString(pts).simplify(1).coords], "w": w})
        elif t.get("leisure") in ("park", "nature_reserve"):
            g = element_polygon(el)
            if g is not None and not g.is_empty and g.area > 2000:
                parks.append({"id": f"p{el['id']}", "name": t.get("name"), "kind": t["leisure"], "rings": coords_of(g.simplify(3.0))})
        elif el["type"] == "node" and t.get("railway") in ("station", "halt", "tram_stop"):
            x, y = to_gk.transform(el["lon"], el["lat"])
            stations.append({"name": t.get("name"), "kind": t.get("station") or t["railway"], "x": round(x - E0, 1), "y": round(y - N0, 1)})
        elif el["type"] == "node" and "place" in t and t.get("name"):
            x, y = to_gk.transform(el["lon"], el["lat"])
            places.append({"name": t["name"], "kind": t["place"], "x": round(x - E0, 1), "y": round(y - N0, 1)})

    # Ground height under each building, so the view and the checks share it
    for b in buildings:
        c, r = int(b["cx"] / CELL), int(b["cy"] / CELL)
        b["base"] = round(float(dem[min(max(r, 0), ROWS - 1), min(max(c, 0), COLS - 1)]), 1)
    print(f"  osm: {len(buildings)} buildings, {len(roads)} roads, {len(rails)} rails, {len(water)} water, {len(parks)} parks, {len(stations)} stops")
    return buildings, roads, rails, water, parks, stations, places


# ---------- Helsinki WFS ----------

def helsinki_layer(name):
    bbox = f"{E0},{N0},{E1},{N1},EPSG:3879"
    q = urllib.parse.urlencode({"service": "WFS", "version": "2.0.0", "request": "GetFeature", "typeNames": f"avoindata:{name}",
                                "outputFormat": "application/json", "srsName": "EPSG:3879", "bbox": bbox, "count": "20000"})
    body = fetch("https://kartta.hel.fi/ws/geoserver/avoindata/wfs?" + q, f"hki_{name}.json")
    feats = json.loads(body).get("features", [])
    out = []
    for f in feats:
        if not f.get("geometry"):
            continue
        try:
            g = local_geom(shape(f["geometry"]))
        except Exception:
            continue
        out.append((g, f.get("properties", {})))
    print(f"  helsinki {name}: {len(out)}")
    return out


# ---------- GTK soil ----------

SOIL_CLASS = [
    ("Kalliomaa", "rock"), ("moreeni", "till"), ("Moreeni", "till"), ("Lieju", "mud"), ("Liejusavi", "mud"),
    ("Savi", "clay"), ("Hieta", "silt"), ("Hiesu", "silt"), ("Hiekka", "sand"), ("Sora", "gravel"),
    ("Täytemaa", "fill"), ("Turve", "peat"), ("Vesi", "water"), ("Kartoittamaton", "unmapped"),
]


def soil_class(text):
    for key, cls in SOIL_CLASS:
        if key in (text or ""):
            return cls
    return "unmapped"


def gtk_soil():
    # GTK's firewall answers custom user agents and paging with an HTML page; the corridor fits one answer
    q = urllib.parse.urlencode({"geometry": f"{WEST},{SOUTH},{EAST},{NORTH}", "geometryType": "esriGeometryEnvelope", "inSR": "4326",
                                "spatialRel": "esriSpatialRelIntersects", "outFields": "PINTAMAALAJI,POHJAMAALAJI", "returnGeometry": "true",
                                "outSR": "3879", "f": "geojson"})
    body = fetch("https://gtkdata.gtk.fi/arcgis/rest/services/Rajapinnat/GTK_Maapera_WMS/MapServer/46/query?" + q, "gtk_soil.json", agent=None)
    if not body.lstrip().startswith(b"{"):
        (CACHE / "gtk_soil.json").unlink()
        raise RuntimeError("GTK answered with a page, not GeoJSON")
    feats = json.loads(body).get("features", [])
    out = []
    for f in feats:
        if not f.get("geometry"):
            continue
        g = local_geom(shape(f["geometry"])).buffer(0)
        p = f.get("properties", {})
        out.append((g, soil_class(p.get("POHJAMAALAJI")), p.get("POHJAMAALAJI") or ""))
    print(f"  gtk soil: {len(out)} polygons")
    return out


# ---------- modelled ground ----------

def bedrock_depth(soil, dem):
    """Depth to bedrock in metres below the ground, modelled from the soil map: rock at the
    surface on outcrops, a few metres of till beside them, and clay and mud valleys that
    deepen away from the nearest rock, as Helsinki's clay valleys do (10 to 40 m)."""
    gc, gr = int((E1 - E0) / GROUND_CELL), int((N1 - N0) / GROUND_CELL)
    gx = (np.arange(gc) + 0.5) * GROUND_CELL
    gy = (np.arange(gr) + 0.5) * GROUND_CELL
    X, Y = np.meshgrid(gx, gy)
    cls = np.full((gr, gc), "unmapped", dtype=object)
    for g, c, _ in soil:
        mask = contains_xy(g, X, Y)
        cls[mask] = c
    rock = cls == "rock"
    dist = ndimage.distance_transform_edt(~rock) * GROUND_CELL
    rng = np.random.default_rng(1550)  # the year Helsinki was founded at the rapids
    noise = ndimage.gaussian_filter(rng.normal(0, 1, (gr, gc)), 6)
    noise = noise / (np.abs(noise).max() + 1e-9)

    # Ground height on the coarse grid, and how far it stands above the low ground around it:
    # in Helsinki the hills are rock and the valleys between them clay
    rows_per, cols_per = int(GROUND_CELL / CELL), int(GROUND_CELL / CELL)
    h = dem[: gr * rows_per, : gc * cols_per].reshape(gr, rows_per, gc, cols_per).mean(axis=(1, 3))
    rise = h - ndimage.minimum_filter(ndimage.gaussian_filter(h, 2), size=25)

    soft = np.isin(cls, ["clay", "mud", "water", "fill", "peat", "silt"])
    valley = 3.0 + 34.0 * (1 - np.exp(-dist / 230.0)) + 5.0 * noise - 0.5 * np.clip(h, 0, 30)
    unmapped = np.clip(valley - 1.2 * rise, 1.0, 30.0)
    depth = np.where(rock, 0.5 + 0.8 * np.clip(noise, 0, 1),
             np.where(np.isin(cls, ["till", "sand", "gravel"]), 2.0 + 0.012 * dist + 2.5 * np.abs(noise),
             np.where(soft, valley, unmapped)))
    # Under the sea and the bay the valley keeps going down below the water
    depth = np.where(cls == "water", depth + 4.0, depth)
    depth = np.clip(depth, 0.3, 46.0).astype(np.float32)
    print(f"  bedrock depth {depth.min():.1f} .. {depth.max():.1f} m (modelled)")
    return depth, gc, gr, cls


def slim(site):
    """Keeps only what the app reads: corners rounded to half a metre, and no empty fields."""
    def pts(points):
        return [[round(x * 2) / 2, round(y * 2) / 2] for x, y in points]

    def item(source, keep):
        out = {k: source[k] for k in keep if source.get(k) not in (None, False, "", [])}
        for k in ("rings", "holes"):
            if source.get(k):
                out[k] = [pts(r) for r in source[k]]
        for k in ("pts", "line"):
            if source.get(k):
                out[k] = pts(source[k])
        return out

    return {
        **{k: site[k] for k in ("name", "size", "terrain", "stations", "places")},
        "sources": site["sources"],
        "buildings": [item(b, ("name", "kind", "h", "levels", "area", "heritage", "base", "cx", "cy")) for b in site["buildings"]],
        "roads": [item(r, ("name", "cls", "w", "clear", "bridge", "tunnel")) for r in site["roads"]],
        "rails": [item(r, ("cls", "clear", "bridge", "tunnel")) for r in site["rails"]],
        "water": [item(w, ("name", "w", "sea")) for w in site["water"]],
        "parks": [item(p, ()) for p in site["parks"]],
        "protected": [item(p, ("kind", "name")) for p in site["protected"]],
    }


def main():
    dem = terrain()
    elements = overpass()
    buildings, roads, rails, water, parks, stations, places = osm_features(elements, dem)

    protected_buildings = helsinki_layer("Asemakaavoissa_suojellut_rakennukset_alue")
    natura = helsinki_layer("LTJ_avoin_rauhoitettu_Natura_aluemaiset")
    reserves = helsinki_layer("LTJ_avoin_rauhoitettu_luonnonsuojelualueet")
    # OSM maps the sea as a coastline, not as water areas
    for g, p in helsinki_layer("Maavesi_merialue"):
        g = g.buffer(0).intersection(Polygon([(0, 0), (E1 - E0, 0), (E1 - E0, N1 - N0), (0, N1 - N0)])).simplify(2.0)
        if not g.is_empty:
            for poly in ([g] if isinstance(g, Polygon) else list(getattr(g, "geoms", []))):
                if isinstance(poly, Polygon) and poly.area > 200:
                    water.append({"id": "sea", "name": "Sea", "sea": True,
                                  "rings": [[[round(x, 1), round(y, 1)] for x, y in poly.exterior.coords[:-1]]],
                                  "holes": [[[round(x, 1), round(y, 1)] for x, y in h.coords[:-1]] for h in poly.interiors if Polygon(h).area > 200]})

    # A building is heritage when a protected-building area of the town plan covers most of it
    if protected_buildings:
        prot = unary_union([g.buffer(0) for g, _ in protected_buildings])
        for b in buildings:
            try:
                poly = Polygon(b["rings"][0])
                if poly.is_valid and poly.area > 0 and poly.intersection(prot).area / poly.area > 0.5:
                    b["heritage"] = True
            except Exception:
                pass

    soil = gtk_soil()
    depth, gc, gr, cls = bedrock_depth(soil, dem)

    def areas(items, kind):
        out = []
        for g, p in items:
            g = g.buffer(0).simplify(2.0)
            if g.is_empty:
                continue
            out.append({"kind": kind, "name": p.get("nimi") or p.get("NIMI") or p.get("kohde") or p.get("name"), "rings": coords_of(g)})
        return out

    protected = areas(natura, "natura") + areas(reserves, "reserve")
    site = {
        "name": "Kalasatama–Viikki",
        "crs": "EPSG:3879",
        "origin": {"e": E0, "n": N0, "lat": round(LAT0, 6), "lon": round(LON0, 6)},
        "size": {"w": E1 - E0, "h": N1 - N0},
        "terrain": {"file": "terrain.bin", "cell": CELL, "cols": COLS, "rows": ROWS},
        "sources": [
            "Terrain: City of Helsinki, Korkeusmalli 2021 (1 m), CC BY 4.0",
            "Buildings, streets, rail, water: © OpenStreetMap contributors, ODbL",
            "Protected buildings, Natura 2000 and nature reserves: City of Helsinki open data, CC BY 4.0",
            "Soil: Geological Survey of Finland (GTK), base soil map 1:20 000, CC BY 4.0",
            "Depth to bedrock: modelled from the soil map for this app, not measured",
        ],
        "buildings": buildings, "roads": roads, "rails": rails, "water": water, "parks": parks,
        "stations": stations, "places": places, "protected": protected,
    }

    pub = APP / "public" / "site"
    pub.mkdir(parents=True, exist_ok=True)
    (pub / "site.json").write_text(json.dumps(slim(site), ensure_ascii=False, separators=(",", ":")))
    dem.astype("<f4").tofile(pub / "terrain.bin")
    depth.astype("<f4").tofile(APP / "private" / "ground.bin")
    print(f"wrote {pub / 'site.json'} ({(pub / 'site.json').stat().st_size / 1e6:.1f} MB), terrain.bin, ground.bin")


if __name__ == "__main__":
    main()
