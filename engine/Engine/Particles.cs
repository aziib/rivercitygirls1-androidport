using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object; using Curve = Rcg.CurveCalls.Curve; using Grad = Rcg.GradientCalls.G;
namespace Rcg
{
    /// <summary>A number that can be fixed, random or follow a curve.</summary>
    public struct MM
    {
        public int mode; public float max, min; public Curve hi, lo;
        public MM(float v) { mode = 0; max = v; min = 0; hi = lo = null; }
        public MM(ref Rd r) { mode = r.I16(); r.Align(); max = r.F(); min = r.F(); hi = Serial.Curve(ref r); lo = Serial.Curve(ref r); }
        public float At(float t, float rnd) => mode switch { 0 => max, 1 => max * CurveCalls.Evaluate(hi, t), 2 => max * (CurveCalls.Evaluate(lo, t) * (1 - rnd) + CurveCalls.Evaluate(hi, t) * rnd), _ => min + (max - min) * rnd };
        public bool Zero => mode == 0 && max == 0 || mode == 3 && max == 0 && min == 0;
        public float Biggest { get { if (mode == 0) return max; if (mode == 3) return Math.Max(max, min); float b = 0; foreach (var k in hi.k) b = Math.Max(b, k.value); if (mode == 2) foreach (var k in lo.k) b = Math.Max(b, k.value); return b * max; } }
        public ParticleSystem.MinMaxCurve Out() { AnimationCurve C(Curve c) { if (c == null) return null; var a = new AnimationCurve(c.k.ToArray()) { preWrapMode = c.pre, postWrapMode = c.post }; return a; } return new ParticleSystem.MinMaxCurve { m_Mode = (ParticleSystemCurveMode)mode, m_CurveMultiplier = max, m_ConstantMax = max, m_ConstantMin = min, m_CurveMax = C(hi), m_CurveMin = C(lo) }; }
        public static MM In(in ParticleSystem.MinMaxCurve c) { Curve C(AnimationCurve a) { if (a == null) return null; return new Curve { k = new(a.keys), pre = a.preWrapMode, post = a.postWrapMode }; } int m = (int)c.m_Mode; return new MM { mode = m, max = m is 1 or 2 ? c.m_CurveMultiplier : c.m_ConstantMax, min = c.m_ConstantMin, hi = C(c.m_CurveMax), lo = C(c.m_CurveMin) }; }
    }
    /// <summary>A color that can be fixed, random or follow a gradient.</summary>
    public struct MG
    {
        public int mode; public Color min, max; public Grad hi, lo;
        public MG(ref Rd r) { mode = r.I16(); r.Align(); min = r.C(); max = r.C(); hi = Serial.Grad(ref r); lo = Serial.Grad(ref r); }
        public Color At(float t, float rnd) => mode switch { 0 => max, 1 => GradientCalls.Evaluate(hi, t), 2 => Color.LerpUnclamped(min, max, rnd), 3 => Color.LerpUnclamped(GradientCalls.Evaluate(lo, t), GradientCalls.Evaluate(hi, t), rnd), _ => GradientCalls.Evaluate(hi, rnd) };
        public ParticleSystem.MinMaxGradient Out() { Gradient G(Grad g) { if (g == null) return null; var x = new Gradient(); var n = Boxes.Get<Grad>(x.m_Ptr); n.c = (GradientColorKey[])g.c.Clone(); n.a = (GradientAlphaKey[])g.a.Clone(); n.mode = g.mode; return x; } return new ParticleSystem.MinMaxGradient { m_Mode = (ParticleSystemGradientMode)mode, m_ColorMin = min, m_ColorMax = max, m_GradientMax = G(hi), m_GradientMin = G(lo) }; }
        public static MG In(in ParticleSystem.MinMaxGradient c) => new MG { mode = (int)c.m_Mode, min = c.m_ColorMin, max = c.m_ColorMax, hi = c.m_GradientMax == null ? null : Boxes.Get<Grad>(c.m_GradientMax.m_Ptr), lo = c.m_GradientMin == null ? null : Boxes.Get<Grad>(c.m_GradientMin.m_Ptr) };
    }

    /// <summary>The settings of one effect, as the game's files store them. Copies of an object share this until something changes it.</summary>
    public sealed class PSet
    {
        public float length, speed, size1; public int stop, culling, ring, velMode, space, scaling; public Vector2 ringRange; public bool loop, prewarm, awake, unscaled, autoSeed; public MM delay; public Object custom; public int seed;
        public MM life, startSpeed, sx, sy, sz, rx, ry, rz, gravity; public MG startColor; public float flipRot; public int maxCount; public Vector3 emitVel; public bool size3, rot3;
        public bool shapeOn; public int shape; public float angle, shapeLen, radThick, donut, radius, arc; public Vector3 boxThick, sPos, sRot, sScale; public int place; public int meshSpawn, radMode, arcMode; public float radSpread, arcSpread; public MM radSpeed, arcSpeed; public Object mesh, meshRend, skinRend, sprite, spriteRend; public bool align, meshColors; public float rndDir, sphDir, rndPos, normalOff;
        public bool emitOn; public MM rate, rateDist; public struct Burst { public float time, every, chance; public MM count; public int cycles; } public Burst[] bursts;
        public bool sizeOn, sizeSep, rotOn, rotSep, colOn, uvOn; public MM lx, ly, lz, ax, ay, az; public MG col; public int uvMode, uvTime, tilesX, tilesY, uvAnim, uvRow, uvMask, uvRowMode; public float fps, cycles; public MM frame, frame0; public Vector2 uvSpeed; public Object[] sprites;
        public bool velOn, velWorld; public MM vx, vy, vz, ox, oy, oz, oox, ooy, ooz, radial, speedMod; public bool inheritOn; public int inheritMode; public MM inherit; public bool emitLifeOn;
        public bool forceOn, forceWorld, forceRandom; public MM fx, fy, fz; public bool extOn; public MM extMul;
        public bool clampOn, clampSep, clampWorld, dragSize, dragVel; public MM cx, cy, cz, cmag, drag; public float dampen;
        public bool noiseOn, noiseSep, noiseDamp, remapOn; public MM nx, ny, nz, scroll, rmx, rmy, rmz, nPos, nRot, nSize; public float freq, octMul, octScale; public int octaves, quality;
        public bool sbsOn, sbsSep, rbsOn, rbsSep, cbsOn; public MM sbx, sby, sbz, rbx, rby, rbz; public MG cbs; public Vector2 sbRange, rbRange, cbRange;
        public bool hitOn; public int hitType, hitMode; public Object[] planes; public MM hitDampen, hitBounce, hitLoss; public float killMin, killMax, hitRadius; public int hitMask; public bool triggerOn;
        public bool subOn; public struct Sub { public Object ps; public int type, props; public float chance; } public Sub[] subs; public bool lightOn;
        public bool trailOn; public int trailMode, trailTex, ribbons; public float trailRatio, trailMin; public MM trailLife, trailWidth; public bool trailWorld, trailDie, trailSize, trailSizeLife, trailInherit, trailAttach; public MG trailCol, trailOver;
        public bool customOn; public int[] cMode = new int[2], cCount = new int[2]; public MG[] cCol = new MG[2]; public MM[][] cVec = new MM[2][];

        public static PSet Read(ref Rd r)
        {
            var s = new PSet(); bool On(ref Rd q) { bool b = q.Bool(); q.Align(); return b; } MM C(ref Rd q) => new MM(ref q);
            s.length = r.F(); s.speed = r.F(); s.stop = r.I32(); s.culling = r.I32(); s.ring = r.I32(); s.ringRange = r.V2(); s.velMode = r.I32(); s.loop = r.Bool(); s.prewarm = r.Bool(); s.awake = r.Bool(); s.unscaled = r.Bool(); s.autoSeed = On(ref r); s.delay = C(ref r); s.space = r.I32(); s.custom = r.Obj(); s.scaling = r.I32(); s.seed = r.I32();
            On(ref r); s.life = C(ref r); s.startSpeed = C(ref r); s.startColor = new MG(ref r); s.sx = C(ref r); s.sy = C(ref r); s.sz = C(ref r); s.rx = C(ref r); s.ry = C(ref r); s.rz = C(ref r); s.flipRot = r.F(); s.maxCount = r.I32(); s.emitVel = r.V3(); s.size3 = r.Bool(); s.rot3 = r.Bool(); r.Align(); s.gravity = C(ref r);
            s.shapeOn = On(ref r); s.shape = r.I32(); s.angle = r.F(); s.shapeLen = r.F(); s.boxThick = r.V3(); s.radThick = r.F(); s.donut = r.F(); s.sPos = r.V3(); s.sRot = r.V3(); s.sScale = r.V3(); s.place = r.I32(); r.I32(); s.normalOff = r.F(); s.meshSpawn = r.I32(); r.F(); C(ref r); s.mesh = r.Obj(); s.meshRend = r.Obj(); s.skinRend = r.Obj(); s.sprite = r.Obj(); s.spriteRend = r.Obj(); r.Bool(); s.meshColors = r.Bool(); s.align = r.Bool(); r.Align(); r.Obj(); r.I32(); r.F(); r.I32(); r.I32(); s.rndDir = r.F(); s.sphDir = r.F(); s.rndPos = r.F(); s.radius = r.F(); s.radMode = r.I32(); s.radSpread = r.F(); s.radSpeed = C(ref r); s.arc = r.F(); s.arcMode = r.I32(); s.arcSpread = r.F(); s.arcSpeed = C(ref r);
            s.emitOn = On(ref r); s.rate = C(ref r); s.rateDist = C(ref r); int nb = r.I32(); s.bursts = new Burst[r.Count(56)]; if (nb != s.bursts.Length) throw new System.IO.InvalidDataException("bursts"); for (int i = 0; i < nb; i++) s.bursts[i] = new Burst { time = r.F(), count = C(ref r), cycles = r.I32(), every = r.F(), chance = r.F() };
            s.sizeOn = On(ref r); s.lx = C(ref r); s.ly = C(ref r); s.lz = C(ref r); s.sizeSep = On(ref r); s.rotOn = On(ref r); s.ax = C(ref r); s.ay = C(ref r); s.az = C(ref r); s.rotSep = On(ref r); s.colOn = On(ref r); s.col = new MG(ref r);
            s.uvOn = On(ref r); s.uvMode = r.I32(); s.uvTime = r.I32(); s.fps = r.F(); s.frame = C(ref r); s.frame0 = C(ref r); s.uvSpeed = r.V2(); s.tilesX = r.I32(); s.tilesY = r.I32(); s.uvAnim = r.I32(); s.uvRow = r.I32(); s.cycles = r.F(); s.uvMask = r.I32(); s.uvRowMode = r.I32(); s.sprites = new Object[r.Count(12)]; for (int i = 0; i < s.sprites.Length; i++) s.sprites[i] = r.Obj(); r.o += 8;
            s.velOn = On(ref r); s.vx = C(ref r); s.vy = C(ref r); s.vz = C(ref r); s.ox = C(ref r); s.oy = C(ref r); s.oz = C(ref r); s.oox = C(ref r); s.ooy = C(ref r); s.ooz = C(ref r); s.radial = C(ref r); s.speedMod = C(ref r); s.velWorld = On(ref r);
            s.inheritOn = On(ref r); s.inheritMode = r.I32(); s.inherit = C(ref r); s.emitLifeOn = On(ref r); C(ref r); r.V2(); s.forceOn = On(ref r); s.fx = C(ref r); s.fy = C(ref r); s.fz = C(ref r); s.forceWorld = r.Bool(); s.forceRandom = r.Bool(); r.Align(); s.extOn = On(ref r); s.extMul = C(ref r); r.I32(); r.I32(); for (int i = r.Count(12); i > 0; i--) r.Obj();
            s.clampOn = On(ref r); s.cx = C(ref r); s.cy = C(ref r); s.cz = C(ref r); s.cmag = C(ref r); s.clampSep = r.Bool(); s.clampWorld = r.Bool(); s.dragSize = r.Bool(); s.dragVel = r.Bool(); s.dampen = r.F(); s.drag = C(ref r);
            s.noiseOn = On(ref r); s.nx = C(ref r); s.ny = C(ref r); s.nz = C(ref r); s.noiseSep = On(ref r); s.freq = r.F(); s.noiseDamp = On(ref r); s.octaves = r.I32(); s.octMul = r.F(); s.octScale = r.F(); s.quality = r.I32(); s.scroll = C(ref r); s.rmx = C(ref r); s.rmy = C(ref r); s.rmz = C(ref r); s.remapOn = On(ref r); s.nPos = C(ref r); s.nRot = C(ref r); s.nSize = C(ref r);
            s.sbsOn = On(ref r); s.sbx = C(ref r); s.sby = C(ref r); s.sbz = C(ref r); s.sbRange = r.V2(); s.sbsSep = On(ref r); s.rbsOn = On(ref r); s.rbx = C(ref r); s.rby = C(ref r); s.rbz = C(ref r); s.rbsSep = On(ref r); s.rbRange = r.V2(); s.cbsOn = On(ref r); s.cbs = new MG(ref r); s.cbRange = r.V2();
            s.hitOn = On(ref r); s.hitType = r.I32(); s.hitMode = r.I32(); r.F(); r.I32(); s.planes = new Object[r.Count(12)]; for (int i = 0; i < s.planes.Length; i++) s.planes[i] = r.Obj(); s.hitDampen = C(ref r); s.hitBounce = C(ref r); s.hitLoss = C(ref r); s.killMin = r.F(); s.killMax = r.F(); s.hitRadius = r.F(); s.hitMask = r.I32(); r.I32(); r.I32(); r.F(); r.I32();
            s.triggerOn = On(ref r); r.o += 20; r.F(); for (int i = r.Count(12); i > 0; i--) r.Obj(); s.subOn = On(ref r); s.subs = new Sub[r.Count(24)]; for (int i = 0; i < s.subs.Length; i++) s.subs[i] = new Sub { ps = r.Obj(), type = r.I32(), props = r.I32(), chance = r.F() };
            s.lightOn = On(ref r); r.F(); r.Obj(); r.I32(); C(ref r); C(ref r); r.I32(); s.trailOn = On(ref r); s.trailMode = r.I32(); s.trailRatio = r.F(); s.trailLife = C(ref r); s.trailMin = r.F(); s.trailTex = r.I32(); s.ribbons = r.I32(); r.F(); s.trailWorld = r.Bool(); s.trailDie = r.Bool(); s.trailSize = r.Bool(); s.trailSizeLife = r.Bool(); s.trailInherit = r.Bool(); r.Bool(); r.Bool(); s.trailAttach = r.Bool(); s.trailCol = new MG(ref r); s.trailWidth = C(ref r); s.trailOver = new MG(ref r);
            s.customOn = On(ref r); for (int i = 0; i < 2; i++) { s.cMode[i] = r.I32(); s.cCount[i] = r.I32(); s.cCol[i] = new MG(ref r); s.cVec[i] = new MM[4]; for (int k = 0; k < 4; k++) s.cVec[i][k] = C(ref r); }
            return s;
        }
        public PSet Clone() { var s = (PSet)MemberwiseClone(); s.bursts = (Burst[])bursts.Clone(); s.subs = (Sub[])subs.Clone(); return s; }
    }
}
