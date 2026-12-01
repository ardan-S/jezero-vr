// Jezero VR web viewer: the tabletop's terrain, views, place names and rover
// route in three.js. Data comes from scripts/web/build_web_data.py.
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { CSS2DRenderer, CSS2DObject } from 'three/addons/renderers/CSS2DRenderer.js';

const KM = 1 / 1000;            // scene units are kilometres
const BASE = -0.3;              // bottom of the model's walls, km below the lowest point
// Start looking north-west across the crater floor towards the delta, far enough
// back that the whole model fits the window's width.
const START = { direction: new THREE.Vector3(0.36, 0.56, 0.75).normalize(), target: new THREE.Vector3(-0.3, 0.1, -0.2) };
const startDistance = () => 17.5 * Math.max(1, 1.15 / (innerWidth / innerHeight));

const $ = (id) => document.getElementById(id);
const params = new URLSearchParams(location.search);
const coarse = matchMedia('(pointer: coarse)').matches;

const container = $('scene');
const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
renderer.setSize(innerWidth, innerHeight);
container.appendChild(renderer.domElement);
const labels = new CSS2DRenderer();
labels.setSize(innerWidth, innerHeight);
labels.domElement.style.cssText = 'position:fixed;inset:0;pointer-events:none';
container.appendChild(labels.domElement);

const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(38, innerWidth / innerHeight, 0.01, 200);
const controls = new OrbitControls(camera, renderer.domElement);
camera.position.copy(START.direction).multiplyScalar(startDistance()).add(START.target);
controls.target.copy(START.target);
controls.enableDamping = true;
controls.dampingFactor = 0.08;
controls.screenSpacePanning = false;
controls.zoomToCursor = true;
controls.minDistance = 0.25;
controls.maxDistance = 60;
controls.maxPolarAngle = 1.48;
controls.autoRotate = !params.has('still');
controls.autoRotateSpeed = 0.35;
controls.addEventListener('start', () => { controls.autoRotate = false; });

scene.add(new THREE.AmbientLight(0xffffff, 0.75));
const sun = new THREE.DirectionalLight(0xfff4e8, 0.55);
sun.position.set(-6, 8, 5);   // from the north-west-ish, like the imagery's lighting
scene.add(sun);

let site, grid, mesh, walls, table, routePoints, exaggeration = 3, mode = 0;
const pins = [];
const textures = {};
const materials = {
  lit: new THREE.MeshLambertMaterial(),
  unlit: new THREE.MeshBasicMaterial(),
};
const wallMaterial = new THREE.MeshLambertMaterial({ color: 0x3e2d24 });
const textureSize = ['2k', '4k'].includes(params.get('q')) ? params.get('q') : (coarse || renderer.capabilities.maxTextureSize < 8192 ? '2k' : '4k');

function setLoading(text) { $('loading-text').textContent = text; }

async function load() {
  setLoading('Loading Mars terrain…');
  const [siteResponse, heightResponse] = await Promise.all([fetch('data/site.json'), fetch('data/heights.bin')]);
  if (!siteResponse.ok || !heightResponse.ok) throw new Error('terrain data missing');
  site = await siteResponse.json();
  const raw = new Uint16Array(await heightResponse.arrayBuffer());
  const g = site.grid;
  grid = { size: g.size, spacing: g.spacing, heights: new Float32Array(raw.length) };
  for (let i = 0; i < raw.length; i++) grid.heights[i] = raw[i] === g.noData ? 0 : g.min + (raw[i] / 65534) * (g.max - g.min);
  buildTerrain();
  buildMarkers();
  setLoading('Loading imagery…');
  // ?view=elevation (or 1-4) opens a particular view, for sharing links.
  const requested = params.get('view');
  const index = site.layers.findIndex((l, i) => l.id === requested || String(i + 1) === requested);
  await setMode(Math.max(0, index));
  $('loading').classList.add('done');
  // Fetch the other views in the background so switching is instant.
  for (const layer of site.layers) loadTexture(layer.id).catch(() => {});
}

/** Relative height in metres at a site position (metres east, north of the centre). */
function sampleHeight(east, north) {
  const { size, spacing, heights } = grid;
  const half = site.width / 2;
  const x = THREE.MathUtils.clamp((east + half) / spacing, 0, size - 1.001);
  const y = THREE.MathUtils.clamp((north + half) / spacing, 0, size - 1.001); // south row first
  const c = Math.floor(x), r = Math.floor(y), fx = x - c, fy = y - r;
  const at = (rr, cc) => heights[rr * size + cc];
  return (at(r, c) * (1 - fx) + at(r, c + 1) * fx) * (1 - fy) + (at(r + 1, c) * (1 - fx) + at(r + 1, c + 1) * fx) * fy;
}
const toScene = (east, north, metres) => new THREE.Vector3(east * KM, metres * KM * exaggeration, -north * KM);

function buildTerrain() {
  const n = grid.size, width = site.width * KM;
  const geometry = new THREE.PlaneGeometry(width, width, n - 1, n - 1);
  geometry.rotateX(-Math.PI / 2);   // row 0 is now the northern edge
  mesh = new THREE.Mesh(geometry, materials.lit);
  scene.add(mesh);
  walls = new THREE.Mesh(new THREE.BufferGeometry(), wallMaterial);
  scene.add(walls);
  table = new THREE.Mesh(new THREE.CircleGeometry(width * 0.95, 96), new THREE.MeshLambertMaterial({ color: 0x241c1a }));
  table.rotation.x = -Math.PI / 2;
  scene.add(table);
  applyHeights();
}

function applyHeights() {
  const n = grid.size, position = mesh.geometry.attributes.position;
  for (let r = 0; r < n; r++)
    for (let c = 0; c < n; c++)
      position.setY(r * n + c, grid.heights[(n - 1 - r) * n + c] * KM * exaggeration);
  position.needsUpdate = true;
  mesh.geometry.computeVertexNormals();
  mesh.geometry.computeBoundingSphere();

  // Walls: a strip from each edge of the surface down to the base.
  const vertices = [], half = (site.width * KM) / 2, step = grid.spacing * KM;
  const edge = (cells) => {
    for (let i = 0; i < cells.length - 1; i++) {
      const [a, b] = [cells[i], cells[i + 1]];
      const ta = [a.x, a.y, a.z], tb = [b.x, b.y, b.z], ba = [a.x, BASE, a.z], bb = [b.x, BASE, b.z];
      vertices.push(...ta, ...ba, ...tb, ...tb, ...ba, ...bb);
    }
  };
  const point = (r, c) => ({ x: -half + c * step, y: grid.heights[r * n + c] * KM * exaggeration, z: half - r * step });
  const south = [], north = [], west = [], east = [];
  for (let i = 0; i < n; i++) {
    south.push(point(0, n - 1 - i)); north.push(point(n - 1, i));
    west.push(point(i, 0)); east.push(point(n - 1 - i, n - 1));
  }
  [south, north, west, east].forEach(edge);
  walls.geometry.dispose();
  walls.geometry = new THREE.BufferGeometry();
  walls.geometry.setAttribute('position', new THREE.Float32BufferAttribute(vertices, 3));
  walls.geometry.computeVertexNormals();
  wallMaterial.side = THREE.DoubleSide;
  table.position.y = BASE - 0.002;

  for (const pin of pins) pin.place();
  if (routePoints) placeRoute();
}

function makePin(place, colour, className, always) {
  const group = new THREE.Group();
  const stem = new THREE.Mesh(new THREE.CylinderGeometry(0.01, 0.01, 1, 8), new THREE.MeshBasicMaterial({ color: colour }));
  const head = new THREE.Mesh(new THREE.SphereGeometry(0.05, 16, 12), new THREE.MeshBasicMaterial({ color: colour }));
  group.add(stem, head);
  const element = document.createElement('div');
  element.className = `label ${className}`;
  element.innerHTML = `<b></b><span></span>`;
  element.querySelector('b').textContent = place.name;
  element.querySelector('span').textContent = place.detail;
  const label = new CSS2DObject(element);
  label.center.set(0.5, 1);   // anchor the label's bottom centre just above the pin head
  group.add(label);
  scene.add(group);
  const pin = {
    group, label, always, height: 0.42,
    place() {
      group.position.copy(toScene(place.east, place.north, sampleHeight(place.east, place.north)));
    },
    scale(s) {
      stem.scale.set(s, pin.height * s, s);
      stem.position.y = (pin.height * s) / 2;
      head.scale.setScalar(s);
      head.position.y = pin.height * s;
      label.position.y = pin.height * s + 0.06 * s;
    },
  };
  pin.place();
  pins.push(pin);
  return pin;
}

function buildMarkers() {
  makePin(site.landing, 0xffffff, 'landing', true);
  for (const place of site.places) makePin(place, 0x8ce0ff, 'place', false);
  const count = site.route.reduce((total, segment) => total + segment.length, 0);
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute(new Float32Array(count * 3), 3));
  routePoints = new THREE.Points(geometry, new THREE.PointsMaterial({ color: 0xffffff, size: coarse ? 2.5 : 2.2, sizeAttenuation: false }));
  scene.add(routePoints);
  placeRoute();
}

function placeRoute() {
  const position = routePoints.geometry.attributes.position;
  let i = 0;
  for (const segment of site.route)
    for (const [east, north] of segment) {
      const p = toScene(east, north, sampleHeight(east, north));
      position.setXYZ(i++, p.x, p.y + 0.004, p.z);
    }
  position.needsUpdate = true;
  routePoints.geometry.computeBoundingSphere();
}

function loadTexture(id) {
  if (!textures[id]) {
    textures[id] = new THREE.TextureLoader().loadAsync(`data/${id}_${textureSize}.jpg`).then((texture) => {
      texture.colorSpace = THREE.SRGBColorSpace;
      texture.anisotropy = renderer.capabilities.getMaxAnisotropy();
      return texture;
    });
  }
  return textures[id];
}

async function setMode(value) {
  mode = value;
  const layer = site.layers[mode];
  document.querySelectorAll('.views button').forEach((b) => b.setAttribute('aria-checked', String(Number(b.dataset.mode) === mode)));
  const texture = await loadTexture(layer.id);
  if (mode !== value) return;   // a later choice won
  // Imagery is lit for a relief cue; the scientific palettes stay unlit so colours keep their meaning.
  const material = layer.id === 'colour' || layer.id === 'monochrome' ? materials.lit : materials.unlit;
  material.map = texture;
  material.needsUpdate = true;
  mesh.material = material;
  const scientific = layer.id === 'elevation' || layer.id === 'slope';
  $('legend').hidden = !scientific;
  if (scientific) {
    $('ramp').style.backgroundImage = `url(data/${layer.id}_legend.png)`;
    $('legend-lo').textContent = layer.id === 'slope' ? '0° (flat)' : `${Math.round(site.elevation.min)} m`;
    $('legend-hi').textContent = layer.id === 'slope' ? '45°+ (steep)' : `${Math.round(site.elevation.max)} m`;
  }
  $('caption').textContent = layer.legend.split('|')[0].trim();
}

function setNames(visible) {
  $('names').setAttribute('aria-pressed', String(visible));
  for (const pin of pins) {
    pin.label.visible = visible;
    pin.label.element.style.display = visible ? '' : 'none';
    if (!pin.always) pin.group.visible = visible;
  }
}
function setRoute(visible) {
  $('route').setAttribute('aria-pressed', String(visible));
  routePoints.visible = visible;
}
function setExaggeration(value) {
  exaggeration = value;
  const button = $('exaggerate');
  button.textContent = `Heights ×${value}`;
  button.setAttribute('aria-pressed', String(value !== 1));
  applyHeights();
}
function resetView() {
  camera.position.copy(START.direction).multiplyScalar(startDistance()).add(START.target);
  controls.target.copy(START.target);
  controls.update();
}

// Keep the orbit centre over the model and the camera above the ground.
const limit = new THREE.Vector3();
controls.addEventListener('change', () => {
  if (!site) return;
  const half = (site.width * KM) / 2;
  limit.copy(controls.target);
  controls.target.x = THREE.MathUtils.clamp(controls.target.x, -half, half);
  controls.target.z = THREE.MathUtils.clamp(controls.target.z, -half, half);
  camera.position.add(limit.subVectors(controls.target, limit));
  const ground = Math.abs(camera.position.x) < half && Math.abs(camera.position.z) < half
    ? sampleHeight(camera.position.x / KM, -camera.position.z / KM) * KM * exaggeration : BASE;
  if (camera.position.y < ground + 0.03) camera.position.y = ground + 0.03;
});

document.querySelectorAll('.views button').forEach((b) => b.addEventListener('click', () => setMode(Number(b.dataset.mode))));
$('names').addEventListener('click', () => setNames($('names').getAttribute('aria-pressed') !== 'true'));
$('route').addEventListener('click', () => setRoute(!routePoints.visible));
$('exaggerate').addEventListener('click', () => setExaggeration(exaggeration === 3 ? 1 : 3));
$('reset').addEventListener('click', resetView);
$('about').addEventListener('click', () => $('about-dialog').showModal());
$('compass').addEventListener('click', () => {
  // Swing round to look north, keeping the same distance and tilt.
  const offset = camera.position.clone().sub(controls.target);
  const flat = Math.hypot(offset.x, offset.z);
  camera.position.set(controls.target.x, camera.position.y, controls.target.z + flat);
  controls.update();
});
addEventListener('keydown', (event) => {
  if (event.target.closest('dialog') || event.ctrlKey || event.metaKey || event.altKey || !site) return;
  const key = event.key.toLowerCase();
  if (key >= '1' && key <= '4') setMode(Number(key) - 1);
  else if (key === 'c') setMode((mode + 1) % site.layers.length);
  else if (key === 'l') $('names').click();
  else if (key === 't') $('route').click();
  else if (key === 'h') $('exaggerate').click();
  else if (key === 'r') resetView();
});
addEventListener('resize', () => {
  camera.aspect = innerWidth / innerHeight;
  camera.updateProjectionMatrix();
  renderer.setSize(innerWidth, innerHeight);
  labels.setSize(innerWidth, innerHeight);
});

const compass = $('compass').firstElementChild;
renderer.setAnimationLoop(() => {
  controls.update();
  if (site) {
    // Pins keep a readable size: smaller when close, capped when far.
    // Descriptions appear only when zoomed in, so the overview shows just names.
    const far = innerWidth < 640 ? 9 : 22;
    for (const pin of pins) {
      const distance = camera.position.distanceTo(pin.group.position);
      pin.scale(THREE.MathUtils.clamp(distance / 12, 0.08, 1));
      pin.label.element.classList.toggle('far', distance > far);
    }
    compass.style.setProperty('--heading', `${controls.getAzimuthalAngle()}rad`);
  }
  renderer.render(scene, camera);
  labels.render(scene, camera);
});

load().catch((error) => {
  console.error(error);
  setLoading('Sorry, the terrain could not be loaded. Your browser may not support WebGL.');
});
