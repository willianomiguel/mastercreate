import * as THREE from "three";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";

function mulberry32(seed) {
  let a = seed >>> 0;
  return function () {
    a |= 0;
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function clamp(v, lo, hi) {
  return Math.max(lo, Math.min(hi, v));
}

function smoothstep(e0, e1, x) {
  const t = clamp((x - e0) / Math.max(1e-6, e1 - e0), 0, 1);
  return t * t * (3 - 2 * t);
}

function smootherstep(e0, e1, x) {
  const t = clamp((x - e0) / Math.max(1e-6, e1 - e0), 0, 1);
  return t * t * t * (t * (t * 6 - 15) + 10);
}

function makeContactShadowTexture() {
  const c = document.createElement("canvas");
  c.width = 512;
  c.height = 512;
  const ctx = c.getContext("2d");
  const g = ctx.createRadialGradient(256, 256, 28, 256, 256, 245);
  g.addColorStop(0, "rgba(0, 0, 0, 0.82)");
  g.addColorStop(0.48, "rgba(0, 0, 0, 0.46)");
  g.addColorStop(0.78, "rgba(0, 0, 0, 0.12)");
  g.addColorStop(1, "rgba(0, 0, 0, 0)");
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, 512, 512);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeGaugeDialTexture() {
  const c = document.createElement("canvas");
  c.width = 512;
  c.height = 512;
  const ctx = c.getContext("2d");

  ctx.fillStyle = "#F6EFE4";
  ctx.beginPath();
  ctx.arc(256, 256, 246, 0, Math.PI * 2);
  ctx.fill();

  // Subtle inner ring
  ctx.strokeStyle = "#C8B8A2";
  ctx.lineWidth = 6;
  ctx.beginPath();
  ctx.arc(256, 256, 224, 0, Math.PI * 2);
  ctx.stroke();

  // Optimal 8-10 bar espresso arc (angles mapped from 0..12 bar over 240 deg)
  const startAngle = (150 * Math.PI) / 180;
  const totalSweep = (240 * Math.PI) / 180;
  const a8 = startAngle + (8 / 12) * totalSweep;
  const a10 = startAngle + (10 / 12) * totalSweep;
  ctx.strokeStyle = "#D97724";
  ctx.lineWidth = 26;
  ctx.beginPath();
  ctx.arc(256, 256, 186, a8, a10);
  ctx.stroke();

  // Danger 10-12 bar zone
  const a12 = startAngle + totalSweep;
  ctx.strokeStyle = "#B8332A";
  ctx.lineWidth = 18;
  ctx.beginPath();
  ctx.arc(256, 256, 186, a10, a12);
  ctx.stroke();

  // Ticks 0..12
  for (let i = 0; i <= 24; i++) {
    const frac = i / 24;
    const ang = startAngle + frac * totalSweep;
    const isMajor = i % 2 === 0;
    const r0 = isMajor ? 156 : 172;
    const r1 = 204;
    ctx.strokeStyle = "#231A15";
    ctx.lineWidth = isMajor ? 7 : 3.5;
    ctx.beginPath();
    ctx.moveTo(256 + Math.cos(ang) * r0, 256 + Math.sin(ang) * r0);
    ctx.lineTo(256 + Math.cos(ang) * r1, 256 + Math.sin(ang) * r1);
    ctx.stroke();
  }

  ctx.fillStyle = "#231A15";
  ctx.font = "bold 36px sans-serif";
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  for (const val of [0, 3, 6, 9, 12]) {
    const ang = startAngle + (val / 12) * totalSweep;
    const rx = 256 + Math.cos(ang) * 122;
    const ry = 256 + Math.sin(ang) * 122;
    ctx.fillText(String(val), rx, ry);
  }

  ctx.fillStyle = "#7A5230";
  ctx.font = "bold 30px monospace";
  ctx.fillText("BAR", 256, 338);

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeCoffeePuckTexture() {
  const c = document.createElement("canvas");
  c.width = 256;
  c.height = 256;
  const ctx = c.getContext("2d");
  ctx.fillStyle = "#2E190E";
  ctx.fillRect(0, 0, 256, 256);
  const rng = mulberry32(4099);
  for (let i = 0; i < 4500; i++) {
    const x = rng() * 256;
    const y = rng() * 256;
    const r = 0.7 + rng() * 1.8;
    const shade = rng();
    ctx.fillStyle =
      shade < 0.35
        ? "#1B0D06"
        : shade < 0.75
          ? "#3B2113"
          : "#56321E";
    ctx.beginPath();
    ctx.arc(x, y, r, 0, Math.PI * 2);
    ctx.fill();
  }
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = THREE.RepeatWrapping;
  tex.wrapT = THREE.RepeatWrapping;
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeCremaTexture() {
  const c = document.createElement("canvas");
  c.width = 512;
  c.height = 512;
  const ctx = c.getContext("2d");
  const g = ctx.createRadialGradient(256, 256, 12, 256, 256, 250);
  g.addColorStop(0, "#E7A858");
  g.addColorStop(0.45, "#CE8235");
  g.addColorStop(0.8, "#9E561D");
  g.addColorStop(1, "#69320E");
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, 512, 512);

  // Tiger-stripe crema swirls + microbubbles
  const rng = mulberry32(9917);
  for (let i = 0; i < 220; i++) {
    const ang = rng() * Math.PI * 2;
    const rad = 25 + rng() * 205;
    const x = 256 + Math.cos(ang) * rad;
    const y = 256 + Math.sin(ang) * rad;
    ctx.fillStyle =
      rng() > 0.45 ? "rgba(246, 194, 122, 0.28)" : "rgba(78, 34, 10, 0.26)";
    ctx.beginPath();
    ctx.ellipse(x, y, 6 + rng() * 18, 2 + rng() * 6, ang + 0.6, 0, Math.PI * 2);
    ctx.fill();
  }
  for (let i = 0; i < 380; i++) {
    const ang = rng() * Math.PI * 2;
    const rad = rng() * 230;
    const x = 256 + Math.cos(ang) * rad;
    const y = 256 + Math.sin(ang) * rad;
    ctx.fillStyle = "rgba(255, 224, 172, 0.35)";
    ctx.beginPath();
    ctx.arc(x, y, 0.9 + rng() * 2.4, 0, Math.PI * 2);
    ctx.fill();
  }
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeRoundedBoxGeometry(w, h, d, radius = 0.08) {
  const shape = new THREE.Shape();
  const hw = w / 2 - radius;
  const hd = d / 2 - radius;
  shape.moveTo(-hw, -hd - radius);
  shape.lineTo(hw, -hd - radius);
  shape.quadraticCurveTo(hw + radius, -hd - radius, hw + radius, -hd);
  shape.lineTo(hw + radius, hd);
  shape.quadraticCurveTo(hw + radius, hd + radius, hw, hd + radius);
  shape.lineTo(-hw, hd + radius);
  shape.quadraticCurveTo(-hw - radius, hd + radius, -hw - radius, hd);
  shape.lineTo(-hw - radius, -hd);
  shape.quadraticCurveTo(-hw - radius, -hd - radius, -hw, -hd - radius);

  const geo = new THREE.ExtrudeGeometry(shape, {
    depth: h,
    bevelEnabled: true,
    bevelSegments: 4,
    steps: 1,
    bevelSize: 0.025,
    bevelThickness: 0.025,
  });
  geo.rotateX(-Math.PI / 2);
  geo.center();
  return geo;
}

export function createEspressoScene(canvas, onOverlayProject) {
  const WIDTH = 1920;
  const HEIGHT = 1080;

  const renderer = new THREE.WebGLRenderer({
    canvas,
    alpha: true,
    antialias: true,
    powerPreference: "high-performance",
  });
  renderer.setSize(WIDTH, HEIGHT, false);
  renderer.setPixelRatio(1);
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.12;

  const scene = new THREE.Scene();

  // Studio IBL environment (roughness >= 0.42 & moderate env intensity per 3d.md)
  const pmrem = new THREE.PMREMGenerator(renderer);
  const envTex = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
  scene.environment = envTex;
  scene.environmentIntensity = 0.52;

  const camera = new THREE.PerspectiveCamera(34, WIDTH / HEIGHT, 0.1, 60);

  // Warm key, cool cyan rim, subtle underfill + internal boiler & cup accent lights
  const keyLight = new THREE.DirectionalLight(0xffe4c2, 2.55);
  keyLight.position.set(4.2, 6.2, 4.8);
  scene.add(keyLight);

  const rimLight = new THREE.DirectionalLight(0x6ecbff, 1.45);
  rimLight.position.set(-5.0, 4.0, -3.6);
  scene.add(rimLight);

  const fillLight = new THREE.HemisphereLight(0xffdfc2, 0x1a1412, 0.65);
  scene.add(fillLight);

  const boilerGlowLight = new THREE.PointLight(0xff591c, 0.4, 2.8, 1.6);
  boilerGlowLight.position.set(-0.04, 1.72, 0.08);
  scene.add(boilerGlowLight);

  const cupWarmLight = new THREE.PointLight(0xffb562, 0.85, 2.4, 1.5);
  cupWarmLight.position.set(0.25, 1.05, 1.15);
  scene.add(cupWarmLight);

  // Materials
  const matInox = new THREE.MeshStandardMaterial({
    color: 0xc9cfd6,
    metalness: 0.86,
    roughness: 0.44,
  });
  const matChrome = new THREE.MeshStandardMaterial({
    color: 0xdce2e8,
    metalness: 0.9,
    roughness: 0.36,
  });
  const matDarkChassis = new THREE.MeshStandardMaterial({
    color: 0x1d1714,
    metalness: 0.55,
    roughness: 0.52,
  });
  const matInteriorWall = new THREE.MeshStandardMaterial({
    color: 0x161210,
    metalness: 0.48,
    roughness: 0.62,
    side: THREE.DoubleSide,
  });
  const matBrass = new THREE.MeshStandardMaterial({
    color: 0xd89b42,
    metalness: 0.84,
    roughness: 0.42,
  });
  const matCopper = new THREE.MeshStandardMaterial({
    color: 0xd97543,
    metalness: 0.86,
    roughness: 0.4,
    emissive: new THREE.Color(0xff3d08),
    emissiveIntensity: 0.04,
  });
  const matHeater = new THREE.MeshStandardMaterial({
    color: 0x5c2b1e,
    metalness: 0.5,
    roughness: 0.46,
    emissive: new THREE.Color(0xff4712),
    emissiveIntensity: 0.15,
  });
  const matSolenoid = new THREE.MeshStandardMaterial({
    color: 0xc83728,
    metalness: 0.25,
    roughness: 0.48,
  });
  const matWalnut = new THREE.MeshStandardMaterial({
    color: 0x4f2b18,
    metalness: 0.08,
    roughness: 0.56,
  });
  const matAcrylic = new THREE.MeshPhysicalMaterial({
    color: 0xcfefff,
    metalness: 0.0,
    roughness: 0.18,
    transparent: true,
    opacity: 0.26,
    depthWrite: false,
    side: THREE.DoubleSide,
  });
  const matWater = new THREE.MeshStandardMaterial({
    color: 0x2cbdf8,
    metalness: 0.1,
    roughness: 0.24,
    emissive: new THREE.Color(0x0b6fa4),
    emissiveIntensity: 0.32,
    transparent: true,
    opacity: 0.66,
  });
  const matTubeGlass = new THREE.MeshStandardMaterial({
    color: 0x9ed8f5,
    metalness: 0.15,
    roughness: 0.3,
    transparent: true,
    opacity: 0.28,
    depthWrite: false,
  });
  const matCutawayShell = new THREE.MeshStandardMaterial({
    color: 0xc8cfd6,
    metalness: 0.85,
    roughness: 0.44,
    transparent: true,
    opacity: 1.0,
    side: THREE.DoubleSide,
  });
  const matPuck = new THREE.MeshStandardMaterial({
    map: makeCoffeePuckTexture(),
    color: 0xffffff,
    metalness: 0.04,
    roughness: 0.88,
  });
  const matPorcelain = new THREE.MeshStandardMaterial({
    color: 0xf6efe6,
    metalness: 0.04,
    roughness: 0.28,
    side: THREE.DoubleSide,
  });
  const matEspressoStream = new THREE.MeshStandardMaterial({
    color: 0x2c1307,
    metalness: 0.15,
    roughness: 0.22,
    emissive: new THREE.Color(0x4f2109),
    emissiveIntensity: 0.25,
  });
  const matCrema = new THREE.MeshStandardMaterial({
    map: makeCremaTexture(),
    color: 0xffffff,
    metalness: 0.06,
    roughness: 0.36,
    emissive: new THREE.Color(0x52280a),
    emissiveIntensity: 0.18,
  });

  // Root assembly shifted cleanly to right half of 16:9 stage so left HUD column never collides with handle or tray
  const rootGroup = new THREE.Group();
  rootGroup.position.set(0.56, -0.06, 0);
  scene.add(rootGroup);

  // 1. Studio Plinth + Contact Shadow
  const plinth = new THREE.Mesh(
    new THREE.CylinderGeometry(2.55, 2.7, 0.08, 72),
    new THREE.MeshStandardMaterial({
      color: 0x15100d,
      metalness: 0.35,
      roughness: 0.68,
    }),
  );
  plinth.position.y = -0.04;
  rootGroup.add(plinth);

  const plinthRing = new THREE.Mesh(
    new THREE.RingGeometry(2.38, 2.42, 72),
    new THREE.MeshBasicMaterial({
      color: 0xd89b42,
      transparent: true,
      opacity: 0.24,
      side: THREE.DoubleSide,
    }),
  );
  plinthRing.rotation.x = -Math.PI / 2;
  plinthRing.position.y = 0.002;
  rootGroup.add(plinthRing);

  const shadowPlane = new THREE.Mesh(
    new THREE.PlaneGeometry(3.5, 3.6),
    new THREE.MeshBasicMaterial({
      map: makeContactShadowTexture(),
      transparent: true,
      opacity: 0.92,
      depthWrite: false,
    }),
  );
  shadowPlane.rotation.x = -Math.PI / 2;
  shadowPlane.position.set(0, 0.004, 0.08);
  rootGroup.add(shadowPlane);

  // 2. Machine Base, Feet & Drip Tray
  const footGeo = new THREE.CylinderGeometry(0.11, 0.09, 0.09, 24);
  for (const [fx, fz] of [
    [-0.82, -0.92],
    [0.82, -0.92],
    [-0.82, 0.88],
    [0.82, 0.88],
  ]) {
    const foot = new THREE.Mesh(footGeo, matBrass);
    foot.position.set(fx, 0.045, fz);
    rootGroup.add(foot);
  }

  const baseChassis = new THREE.Mesh(
    makeRoundedBoxGeometry(2.04, 0.28, 2.18, 0.1),
    matDarkChassis,
  );
  baseChassis.position.set(0, 0.22, -0.02);
  rootGroup.add(baseChassis);

  // Front Stainless Drip Tray Box
  const dripTray = new THREE.Mesh(
    makeRoundedBoxGeometry(1.94, 0.24, 0.76, 0.07),
    matInox,
  );
  dripTray.position.set(0, 0.24, 0.78);
  rootGroup.add(dripTray);

  const dripGrille = new THREE.Mesh(
    makeRoundedBoxGeometry(1.82, 0.025, 0.64, 0.04),
    matChrome,
  );
  dripGrille.position.set(0, 0.37, 0.78);
  rootGroup.add(dripGrille);

  // Slotted dark vents on drip grille
  const slotGeo = new THREE.BoxGeometry(0.032, 0.03, 0.44);
  for (let i = -6; i <= 6; i++) {
    const slot = new THREE.Mesh(slotGeo, matDarkChassis);
    slot.position.set(i * 0.12, 0.372, 0.78);
    rootGroup.add(slot);
  }

  // 3. Structural Machine Frame (Back, Left Wall, Internal Partition, Top Cup Warmer)
  const backWall = new THREE.Mesh(
    new THREE.BoxGeometry(2.0, 2.34, 0.08),
    matInox,
  );
  backWall.position.set(0, 1.52, -1.04);
  rootGroup.add(backWall);

  const leftWall = new THREE.Mesh(
    new THREE.BoxGeometry(0.08, 2.34, 1.48),
    matInox,
  );
  leftWall.position.set(-0.96, 1.52, -0.34);
  rootGroup.add(leftWall);

  const innerBackBaffle = new THREE.Mesh(
    new THREE.BoxGeometry(1.86, 2.24, 0.04),
    matInteriorWall,
  );
  innerBackBaffle.position.set(0, 1.5, -0.46);
  rootGroup.add(innerBackBaffle);

  // Upper Front Fascia (holds Manometer + E61 Group Head)
  const upperFascia = new THREE.Mesh(
    makeRoundedBoxGeometry(1.98, 0.74, 0.36, 0.06),
    matInox,
  );
  upperFascia.position.set(0, 2.32, 0.36);
  rootGroup.add(upperFascia);

  // Lower recessed front splash wall (left half solid so interior right side stays visible!)
  const lowerSplashLeft = new THREE.Mesh(
    new THREE.BoxGeometry(0.88, 1.62, 0.05),
    matDarkChassis,
  );
  lowerSplashLeft.position.set(-0.52, 1.16, 0.38);
  rootGroup.add(lowerSplashLeft);

  // Top Crown + Chrome Cup-Warmer Rail
  const topDeck = new THREE.Mesh(
    makeRoundedBoxGeometry(2.04, 0.09, 1.64, 0.08),
    matInox,
  );
  topDeck.position.set(0, 2.71, -0.26);
  rootGroup.add(topDeck);

  const railPostGeo = new THREE.CylinderGeometry(0.025, 0.025, 0.14, 16);
  for (const [px, pz] of [
    [-0.86, -0.92],
    [0.86, -0.92],
    [-0.86, 0.02],
    [0.86, 0.02],
  ]) {
    const post = new THREE.Mesh(railPostGeo, matChrome);
    post.position.set(px, 2.82, pz);
    rootGroup.add(post);
  }
  const railBarBack = new THREE.Mesh(
    new THREE.CylinderGeometry(0.02, 0.02, 1.74, 16),
    matChrome,
  );
  railBarBack.rotation.z = Math.PI / 2;
  railBarBack.position.set(0, 2.88, -0.92);
  rootGroup.add(railBarBack);

  // Cutaway Right & Lower-Right Shell (slides & turns translucent to reveal internals)
  const cutawayGroup = new THREE.Group();
  rootGroup.add(cutawayGroup);

  const rightShell = new THREE.Mesh(
    new THREE.BoxGeometry(0.07, 2.32, 1.58),
    matCutawayShell,
  );
  rightShell.position.set(0.965, 1.52, -0.28);
  cutawayGroup.add(rightShell);

  const frontRightSplash = new THREE.Mesh(
    new THREE.BoxGeometry(1.04, 1.62, 0.05),
    matCutawayShell,
  );
  frontRightSplash.position.set(0.44, 1.16, 0.38);
  cutawayGroup.add(frontRightSplash);

  const rightShellEdges = new THREE.LineSegments(
    new THREE.EdgesGeometry(rightShell.geometry),
    new THREE.LineBasicMaterial({
      color: 0xe5a962,
      transparent: true,
      opacity: 0.0,
    }),
  );
  rightShellEdges.position.copy(rightShell.position);
  cutawayGroup.add(rightShellEdges);

  // 4. Analog Pressure Manometer on Upper Fascia
  const gaugeGroup = new THREE.Group();
  gaugeGroup.position.set(-0.52, 2.34, 0.585);
  rootGroup.add(gaugeGroup);

  const gaugeBacking = new THREE.Mesh(
    new THREE.CylinderGeometry(0.205, 0.205, 0.03, 48),
    matDarkChassis,
  );
  gaugeBacking.rotation.x = Math.PI / 2;
  gaugeBacking.position.z = -0.012;
  gaugeGroup.add(gaugeBacking);

  const gaugeBezel = new THREE.Mesh(
    new THREE.TorusGeometry(0.21, 0.026, 20, 48),
    matBrass,
  );
  gaugeBezel.position.z = 0.01;
  gaugeGroup.add(gaugeBezel);

  const gaugeFace = new THREE.Mesh(
    new THREE.CircleGeometry(0.196, 48),
    new THREE.MeshBasicMaterial({ map: makeGaugeDialTexture() }),
  );
  gaugeFace.position.z = 0.006;
  gaugeGroup.add(gaugeFace);

  const gaugeNeedlePivot = new THREE.Group();
  gaugeNeedlePivot.position.z = 0.022;
  gaugeGroup.add(gaugeNeedlePivot);

  const needleMesh = new THREE.Mesh(
    new THREE.BoxGeometry(0.016, 0.155, 0.008),
    new THREE.MeshBasicMaterial({ color: 0xc92a1d }),
  );
  needleMesh.position.y = 0.052;
  gaugeNeedlePivot.add(needleMesh);

  const needleCap = new THREE.Mesh(
    new THREE.CylinderGeometry(0.026, 0.026, 0.018, 20),
    matBrass,
  );
  needleCap.rotation.x = Math.PI / 2;
  gaugeNeedlePivot.add(needleCap);

  // Power Toggle + Pilot Amber Lamp on right side of fascia
  const pilotLampMat = new THREE.MeshStandardMaterial({
    color: 0xffa033,
    emissive: new THREE.Color(0xff8c1a),
    emissiveIntensity: 1.8,
    roughness: 0.25,
  });
  const pilotLamp = new THREE.Mesh(
    new THREE.SphereGeometry(0.036, 20, 20),
    pilotLampMat,
  );
  pilotLamp.position.set(0.62, 2.42, 0.55);
  rootGroup.add(pilotLamp);

  const brewSwitch = new THREE.Mesh(
    new THREE.CylinderGeometry(0.022, 0.032, 0.14, 16),
    matChrome,
  );
  brewSwitch.rotation.x = Math.PI / 3;
  brewSwitch.position.set(0.62, 2.23, 0.58);
  rootGroup.add(brewSwitch);

  // 5. STAGE 1: Rear Water Tank (20 °C) + Vibratory Brass Pump (9 BAR)
  const tankShell = new THREE.Mesh(
    new THREE.BoxGeometry(1.66, 1.98, 0.44),
    matAcrylic,
  );
  tankShell.position.set(0, 1.44, -0.75);
  rootGroup.add(tankShell);

  const tankEdges = new THREE.LineSegments(
    new THREE.EdgesGeometry(tankShell.geometry),
    new THREE.LineBasicMaterial({
      color: 0x67d4ff,
      transparent: true,
      opacity: 0.34,
    }),
  );
  tankEdges.position.copy(tankShell.position);
  rootGroup.add(tankEdges);

  const waterVolume = new THREE.Mesh(
    new THREE.BoxGeometry(1.58, 1.62, 0.38),
    matWater,
  );
  waterVolume.position.set(0, 1.28, -0.75);
  rootGroup.add(waterVolume);

  // Vibratory Brass Pump Assembly (Lower-Right Interior)
  const pumpGroup = new THREE.Group();
  pumpGroup.position.set(0.36, 0.68, -0.06);
  rootGroup.add(pumpGroup);

  // Red electromagnetic solenoid block
  const solenoidBlock = new THREE.Mesh(
    makeRoundedBoxGeometry(0.38, 0.34, 0.36, 0.04),
    matSolenoid,
  );
  pumpGroup.add(solenoidBlock);

  // Brass pump barrel (cutaway front window to show oscillating piston!)
  const pumpBarrel = new THREE.Mesh(
    new THREE.CylinderGeometry(
      0.115,
      0.115,
      0.56,
      32,
      1,
      false,
      Math.PI * 0.35,
      Math.PI * 1.35,
    ),
    new THREE.MeshStandardMaterial({
      color: 0xd89b42,
      metalness: 0.84,
      roughness: 0.4,
      side: THREE.DoubleSide,
    }),
  );
  pumpBarrel.rotation.z = Math.PI / 2;
  pumpBarrel.position.x = -0.02;
  pumpGroup.add(pumpBarrel);

  // Reciprocating Stainless Piston inside Pump
  const pumpPiston = new THREE.Mesh(
    new THREE.CylinderGeometry(0.078, 0.078, 0.22, 24),
    matChrome,
  );
  pumpPiston.rotation.z = Math.PI / 2;
  pumpGroup.add(pumpPiston);

  // Pump spring rings
  const pumpSpringGroup = new THREE.Group();
  pumpGroup.add(pumpSpringGroup);
  for (let i = 0; i < 6; i++) {
    const coil = new THREE.Mesh(
      new THREE.TorusGeometry(0.072, 0.012, 10, 24),
      matChrome,
    );
    coil.rotation.y = Math.PI / 2;
    coil.position.x = -0.22 + i * 0.032;
    pumpSpringGroup.add(coil);
  }

  // Brass end fittings + mounting bracket
  const pumpFittingIn = new THREE.Mesh(
    new THREE.CylinderGeometry(0.065, 0.065, 0.14, 20),
    matBrass,
  );
  pumpFittingIn.rotation.z = Math.PI / 2;
  pumpFittingIn.position.x = 0.3;
  pumpGroup.add(pumpFittingIn);

  const pumpFittingOut = new THREE.Mesh(
    new THREE.CylinderGeometry(0.065, 0.065, 0.16, 20),
    matBrass,
  );
  pumpFittingOut.position.set(-0.24, 0.14, 0);
  pumpGroup.add(pumpFittingOut);

  // 6. STAGE 2: Cutaway PID Boiler & 5-Turn Copper Heat Exchanger Helix (93 °C)
  const boilerCenter = new THREE.Vector3(-0.04, 1.68, -0.06);
  const boilerGroup = new THREE.Group();
  boilerGroup.position.copy(boilerCenter);
  rootGroup.add(boilerGroup);

  // Open cutaway cylindrical vessel (open toward front-right camera!)
  const boilerShell = new THREE.Mesh(
    new THREE.CylinderGeometry(
      0.44,
      0.44,
      1.04,
      48,
      1,
      false,
      Math.PI * 0.56,
      Math.PI * 1.42,
    ),
    new THREE.MeshStandardMaterial({
      color: 0xc9964c,
      metalness: 0.8,
      roughness: 0.44,
      side: THREE.DoubleSide,
    }),
  );
  boilerGroup.add(boilerShell);

  // Cutaway wall thickness rim highlights
  const boilerTopFlange = new THREE.Mesh(
    new THREE.CylinderGeometry(0.47, 0.47, 0.065, 48),
    matBrass,
  );
  boilerTopFlange.position.y = 0.53;
  boilerGroup.add(boilerTopFlange);

  const boilerBotFlange = new THREE.Mesh(
    new THREE.CylinderGeometry(0.47, 0.47, 0.065, 48),
    matBrass,
  );
  boilerBotFlange.position.y = -0.53;
  boilerGroup.add(boilerBotFlange);

  // Bolts on boiler top flange
  for (let i = 0; i < 8; i++) {
    const a = (i / 8) * Math.PI * 2;
    const bolt = new THREE.Mesh(
      new THREE.CylinderGeometry(0.026, 0.026, 0.04, 6),
      matChrome,
    );
    bolt.position.set(Math.cos(a) * 0.39, 0.57, Math.sin(a) * 0.39);
    boilerGroup.add(bolt);
  }

  // Central U-shaped PID Heating Element (glows hot orange!)
  const heaterPts = [
    new THREE.Vector3(-0.09, -0.48, -0.04),
    new THREE.Vector3(-0.09, 0.34, -0.04),
    new THREE.Vector3(0.0, 0.42, 0.0),
    new THREE.Vector3(0.09, 0.34, 0.04),
    new THREE.Vector3(0.09, -0.48, 0.04),
  ];
  const heaterCurve = new THREE.CatmullRomCurve3(heaterPts);
  const heaterMesh = new THREE.Mesh(
    new THREE.TubeGeometry(heaterCurve, 64, 0.032, 16, false),
    matHeater,
  );
  boilerGroup.add(heaterMesh);

  // 5-Turn Helical Copper Coil inside Boiler
  const helixWorldPts = [];
  const helixLocalPts = [];
  const turns = 4.75;
  const helixSamples = 72;
  for (let i = 0; i <= helixSamples; i++) {
    const u = i / helixSamples;
    const ang = u * turns * Math.PI * 2 + 0.4;
    const rad = 0.27;
    const ly = -0.42 + u * 0.84;
    const lx = Math.cos(ang) * rad;
    const lz = Math.sin(ang) * rad;
    helixLocalPts.push(new THREE.Vector3(lx, ly, lz));
    helixWorldPts.push(
      new THREE.Vector3(
        boilerCenter.x + lx,
        boilerCenter.y + ly,
        boilerCenter.z + lz,
      ),
    );
  }
  const helixCurveLocal = new THREE.CatmullRomCurve3(helixLocalPts);
  const copperHelixMesh = new THREE.Mesh(
    new THREE.TubeGeometry(helixCurveLocal, 180, 0.038, 18, false),
    matCopper,
  );
  boilerGroup.add(copperHelixMesh);

  // 7. STAGE 3: Chrome E61 Group Head, Dispersion Screen, Cutaway Portafilter & 18 g Puck
  const groupX = 0.02;
  const groupZ = 0.76;

  // Chrome neck connecting upper fascia to group head
  const groupBridge = new THREE.Mesh(
    new THREE.CylinderGeometry(0.18, 0.18, 0.38, 32),
    matChrome,
  );
  groupBridge.rotation.x = Math.PI / 2;
  groupBridge.position.set(groupX, 1.84, 0.56);
  rootGroup.add(groupBridge);

  // Stepped E61 Chrome Bell
  const e61TopHex = new THREE.Mesh(
    new THREE.CylinderGeometry(0.24, 0.26, 0.18, 6),
    matChrome,
  );
  e61TopHex.position.set(groupX, 1.98, groupZ);
  rootGroup.add(e61TopHex);

  const e61Body = new THREE.Mesh(
    new THREE.CylinderGeometry(0.31, 0.31, 0.28, 40),
    matChrome,
  );
  e61Body.position.set(groupX, 1.76, groupZ);
  rootGroup.add(e61Body);

  // Perforated Stainless Shower Dispersion Screen
  const showerScreen = new THREE.Mesh(
    new THREE.CylinderGeometry(0.25, 0.25, 0.025, 36),
    new THREE.MeshStandardMaterial({
      color: 0x9aa4b0,
      metalness: 0.88,
      roughness: 0.35,
    }),
  );
  showerScreen.position.set(groupX, 1.6, groupZ);
  rootGroup.add(showerScreen);

  // Portafilter Assembly (rotates slightly to lock into group head!)
  const portafilterGroup = new THREE.Group();
  portafilterGroup.position.set(groupX, 1.47, groupZ);
  rootGroup.add(portafilterGroup);

  // Cutaway Chrome Portafilter Bowl (open front 120° window so 18g Coffee Puck is clearly visible!)
  const pfBowl = new THREE.Mesh(
    new THREE.CylinderGeometry(
      0.295,
      0.245,
      0.24,
      44,
      1,
      false,
      Math.PI * 0.36,
      Math.PI * 1.36,
    ),
    new THREE.MeshStandardMaterial({
      color: 0xd6dce2,
      metalness: 0.9,
      roughness: 0.36,
      side: THREE.DoubleSide,
    }),
  );
  portafilterGroup.add(pfBowl);

  // Inner Stainless Filter Basket Rim
  const basketRim = new THREE.Mesh(
    new THREE.TorusGeometry(0.285, 0.018, 14, 44),
    matChrome,
  );
  basketRim.rotation.x = Math.PI / 2;
  basketRim.position.y = 0.115;
  portafilterGroup.add(basketRim);

  // 18g Finely Ground Compacted Coffee Puck inside cutaway basket
  const coffeePuck = new THREE.Mesh(
    new THREE.CylinderGeometry(0.262, 0.248, 0.115, 40),
    matPuck,
  );
  coffeePuck.position.y = 0.005;
  portafilterGroup.add(coffeePuck);

  // Portafilter Handle (angled toward front-left so cutaway front-right stays unobstructed!)
  const handleArm = new THREE.Group();
  handleArm.rotation.y = -0.52;
  portafilterGroup.add(handleArm);

  const handleNeck = new THREE.Mesh(
    new THREE.CylinderGeometry(0.036, 0.044, 0.24, 20),
    matChrome,
  );
  handleNeck.rotation.x = Math.PI / 2 + 0.12;
  handleNeck.position.set(0, 0.01, 0.36);
  handleArm.add(handleNeck);

  const walnutGrip = new THREE.Mesh(
    new THREE.CylinderGeometry(0.068, 0.046, 0.62, 28),
    matWalnut,
  );
  walnutGrip.rotation.x = Math.PI / 2 + 0.12;
  walnutGrip.position.set(0, -0.04, 0.76);
  handleArm.add(walnutGrip);

  const handlePommel = new THREE.Mesh(
    new THREE.SphereGeometry(0.067, 24, 18),
    matBrass,
  );
  handlePommel.position.set(0, -0.078, 1.07);
  handleArm.add(handlePommel);

  // Double Chrome Spout underneath Portafilter
  const spoutStem = new THREE.Mesh(
    new THREE.CylinderGeometry(0.065, 0.055, 0.11, 24),
    matChrome,
  );
  spoutStem.position.y = -0.16;
  portafilterGroup.add(spoutStem);

  const spoutCrossbar = new THREE.Mesh(
    new THREE.CylinderGeometry(0.036, 0.036, 0.21, 20),
    matChrome,
  );
  spoutCrossbar.rotation.z = Math.PI / 2;
  spoutCrossbar.position.y = -0.21;
  portafilterGroup.add(spoutCrossbar);

  for (const sx of [-0.085, 0.085]) {
    const tip = new THREE.Mesh(
      new THREE.CylinderGeometry(0.028, 0.022, 0.075, 18),
      matChrome,
    );
    tip.position.set(sx, -0.245, 0);
    portafilterGroup.add(tip);
  }

  // 8. STAGE 4: Thick-Walled Italian Porcelain Espresso Cup, Twin Streams, Crema & Steam
  const cupGroup = new THREE.Group();
  cupGroup.position.set(groupX, 0.385, groupZ);
  rootGroup.add(cupGroup);

  // Sculpted Lathe profile (outer wall -> rounded lip -> inner bowl)
  const cupPts = [
    new THREE.Vector2(0.0, 0.0),
    new THREE.Vector2(0.21, 0.0),
    new THREE.Vector2(0.235, 0.04),
    new THREE.Vector2(0.285, 0.22),
    new THREE.Vector2(0.325, 0.46),
    new THREE.Vector2(0.335, 0.53),
    new THREE.Vector2(0.312, 0.555),
    new THREE.Vector2(0.286, 0.53),
    new THREE.Vector2(0.252, 0.28),
    new THREE.Vector2(0.185, 0.08),
    new THREE.Vector2(0.0, 0.065),
  ];
  const cupMesh = new THREE.Mesh(
    new THREE.LatheGeometry(cupPts, 56),
    matPorcelain,
  );
  cupGroup.add(cupMesh);

  // Brass/Gold rim pinstripe around cup
  const cupGoldRim = new THREE.Mesh(
    new THREE.TorusGeometry(0.323, 0.008, 12, 56),
    matBrass,
  );
  cupGoldRim.rotation.x = Math.PI / 2;
  cupGoldRim.position.y = 0.525;
  cupGroup.add(cupGoldRim);

  // Porcelain Ear Handle
  const cupHandle = new THREE.Mesh(
    new THREE.TorusGeometry(0.125, 0.028, 16, 36, Math.PI * 1.18),
    matPorcelain,
  );
  cupHandle.rotation.z = -Math.PI / 2;
  cupHandle.position.set(0.305, 0.31, 0);
  cupGroup.add(cupHandle);

  // Rising Espresso Body + Golden Crema Top Disk inside Cup
  const espressoBody = new THREE.Mesh(
    new THREE.CylinderGeometry(0.27, 0.18, 0.36, 44),
    matEspressoStream,
  );
  espressoBody.position.y = 0.24;
  cupGroup.add(espressoBody);

  const cremaDisk = new THREE.Mesh(
    new THREE.CylinderGeometry(0.278, 0.27, 0.036, 48),
    matCrema,
  );
  cremaDisk.position.y = 0.42;
  cupGroup.add(cremaDisk);

  // Twin Pouring Espresso Streams (from spouts Y = 1.225 down into cup Y = 0.48)
  const streamLeft = new THREE.Mesh(
    new THREE.CylinderGeometry(0.017, 0.011, 0.78, 16),
    matEspressoStream,
  );
  streamLeft.position.set(groupX - 0.085, 0.84, groupZ);
  rootGroup.add(streamLeft);

  const streamRight = new THREE.Mesh(
    new THREE.CylinderGeometry(0.017, 0.011, 0.78, 16),
    matEspressoStream,
  );
  streamRight.position.set(groupX + 0.085, 0.84, groupZ);
  rootGroup.add(streamRight);

  // Deterministic Steam Wisps rising from hot crema
  const steamGroup = new THREE.Group();
  steamGroup.position.set(groupX, 0.92, groupZ);
  rootGroup.add(steamGroup);

  const steamWisps = [];
  const steamMat = new THREE.MeshBasicMaterial({
    color: 0xfff3e4,
    transparent: true,
    opacity: 0.0,
    depthWrite: false,
  });
  for (let i = 0; i < 14; i++) {
    const puff = new THREE.Mesh(
      new THREE.SphereGeometry(0.048 + (i % 3) * 0.016, 14, 14),
      steamMat.clone(),
    );
    steamGroup.add(puff);
    steamWisps.push({
      mesh: puff,
      phase: i / 14,
      ang: i * 2.15,
      rad: 0.04 + (i % 4) * 0.03,
    });
  }

  // 9. Connecting Hydraulic Pipes + 140 Deterministic Flowing Fluid Droplets
  const intakeCurve = new THREE.CatmullRomCurve3([
    new THREE.Vector3(0.55, 0.56, -0.68),
    new THREE.Vector3(0.68, 0.56, -0.35),
    new THREE.Vector3(0.66, 0.68, -0.06),
  ]);
  rootGroup.add(
    new THREE.Mesh(
      new THREE.TubeGeometry(intakeCurve, 36, 0.034, 14, false),
      matTubeGlass,
    ),
  );

  const pumpToBoilerCurve = new THREE.CatmullRomCurve3([
    new THREE.Vector3(0.12, 0.82, -0.06),
    new THREE.Vector3(0.14, 1.08, -0.06),
    helixWorldPts[0].clone(),
  ]);
  rootGroup.add(
    new THREE.Mesh(
      new THREE.TubeGeometry(pumpToBoilerCurve, 36, 0.032, 14, false),
      matTubeGlass,
    ),
  );

  const boilerToGroupCurve = new THREE.CatmullRomCurve3([
    helixWorldPts[helixWorldPts.length - 1].clone(),
    new THREE.Vector3(-0.02, 2.24, 0.06),
    new THREE.Vector3(groupX, 2.16, 0.44),
    new THREE.Vector3(groupX, 1.88, groupZ),
    new THREE.Vector3(groupX, 1.62, groupZ),
  ]);
  rootGroup.add(
    new THREE.Mesh(
      new THREE.TubeGeometry(boilerToGroupCurve, 48, 0.032, 14, false),
      matTubeGlass,
    ),
  );

  // Full continuous fluid path for InstancedMesh particles (Tank -> Pump -> Helix -> Group -> Puck)
  const masterFlowPts = [
    new THREE.Vector3(0.55, 0.92, -0.72),
    ...intakeCurve.getPoints(12),
    new THREE.Vector3(0.36, 0.68, -0.06),
    ...pumpToBoilerCurve.getPoints(10),
    ...helixWorldPts,
    ...boilerToGroupCurve.getPoints(16),
    new THREE.Vector3(groupX, 1.48, groupZ),
    new THREE.Vector3(groupX, 1.32, groupZ),
  ];
  const masterFlowCurve = new THREE.CatmullRomCurve3(masterFlowPts);

  const PARTICLE_COUNT = 136;
  const dropletGeo = new THREE.SphereGeometry(0.026, 12, 12);
  const dropletMat = new THREE.MeshStandardMaterial({
    color: 0xffffff,
    roughness: 0.2,
    metalness: 0.08,
    emissive: new THREE.Color(0x222222),
    emissiveIntensity: 0.45,
  });
  const droplets = new THREE.InstancedMesh(
    dropletGeo,
    dropletMat,
    PARTICLE_COUNT,
  );
  droplets.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
  rootGroup.add(droplets);

  const dummy = new THREE.Object3D();
  const cCold = new THREE.Color(0x38bdf8);
  const cWarm = new THREE.Color(0xfbbf24);
  const cHot = new THREE.Color(0xff5722);
  const cCoffee = new THREE.Color(0xc97b32);
  const tmpColor = new THREE.Color();
  const tmpPos = new THREE.Vector3();

  // Shower droplets under dispersion screen (Beat 3 pre-infusion & 9 bar percolation)
  const SHOWER_COUNT = 36;
  const showerMesh = new THREE.InstancedMesh(
    new THREE.SphereGeometry(0.016, 10, 10),
    new THREE.MeshBasicMaterial({ color: 0xff8a3d }),
    SHOWER_COUNT,
  );
  showerMesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
  rootGroup.add(showerMesh);

  // 3D Callout Anchors in World Space
  const anchors = {
    pump: new THREE.Vector3(0.36, 0.68, 0.08),
    boiler: new THREE.Vector3(0.14, 1.72, 0.18),
    puck: new THREE.Vector3(groupX + 0.04, 1.48, groupZ + 0.16),
    cup: new THREE.Vector3(groupX + 0.05, 0.76, groupZ + 0.22),
  };

  // Camera Choreography Keyframes across [0, 15]s
  // rootGroup is at X = +0.56, so camera looks cleanly with full vertical headroom & left HUD separation
  const camKeys = [
    {
      t: 0.0,
      pos: new THREE.Vector3(3.25, 2.35, 4.95),
      look: new THREE.Vector3(-0.18, 1.38, 0.02),
    },
    {
      t: 1.15,
      pos: new THREE.Vector3(2.95, 1.42, 3.25),
      look: new THREE.Vector3(0.22, 0.88, -0.16),
    },
    {
      t: 3.55,
      pos: new THREE.Vector3(2.78, 1.34, 3.05),
      look: new THREE.Vector3(0.24, 0.86, -0.14),
    },
    {
      t: 4.55,
      pos: new THREE.Vector3(2.68, 2.08, 3.15),
      look: new THREE.Vector3(0.05, 1.72, -0.02),
    },
    {
      t: 7.35,
      pos: new THREE.Vector3(2.52, 2.02, 3.02),
      look: new THREE.Vector3(0.06, 1.7, 0.02),
    },
    {
      t: 8.35,
      pos: new THREE.Vector3(2.08, 1.78, 2.96),
      look: new THREE.Vector3(0.08, 1.48, 0.62),
    },
    {
      t: 11.05,
      pos: new THREE.Vector3(1.96, 1.68, 2.86),
      look: new THREE.Vector3(0.08, 1.44, 0.66),
    },
    {
      t: 11.95,
      pos: new THREE.Vector3(2.05, 1.56, 2.76),
      look: new THREE.Vector3(0.12, 0.78, 0.68),
    },
    {
      t: 13.65,
      pos: new THREE.Vector3(3.18, 2.22, 4.65),
      look: new THREE.Vector3(-0.14, 1.34, 0.16),
    },
    {
      t: 15.0,
      pos: new THREE.Vector3(3.36, 2.3, 4.88),
      look: new THREE.Vector3(-0.18, 1.36, 0.12),
    },
  ];

  const camPos = new THREE.Vector3();
  const camLook = new THREE.Vector3();
  const projVec = new THREE.Vector3();

  function sampleCamera(t) {
    let i = 0;
    while (i < camKeys.length - 2 && t >= camKeys[i + 1].t) i++;
    const k0 = camKeys[i];
    const k1 = camKeys[i + 1];
    const u = smootherstep(k0.t, k1.t, t);
    camPos.lerpVectors(k0.pos, k1.pos, u);
    camLook.lerpVectors(k0.look, k1.look, u);
  }

  function renderAt(rawTime) {
    const t = clamp(rawTime, 0, 15);

    // 1. Rotate environment highlights subtly so metal gleams continuously (3d.md)
    scene.environmentRotation.y = 0.35 + t * 0.16;

    // Subtle poised turntable breath on rootGroup
    rootGroup.rotation.y = -0.16 + Math.sin(t * 0.28) * 0.04;

    // 2. Cutaway shell glides open early (t = 0.18..0.95s) so Beat 1 immediately reveals the 9 bar pump & tank!
    const cutOpen = smootherstep(0.18, 0.95, t);
    cutawayGroup.position.x = cutOpen * 0.68;
    cutawayGroup.position.z = cutOpen * 0.14;
    matCutawayShell.opacity = 1.0 - cutOpen * 0.95;
    rightShellEdges.material.opacity = cutOpen * 0.32;

    // 3. Physical state curves
    // Pressure rises 1 -> 9 bar from t=0.5..2.6s, dips slightly during pre-infusion 7.5..8.3s, holds 9 bar!
    const pumpRamp = smootherstep(0.45, 2.5, t);
    const preInfuseDip =
      smoothstep(7.45, 7.85, t) * (1 - smoothstep(8.15, 8.65, t)) * 0.32;
    const pressureBar =
      1.0 + pumpRamp * 8.0 * (1.0 - preInfuseDip) + Math.sin(t * 22) * 0.08 * pumpRamp;

    // Boiler temperature ramps 20 -> 93 °C across Beat 2 (t = 3.5..6.2s)
    const heatRamp = smootherstep(3.4, 6.2, t);
    matHeater.emissiveIntensity = 0.22 + heatRamp * 2.45;
    matCopper.emissiveIntensity = 0.06 + heatRamp * 0.44;
    boilerGlowLight.intensity = 0.45 + heatRamp * 2.5;

    // Analog Gauge Needle (0..12 bar over 240 deg: +120 deg down to -120 deg)
    const barFrac = clamp(pressureBar / 12, 0, 1);
    gaugeNeedlePivot.rotation.z =
      THREE.MathUtils.degToRad(120) - barFrac * THREE.MathUtils.degToRad(240);

    // Rear tank water level drops gently as water flows
    const tankDrain = smoothstep(0.6, 14.6, t);
    waterVolume.scale.y = 1.0 - tankDrain * 0.26;
    waterVolume.position.y = 1.28 - tankDrain * 0.21;

    // Vibratory Pump Piston Reciprocation
    const pumpActive = smoothstep(0.25, 0.9, t) * (1 - smoothstep(14.6, 15.0, t));
    const stroke = Math.sin(t * 44) * 0.058 * pumpActive;
    pumpPiston.position.x = 0.02 + stroke;
    pumpSpringGroup.scale.x = 1.0 + stroke * 2.2;

    // Portafilter Bayonet Lock Twist (locks firmly into place entering Beat 3!)
    const lockProgress = smootherstep(7.2, 7.85, t);
    handleArm.rotation.y = -0.82 + lockProgress * 0.36;

    // Coffee Puck Saturation (darkens & glistens under 9 bar hot water!)
    const saturation = smootherstep(7.7, 9.6, t);
    const puckShade = 1.0 - saturation * 0.38;
    matPuck.color.setRGB(puckShade, puckShade * 0.94, puckShade * 0.9);
    matPuck.roughness = 0.88 - saturation * 0.42;

    // 4. Deterministic Flowing Fluid Droplets along Master Hydraulic Spline
    const baseFlow = t * 0.12 + smoothstep(0.4, 1.8, t) * (t - 0.4) * 0.14;
    const frontReach = clamp(0.24 + smoothstep(0.2, 9.4, t) * 0.78, 0, 1);

    for (let i = 0; i < PARTICLE_COUNT; i++) {
      const u = ((i / PARTICLE_COUNT) + baseFlow) % 1.0;
      const visible = u <= frontReach;
      if (!visible) {
        dummy.scale.setScalar(0.0001);
        dummy.position.set(0, -10, 0);
        dummy.updateMatrix();
        droplets.setMatrixAt(i, dummy.matrix);
        continue;
      }

      masterFlowCurve.getPointAt(u, tmpPos);
      const pulse = 0.88 + 0.24 * Math.sin(i * 3.7 + t * 14);
      dummy.position.copy(tmpPos);
      dummy.scale.setScalar(pulse);
      dummy.updateMatrix();
      droplets.setMatrixAt(i, dummy.matrix);

      if (u < 0.24) {
        tmpColor.copy(cCold);
      } else if (u < 0.72) {
        const coilFrac = clamp((u - 0.24) / 0.48, 0, 1) * (0.25 + 0.75 * heatRamp);
        if (coilFrac < 0.5) {
          tmpColor.lerpColors(cCold, cWarm, coilFrac * 2);
        } else {
          tmpColor.lerpColors(cWarm, cHot, (coilFrac - 0.5) * 2);
        }
      } else if (u < 0.9) {
        tmpColor.lerpColors(cWarm, cHot, 0.35 + 0.65 * heatRamp);
      } else {
        tmpColor.copy(cCoffee);
      }
      droplets.setColorAt(i, tmpColor);
    }
    droplets.instanceMatrix.needsUpdate = true;
    if (droplets.instanceColor) droplets.instanceColor.needsUpdate = true;

    // 5. Dispersion Shower Droplets onto 18g Puck (t >= 7.55s)
    const showerAmt = smoothstep(7.55, 8.2, t) * (1 - smoothstep(14.5, 14.9, t));
    for (let i = 0; i < SHOWER_COUNT; i++) {
      if (showerAmt <= 0.01) {
        dummy.scale.setScalar(0.0001);
        dummy.position.set(0, -10, 0);
      } else {
        const ringR = 0.04 + ((i * 7) % 11) * 0.019;
        const ang = i * 2.39996;
        const fall = ((t * 4.6 + i * 0.19) % 1.0);
        dummy.position.set(
          groupX + Math.cos(ang) * ringR,
          1.59 - fall * 0.12,
          groupZ + Math.sin(ang) * ringR,
        );
        dummy.scale.setScalar(showerAmt * (1 - fall * 0.35));
      }
      dummy.updateMatrix();
      showerMesh.setMatrixAt(i, dummy.matrix);
    }
    showerMesh.instanceMatrix.needsUpdate = true;

    // 6. Twin Espresso Streams + Rising Golden Crema in Cup (t = 10.4..14.85s)
    const pourIn = smoothstep(10.4, 11.1, t);
    const pourOut = 1 - smoothstep(14.45, 14.88, t);
    const pourActive = pourIn * pourOut;

    if (pourActive > 0.01) {
      const streamWaveL = 1 + Math.sin(t * 28) * 0.12;
      const streamWaveR = 1 + Math.cos(t * 26) * 0.12;
      streamLeft.visible = true;
      streamRight.visible = true;
      streamLeft.scale.set(pourActive * streamWaveL, pourIn, pourActive * streamWaveL);
      streamRight.scale.set(pourActive * streamWaveR, pourIn, pourActive * streamWaveR);
      streamLeft.position.y = 1.23 - 0.39 * pourIn;
      streamRight.position.y = 1.23 - 0.39 * pourIn;
    } else {
      streamLeft.visible = false;
      streamRight.visible = false;
    }

    // Cup fills smoothly from t = 10.9s to 14.4s
    const fillLevel = smootherstep(10.85, 14.35, t);
    if (fillLevel > 0.005) {
      espressoBody.visible = true;
      cremaDisk.visible = true;
      const h = 0.04 + fillLevel * 0.34;
      espressoBody.scale.set(
        0.74 + fillLevel * 0.26,
        h / 0.36,
        0.74 + fillLevel * 0.26,
      );
      espressoBody.position.y = 0.07 + h * 0.5;

      const cremaR = 0.72 + fillLevel * 0.28;
      cremaDisk.scale.set(cremaR, 1, cremaR);
      cremaDisk.position.y = 0.07 + h + 0.012;
      cremaDisk.rotation.y = t * 0.35;
    } else {
      espressoBody.visible = false;
      cremaDisk.visible = false;
    }

    // Rising Steam Wisps above hot crema (t >= 11.4s)
    const steamMaster = smoothstep(11.35, 12.2, t);
    for (const w of steamWisps) {
      if (steamMaster <= 0.01) {
        w.mesh.material.opacity = 0;
        continue;
      }
      const life = (t * 0.48 + w.phase) % 1.0;
      const swayX = Math.sin(life * 5.2 + w.ang) * (w.rad + life * 0.08);
      const swayZ = Math.cos(life * 4.4 + w.ang) * (w.rad + life * 0.05);
      w.mesh.position.set(swayX, life * 0.58, swayZ);
      w.mesh.scale.setScalar(0.55 + life * 1.35);
      const alpha = Math.sin(life * Math.PI) * 0.16 * steamMaster;
      w.mesh.material.opacity = alpha;
    }

    // 7. Camera Update & Render
    sampleCamera(t);
    camera.position.copy(camPos);
    camera.lookAt(camLook);
    camera.updateMatrixWorld();

    renderer.render(scene, camera);

    // 8. Project Active 3D Anchor to 2D Screen Space for Crisp SVG Callout Leader Line
    if (onOverlayProject) {
      let activeKey = "pump";
      let cardAnchorY = 470;
      if (t >= 11.2) {
        activeKey = "cup";
        cardAnchorY = 515;
      } else if (t >= 7.5) {
        activeKey = "puck";
        cardAnchorY = 485;
      } else if (t >= 3.7) {
        activeKey = "boiler";
        cardAnchorY = 465;
      }

      projVec.copy(anchors[activeKey]);
      projVec.applyMatrix4(rootGroup.matrixWorld);
      projVec.project(camera);

      const sx = (projVec.x * 0.5 + 0.5) * WIDTH;
      const sy = (-projVec.y * 0.5 + 0.5) * HEIGHT;
      onOverlayProject({
        t,
        key: activeKey,
        targetX: clamp(sx, 780, 1780),
        targetY: clamp(sy, 140, 940),
        originX: 724,
        originY: cardAnchorY,
        pressureBar,
        tempC: 20 + heatRamp * 73,
        fillMl: fillLevel * 36,
      });
    }
  }

  return { renderAt };
}
