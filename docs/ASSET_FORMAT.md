# Terrain export contract — version 1

The Python exporter and Unity importer share the following contract. Unity never
changes horizontal or vertical scale between layers.

- Coordinates: Unity X=east, Y=source elevation minus `referenceElevation`, Z=north.
  One unit equals one metre. An origin translation does not change the vertical
  datum; elevation legends show absolute source values and the recorded reference.
- Real data: source Mars ellipsoid/sphere is retained in a local azimuthal
  equidistant CRS centred on the site. Planetocentric input latitude is converted
  to geodetic latitude if the source reference body is ellipsoidal. Earth CRSs are
  rejected. Local distance distortion is tested, not assumed from map units.
- `manifest.json`: site dimensions, layer legends, viewpoint candidates, tile
  positions/LOD steps, source metadata/hashes, software versions, processing config,
  persistent coordinate transform, and outstanding acceptance flags.
- Node grids: `gridSize` squared samples, south row first, east column increasing.
  `heights.bytes` contains little-endian float32 relative elevations;
  `valid.bytes` and `landing.bytes` contain uint8 flags. Zero is invalid/unsafe.
- Tile geometry: local tile X/Z start at zero. Neighbouring tiles share their
  border samples and normals computed on the full grid. Every fine source sample
  under a coarse cell must be valid before either triangle is emitted.
- Mesh binary: ASCII `JZMS`; little-endian uint32 version=1, vertex count, index
  count; vertex count times 8 float32 values (position XYZ, normal XYZ, UV);
  index count uint32 triangle indices. Triangle winding faces up. Invalid vertices
  may exist but are never referenced by unsupported triangles.
- `collision.jmesh` excludes skirts and uses the finest grid. `lod_N.jmesh`
  samples every Nth node and includes downward visual-only skirts. Missing areas
  are not filled. Skirts are a crack-hiding technique, not scientific geometry.
- Texture PNGs: north at the image top. Each texture contains nodes including the
  shared tile edge. UVs point at texel centres: `(u*(width-1)+0.5)/width`. Colours
  are display RGB, not quantitative raster values; their associated numeric values
  remain in the DEM/provenance. Elevation uses viridis over a site-wide min/max;
  slope uses magma over 0–45 degrees. Derivatives near NoData/edges are invalid.
- Texture alpha marks unsupported samples. One coordinate frame is used for all
  views. The real-image path currently requires byte RGB/grayscale sources;
  other radiometric encodings fail pending an explicit, consistent stretch.
- Landing support: valid derivative neighbourhood, slope threshold, distance from
  invalid/steep areas, and at most 0.6 m height variation across the default 6 m
  square footprint. These are conservative defaults, not headset guardian rules.
- `checksums.json`: SHA-256 of every export file other than the checksum map itself.
  Keys are relative paths with forward slashes on every operating system,
  including Windows, so nested assets are checked by both Python and Unity.
  Import verifies hashes before replacing the generated Unity resource subtree.
- Unity's imported Site asset retains the complete source manifest as a TextAsset.
  Native prefabs contain LODGroup renderers and a separate measured MeshCollider.
  Coarse context has no collider. Material swaps preserve geometry and camera pose.

The calibration dataset uses the same format but has `isCalibration=true`, no
geological interpretation, and persistent visible synthetic-data labelling.

The Unity importer also accepts extra layer IDs with corresponding PNGs in every
tile and optional `ID_legend.png` ramps. Additional layers use the same meshes and
unlit analysis material; C / controller primary cycles through them. The four
direct panel buttons remain shortcuts to the core views. Preparing and validating
additional georeferenced raster content is separate from navigation/geometry.
