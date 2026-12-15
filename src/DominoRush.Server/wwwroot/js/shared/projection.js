// @ts-check
// Perspective camera shared by the presentation layer (visibility, screen anchors) and every
// rendering adapter, so all of them agree on where a world point appears.
// World axes: x to the right along the track, y up, z towards the side the stone faces look at.
// The floor is y = 0 and the stones stand on the track at z = 0.

import { DEG } from './math.js';

/** Geometry closer to the eye than this is clipped instead of projected. */
export const NEAR_PLANE = 0.1;

export function createView() {
  return {
    ex: 0, ey: 0, ez: 1,
    rx: 1, ry: 0, rz: 0,
    ux: 0, uy: 1, uz: 0,
    fx: 0, fy: 0, fz: -1,
    scale: 1,
    cx: 0,
    cy: 0,
    width: 1,
    height: 1,
    near: 0.05,
    focusX: 0,
    focusY: 0,
    focusZ: 0,
    distance: 1,
    halfWidth: 1,
    lateral: 0,
  };
}

/**
 * Orbit camera. camera: { focusX, focusY, focusZ, distance, yawDeg, elevationDeg, fovDeg, roll,
 * shakeX, shakeY }. The eye sits `distance` away from the focus, raised by elevationDeg and turned
 * around the vertical axis by yawDeg: 0 looks across the track at the stone faces, 90 looks back
 * along the track from beyond its end.
 */
export function updateView(view, camera, width, height) {
  const w = Math.max(1, width);
  const h = Math.max(1, height);
  const tanHalfV = Math.tan((camera.fovDeg * DEG) / 2);
  const tanHalfH = tanHalfV * (w / h);
  const distance = Math.max(0.2, camera.distance);
  const elevation = camera.elevationDeg * DEG;
  const yaw = (camera.yawDeg || 0) * DEG;
  const tx = camera.focusX + camera.shakeX;
  const ty = camera.focusY + camera.shakeY;
  const tz = camera.focusZ || 0;
  const flat = distance * Math.cos(elevation);

  view.ex = tx + flat * Math.sin(yaw);
  view.ey = ty + distance * Math.sin(elevation);
  view.ez = tz + flat * Math.cos(yaw);

  let fx = tx - view.ex;
  let fy = ty - view.ey;
  let fz = tz - view.ez;
  const fl = Math.hypot(fx, fy, fz);
  fx /= fl;
  fy /= fl;
  fz /= fl;

  // right = forward x worldUp, up = right x forward
  let rx = -fz;
  let rz = fx;
  const rl = Math.hypot(rx, rz) || 1;
  rx /= rl;
  rz /= rl;
  const ry = 0;
  let ux = ry * fz - rz * fy;
  let uy = rz * fx - rx * fz;
  let uz = rx * fy - ry * fx;

  // Cinematic roll rotates the image plane around the viewing direction.
  const roll = camera.roll || 0;
  if (roll !== 0) {
    const c = Math.cos(roll);
    const s = Math.sin(roll);
    view.rx = rx * c + ux * s;
    view.ry = ry * c + uy * s;
    view.rz = rz * c + uz * s;
    ux = ux * c - rx * s;
    uy = uy * c - ry * s;
    uz = uz * c - rz * s;
  } else {
    view.rx = rx;
    view.ry = ry;
    view.rz = rz;
  }

  view.ux = ux;
  view.uy = uy;
  view.uz = uz;
  view.fx = fx;
  view.fy = fy;
  view.fz = fz;
  view.scale = h / 2 / tanHalfV;
  view.cx = w / 2;
  view.cy = h / 2;
  view.width = w;
  view.height = h;
  view.focusX = camera.focusX;
  view.focusY = camera.focusY;
  view.focusZ = tz;
  view.distance = distance;
  view.halfWidth = distance * tanHalfH;
  view.lateral = view.ex * view.rx + view.ez * view.rz;
  return view;
}

/** Writes { x, y, k, depth } into out; k is pixels per world unit at that point. */
export function project(view, x, y, z, out) {
  const dx = x - view.ex;
  const dy = y - view.ey;
  const dz = z - view.ez;
  const depth = dx * view.fx + dy * view.fy + dz * view.fz;
  const xc = dx * view.rx + dy * view.ry + dz * view.rz;
  const yc = dx * view.ux + dy * view.uy + dz * view.uz;
  const k = view.scale / (depth < view.near ? view.near : depth);
  out.x = view.cx + xc * k;
  out.y = view.cy - yc * k;
  out.k = k;
  out.depth = depth;
  return out;
}

/** Distance of a world point in front of the eye, along the viewing direction. */
export function depthOf(view, x, y, z) {
  return (x - view.ex) * view.fx + (y - view.ey) * view.fy + (z - view.ez) * view.fz;
}

/** Straight-line distance from the eye; fog and far culling use it so they do not depend on the heading. */
export function distanceOf(view, x, y, z) {
  return Math.hypot(x - view.ex, y - view.ey, z - view.ez);
}

/**
 * Projects a direction (a point infinitely far away: sun, clouds, horizon hills). Returns false when
 * the direction points behind the eye.
 */
export function projectDirection(view, dx, dy, dz, out) {
  const depth = dx * view.fx + dy * view.fy + dz * view.fz;
  if (depth <= 1e-6) {
    return false;
  }
  const k = view.scale / depth;
  out.x = view.cx + (dx * view.rx + dy * view.ry + dz * view.rz) * k;
  out.y = view.cy - (dx * view.ux + dy * view.uy + dz * view.uz) * k;
  out.k = k;
  out.depth = depth;
  return true;
}

/** World direction (azimuth in radians: 0 = -z, PI/2 = -x; elevation above the horizon) as dx, dy, dz. */
export function direction(azimuth, elevation, out) {
  const c = Math.cos(elevation);
  out[0] = -Math.sin(azimuth) * c;
  out[1] = Math.sin(elevation);
  out[2] = -Math.cos(azimuth) * c;
  return out;
}

const cornerX = [0, 1, 0, 1];
const cornerY = [0, 0, 1, 1];

/**
 * Conservative world x-range of the vertical plane z = zPlane inside the view, limited to `far`
 * from the eye. Uses the four corner rays of the view: where a ray never reaches the plane the
 * visible part is unbounded on that side, so the far limit bounds it. When the eye lies in the
 * plane (first person, looking along the row) the visible part is the wedge from the eye.
 */
export function planeRangeX(view, zPlane, far, out) {
  let x0 = view.ex;
  let x1 = view.ex;
  const toPlane = zPlane - view.ez;
  const inPlane = Math.abs(toPlane) < 1e-6;
  for (let i = 0; i < 4; i += 1) {
    const a = ((cornerX[i] * view.width) - view.cx) / view.scale;
    const b = (view.cy - (cornerY[i] * view.height)) / view.scale;
    const dx = view.fx + view.rx * a + view.ux * b;
    const dy = view.fy + view.ry * a + view.uy * b;
    const dz = view.fz + view.rz * a + view.uz * b;
    const length = Math.hypot(dx, dy, dz);
    let x;
    if (inPlane) {
      x = view.ex + (dx / length) * far;
    } else if (dz * toPlane > 1e-9) {
      const t = Math.min(toPlane / dz, far / length);
      x = view.ex + dx * t;
    } else {
      x = view.ex + (Math.abs(dx) < 1e-9 ? 0 : Math.sign(dx) * far);
    }
    x0 = Math.min(x0, x);
    x1 = Math.max(x1, x);
  }
  out[0] = Math.max(x0, view.ex - far);
  out[1] = Math.min(x1, view.ex + far);
  return out;
}

/** Heading of the view around the vertical axis: 0 looks along -z, PI/2 looks along -x. */
export function viewYaw(view) {
  return Math.atan2(-view.fx, -view.fz);
}

/** Downward tilt of the viewing direction in radians. */
export function viewPitch(view) {
  return Math.asin(Math.max(-1, Math.min(1, -view.fy)));
}

/** Screen y of the horizon (vanishing line of horizontal planes) at the screen centre. */
export function horizonY(view) {
  const len2 = view.fx * view.fx + view.fz * view.fz;
  if (len2 < 1e-9) {
    return -Infinity;
  }
  return view.cy - ((view.fx * view.ux + view.fz * view.uz) / len2) * view.scale;
}

/** World azimuth (radians, 0 = -z, PI/2 = -x) seen on the horizon at a screen column. */
export function azimuthAt(view, screenX) {
  return viewYaw(view) - Math.atan(((screenX - view.cx) * Math.cos(viewPitch(view))) / view.scale);
}

const clipScratch = { x: 0, y: 0, k: 1, depth: 1 };

/** Clips a segment against the near plane and projects it into out [x0, y0, x1, y1]; false when hidden. */
export function clipSegment(view, ax, ay, az, bx, by, bz, out, near = NEAR_PLANE) {
  const da = depthOf(view, ax, ay, az) - near;
  const db = depthOf(view, bx, by, bz) - near;
  if (da < 0 && db < 0) {
    return false;
  }
  let x0 = ax;
  let y0 = ay;
  let z0 = az;
  let x1 = bx;
  let y1 = by;
  let z1 = bz;
  if (da < 0) {
    const t = da / (da - db);
    x0 = ax + (bx - ax) * t;
    y0 = ay + (by - ay) * t;
    z0 = az + (bz - az) * t;
  } else if (db < 0) {
    const t = da / (da - db);
    x1 = ax + (bx - ax) * t;
    y1 = ay + (by - ay) * t;
    z1 = az + (bz - az) * t;
  }
  project(view, x0, y0, z0, clipScratch);
  out[0] = clipScratch.x;
  out[1] = clipScratch.y;
  project(view, x1, y1, z1, clipScratch);
  out[2] = clipScratch.x;
  out[3] = clipScratch.y;
  return true;
}

/**
 * Clips a polygon (flat x,y,z triples) against the near plane, projects it and writes screen x,y
 * pairs into out. Returns the number of vertices written; 0 means it is entirely behind the eye.
 */
export function clipProject(view, points, count, out, near = NEAR_PLANE) {
  let written = 0;
  for (let i = 0; i < count; i += 1) {
    const j = i + 1 === count ? 0 : i + 1;
    const ax = points[i * 3];
    const ay = points[i * 3 + 1];
    const az = points[i * 3 + 2];
    const bx = points[j * 3];
    const by = points[j * 3 + 1];
    const bz = points[j * 3 + 2];
    const da = depthOf(view, ax, ay, az) - near;
    const db = depthOf(view, bx, by, bz) - near;
    if (da >= 0) {
      project(view, ax, ay, az, clipScratch);
      out[written * 2] = clipScratch.x;
      out[written * 2 + 1] = clipScratch.y;
      written += 1;
    }
    if ((da >= 0) !== (db >= 0)) {
      const t = da / (da - db);
      project(view, ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t, clipScratch);
      out[written * 2] = clipScratch.x;
      out[written * 2 + 1] = clipScratch.y;
      written += 1;
    }
  }
  return written;
}
