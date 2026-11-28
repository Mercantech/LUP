"""Build the offline route graphs and matching regional SVG paths.

Download https://api-opgaver.mercantec.tech/Opgaver/CountriesRAW and Natural Earth's
public-domain 1:50m Admin 0 Countries (5.1.1) from https://www.naturalearthdata.com/.
Run: python scripts/import-daily-route.py countries.json ne_50m_admin_0_countries.shp
Import-only dependencies: pyshp, shapely>=2.1, pyproj, Babel. No network calls at game time.
"""
import argparse
import json
from dataclasses import dataclass
from pathlib import Path

import shapefile
from babel import Locale
from pyproj import Transformer
from shapely import make_valid, transform
from shapely.geometry import Polygon, box, shape
from shapely.ops import unary_union


@dataclass(frozen=True)
class Region:
    id: str
    name: str
    center: tuple
    extent: tuple


REGIONS = {
    "Europe": Region("europa", "Europa", (16, 53), (-26, 34, 45, 73)),
    "Africa": Region("afrika", "Afrika", (18, 2), (-26, -36, 58, 39)),
    "Asia": Region("asien", "Asien", (89, 27), (25, -12, 148, 57)),
    "North America": Region("nordamerika", "Nordamerika", (-99, 39), (-170, 6, -49, 75)),
    "South America": Region("sydamerika", "Sydamerika", (-61, -20), (-84, -57, -34, 14)),
}
ROOT = Path(__file__).resolve().parents[1]
DANISH = Locale.parse("da")
MAP_WIDTH, MAP_HEIGHT = 800, 500


def region_of(country):
    if country["region"] == "Americas":
        return "South America" if country.get("subregion") == "South America" else "North America"
    return country["region"]


def polygons(geometry):
    if geometry.is_empty:
        return
    if isinstance(geometry, Polygon):
        yield geometry
    elif hasattr(geometry, "geoms"):
        for part in geometry.geoms:
            yield from polygons(part)


def read_shapes(filename, countries):
    parts = {}
    with shapefile.Reader(str(filename)) as reader:
        for feature in reader.iterShapeRecords():
            record = feature.record
            geometry = shape(feature.shape.__geo_interface__)
            if not geometry.is_valid:
                geometry = make_valid(geometry)
            admin = record["ADM0_A3"]
            if admin == "IOA":
                # Natural Earth groups Christmas Island and the Cocos Islands in one record.
                for island in polygons(geometry):
                    lon = island.representative_point().x
                    code = min(("CXR", "CCK"), key=lambda candidate: abs(countries[candidate]["latlng"][1] - lon))
                    parts.setdefault(code, []).append(island)
                continue
            # Preserve other mapped land as neutral geography, even without a catalog entry.
            code = next((key for key in (record["ISO_A3_EH"], admin) if key in countries),
                        "UNK" if admin == "KOS" else admin)
            parts.setdefault(code, []).append(geometry)
    return {code: geometries[0] if len(geometries) == 1 else unary_union(geometries)
            for code, geometries in parts.items()}


def outline(geometry):
    paths = []
    # Keep tiny playable countries, including the Vatican, as genuine polygons.
    precision = 3 if geometry.area < 4 else 1
    detailed = geometry if precision == 3 else geometry.simplify(.34, preserve_topology=True)
    for polygon in polygons(detailed):
        for ring in [polygon.exterior, *polygon.interiors]:
            coords = list(ring.coords)[:-1]
            if len(coords) >= 3:
                paths.append("M" + " ".join(f"{x:.{precision}f},{y:.{precision}f}" for x, y in coords) + "Z")
    return "".join(paths)


def build_region(region, countries, shapes):
    clip = box(*region.extent)
    lon, lat = region.center
    projection = Transformer.from_crs("EPSG:4326", f"+proj=laea +lon_0={lon} +lat_0={lat} +datum=WGS84",
                                      always_xy=True)
    projected = {}
    for code in sorted(countries.keys() & shapes.keys()):
        clipped = unary_union(list(polygons(shapes[code].intersection(clip))))
        if not clipped.is_empty:
            projected[code] = transform(clipped, projection.transform, interleaved=False)

    west, south, east, north = unary_union(list(projected.values())).bounds
    scale = min((MAP_WIDTH - 32) / (east - west), (MAP_HEIGHT - 32) / (north - south))
    x_offset = (MAP_WIDTH - (east - west) * scale) / 2
    y_offset = (MAP_HEIGHT - (north - south) * scale) / 2

    def pixel(x, y):
        return (x - west) * scale + x_offset, (north - y) * scale + y_offset

    # Surround the playable region with real neighbouring land. Clip at the edge of
    # the SVG itself rather than drawing a false coastline at a longitude cutoff.
    left, bottom, right, top = region.extent
    nearby = box(max(-180, left - 40), max(-89, bottom - 25), min(180, right + 40), min(89, top + 25))
    viewport = box(west - x_offset / scale, north - (MAP_HEIGHT - y_offset) / scale,
                   west + (MAP_WIDTH - x_offset) / scale, north + y_offset / scale)
    map_countries, nodes = [], []
    for code in sorted(shapes):
        land = shapes[code].intersection(nearby)
        if land.is_empty:
            continue
        land = transform(land, projection.transform, interleaved=False)
        if not land.is_valid:
            land = make_valid(land)
        visible = unary_union(list(polygons(land.intersection(viewport))))
        if visible.is_empty:
            continue
        geometry = projected.get(code, visible)
        # The label stays on the largest mainland polygon, away from detached islands and holes.
        mainland = max(polygons(geometry), key=lambda poly: poly.area)
        label = mainland.representative_point()
        x, y = pixel(label.x, label.y)
        path = outline(transform(visible, pixel, interleaved=False))
        area = dict(code=code, path=path, x=round(x, 1), y=round(y, 1))
        if code in projected:
            area["regional"] = True
        map_countries.append(area)
        if code not in projected:
            continue
        country = countries[code]
        # Exclude maritime/overseas borders outside this map window. A small tolerance
        # accommodates simplified coastlines and enclaves in the 1:50m cartography.
        borders = sorted(neighbor for neighbor in set(country.get("borders", [])) & projected.keys()
                         if neighbor != code and code in countries[neighbor].get("borders", [])
                         and geometry.distance(projected[neighbor]) < 3500)
        if borders:
            nodes.append(dict(code=code, name=DANISH.territories.get(country["cca2"], country["name"]["common"]),
                              borders=borders))
    assert len(nodes) > 2 and all(item["path"] for item in map_countries)
    return dict(id=region.id, name=region.name, countries=nodes), dict(
        viewBox=f"0 0 {MAP_WIDTH} {MAP_HEIGHT}", countries=map_countries)


def build_world(countries, shapes):
    def pixel(lon, lat):
        return (lon + 180) * MAP_WIDTH / 360, MAP_HEIGHT / 2 - lat * MAP_WIDTH / 360

    artwork = []
    for code in sorted(countries.keys() | shapes.keys()):
        geometry = shapes.get(code)
        if geometry is None:
            # Some islands and territories have no separate 1:50m outline. A map
            # marker uses their coordinates. Two upstream latitudes have lost a minus sign.
            # https://npolar.no/en/themes/bouvetoya/
            # https://www.ga.gov.au/scientific-topics/national-location-information/geography/external-territories
            lat, lon = countries[code]["latlng"]
            if code in {"BVT", "CCK"}:
                lat = -abs(lat)
            x, y = pixel(lon, lat)
            path = ""
        else:
            largest = max(polygons(geometry), key=lambda polygon: polygon.area)
            point = largest.representative_point()
            x, y = pixel(point.x, point.y)
            path = outline(transform(geometry, pixel, interleaved=False))
        artwork.append(dict(code=code, x=round(x, 2), y=round(y, 2), path=path))
    return dict(viewBox=f"0 0 {MAP_WIDTH} {MAP_HEIGHT}", countries=artwork)


def write_json(path, value, pretty=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    text = json.dumps(value, ensure_ascii=False, indent=2 if pretty else None,
                      separators=None if pretty else (",", ":"))
    path.write_text(text + "\n", encoding="utf-8", newline="\n")


def write_guess_catalog(countries):
    # Islands and territories remain valid guesses even without a border or a map outline.
    # CLDR's Danish label for BQ also describes the former, larger Netherlands Antilles.
    names = {"BES": "Bonaire, Sint Eustatius og Saba"}
    catalog = [dict(code=code, name=names.get(code, DANISH.territories[country["cca2"]]))
               for code, country in sorted(countries.items())]
    write_json(ROOT / "api/DailyGames/Data/route-countries.json", catalog, pretty=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("countries", type=Path)
    parser.add_argument("shapefile", type=Path)
    args = parser.parse_args()
    countries = {row["cca3"]: row for row in json.loads(args.countries.read_text(encoding="utf-8-sig"))
                 if row.get("cca3")}
    write_guess_catalog(countries)
    shapes = read_shapes(args.shapefile, countries)
    write_json(ROOT / "web/wwwroot/images/games/route/world.json", build_world(countries, shapes))
    regions = []
    for source, region in REGIONS.items():
        members = {code: row for code, row in countries.items() if region_of(row) == source}
        board, artwork = build_region(region, members, shapes)
        write_json(ROOT / f"web/wwwroot/images/games/route/{region.id}.json", artwork)
        regions.append(board)
        print(f"{region.name}: {len(board['countries'])} playable countries, {len(artwork['countries'])} outlines")
    write_json(ROOT / "api/DailyGames/Data/route-regions.json", regions, pretty=True)


if __name__ == "__main__":
    main()
