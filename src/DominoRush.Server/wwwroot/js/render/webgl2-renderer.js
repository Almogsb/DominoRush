// WebGL2 rendering adapter, PREVIEW. Opt-in with `?renderer=webgl2`; the Canvas 2D adapter stays the
// default. WebGL2 is built into the approved browser, so this adds no dependency
// (docs/VISUAL_ARCHITECTURE.md section 7).
//
// Draws the same frame snapshot as the Canvas 2D adapter in real 3D: a procedural sky (gradient,
// sun, clouds, mountain and hill silhouettes), a ground plane, a 3D ridge, a raised wooden track
// and the dominoes as beveled rounded-box meshes with physically based lighting (sun plus
// hemisphere ambient, GGX specular, a clear-coat lacquer layer, sky reflections), a soft PCF shadow
// map from the sun, contact shadows, MSAA and up to 3x device pixel ratio. The face art is the
// existing face sprite (sprites.js) uploaded once per preset variant as a front/side atlas texture.
// Effects, particles, popups, banners, the vignette and the HUD flights are drawn by a composed
// Canvas 2D adapter on a transparent layer above the 3D canvas.
//
// Not drawn yet: trees, castle and other scenery decorations, auras, frost/rainbow face overlays,
// rainbow and electric edges, shimmer, stars and bokeh.
//
// Read-only with respect to the frame; no game API, clock, storage or random access (the frame
// carries time, noise is a pure hash of world positions).

import { createView, depthOf, direction, distanceOf, planeRangeX, updateView } from '../shared/projection.js';
import { mix, parseHex } from '../shared/color.js';
import { DEG, clamp01 } from '../shared/math.js';
import { MATERIAL_FINISHES, MATERIAL_PATTERNS, PARTICLE_SHAPES, SYMBOL_SHAPES } from '../shared/vocabulary.js';
import { Canvas2DRenderer } from './canvas2d-renderer.js';
import { Scenery } from './scenery.js';
import { faceSprite, makeCanvas } from './sprites.js';

const TRACK_HALF_DEPTH = 0.5;
const TRACK_THICKNESS = 0.14;
const RAIL_INNER = 0.43;
const RAIL_HEIGHT = 0.035;
const GROUND_Y = -TRACK_THICKNESS;
const RIDGE_Z = -3.6;
const RIDGE_HEIGHT = 1.3;
const RIDGE_PROFILE_Z = [1.9, 1.0, 0.35, 0, -0.5, -1.4, -2.8];
const RIDGE_PROFILE_H = [0, 0.42, 0.86, 1, 0.9, 0.5, 0];
// Stones with a corner closer than this to the eye are not drawn (the hand entrance starts near it).
const STONE_NEAR = 0.12;
const BEVEL_SHARE = 0.13;
const BEVEL_SEGMENTS = 5;
const MAX_DPR = 3;
const NEAR = 0.05;
const ART_PAD = 8;
const SUN = (() => {
  const l = Math.hypot(-0.45, 0.75, 0.5);
  return Object.freeze([-0.45 / l, 0.75 / l, 0.5 / l]);
})();
// Scenery decorations come from the shared seeded layout (scenery.js); these mirror its cell size
// and per-kind [world height, width / height] so the billboards match the Canvas 2D placement.
const DECOR_CELL = 1.25;
const DECOR_SIZE = Object.freeze({
  tree: [1.9, 0.78], pine: [2.1, 0.56], palm: [2.3, 0.85], deadTree: [1.7, 0.75], pillar: [1.6, 0.34],
  crystal: [1.0, 0.7], mushroom: [0.9, 0.85], bush: [0.5, 1.6], flowers: [0.26, 1.5], rock: [0.36, 1.5],
  lantern: [0.56, 0.36], post: [0.42, 0.3], torch: [0.6, 0.36],
});
const DECOR_SPRITE_PX = 256;
// How each finish takes the light. metal: metalness, rough: base roughness, coat: lacquer layer,
// emissive: share of the light colour the body emits (ember, magic).
const FINISH_PBR = Object.freeze({
  metal: Object.freeze({ metal: 0.45, rough: 0.26, coat: 0.35, emissive: 0 }),
  crystal: Object.freeze({ metal: 0.05, rough: 0.1, coat: 1, emissive: 0.08 }),
  ice: Object.freeze({ metal: 0, rough: 0.16, coat: 0.85, emissive: 0.06 }),
  ember: Object.freeze({ metal: 0, rough: 0.5, coat: 0.3, emissive: 0.3 }),
  magic: Object.freeze({ metal: 0.12, rough: 0.26, coat: 0.65, emissive: 0.16 }),
  matte: Object.freeze({ metal: 0, rough: 0.4, coat: 0.85, emissive: 0 }),
  stone: Object.freeze({ metal: 0, rough: 0.78, coat: 0.1, emissive: 0 }),
});

function ridgeHeight(x) {
  return RIDGE_HEIGHT * (0.58 + 0.22 * Math.sin(x * 0.55 + 1.7) + 0.12 * Math.sin(x * 1.7 + 0.4));
}

// ---- Colours -----------------------------------------------------------------------------------

const colorCache = new Map();

/** Theme colour as [r, g, b] in 0..1, either display (sRGB) or linear light. */
function rgb(hex, linear) {
  const key = `${linear ? 'l' : 's'}${hex}`;
  let value = colorCache.get(key);
  if (!value) {
    const c = parseHex(hex);
    const f = (v) => {
      const s = v / 255;
      if (!linear) {
        return s;
      }
      return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
    };
    value = new Float32Array([f(c.r), f(c.g), f(c.b)]);
    if (colorCache.size > 2048) {
      colorCache.clear();
    }
    colorCache.set(key, value);
  }
  return value;
}

// ---- Shaders -----------------------------------------------------------------------------------

const COMMON = `
precision highp float;
precision highp sampler2DShadow;
uniform vec3 uEye;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uSkyAmb;
uniform vec3 uGroundAmb;
uniform vec3 uSkyZenith;
uniform vec3 uSkyHorizon;
uniform vec3 uGroundRefl;
uniform vec3 uFogColor;
uniform vec2 uFog;
uniform sampler2DShadow uShadowMap;
uniform mat4 uLightVP;
uniform float uShadowOn;
uniform vec2 uShadowTexel;
uniform float uExposure;
const float PI = 3.14159265;

float shadowAt(vec3 wp, vec3 n) {
  if (uShadowOn < 0.5) return 1.0;
  vec4 lp = uLightVP * vec4(wp + n * 0.012, 1.0);
  vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
  if (p.x <= 0.002 || p.x >= 0.998 || p.y <= 0.002 || p.y >= 0.998) return 1.0;
  float z = min(p.z, 0.9999) - 0.0006;
  float s = 0.0;
  for (int i = -2; i <= 2; i++) {
    for (int j = -2; j <= 2; j++) {
      s += texture(uShadowMap, vec3(p.xy + vec2(float(i), float(j)) * uShadowTexel, z));
    }
  }
  return s / 25.0;
}

// Radiance seen in a reflection: sky above, the lit ground below and a bright horizon band, so
// lacquered faces and bevels show a crisp horizon line like a real glossy object outdoors.
vec3 envColor(vec3 r) {
  vec3 sky = mix(uSkyHorizon * 1.1, uSkyZenith, smoothstep(0.0, 0.7, r.y));
  vec3 ground = mix(uSkyHorizon * 0.85, uGroundRefl, smoothstep(0.0, 0.25, -r.y));
  return (r.y >= 0.0 ? sky : ground) + uSkyHorizon * 0.45 * exp(-abs(r.y) * 22.0);
}

// Linear up to the shoulder so theme colours keep their saturation, then a soft roll-off for
// specular highlights; a slight saturation lift compensates the sRGB re-encode of lit art.
vec3 toDisplay(vec3 c) {
  c *= uExposure;
  float knee = 0.78;
  vec3 over = max(c - knee, 0.0);
  c = min(c, vec3(knee)) + (1.0 - knee) * (1.0 - exp(-over / (1.0 - knee)));
  float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
  c = max(mix(vec3(l), c, 1.08), 0.0);
  return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2));
}

vec3 applyFog(vec3 display, vec3 wp, float maxFog) {
  float d = distance(uEye, wp);
  float t = clamp((d - uFog.x) / max(1e-3, uFog.y - uFog.x), 0.0, 1.0) * maxFog;
  return mix(display, uFogColor, t);
}

float hash12(vec2 p) {
  vec3 p3 = fract(vec3(p.xyx) * 0.1031);
  p3 += dot(p3, p3.yzx + 33.33);
  return fract((p3.x + p3.y) * p3.z);
}

float vnoise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  vec2 u = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), u.x), mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), u.x), u.y);
}

float fbm(vec2 p) {
  float s = 0.0;
  float a = 0.5;
  for (int i = 0; i < 4; i++) {
    s += a * vnoise(p);
    p = p * 2.03 + vec2(1.7, 9.2);
    a *= 0.5;
  }
  return s;
}

float ggx(float NdH, float rough) {
  float a = rough * rough;
  float a2 = a * a;
  float d = NdH * NdH * (a2 - 1.0) + 1.0;
  return a2 / (PI * d * d);
}

float smithG(float NdL, float NdV, float rough) {
  float k = (rough + 1.0) * (rough + 1.0) / 8.0;
  return (NdL / (NdL * (1.0 - k) + k)) * (NdV / (NdV * (1.0 - k) + k));
}

// Metal/rough surface with an optional clear coat (lacquer), lit by the sun, the hemisphere and
// a sky reflection. Linear light in, linear light out.
vec3 shadeSurface(vec3 albedo, vec3 N, vec3 wp, float metal, float rough, float coat, float sh) {
  vec3 V = normalize(uEye - wp);
  vec3 L = uSunDir;
  vec3 H = normalize(L + V);
  float NdL = max(dot(N, L), 0.0);
  float NdV = max(dot(N, V), 1e-4);
  float NdH = max(dot(N, H), 0.0);
  float VdH = max(dot(V, H), 0.0);
  vec3 F0 = mix(vec3(0.04), albedo, metal);
  vec3 F = F0 + (1.0 - F0) * pow(1.0 - VdH, 5.0);
  vec3 spec = ggx(NdH, rough) * smithG(NdL, NdV, rough) * F / (4.0 * NdL * NdV + 1e-4);
  vec3 kd = (1.0 - F) * (1.0 - metal);
  vec3 hemi = mix(uGroundAmb, uSkyAmb, N.y * 0.5 + 0.5);
  vec3 R = reflect(-V, N);
  vec3 Fr = F0 + (max(vec3(1.0 - rough), F0) - F0) * pow(1.0 - NdV, 5.0);
  vec3 c = (kd * albedo + spec * PI) * uSunColor * NdL * sh
    + kd * albedo * hemi
    + envColor(R) * Fr * (1.0 - 0.6 * rough) * mix(0.55, 1.0, sh);
  if (coat > 0.0) {
    float Fc = 0.04 + 0.96 * pow(1.0 - NdV, 5.0);
    float Fs = 0.04 + 0.96 * pow(1.0 - VdH, 5.0);
    float coatSpec = ggx(NdH, 0.14) * smithG(NdL, NdV, 0.14) * Fs / (4.0 * NdL * NdV + 1e-4);
    c = c * (1.0 - coat * Fc) + coat * (coatSpec * PI * uSunColor * NdL * sh + envColor(R) * Fc * mix(0.6, 1.0, sh));
  }
  return c;
}
`;

const STONE_VS = `#version 300 es
in vec3 aPos;
in vec3 aNormal;
uniform mat4 uViewProj;
uniform mat4 uModel;
uniform mat3 uNormalMat;
out vec3 vWorld;
out vec3 vNormal;
out vec3 vLocal;
out vec3 vLocalN;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vWorld = w.xyz;
  vNormal = uNormalMat * aNormal;
  vLocal = aPos;
  vLocalN = aNormal;
  gl_Position = uViewProj * w;
}`;

const STONE_FS = `#version 300 es
${COMMON}
in vec3 vWorld;
in vec3 vNormal;
in vec3 vLocal;
in vec3 vLocalN;
uniform sampler2D uArt;
uniform vec4 uFrontUV;
uniform vec4 uSideUV;
uniform vec3 uHalf;
uniform float uBevel;
uniform vec3 uBody;
uniform vec4 uFinish;
uniform vec3 uEmissive;
uniform vec3 uGlow;
uniform float uHighlight;
uniform float uAlpha;
uniform float uFogMax;
uniform vec4 uGhost;
out vec4 outColor;
void main() {
  vec3 N = normalize(vNormal);
  vec3 V = normalize(uEye - vWorld);
  if (uGhost.a > 0.0) {
    float fr = pow(1.0 - abs(dot(N, V)), 2.0);
    outColor = vec4(uGhost.rgb * (0.75 + 0.5 * fr), uGhost.a * (0.3 + 0.7 * fr));
    return;
  }
  vec2 flatHalf = uHalf.xy - uBevel;
  vec3 albedo = uBody;
  if (vLocalN.z > 0.995) {
    vec2 uv = clamp((vLocal.xy + flatHalf) / (2.0 * flatHalf), 0.0, 1.0);
    albedo = texture(uArt, vec2(mix(uFrontUV.x, uFrontUV.y, uv.x), mix(uFrontUV.w, uFrontUV.z, uv.y))).rgb;
  } else if (vLocalN.x > 0.995) {
    float fz = uHalf.z - uBevel;
    vec2 uv = clamp(vec2((fz - vLocal.z) / (2.0 * fz), (vLocal.y + flatHalf.y) / (2.0 * flatHalf.y)), 0.0, 1.0);
    albedo = texture(uArt, vec2(mix(uSideUV.x, uSideUV.y, uv.x), mix(uSideUV.w, uSideUV.z, uv.y))).rgb;
  }
  float sh = shadowAt(vWorld, N);
  vec3 c = shadeSurface(albedo, N, vWorld, uFinish.x, uFinish.y, uFinish.z, sh);
  c += uEmissive + uGlow;
  float NdV = max(dot(N, V), 0.0);
  c += vec3(1.0, 0.85, 0.35) * uHighlight * (0.25 + 1.5 * pow(1.0 - NdV, 2.0));
  outColor = vec4(applyFog(toDisplay(c), vWorld, uFogMax), uAlpha);
}`;

const WORLD_VS = `#version 300 es
in vec3 aPos;
in vec3 aNormal;
uniform mat4 uViewProj;
uniform vec3 uOffset;
out vec3 vWorld;
out vec3 vNormal;
void main() {
  vec3 w = aPos + uOffset;
  vWorld = w;
  vNormal = aNormal;
  gl_Position = uViewProj * vec4(w, 1.0);
}`;

const WORLD_FS = `#version 300 es
${COMMON}
in vec3 vWorld;
in vec3 vNormal;
uniform int uKind;
uniform vec3 uColA;
uniform vec3 uColB;
uniform vec3 uColC;
uniform float uPlank;
out vec4 outColor;
void main() {
  vec3 N = normalize(vNormal);
  vec3 p = vWorld;
  vec3 albedo;
  float rough = 0.92;
  float coat = 0.0;
  if (uKind == 0) {
    // Meadow: large soft patches, fine blades and a lighter far field.
    float dist = distance(uEye.xz, p.xz);
    float n = fbm(p.xz * 0.55);
    float fine = vnoise(p.xz * 11.0);
    albedo = mix(uColA, uColB, smoothstep(6.0, 60.0, dist));
    albedo *= 0.74 + 0.36 * n + 0.12 * fine * (1.0 - smoothstep(4.0, 20.0, dist));
  } else if (uKind == 1) {
    if (abs(p.z) > ${RAIL_INNER.toFixed(3)} - 0.001 || N.y < 0.5) {
      // Rails and the board edges: darker end grain running along the track.
      float g = vnoise(vec2(p.x * 2.0, (p.y + p.z) * 70.0));
      albedo = uColC * (0.8 + 0.32 * g);
      rough = 0.55;
      coat = 0.3;
    } else {
      // Boards laid across the track with seams every uPlank, varnished wood grain along x.
      float q = p.x / uPlank - 0.5;
      float board = floor(q);
      float seam = min(fract(q), 1.0 - fract(q)) * uPlank;
      float warp = fbm(vec2(p.x * 0.9 + board * 7.1, p.z * 2.2)) * 2.4;
      float rings = 0.5 + 0.5 * sin((p.z * 7.0 + warp + board * 3.7) * 6.2831);
      float streak = vnoise(vec2(p.x * 1.6 + board * 11.0, p.z * 48.0));
      float tone = hash12(vec2(board, 3.0));
      albedo = mix(uColB, uColA, 0.3 + 0.3 * rings + 0.35 * streak) * (0.86 + 0.22 * tone);
      albedo *= mix(0.4, 1.0, smoothstep(0.003, 0.014, seam));
      rough = 0.42;
      coat = 0.4;
    }
  } else {
    float n = fbm(p.xz * 1.3 + vec2(0.0, p.y * 2.0));
    albedo = mix(uColA, uColB, smoothstep(0.3, 1.4, p.y) * 0.4) * (0.8 + 0.32 * n);
  }
  float sh = shadowAt(p, N);
  vec3 c = shadeSurface(albedo, N, p, 0.0, rough, coat, sh);
  outColor = vec4(applyFog(toDisplay(c), p, 1.0), 1.0);
}`;

const SKY_VS = `#version 300 es
out vec2 vNdc;
void main() {
  vec2 p = vec2(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0);
  vNdc = p;
  gl_Position = vec4(p, 0.0, 1.0);
}`;

const SKY_FS = `#version 300 es
precision highp float;
in vec2 vNdc;
uniform vec3 uR;
uniform vec3 uU;
uniform vec3 uF;
uniform vec2 uTan;
uniform float uLateral;
uniform float uTime;
uniform vec3 uTop;
uniform vec3 uMid;
uniform vec3 uBottom;
uniform vec3 uGlowC;
uniform vec3 uSunC;
uniform vec3 uCloudC;
uniform vec3 uCloudShadeC;
uniform vec3 uFogC;
uniform vec3 uHillFar;
uniform vec3 uHillNear;
uniform vec3 uMount;
uniform vec3 uSnow;
uniform vec3 uSunSky;
uniform float uClouds;
uniform float uCloudSpeed;
uniform float uMountH;
out vec4 outColor;

float hash13(vec3 p) {
  p = fract(p * 0.1031);
  p += dot(p, p.zyx + 31.32);
  return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p) {
  vec3 i = floor(p);
  vec3 f = fract(p);
  vec3 u = f * f * (3.0 - 2.0 * f);
  float a = mix(mix(hash13(i), hash13(i + vec3(1, 0, 0)), u.x), mix(hash13(i + vec3(0, 1, 0)), hash13(i + vec3(1, 1, 0)), u.x), u.y);
  float b = mix(mix(hash13(i + vec3(0, 0, 1)), hash13(i + vec3(1, 0, 1)), u.x), mix(hash13(i + vec3(0, 1, 1)), hash13(i + vec3(1, 1, 1)), u.x), u.y);
  return mix(a, b, u.z);
}

float fbm3(vec3 p) {
  float s = 0.0;
  float a = 0.5;
  for (int i = 0; i < 5; i++) {
    s += a * noise3(p);
    p = p * 2.02 + vec3(3.1, 1.7, 5.3);
    a *= 0.5;
  }
  return s;
}

float layer(float u, float base, float amp, vec3 k, float seed) {
  return base + amp * (0.55 + 0.3 * sin(u * k.x + seed) + 0.15 * sin(u * k.y + seed * 2.0) + 0.08 * sin(u * k.z + seed * 3.0));
}

float cover(float e, float h) {
  return clamp((h - e) / max(fwidth(e), 1e-5) + 0.5, 0.0, 1.0);
}

void main() {
  vec3 d = normalize(uF + uR * vNdc.x * uTan.x + uU * vNdc.y * uTan.y);
  float e = asin(clamp(d.y, -1.0, 1.0));
  float az = atan(-d.x, -d.z);
  vec3 c = mix(uBottom, uMid, smoothstep(0.0, 0.3, e));
  c = mix(c, uTop, smoothstep(0.25, 1.0, e));
  c = mix(c, uGlowC, 0.4 * (1.0 - smoothstep(0.0, 0.2, e)));
  float sd = max(dot(d, uSunSky), 0.0);
  c += uSunC * (0.35 * pow(sd, 16.0) + 0.6 * pow(sd, 300.0));
  c = mix(c, vec3(1.0), smoothstep(0.99955, 0.99975, sd));

  if (uClouds > 0.0) {
    float band = smoothstep(0.015, 0.06, e) * (1.0 - smoothstep(0.17, 0.33, e));
    if (band > 0.0) {
      vec3 q = vec3(cos(az) * 2.8, sin(az) * 2.8, e * 11.0) + vec3(uTime * 0.000012 * uCloudSpeed, 0.0, 0.0);
      float cov = mix(0.6, 0.44, clamp(uClouds / 10.0, 0.0, 1.0));
      float n = fbm3(q);
      float a = smoothstep(cov, cov + 0.14, n) * band;
      float lit = fbm3(q + vec3(0.0, 0.0, 0.22));
      vec3 cloud = mix(uCloudShadeC, uCloudC, clamp(0.45 + (n - lit) * 4.0 + (e - 0.05) * 2.0, 0.0, 1.0));
      c = mix(c, cloud, a * 0.96);
    }
  }

  float hm = layer(az - uLateral * 0.001, 0.03, 0.075 * uMountH, vec3(2.0, 5.0, 13.0), 0.7);
  hm += 0.025 * uMountH * pow(abs(sin(az * 7.0 + 1.3)), 6.0);
  float am = cover(e, hm);
  if (am > 0.0) {
    vec3 m = mix(uMount, uFogC, 0.3);
    m = mix(m, uSnow, smoothstep(0.012, 0.0, hm - e) * smoothstep(0.06, 0.1, hm));
    c = mix(c, m * (0.9 + 0.1 * smoothstep(0.0, 0.05, hm - e)), am);
  }
  float h1 = layer(az - uLateral * 0.0025, 0.03, 0.04, vec3(3.0, 7.0, 17.0), 1.3);
  float a1 = cover(e, h1);
  if (a1 > 0.0) {
    c = mix(c, mix(uHillFar * 1.12, uHillFar, smoothstep(0.0, 0.03, h1 - e)), a1);
  }
  float h2 = layer(az - uLateral * 0.007, 0.012, 0.03, vec3(5.0, 11.0, 23.0), 4.1);
  float a2 = cover(e, h2);
  if (a2 > 0.0) {
    c = mix(c, mix(uHillNear * 1.12, uHillNear, smoothstep(0.0, 0.025, h2 - e)), a2);
  }
  c = mix(c, uFogC, 0.45 * (1.0 - smoothstep(0.0, 0.04, abs(e))));
  if (e < 0.0) {
    c = uFogC;
  }
  outColor = vec4(c, 1.0);
}`;

const DEPTH_VS = `#version 300 es
in vec3 aPos;
uniform mat4 uLightVP;
uniform mat4 uModel;
void main() {
  gl_Position = uLightVP * uModel * vec4(aPos, 1.0);
}`;

const DEPTH_FS = `#version 300 es
precision mediump float;
void main() {}`;

// Soft rectangle on the track: contact shadow (black, normal blend) or the slot marker glow (additive).
const BLOB_VS = `#version 300 es
in vec2 aCorner;
uniform mat4 uViewProj;
uniform vec4 uRect;
uniform float uY;
out vec2 vQ;
void main() {
  vQ = aCorner;
  gl_Position = uViewProj * vec4(uRect.x + aCorner.x * uRect.z, uY, uRect.y + aCorner.y * uRect.w, 1.0);
}`;

const BLOB_FS = `#version 300 es
precision mediump float;
in vec2 vQ;
uniform vec2 uInner;
uniform vec4 uColor;
out vec4 outColor;
void main() {
  vec2 d = max(abs(vQ) - uInner, 0.0) / max(1.0 - uInner, vec2(1e-3));
  float a = 1.0 - smoothstep(0.0, 1.0, length(d));
  outColor = vec4(uColor.rgb, uColor.a * a * a);
}`;

// ---- GL helpers --------------------------------------------------------------------------------

// Upright decoration billboard turned towards the camera around the vertical axis; the painted
// sprite is premultiplied, its edges resolve through alpha-to-coverage with MSAA.
const DECOR_VS = `#version 300 es
in vec2 aCorner;
uniform mat4 uViewProj;
uniform vec3 uBase;
uniform vec3 uRight;
uniform vec3 uSize;
out vec2 vUv;
out vec3 vWorld;
void main() {
  float u = aCorner.x * 0.5 + 0.5;
  float v = aCorner.y * 0.5 + 0.5;
  vec3 w = uBase + uRight * ((u - 0.5) * abs(uSize.x) + v * uSize.z * uSize.y) + vec3(0.0, v * uSize.y, 0.0);
  vUv = vec2(uSize.x < 0.0 ? 1.0 - u : u, 1.0 - v);
  vWorld = w;
  gl_Position = uViewProj * vec4(w, 1.0);
}`;

const DECOR_FS = `#version 300 es
precision mediump float;
in vec2 vUv;
in vec3 vWorld;
uniform sampler2D uTex;
uniform vec3 uEye;
uniform vec3 uFogColor;
uniform vec2 uFog;
uniform float uAlpha;
out vec4 outColor;
void main() {
  vec4 t = texture(uTex, vUv);
  if (t.a < 0.02) discard;
  vec3 c = t.rgb / t.a;
  float d = distance(uEye, vWorld);
  float f = clamp((d - uFog.x) / max(1e-3, uFog.y - uFog.x), 0.0, 1.0);
  outColor = vec4(mix(c, uFogColor, f), t.a * uAlpha);
}`;

function compile(gl, type, source, label) {
  const shader = gl.createShader(type);
  gl.shaderSource(shader, source);
  gl.compileShader(shader);
  if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS) && !gl.isContextLost()) {
    const log = gl.getShaderInfoLog(shader);
    gl.deleteShader(shader);
    throw new Error(`WebGL2 ${label} shader failed to compile: ${log}`);
  }
  return shader;
}

function program(gl, vs, fs, label) {
  const p = gl.createProgram();
  const v = compile(gl, gl.VERTEX_SHADER, vs, `${label} vertex`);
  const f = compile(gl, gl.FRAGMENT_SHADER, fs, `${label} fragment`);
  gl.attachShader(p, v);
  gl.attachShader(p, f);
  gl.bindAttribLocation(p, 0, 'aPos');
  gl.bindAttribLocation(p, 1, 'aNormal');
  gl.bindAttribLocation(p, 0, 'aCorner');
  gl.linkProgram(p);
  gl.deleteShader(v);
  gl.deleteShader(f);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS) && !gl.isContextLost()) {
    const log = gl.getProgramInfoLog(p);
    gl.deleteProgram(p);
    throw new Error(`WebGL2 ${label} program failed to link: ${log}`);
  }
  const uniforms = {};
  const count = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < count; i += 1) {
    const info = gl.getActiveUniform(p, i);
    const name = info.name.replace(/\[0\]$/, '');
    uniforms[name] = gl.getUniformLocation(p, info.name);
  }
  return { program: p, u: uniforms };
}

/** Interleaved position + normal buffer in a vertex array (attributes 0 and 1). */
function meshVao(gl, data, indices, usage) {
  const vao = gl.createVertexArray();
  gl.bindVertexArray(vao);
  const vbo = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, vbo);
  gl.bufferData(gl.ARRAY_BUFFER, data, usage);
  gl.enableVertexAttribArray(0);
  gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 24, 0);
  gl.enableVertexAttribArray(1);
  gl.vertexAttribPointer(1, 3, gl.FLOAT, false, 24, 12);
  let ibo = null;
  if (indices) {
    ibo = gl.createBuffer();
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ibo);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, indices, usage);
  }
  gl.bindVertexArray(null);
  return { vao, vbo, ibo, count: indices ? indices.length : data.length / 6, key: '' };
}

function updateMesh(gl, mesh, data, indices) {
  gl.bindVertexArray(mesh.vao);
  gl.bindBuffer(gl.ARRAY_BUFFER, mesh.vbo);
  gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
  if (indices) {
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, mesh.ibo);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, indices, gl.DYNAMIC_DRAW);
  }
  gl.bindVertexArray(null);
  mesh.count = indices ? indices.length : data.length / 6;
}

// ---- Geometry ----------------------------------------------------------------------------------

/** Pushes one quad (two triangles) wound counter-clockwise around the outward normal n. */
function pushQuad(out, a, b, c, d, n) {
  const ux = b[0] - a[0];
  const uy = b[1] - a[1];
  const uz = b[2] - a[2];
  const vx = c[0] - a[0];
  const vy = c[1] - a[1];
  const vz = c[2] - a[2];
  const facing = (uy * vz - uz * vy) * n[0] + (uz * vx - ux * vz) * n[1] + (ux * vy - uy * vx) * n[2];
  const order = facing >= 0 ? [a, b, c, a, c, d] : [a, c, b, a, d, c];
  for (const p of order) {
    out.push(p[0], p[1], p[2], n[0], n[1], n[2]);
  }
}

/**
 * Rounded box centred on the origin: a subdivided cube whose points are pushed onto the bevel
 * (inner box + radius along the normal). Bevel samples are spaced by equal angles, so the rounded
 * edges and corners are smooth with per-vertex normals; each face keeps one flat centre quad.
 */
function roundedBox(hx, hy, hz, r, segments) {
  const half = [hx, hy, hz];
  const coords = (h) => {
    const list = [];
    for (let i = segments; i >= 0; i -= 1) {
      list.push(-((h - r) + r * Math.tan((i / segments) * (Math.PI / 4))));
    }
    for (let i = 0; i <= segments; i += 1) {
      list.push((h - r) + r * Math.tan((i / segments) * (Math.PI / 4)));
    }
    return list;
  };
  const faces = [
    { axis: 0, sign: 1, u: 1, v: 2 }, { axis: 0, sign: -1, u: 2, v: 1 },
    { axis: 1, sign: 1, u: 2, v: 0 }, { axis: 1, sign: -1, u: 0, v: 2 },
    { axis: 2, sign: 1, u: 0, v: 1 }, { axis: 2, sign: -1, u: 1, v: 0 },
  ];
  const data = [];
  const indices = [];
  const p = [0, 0, 0];
  for (const face of faces) {
    const us = coords(half[face.u]);
    const vs = coords(half[face.v]);
    const base = data.length / 6;
    for (let j = 0; j < vs.length; j += 1) {
      for (let i = 0; i < us.length; i += 1) {
        p[face.axis] = face.sign * half[face.axis];
        p[face.u] = us[i];
        p[face.v] = vs[j];
        const inner = p.map((value, k) => Math.max(-(half[k] - r), Math.min(half[k] - r, value)));
        let nx = p[0] - inner[0];
        let ny = p[1] - inner[1];
        let nz = p[2] - inner[2];
        const l = Math.hypot(nx, ny, nz) || 1;
        nx /= l;
        ny /= l;
        nz /= l;
        data.push(inner[0] + nx * r, inner[1] + ny * r, inner[2] + nz * r, nx, ny, nz);
      }
    }
    const row = us.length;
    for (let j = 0; j + 1 < vs.length; j += 1) {
      for (let i = 0; i + 1 < us.length; i += 1) {
        const a = base + j * row + i;
        // u x v is the outward normal for every face above, so (a, a+1, a+row+1) is counter-clockwise.
        indices.push(a, a + 1, a + row + 1, a, a + row + 1, a + row);
      }
    }
  }
  return { data: new Float32Array(data), indices: new Uint16Array(indices) };
}

function trackGeometry(x0, x1) {
  const out = [];
  const h = TRACK_HALF_DEPTH;
  const t = -TRACK_THICKNESS;
  pushQuad(out, [x0, 0, -RAIL_INNER], [x1, 0, -RAIL_INNER], [x1, 0, RAIL_INNER], [x0, 0, RAIL_INNER], [0, 1, 0]);
  for (const s of [1, -1]) {
    const zi = s * RAIL_INNER;
    const zo = s * h;
    const top = RAIL_HEIGHT;
    // Rail top, its inner face, and the outer side of board and rail down to the ground.
    pushQuad(out, [x0, top, zi], [x1, top, zi], [x1, top, zo], [x0, top, zo], [0, 1, 0]);
    pushQuad(out, [x0, 0, zi], [x1, 0, zi], [x1, top, zi], [x0, top, zi], [0, 0, -s]);
    pushQuad(out, [x0, t, zo], [x1, t, zo], [x1, top, zo], [x0, top, zo], [0, 0, s]);
  }
  return new Float32Array(out);
}

function ridgeGeometry(x0, step, count) {
  const rows = RIDGE_PROFILE_Z.length;
  const data = new Float32Array((count + 1) * rows * 6);
  const indices = [];
  for (let i = 0; i <= count; i += 1) {
    const x = x0 + i * step;
    const h = ridgeHeight(x);
    const slope = (ridgeHeight(x + 0.01) - ridgeHeight(x - 0.01)) / 0.02;
    for (let j = 0; j < rows; j += 1) {
      const y = GROUND_Y + h * RIDGE_PROFILE_H[j];
      const z = RIDGE_Z + RIDGE_PROFILE_Z[j];
      // Normal from the profile slope (across) and the ridge slope (along x).
      const jp = Math.max(0, j - 1);
      const jn = Math.min(rows - 1, j + 1);
      const dz = RIDGE_PROFILE_Z[jn] - RIDGE_PROFILE_Z[jp];
      const dy = h * (RIDGE_PROFILE_H[jn] - RIDGE_PROFILE_H[jp]);
      const dydx = slope * RIDGE_PROFILE_H[j];
      // Tangents: tx = (1, dydx, 0), tp = (0, dy, dz); normal = tp x tx, oriented up.
      let nx = dy * 0 - dz * dydx;
      let ny = dz * 1 - 0 * 0;
      let nz = 0 * dydx - dy * 1;
      if (ny < 0) {
        nx = -nx;
        ny = -ny;
        nz = -nz;
      }
      const l = Math.hypot(nx, ny, nz) || 1;
      const o = (i * rows + j) * 6;
      data[o] = x;
      data[o + 1] = y;
      data[o + 2] = z;
      data[o + 3] = nx / l;
      data[o + 4] = ny / l;
      data[o + 5] = nz / l;
    }
  }
  for (let i = 0; i < count; i += 1) {
    for (let j = 0; j + 1 < rows; j += 1) {
      const a = i * rows + j;
      const b = (i + 1) * rows + j;
      // Rows run from the front foot (+z) to the back foot: (a, b, b+1) faces up and outwards.
      indices.push(a, b, b + 1, a, b + 1, a + 1);
    }
  }
  return { data, indices: new Uint16Array(indices) };
}

// ---- Matrices (column-major) -----------------------------------------------------------------

function viewProjection(view, near, far, out) {
  const sx = (2 * view.scale) / view.width;
  const sy = (2 * view.scale) / view.height;
  const a = -(far + near) / (far - near);
  const b = (-2 * far * near) / (far - near);
  const re = view.rx * view.ex + view.ry * view.ey + view.rz * view.ez;
  const ue = view.ux * view.ex + view.uy * view.ey + view.uz * view.ez;
  const fe = view.fx * view.ex + view.fy * view.ey + view.fz * view.ez;
  // Rows of the view matrix: right, up, -forward (camera looks down -z).
  const rows = [
    [view.rx * sx, view.ry * sx, view.rz * sx, -re * sx],
    [view.ux * sy, view.uy * sy, view.uz * sy, -ue * sy],
    [-view.fx * a, -view.fy * a, -view.fz * a, fe * a + b],
    [view.fx, view.fy, view.fz, -fe],
  ];
  for (let r = 0; r < 4; r += 1) {
    for (let c = 0; c < 4; c += 1) {
      out[c * 4 + r] = rows[r][c];
    }
  }
  return out;
}

/** Orthographic sun view fitted around an axis-aligned box of shadow casters and receivers. */
function lightViewProjection(box, out) {
  const [lx, ly, lz] = SUN;
  // Basis: back = SUN, right = up x back, top = back x right.
  let rx = lz;
  let ry = 0;
  let rz = -lx;
  const rl = Math.hypot(rx, ry, rz) || 1;
  rx /= rl;
  ry /= rl;
  rz /= rl;
  const tx = ly * rz - lz * ry;
  const ty = lz * rx - lx * rz;
  const tz = lx * ry - ly * rx;
  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  let minZ = Infinity;
  let maxZ = -Infinity;
  for (let i = 0; i < 8; i += 1) {
    const px = i & 1 ? box[3] : box[0];
    const py = i & 2 ? box[4] : box[1];
    const pz = i & 4 ? box[5] : box[2];
    const vx = px * rx + py * ry + pz * rz;
    const vy = px * tx + py * ty + pz * tz;
    const vz = px * lx + py * ly + pz * lz;
    minX = Math.min(minX, vx);
    maxX = Math.max(maxX, vx);
    minY = Math.min(minY, vy);
    maxY = Math.max(maxY, vy);
    minZ = Math.min(minZ, vz);
    maxZ = Math.max(maxZ, vz);
  }
  minZ -= 0.5;
  maxZ += 0.5;
  // View space looks down -back, so depth runs from -maxZ (near) to -minZ (far).
  const sx = 2 / (maxX - minX);
  const sy = 2 / (maxY - minY);
  const cx = -(maxX + minX) / (maxX - minX);
  const cy = -(maxY + minY) / (maxY - minY);
  // Depth: -1 at the side facing the sun (maxZ), +1 at the far side (minZ).
  const az = -2 / (maxZ - minZ);
  const bz = (maxZ + minZ) / (maxZ - minZ);
  const rows = [
    [rx * sx, ry * sx, rz * sx, cx],
    [tx * sy, ty * sy, tz * sy, cy],
    [lx * az, ly * az, lz * az, bz],
    [0, 0, 0, 1],
  ];
  for (let r = 0; r < 4; r += 1) {
    for (let c = 0; c < 4; c += 1) {
      out[c * 4 + r] = rows[r][c];
    }
  }
  return out;
}

/**
 * Model and normal matrices of a stone in its pose, matching the Canvas 2D adapter exactly:
 * scale, pitch about x, yaw about y (around the box centre), then roll about the pivot on the floor
 * (the leading bottom edge), plus lift, sink and offsets.
 */
function stoneMatrices(scene, e, model, normal) {
  const W = scene.width;
  const H = scene.height;
  const cr = Math.cos(e.roll);
  const sr = Math.sin(e.roll);
  const cp = Math.cos(e.pitch);
  const sp = Math.sin(e.pitch);
  const cy = Math.cos(e.yaw);
  const sy = Math.sin(e.yaw);
  // A = yaw * pitch
  const a00 = cy;
  const a01 = sy * sp;
  const a02 = sy * cp;
  const a10 = 0;
  const a11 = cp;
  const a12 = -sp;
  const a20 = -sy;
  const a21 = cy * sp;
  const a22 = cy * cp;
  // M = roll * A
  const m00 = cr * a00 + sr * a10;
  const m01 = cr * a01 + sr * a11;
  const m02 = cr * a02 + sr * a12;
  const m10 = -sr * a00 + cr * a10;
  const m11 = -sr * a01 + cr * a11;
  const m12 = -sr * a02 + cr * a12;
  const sx = e.scaleX;
  const syc = e.scaleY;
  const pivotX = scene.pivotX(e.position) + e.offsetX;
  const baseY = e.lift - e.sink * H;
  const centerY = (H / 2) * syc;
  const tx = -W / 2;
  model[0] = m00 * sx;
  model[1] = m10 * sx;
  model[2] = a20 * sx;
  model[3] = 0;
  model[4] = m01 * syc;
  model[5] = m11 * syc;
  model[6] = a21 * syc;
  model[7] = 0;
  model[8] = m02 * sx;
  model[9] = m12 * sx;
  model[10] = a22 * sx;
  model[11] = 0;
  model[12] = pivotX + tx * cr + centerY * sr;
  model[13] = baseY - tx * sr + centerY * cr;
  model[14] = e.offsetZ;
  model[15] = 1;
  // Inverse transpose of M * S is M * S^-1 because M is a rotation.
  const ix = 1 / (Math.abs(sx) > 1e-4 ? sx : 1e-4);
  const iy = 1 / (Math.abs(syc) > 1e-4 ? syc : 1e-4);
  normal[0] = m00 * ix;
  normal[1] = m10 * ix;
  normal[2] = a20 * ix;
  normal[3] = m01 * iy;
  normal[4] = m11 * iy;
  normal[5] = a21 * iy;
  normal[6] = m02 * ix;
  normal[7] = m12 * ix;
  normal[8] = a22 * ix;
}

const IDENTITY3 = new Float32Array([1, 0, 0, 0, 1, 0, 0, 0, 1]);

export class WebGL2Renderer {
  static get capabilities() {
    return Object.freeze({
      name: 'webgl2-preview',
      threeD: true,
      preview: true,
      environments: true,
      symbols: SYMBOL_SHAPES,
      finishes: MATERIAL_FINISHES,
      patterns: MATERIAL_PATTERNS,
      particleShapes: PARTICLE_SHAPES,
    });
  }

  constructor() {
    this.capabilities = WebGL2Renderer.capabilities;
    this.view = createView();
    this.gl = null;
    this.world = null;
    this.overlay = null;
    this.fxCanvas = null;
    this.fx = null;
    this.lost = false;
    this.quality = null;
    this.dpr = 1;
    this.cssWidth = 1;
    this.cssHeight = 1;
    this.environmentId = 'meadow';
    this.env = null;
    this.far = 100;
    this.fogStart = 40;
    this.viewProj = new Float32Array(16);
    this.lightVP = new Float32Array(16);
    this.box = new Float64Array(6);
    this.point = { x: 0, y: 0, z: 0 };
    this.items = [];
    this.visible = [];
    this.blended = [];
    this.art = new WeakMap();
    this.textures = [];
    this.shadowSize = 0;
    this.anisotropy = null;
    this.ghostModel = new Float32Array(16);
    this.scenery = new Scenery();
    this.decorKey = '';
    this.decorTextures = new Map();
    this.decorItems = [];
    this.decorRange = [0, 0];
    this.onLost = (event) => {
      event.preventDefault();
      this.lost = true;
    };
  }

  attach({ world, overlay = null }) {
    const gl = world.getContext('webgl2', {
      antialias: true,
      alpha: false,
      depth: true,
      stencil: false,
      premultipliedAlpha: true,
      preserveDrawingBuffer: false,
      powerPreference: 'high-performance',
    });
    if (!gl) {
      throw new Error('WebGL2 is not available for this canvas.');
    }
    this.gl = gl;
    this.world = world;
    this.overlay = overlay;
    try {
      this.initGl();
      this.createEffectsLayer(world, overlay);
    } catch (error) {
      this.dispose();
      throw error;
    }
    world.addEventListener('webglcontextlost', this.onLost);
    this.resize();
  }

  initGl() {
    const gl = this.gl;
    this.stoneProgram = program(gl, STONE_VS, STONE_FS, 'stone');
    this.worldProgram = program(gl, WORLD_VS, WORLD_FS, 'world');
    this.skyProgram = program(gl, SKY_VS, SKY_FS, 'sky');
    this.depthProgram = program(gl, DEPTH_VS, DEPTH_FS, 'shadow');
    this.blobProgram = program(gl, BLOB_VS, BLOB_FS, 'contact');
    this.decorProgram = program(gl, DECOR_VS, DECOR_FS, 'decoration');
    this.anisotropy = gl.getExtension('EXT_texture_filter_anisotropic');
    this.emptyVao = gl.createVertexArray();
    this.trackMesh = meshVao(gl, new Float32Array(6), null, gl.DYNAMIC_DRAW);
    this.ridgeMesh = meshVao(gl, new Float32Array(6), new Uint16Array(3), gl.DYNAMIC_DRAW);
    this.groundMesh = meshVao(gl, new Float32Array(6), null, gl.DYNAMIC_DRAW);
    this.stoneMesh = null;
    this.stoneKey = '';
    this.blobVao = gl.createVertexArray();
    gl.bindVertexArray(this.blobVao);
    this.blobVbo = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.blobVbo);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, 1, 1, -1, -1, 1, 1, -1, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 8, 0);
    gl.bindVertexArray(null);
    // Bound to the art unit while no face texture is (the ghost marker draws before any stone).
    this.whiteTexture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.whiteTexture);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([255, 255, 255, 255]));
    this.textures.push(this.whiteTexture);
    this.ensureShadowTarget(1024);
    if (gl.getError() !== gl.NO_ERROR && !gl.isContextLost()) {
      throw new Error('WebGL2 setup failed.');
    }
  }

  /** Transparent Canvas 2D layer over the 3D canvas for effects, popups, banners and the vignette. */
  createEffectsLayer(world, overlay) {
    const doc = world.ownerDocument;
    if (!doc || !world.parentNode) {
      return;
    }
    const layer = doc.createElement('canvas');
    layer.className = 'webgl2-effects-layer';
    layer.setAttribute('aria-hidden', 'true');
    layer.style.position = 'absolute';
    layer.style.pointerEvents = 'none';
    layer.style.left = '0px';
    layer.style.top = '0px';
    layer.style.width = '1px';
    layer.style.height = '1px';
    world.insertAdjacentElement('afterend', layer);
    this.fxCanvas = layer;
    this.fx = new Canvas2DRenderer();
    this.fx.attach({ world: layer, overlay });
  }

  ensureShadowTarget(size) {
    if (this.shadowSize === size) {
      return;
    }
    const gl = this.gl;
    if (this.shadowTexture) {
      gl.deleteTexture(this.shadowTexture);
      gl.deleteFramebuffer(this.shadowFbo);
    }
    this.shadowTexture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.shadowTexture);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, size, size);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL);
    this.shadowFbo = gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, this.shadowTexture, 0);
    gl.drawBuffers([gl.NONE]);
    gl.readBuffer(gl.NONE);
    const status = gl.checkFramebufferStatus(gl.FRAMEBUFFER);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    if (status !== gl.FRAMEBUFFER_COMPLETE && !gl.isContextLost()) {
      throw new Error('WebGL2 shadow map framebuffer is incomplete.');
    }
    this.shadowSize = size;
  }

  setQuality(quality) {
    this.quality = quality;
    this.resize();
    if (this.fx && quality) {
      this.fx.setQuality(quality);
    }
  }

  resize() {
    if (!this.world) {
      return;
    }
    let cap = this.quality ? this.quality.maxDevicePixelRatio : 2;
    // The high tier may use the full density of current phones (3x); lower tiers keep their cap.
    if (cap >= 2) {
      cap = Math.max(cap, MAX_DPR);
    }
    const device = (typeof window !== 'undefined' && window.devicePixelRatio) || 1;
    this.dpr = Math.max(0.5, Math.min(device, cap));
    this.cssWidth = Math.max(1, this.world.clientWidth || this.world.width);
    this.cssHeight = Math.max(1, this.world.clientHeight || this.world.height);
    const width = Math.round(this.cssWidth * this.dpr);
    const height = Math.round(this.cssHeight * this.dpr);
    if (this.world.width !== width) {
      this.world.width = width;
    }
    if (this.world.height !== height) {
      this.world.height = height;
    }
    if (this.fxCanvas) {
      const style = this.fxCanvas.style;
      style.left = `${this.world.offsetLeft + this.world.clientLeft}px`;
      style.top = `${this.world.offsetTop + this.world.clientTop}px`;
      style.width = `${this.cssWidth}px`;
      style.height = `${this.cssHeight}px`;
      this.fx.resize();
    }
  }

  dispose() {
    const gl = this.gl;
    if (gl && !gl.isContextLost()) {
      for (const p of [this.stoneProgram, this.worldProgram, this.skyProgram, this.depthProgram, this.blobProgram, this.decorProgram]) {
        if (p) {
          gl.deleteProgram(p.program);
        }
      }
      for (const mesh of [this.trackMesh, this.ridgeMesh, this.groundMesh, this.stoneMesh]) {
        if (mesh) {
          gl.deleteVertexArray(mesh.vao);
          gl.deleteBuffer(mesh.vbo);
          if (mesh.ibo) {
            gl.deleteBuffer(mesh.ibo);
          }
        }
      }
      for (const texture of this.textures) {
        gl.deleteTexture(texture);
      }
      for (const texture of this.decorTextures.values()) {
        gl.deleteTexture(texture);
      }
      if (this.shadowTexture) {
        gl.deleteTexture(this.shadowTexture);
        gl.deleteFramebuffer(this.shadowFbo);
      }
      if (this.blobVao) {
        gl.deleteVertexArray(this.blobVao);
        gl.deleteBuffer(this.blobVbo);
      }
      if (this.emptyVao) {
        gl.deleteVertexArray(this.emptyVao);
      }
    }
    if (this.world) {
      this.world.removeEventListener('webglcontextlost', this.onLost);
    }
    if (this.fx) {
      this.fx.dispose();
    }
    if (this.fxCanvas && this.fxCanvas.parentNode) {
      this.fxCanvas.parentNode.removeChild(this.fxCanvas);
    }
    this.textures = [];
    this.art = new WeakMap();
    this.shadowTexture = null;
    this.shadowSize = 0;
    this.fx = null;
    this.fxCanvas = null;
    this.gl = null;
    this.world = null;
    this.overlay = null;
  }

  /** Optional capability (render/contract.js): switches the environment palette. Purely visual. */
  setEnvironment(id) {
    this.environmentId = typeof id === 'string' && id.length > 0 ? id : 'meadow';
    if (this.fx) {
      this.fx.setEnvironment(this.environmentId);
    }
  }

  environmentFor(theme) {
    const named = theme.environments;
    return named && named[this.environmentId] ? named[this.environmentId] : theme.environment;
  }

  get size() {
    return { width: this.cssWidth, height: this.cssHeight };
  }

  fog(distance) {
    return clamp01((distance - this.fogStart) / (this.far - this.fogStart));
  }

  render(frame) {
    const gl = this.gl;
    if (!gl || this.lost || gl.isContextLost()) {
      return;
    }
    let view = frame.view;
    if (Math.abs(frame.width - this.cssWidth) > 0.5 || Math.abs(frame.height - this.cssHeight) > 0.5) {
      view = updateView(this.view, frame.camera, this.cssWidth, this.cssHeight);
    }
    if (frame.quality !== this.quality) {
      this.setQuality(frame.quality);
    }
    const env = this.environmentFor(frame.theme);
    this.env = env;
    this.far = frame.far > 0 ? frame.far : 1e6;
    this.fogStart = Math.min(frame.fogStart > 0 ? frame.fogStart : this.far, this.far * 0.999);
    this.ensureStoneMesh(frame.scene);
    this.collect(frame, view);
    viewProjection(view, NEAR, Math.max(60, this.far * 2.2), this.viewProj);

    const shadows = Boolean(this.quality && this.quality.shadows) && this.visible.length > 0;
    if (shadows) {
      this.ensureShadowTarget(this.quality.faceDetail >= 2 ? 2048 : 1024);
      this.renderShadowMap();
    }

    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.viewport(0, 0, this.world.width, this.world.height);
    const fogColor = rgb(env.fog, false);
    gl.clearColor(fogColor[0], fogColor[1], fogColor[2], 1);
    gl.depthMask(true);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);

    this.drawSky(frame, view, env);
    this.drawWorld(frame, view, env, shadows);
    this.drawDecorations(frame, view, env);
    this.drawContactShadows(frame, view, env);
    this.drawStones(frame, view, env, shadows);
    this.drawOverlayLayer(frame, view);
  }

  ensureStoneMesh(scene) {
    const key = `${scene.width}|${scene.height}|${scene.depth}`;
    if (key === this.stoneKey) {
      return;
    }
    const gl = this.gl;
    const r = Math.min(scene.width, scene.height, scene.depth) * BEVEL_SHARE;
    const box = roundedBox(scene.width / 2, scene.height / 2, scene.depth / 2, r, BEVEL_SEGMENTS);
    if (this.stoneMesh) {
      gl.deleteVertexArray(this.stoneMesh.vao);
      gl.deleteBuffer(this.stoneMesh.vbo);
      gl.deleteBuffer(this.stoneMesh.ibo);
    }
    this.stoneMesh = meshVao(gl, box.data, box.indices, gl.STATIC_DRAW);
    this.bevel = r;
    this.stoneKey = key;
  }

  // ---- Stones ------------------------------------------------------------------------------

  collect(frame, view) {
    const scene = frame.scene;
    const visible = this.visible;
    const blended = this.blended;
    visible.length = 0;
    blended.length = 0;
    const box = this.box;
    box[0] = Infinity;
    box[1] = GROUND_Y - 0.05;
    box[2] = -TRACK_HALF_DEPTH - 0.3;
    box[3] = -Infinity;
    box[4] = scene.height * 1.2;
    box[5] = TRACK_HALF_DEPTH + 0.3;
    const hx = scene.width / 2;
    const hy = scene.height / 2;
    const hz = scene.depth / 2;
    for (let i = frame.first; i <= frame.last; i += 1) {
      const e = frame.stones[i];
      if (!e || e.alpha <= 0.01) {
        continue;
      }
      scene.center(e, this.point);
      const distance = distanceOf(view, this.point.x, this.point.y, this.point.z);
      if (distance > this.far) {
        continue;
      }
      let item = this.items[visible.length];
      if (!item) {
        item = { entity: null, distance: 0, fog: 0, model: new Float32Array(16), normal: new Float32Array(9) };
        this.items.push(item);
      }
      stoneMatrices(scene, e, item.model, item.normal);
      const m = item.model;
      let near = false;
      for (let k = 0; k < 8 && !near; k += 1) {
        const lx = k & 1 ? hx : -hx;
        const ly = k & 2 ? hy : -hy;
        const lz = k & 4 ? hz : -hz;
        const wx = m[0] * lx + m[4] * ly + m[8] * lz + m[12];
        const wy = m[1] * lx + m[5] * ly + m[9] * lz + m[13];
        const wz = m[2] * lx + m[6] * ly + m[10] * lz + m[14];
        near = depthOf(view, wx, wy, wz) < STONE_NEAR;
      }
      if (near) {
        continue;
      }
      item.entity = e;
      item.distance = distance;
      item.fog = this.fog(distance) * 0.92;
      visible.push(item);
      if (e.alpha < 0.995) {
        blended.push(item);
      }
      if (e.alpha > 0.3) {
        box[0] = Math.min(box[0], this.point.x - 1.3);
        box[3] = Math.max(box[3], this.point.x + 1.3);
        box[1] = Math.min(box[1], this.point.y - 1.2);
        box[4] = Math.max(box[4], this.point.y + 1.2);
        box[2] = Math.min(box[2], e.offsetZ - 0.9);
        box[5] = Math.max(box[5], e.offsetZ + 0.9);
      }
    }
    blended.sort((p, q) => q.distance - p.distance);
    if (box[0] > box[3]) {
      box[0] = view.focusX - 2;
      box[3] = view.focusX + 2;
    }
    // A very long run is limited around the camera focus so the shadow map keeps its resolution.
    const span = 90;
    if (box[3] - box[0] > span) {
      box[0] = Math.max(box[0], view.focusX - span / 2);
      box[3] = Math.min(box[3], view.focusX + span / 2);
    }
  }

  renderShadowMap() {
    const gl = this.gl;
    lightViewProjection(this.box, this.lightVP);
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.viewport(0, 0, this.shadowSize, this.shadowSize);
    gl.depthMask(true);
    gl.clear(gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST);
    gl.depthFunc(gl.LEQUAL);
    gl.enable(gl.CULL_FACE);
    gl.cullFace(gl.BACK);
    gl.disable(gl.BLEND);
    gl.enable(gl.POLYGON_OFFSET_FILL);
    gl.polygonOffset(1.5, 3);
    const p = this.depthProgram;
    gl.useProgram(p.program);
    gl.uniformMatrix4fv(p.u.uLightVP, false, this.lightVP);
    gl.bindVertexArray(this.stoneMesh.vao);
    for (const item of this.visible) {
      if (item.entity.alpha <= 0.3) {
        continue;
      }
      gl.uniformMatrix4fv(p.u.uModel, false, item.model);
      gl.drawElements(gl.TRIANGLES, this.stoneMesh.count, gl.UNSIGNED_SHORT, 0);
    }
    gl.bindVertexArray(null);
    gl.disable(gl.POLYGON_OFFSET_FILL);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  }

  /** Lighting, fog and shadow uniforms shared by the lit programs. */
  setLighting(p, view, env, shadows) {
    const gl = this.gl;
    const u = p.u;
    gl.uniformMatrix4fv(u.uViewProj, false, this.viewProj);
    gl.uniform3f(u.uEye, view.ex, view.ey, view.ez);
    gl.uniform3f(u.uSunDir, SUN[0], SUN[1], SUN[2]);
    const sun = rgb(mix(env.sun, '#ffffff', 0.55), true);
    const sunPower = 1.55;
    gl.uniform3f(u.uSunColor, sun[0] * sunPower, sun[1] * sunPower, sun[2] * sunPower);
    const ambient = 0.35 + 0.45 * (typeof env.ambient === 'number' ? env.ambient : 0.6);
    const sky = rgb(mix(env.skyMiddle, '#ffffff', 0.35), true);
    gl.uniform3f(u.uSkyAmb, sky[0] * ambient, sky[1] * ambient, sky[2] * ambient);
    const ground = rgb(mix(env.floorNear, env.trackTop, 0.4), true);
    gl.uniform3f(u.uGroundAmb, ground[0] * 0.5, ground[1] * 0.5, ground[2] * 0.5);
    gl.uniform3f(u.uGroundRefl, ground[0] * 1.1, ground[1] * 1.1, ground[2] * 1.1);
    gl.uniform3fv(u.uSkyZenith, rgb(env.skyTop, true));
    gl.uniform3fv(u.uSkyHorizon, rgb(env.skyBottom, true));
    gl.uniform3fv(u.uFogColor, rgb(env.fog, false));
    gl.uniform2f(u.uFog, this.fogStart, this.far);
    gl.uniform1f(u.uExposure, 0.95);
    gl.uniformMatrix4fv(u.uLightVP, false, this.lightVP);
    gl.uniform1f(u.uShadowOn, shadows ? 1 : 0);
    gl.uniform2f(u.uShadowTexel, 1 / this.shadowSize, 1 / this.shadowSize);
    gl.activeTexture(gl.TEXTURE1);
    gl.bindTexture(gl.TEXTURE_2D, this.shadowTexture);
    gl.uniform1i(u.uShadowMap, 1);
    gl.activeTexture(gl.TEXTURE0);
  }

  drawSky(frame, view, env) {
    const gl = this.gl;
    const p = this.skyProgram;
    const u = p.u;
    gl.disable(gl.DEPTH_TEST);
    gl.depthMask(false);
    gl.disable(gl.CULL_FACE);
    gl.disable(gl.BLEND);
    gl.useProgram(p.program);
    gl.uniform3f(u.uR, view.rx, view.ry, view.rz);
    gl.uniform3f(u.uU, view.ux, view.uy, view.uz);
    gl.uniform3f(u.uF, view.fx, view.fy, view.fz);
    gl.uniform2f(u.uTan, view.width / 2 / view.scale, view.height / 2 / view.scale);
    gl.uniform1f(u.uLateral, view.lateral);
    gl.uniform1f(u.uTime, frame.reducedMotion ? 0 : frame.realTime);
    gl.uniform3fv(u.uTop, rgb(env.skyTop, false));
    gl.uniform3fv(u.uMid, rgb(env.skyMiddle, false));
    gl.uniform3fv(u.uBottom, rgb(env.skyBottom, false));
    gl.uniform3fv(u.uGlowC, rgb(env.horizonGlow, false));
    gl.uniform3fv(u.uSunC, rgb(env.sun, false));
    gl.uniform3fv(u.uCloudC, rgb(env.cloud, false));
    gl.uniform3fv(u.uCloudShadeC, rgb(env.cloudShade, false));
    gl.uniform3fv(u.uFogC, rgb(env.fog, false));
    gl.uniform3fv(u.uHillFar, rgb(env.hillsFar, false));
    gl.uniform3fv(u.uHillNear, rgb(env.hillsNear, false));
    gl.uniform3fv(u.uMount, rgb(env.mountains || env.hillsFar, false));
    gl.uniform3fv(u.uSnow, rgb(env.mountainSnow || '#ffffff', false));
    const sunDir = direction((env.sunAzimuthDeg || 0) * DEG, (env.sunElevationDeg || 10) * DEG, [0, 0, 0]);
    gl.uniform3f(u.uSunSky, sunDir[0], sunDir[1], sunDir[2]);
    gl.uniform1f(u.uClouds, env.clouds || 0);
    gl.uniform1f(u.uCloudSpeed, env.cloudSpeed ?? 1);
    gl.uniform1f(u.uMountH, env.mountainHeight ?? 1);
    gl.bindVertexArray(this.emptyVao);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.bindVertexArray(null);
  }

  drawWorld(frame, view, env, shadows) {
    const gl = this.gl;
    const p = this.worldProgram;
    const u = p.u;
    gl.enable(gl.DEPTH_TEST);
    gl.depthFunc(gl.LEQUAL);
    gl.depthMask(true);
    gl.enable(gl.CULL_FACE);
    gl.cullFace(gl.BACK);
    gl.disable(gl.BLEND);
    gl.useProgram(p.program);
    this.setLighting(p, view, env, shadows);

    // Track: rebuilt only when the visible stretch moves by a whole grid step.
    const range = [0, 0];
    planeRangeX(view, TRACK_HALF_DEPTH, this.far, range);
    const t0 = Math.floor((range[0] - 3) / 4) * 4;
    const t1 = Math.ceil((range[1] + 3) / 4) * 4;
    const trackKey = `${t0}|${t1}`;
    if (this.trackMesh.key !== trackKey && t1 > t0) {
      updateMesh(gl, this.trackMesh, trackGeometry(t0, t1), null);
      this.trackMesh.key = trackKey;
    }
    gl.uniform3f(u.uOffset, 0, 0, 0);
    gl.uniform1i(u.uKind, 1);
    gl.uniform3fv(u.uColA, rgb(env.trackTop, true));
    gl.uniform3fv(u.uColB, rgb(mix(env.trackTopFar, env.trackSide, 0.35), true));
    gl.uniform3fv(u.uColC, rgb(env.trackSide, true));
    gl.uniform1f(u.uPlank, frame.scene.spacing * 2);
    gl.bindVertexArray(this.trackMesh.vao);
    gl.drawArrays(gl.TRIANGLES, 0, this.trackMesh.count);

    // Ridge behind the track, on a fixed x grid so it never swims.
    planeRangeX(view, RIDGE_Z, this.far, range);
    let step = 0.3;
    let k0 = Math.floor((range[0] - 3) / step);
    let k1 = Math.ceil((range[1] + 3) / step);
    while (k1 - k0 > 1200) {
      step *= 2;
      k0 = Math.floor((range[0] - 3) / step);
      k1 = Math.ceil((range[1] + 3) / step);
    }
    const ridgeKey = `${k0}|${k1}|${step}`;
    if (this.ridgeMesh.key !== ridgeKey && k1 > k0) {
      const ridge = ridgeGeometry(k0 * step, step, k1 - k0);
      updateMesh(gl, this.ridgeMesh, ridge.data, ridge.indices);
      this.ridgeMesh.key = ridgeKey;
    }
    gl.uniform1i(u.uKind, 2);
    gl.uniform3fv(u.uColA, rgb(env.ridge, true));
    gl.uniform3fv(u.uColB, rgb(env.ridgeEdge, true));
    gl.bindVertexArray(this.ridgeMesh.vao);
    gl.drawElements(gl.TRIANGLES, this.ridgeMesh.count, gl.UNSIGNED_SHORT, 0);

    // Ground: a large plane that follows the eye on a coarse grid (its noise is in world space).
    const extent = Math.max(80, this.far * 1.6);
    const groundKey = `${extent}`;
    if (this.groundMesh.key !== groundKey) {
      const g = [];
      pushQuad(g, [-extent, GROUND_Y, -extent], [extent, GROUND_Y, -extent], [extent, GROUND_Y, extent], [-extent, GROUND_Y, extent], [0, 1, 0]);
      updateMesh(gl, this.groundMesh, new Float32Array(g), null);
      this.groundMesh.key = groundKey;
    }
    gl.uniform3f(u.uOffset, Math.round(view.ex / 8) * 8, 0, Math.round(view.ez / 8) * 8);
    gl.uniform1i(u.uKind, 0);
    gl.uniform3fv(u.uColA, rgb(env.floorNear, true));
    gl.uniform3fv(u.uColB, rgb(env.floorFar, true));
    gl.bindVertexArray(this.groundMesh.vao);
    gl.drawArrays(gl.TRIANGLES, 0, this.groundMesh.count);
    gl.bindVertexArray(null);
  }

  /**
   * Trees, bushes, rocks, crystals and track-side lights from the shared seeded layout, as upright
   * billboards with depth. Same visibility rules as the Canvas 2D adapter: the near band only
   * shows while the camera looks along the track, and nothing may fill the view.
   */
  drawDecorations(frame, view, env) {
    const quality = this.quality;
    if (!quality || !(quality.decorations > 0) || !(env.decorDensity > 0)) {
      return;
    }
    const gl = this.gl;
    const named = frame.theme.environments;
    const envId = named && named[this.environmentId] ? this.environmentId : 'meadow';
    const key = `${frame.theme.themeId}|${envId}`;
    this.scenery.setEnvironment(env, key);
    if (key !== this.decorKey) {
      for (const texture of this.decorTextures.values()) {
        gl.deleteTexture(texture);
      }
      this.decorTextures.clear();
      this.decorKey = key;
    }
    planeRangeX(view, 0, this.far, this.decorRange);
    const first = Math.floor((this.decorRange[0] - 5) / DECOR_CELL);
    const last = Math.ceil((this.decorRange[1] + 5) / DECOR_CELL);
    if (!(last >= first) || last - first > 400) {
      return;
    }
    const nearFade = clamp01((Math.abs(frame.camera.yawDeg || 0) - 35) / 30);
    const reduced = quality.decorations < 2;
    const h = view.height;
    let rx = view.rx;
    let rz = view.rz;
    const rl = Math.hypot(rx, rz) || 1;
    rx /= rl;
    rz /= rl;
    const p = this.decorProgram;
    const u = p.u;
    gl.useProgram(p.program);
    gl.uniformMatrix4fv(u.uViewProj, false, this.viewProj);
    gl.uniform3f(u.uEye, view.ex, view.ey, view.ez);
    gl.uniform3fv(u.uFogColor, rgb(env.fog, false));
    gl.uniform2f(u.uFog, this.fogStart, this.far);
    gl.uniform3f(u.uRight, rx, 0, rz);
    gl.uniform1i(u.uTex, 0);
    gl.activeTexture(gl.TEXTURE0);
    gl.enable(gl.DEPTH_TEST);
    gl.depthMask(true);
    gl.disable(gl.CULL_FACE);
    gl.disable(gl.BLEND);
    gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    gl.bindVertexArray(this.blobVao);
    const motion = !frame.reducedMotion;
    for (let c = first; c <= last; c += 1) {
      const list = this.scenery.cell(c, env);
      for (let i = 0; i < list.length; i += 1) {
        const d = list[i];
        if ((d.near && nearFade <= 0.01) || (reduced && (d.kind === 'flowers' || (i & 1) === 1))) {
          continue;
        }
        const size = DECOR_SIZE[d.kind];
        if (!size) {
          continue;
        }
        const depth = depthOf(view, d.x, 0, d.z);
        const distance = distanceOf(view, d.x, 0, d.z);
        if (depth < 0.4 || distance > this.far) {
          continue;
        }
        const height = size[0] * d.scale;
        const pixels = (height * view.scale) / depth;
        let alpha = (1 - this.fog(distance)) * (d.near ? nearFade : 1);
        alpha *= clamp01((0.95 * h - pixels) / (0.2 * h)) * clamp01((distance - 2.4) / 0.4);
        if (alpha <= 0.02 || pixels < 3) {
          continue;
        }
        const sway = motion && (d.kind === 'tree' || d.kind === 'palm' || d.kind === 'pine') ? Math.sin(frame.realTime * 0.0012 + d.phase) * 0.025 : 0;
        gl.bindTexture(gl.TEXTURE_2D, this.decorTexture(d, env));
        gl.uniform3f(u.uBase, d.x, GROUND_Y + 0.02, d.z);
        gl.uniform3f(u.uSize, height * size[1] * (d.flip ? -1 : 1), height, sway);
        gl.uniform1f(u.uAlpha, alpha);
        gl.drawArrays(gl.TRIANGLES, 0, 6);
      }
    }
    gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    gl.bindVertexArray(null);
  }

  decorTexture(d, env) {
    const key = d.k * 10 + d.variant;
    let texture = this.decorTextures.get(key);
    if (texture) {
      return texture;
    }
    const gl = this.gl;
    const sprite = this.scenery.sprite(d, DECOR_SPRITE_PX, env);
    texture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, texture);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, sprite);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    this.decorTextures.set(key, texture);
    return texture;
  }

  /** Soft contact shadows under standing stones and the glow of the next free slot. */
  drawContactShadows(frame, view, env) {
    const gl = this.gl;
    const p = this.blobProgram;
    const u = p.u;
    const scene = frame.scene;
    const W = scene.width;
    const H = scene.height;
    const D = scene.depth;
    gl.enable(gl.DEPTH_TEST);
    gl.depthMask(false);
    gl.disable(gl.CULL_FACE);
    gl.enable(gl.BLEND);
    gl.useProgram(p.program);
    gl.uniformMatrix4fv(u.uViewProj, false, this.viewProj);
    gl.bindVertexArray(this.blobVao);
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    gl.uniform1f(u.uY, 0.004);
    for (const item of this.visible) {
      const e = item.entity;
      const touch = e.alpha * (1 - e.sink) * clamp01(1 - e.lift * 4) * (1 - item.fog);
      if (touch < 0.02) {
        continue;
      }
      const c = Math.cos(e.roll);
      const s = Math.sin(e.roll);
      const cx = scene.pivotX(e.position) + e.offsetX - (W / 2) * c + (H / 2) * s;
      const halfLength = (W / 2) * Math.abs(c) + (H / 2) * Math.abs(s);
      const rx = halfLength + 0.09;
      const rz = D / 2 + 0.09;
      gl.uniform4f(u.uRect, cx, e.offsetZ, rx, rz);
      gl.uniform2f(u.uInner, (halfLength * 0.8) / rx, (D * 0.4) / rz);
      gl.uniform4f(u.uColor, 0, 0, 0, 0.42 * touch);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
    }
    if (typeof frame.nextSlot === 'number') {
      const fade = 1 - this.fog(distanceOf(view, frame.nextSlot, 0, 0));
      const pulse = frame.reducedMotion ? 0.7 : 0.55 + 0.45 * Math.sin(frame.realTime * 0.005);
      const marker = rgb(env.marker, false);
      gl.blendFunc(gl.SRC_ALPHA, gl.ONE);
      gl.uniform4f(u.uRect, frame.nextSlot, 0, W * 1.3, Math.min(D * 1.8, 0.62) * 0.8);
      gl.uniform2f(u.uInner, 0.15, 0.15);
      gl.uniform4f(u.uColor, marker[0], marker[1], marker[2], (0.35 + 0.35 * pulse) * Math.max(0.3, fade));
      gl.drawArrays(gl.TRIANGLES, 0, 6);
    }
    gl.bindVertexArray(null);
    gl.disable(gl.BLEND);
    gl.depthMask(true);
  }

  drawStones(frame, view, env, shadows) {
    const gl = this.gl;
    const p = this.stoneProgram;
    const u = p.u;
    const scene = frame.scene;
    gl.enable(gl.DEPTH_TEST);
    gl.depthFunc(gl.LEQUAL);
    gl.depthMask(true);
    gl.enable(gl.CULL_FACE);
    gl.cullFace(gl.BACK);
    gl.disable(gl.BLEND);
    gl.useProgram(p.program);
    this.setLighting(p, view, env, shadows);
    gl.uniform3f(u.uHalf, scene.width / 2, scene.height / 2, scene.depth / 2);
    gl.uniform1f(u.uBevel, this.bevel);
    gl.uniform1i(u.uArt, 0);
    gl.uniform4f(u.uGhost, 0, 0, 0, 0);
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, this.whiteTexture);
    gl.bindVertexArray(this.stoneMesh.vao);
    for (const item of this.visible) {
      if (item.entity.alpha >= 0.995) {
        this.drawStone(frame, item, env);
      }
    }
    // Translucent stones (entrances, sinking) far to near over the opaque scene.
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    for (const item of this.blended) {
      this.drawStone(frame, item, env);
    }
    if (typeof frame.nextSlot === 'number') {
      this.drawGhost(frame, view, env);
    }
    gl.disable(gl.BLEND);
    gl.bindVertexArray(null);
  }

  drawStone(frame, item, env) {
    const gl = this.gl;
    const u = this.stoneProgram.u;
    const e = item.entity;
    const m = e.preset.material;
    const look = FINISH_PBR[m.finish] || FINISH_PBR.matte;
    const art = this.artFor(frame, e);
    gl.uniformMatrix4fv(u.uModel, false, item.model);
    gl.uniformMatrix3fv(u.uNormalMat, false, item.normal);
    gl.bindTexture(gl.TEXTURE_2D, art.texture);
    gl.uniform4fv(u.uFrontUV, art.front);
    gl.uniform4fv(u.uSideUV, art.side);
    gl.uniform3fv(u.uBody, rgb(mix(m.base, m.light, 0.25), true));
    gl.uniform4f(u.uFinish, look.metal, look.rough, look.coat, 0);
    const light = rgb(m.light, true);
    const em = look.emissive * 0.6;
    gl.uniform3f(u.uEmissive, light[0] * em, light[1] * em, light[2] * em);
    let pulse = 0;
    if (e.pulse && !frame.reducedMotion) {
      pulse = e.pulse.intensity * (0.5 + 0.5 * Math.sin((Math.PI * 2 * frame.realTime) / e.pulse.periodMs + e.seed * Math.PI * 2));
    }
    const glow = Math.max(e.glow, pulse);
    if (glow > 0.01) {
      const color = rgb(e.glow >= pulse ? e.glowColor : e.pulse.color, true);
      const k = glow * 0.9;
      gl.uniform3f(u.uGlow, color[0] * k, color[1] * k, color[2] * k);
    } else {
      gl.uniform3f(u.uGlow, 0, 0, 0);
    }
    gl.uniform1f(u.uHighlight, e.highlight || 0);
    gl.uniform1f(u.uAlpha, e.alpha);
    gl.uniform1f(u.uFogMax, 0.92);
    gl.drawElements(gl.TRIANGLES, this.stoneMesh.count, gl.UNSIGNED_SHORT, 0);
  }

  /** Next free slot: a translucent ghost stone (Fresnel edges) in the marker colour. */
  drawGhost(frame, view, env) {
    const gl = this.gl;
    const u = this.stoneProgram.u;
    const scene = frame.scene;
    const x = frame.nextSlot;
    const fade = 1 - this.fog(distanceOf(view, x, scene.height / 2, 0));
    if (fade < 0.03 || depthOf(view, x, scene.height / 2, 0) < STONE_NEAR + 0.5) {
      return;
    }
    const pulse = frame.reducedMotion ? 0.7 : 0.55 + 0.45 * Math.sin(frame.realTime * 0.005);
    const m = this.ghostModel;
    m.fill(0);
    m[0] = 1;
    m[5] = 1;
    m[10] = 1;
    m[12] = x;
    m[13] = scene.height / 2;
    m[15] = 1;
    const marker = rgb(env.marker, false);
    gl.depthMask(false);
    gl.uniformMatrix4fv(u.uModel, false, m);
    gl.uniformMatrix3fv(u.uNormalMat, false, IDENTITY3);
    gl.uniform4f(u.uGhost, marker[0], marker[1], marker[2], (0.3 + 0.25 * pulse) * fade);
    gl.drawElements(gl.TRIANGLES, this.stoneMesh.count, gl.UNSIGNED_SHORT, 0);
    gl.uniform4f(u.uGhost, 0, 0, 0, 0);
    gl.depthMask(true);
  }

  /**
   * Face art atlas of a preset variant: the front face and the end face side by side, drawn once by
   * the shared face sprite code and uploaded as an sRGB texture with mipmaps.
   */
  artFor(frame, e) {
    let variants = this.art.get(e.preset);
    if (!variants) {
      variants = new Map();
      this.art.set(e.preset, variants);
    }
    const fh = this.quality && this.quality.faceDetail >= 2 ? 512 : 256;
    const key = `${fh}|${e.revealedIcon || ''}|${e.revealedColor || ''}`;
    let art = variants.get(key);
    if (art) {
      return art;
    }
    const scene = frame.scene;
    const r = this.bevel;
    const innerH = scene.height - 2 * r;
    const fw = Math.max(8, Math.round((fh * (scene.width - 2 * r)) / innerH));
    const sw = Math.max(8, Math.round((fh * (scene.depth - 2 * r)) / innerH));
    const front = faceSprite(e.preset, fw, fh, e.revealedIcon, e.revealedColor, true);
    const side = faceSprite(e.preset, sw, fh, e.revealedIcon, e.revealedColor, true);
    const aw = fw + ART_PAD + sw;
    const atlas = makeCanvas(aw, fh);
    const ctx = atlas.getContext('2d');
    ctx.drawImage(front, 0, 0, fw, fh);
    // The gap repeats the facing edges so mipmaps never blend the two faces.
    ctx.drawImage(front, fw - 1, 0, 1, fh, fw, 0, ART_PAD / 2, fh);
    ctx.drawImage(side, 0, 0, 1, fh, fw + ART_PAD / 2, 0, ART_PAD / 2, fh);
    ctx.drawImage(side, fw + ART_PAD, 0, sw, fh);
    const gl = this.gl;
    const texture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, texture);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.SRGB8_ALPHA8, gl.RGBA, gl.UNSIGNED_BYTE, atlas);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    if (this.anisotropy) {
      const max = gl.getParameter(this.anisotropy.MAX_TEXTURE_MAX_ANISOTROPY_EXT);
      gl.texParameterf(gl.TEXTURE_2D, this.anisotropy.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(8, max));
    }
    this.textures.push(texture);
    const half = 0.5;
    art = {
      texture,
      front: new Float32Array([half / aw, (fw - half) / aw, half / fh, (fh - half) / fh]),
      side: new Float32Array([(fw + ART_PAD + half) / aw, (aw - half) / aw, half / fh, (fh - half) / fh]),
    };
    variants.set(key, art);
    return art;
  }

  // ---- Effects layer -------------------------------------------------------------------------

  /** Effects, particles, popups, banners, vignette and HUD flights through the Canvas 2D adapter. */
  drawOverlayLayer(frame, view) {
    const inner = this.fx;
    if (!inner || !inner.ctx) {
      return;
    }
    if (frame.quality !== inner.quality) {
      inner.setQuality(frame.quality);
    }
    inner.env = inner.environmentFor(frame.theme);
    inner.far = this.far;
    inner.fogStart = this.fogStart;
    const ctx = inner.ctx;
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.globalAlpha = 1;
    ctx.globalCompositeOperation = 'source-over';
    ctx.clearRect(0, 0, this.fxCanvas.width, this.fxCanvas.height);
    ctx.setTransform(inner.dpr, 0, 0, inner.dpr, 0, 0);
    let fxView = view;
    if (Math.abs(inner.cssWidth - view.width) > 0.5 || Math.abs(inner.cssHeight - view.height) > 0.5) {
      fxView = updateView(inner.view, frame.camera, inner.cssWidth, inner.cssHeight);
    }
    if (frame.emptyHint) {
      inner.drawEmptyHint(ctx, frame, fxView);
    }
    inner.drawEffects(ctx, frame, fxView);
    inner.drawPopups(ctx, frame, fxView);
    inner.drawScreenEffects(ctx, frame);
    inner.renderOverlay(frame);
    ctx.globalAlpha = 1;
    ctx.globalCompositeOperation = 'source-over';
  }
}
