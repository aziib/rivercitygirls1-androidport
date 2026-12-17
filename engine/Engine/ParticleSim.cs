using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;
namespace Rcg
{
    public struct Pt { public Vector3 pos, vel, move, size, rot; public float life, total, flip, carry; public Color col; public uint seed; }
    public sealed class NParticles : NComponent
    {
        public PSet s; bool own; public bool playing, paused, emitting, isSub; public Pt[] p = new Pt[8]; public int n; public float time, wait, carry; Vector3 lastPos; bool first; static uint seeds = 12345; public static readonly List<NParticles> Running = new(); bool running; float distance;
        public override void Parse(Rd r) { r.o = 12; s = PSet.Read(ref r); if (r.o != r.end) Log.Error("particles", new Exception($"record off by {r.end - r.o}")); }
        /// <summary>The settings, made private to this object because they are about to change.</summary>
        public PSet W { get { if (!own) { s = s.Clone(); own = true; } return s; } }
        public override Native Copy() { var c = (NParticles)base.Copy(); own = false; c.own = false; c.p = new Pt[8]; c.n = 0; c.playing = c.paused = c.emitting = c.running = c.isSub = false; return c; }
        public override void Remap(Cloner c) { for (int i = 0; i < s.subs.Length; i++) W.subs[i].ps = c.Map(s.subs[i].ps); }
        static NParticles Of(Object o) => Table.Alive(o) ? Table.Get<NParticles>(o) : null;
        public void MarkSubs() { if (s.subOn) foreach (var u in s.subs) if (Of(u.ps) is { } q) q.isSub = true; }
        public override void Switched(bool on) { n = 0; playing = paused = emitting = false; if (!on) return; MarkSubs(); if (s.awake) Play(); }
        public override void Removed() { playing = false; n = 0; }
        public static uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; return x ^ x >> 16; }
        public static float R(uint seed, uint k) => (Hash(seed + k * 0x9E3779B9u) >> 8) / 16777216f;
        static uint Next() => seeds = Hash(seeds + 0x6D2B79F5u); static float Rnd() => (Next() >> 8) / 16777216f;

        public void Play()
        {
            if (paused) { paused = false; return; } if (playing && emitting) return; playing = emitting = true; time = 0; carry = 0; first = true; wait = s.delay.At(0, Rnd()); lastPos = Pos; if (!running) { running = true; Running.Add(this); }
            if (s.prewarm && s.loop) { wait = 0; float q = Math.Min(s.length, 20); for (float t = 0; t < q; t += 1 / 30f) Step(1 / 30f / Math.Max(.01f, s.speed)); }
        }
        public void Stop(bool clear) { emitting = false; paused = false; if (clear) n = 0; if (n == 0) playing = false; }
        Vector3 Pos { get { var m = go.tr.World; return new(m.m03, m.m13, m.m23); } }
        public Vector3 Scale => s.scaling switch { 0 => go.tr.Lossy, 1 => go.tr.scale, _ => new(1, 1, 1) };
        public Matrix4x4 Sys => Geo.TRS(Pos, go.tr.Rotation, Scale);

        public static void Frame()
        {
            for (int i = Running.Count - 1; i >= 0; i--)
            {
                var q = Running[i]; if (!q.playing || q.destroyed || q.go == null || !q.go.active) { q.running = false; Running[i] = Running[^1]; Running.RemoveAt(Running.Count - 1); continue; }
                if (q.paused) continue; float dt = q.s.unscaled ? Player.UnscaledDelta : Player.Delta; if (dt > 0) try { q.Step(Math.Min(dt, .25f)); } catch (Exception e) { Log.Error("particles " + q.go.name, e); q.playing = false; }
            }
        }
        public void Step(float dt)
        {
            dt *= s.speed; if (dt <= 0) return; if (wait > 0) { wait -= dt; if (wait > 0) return; dt = Math.Max(-wait, 1e-5f); wait = 0; }
            var sys = Sys; var rot = go.tr.Rotation; var sc = Scale; for (int i = n - 1; i >= 0; i--) Advance(i, dt, sys, rot, sc);
            if (emitting) Source(dt, sys, rot, sc); lastPos = new(sys.m03, sys.m13, sys.m23); if (!emitting && n == 0) playing = false;
        }
        void Source(float dt, in Matrix4x4 sys, Quaternion rot, Vector3 sc)
        {
            float t0 = time, t1 = t0 + dt; time = t1; var white = new Color(1, 1, 1, 1); if (!isSub && s.emitOn)
            {
                float end = s.loop ? t1 : Math.Min(t1, s.length); if (end > t0 || first) Pour(t0, end, dt, ref carry, sys, rot, sc, white, 1);
                if (!s.rateDist.Zero) { var d = new Vector3(sys.m03, sys.m13, sys.m23) - lastPos; distance += d.magnitude * s.rateDist.At(t0 / Math.Max(1e-4f, s.length) % 1, .5f); int k = (int)distance; distance -= k; for (int i = 0; i < k; i++) Emit((i + 1f) / (k + 1) * dt, t0, sys, rot, sc, white, 1); }
            }
            first = false; if (!s.loop && time >= s.length) emitting = false;
        }
        /// <summary>Emits what is due between two times, from the steady rate and the bursts.</summary>
        void Pour(float t0, float t1, float dt, ref float left, in Matrix4x4 sys, Quaternion rot, Vector3 sc, Color tint, float grow)
        {
            float L = Math.Max(1e-4f, s.length), u = s.loop ? t0 / L % 1 : Math.Min(1, t0 / L); left += s.rate.At(u, Rnd()) * (t1 - t0); int k = (int)left; left -= k; for (int i = 0; i < k; i++) Emit((i + Rnd()) / k * dt, t0, sys, rot, sc, tint, grow);
            foreach (var b in s.bursts)
                for (float loop = s.loop ? MathF.Floor(t0 / L) : 0; loop * L <= t1 && (s.loop || loop == 0); loop++)
                    for (int c = 0; c < (b.cycles == 0 ? 10000 : b.cycles); c++)
                    {
                        float at = b.time + c * Math.Max(.01f, b.every); if (at > L) break; at += loop * L; if (at >= t1 && !(at == t1 && t1 == t0)) break; if (at < t0 || b.chance < 1 && Rnd() > b.chance) continue;
                        int m = Mathf.RoundToInt(b.count.At(u, Rnd())); for (int i = 0; i < m; i++) Emit(Math.Max(0, t1 - at), t0, sys, rot, sc, tint, grow);
                    }
        }
        public void Emit(float age, float t, in Matrix4x4 sys, Quaternion rot, Vector3 sc, Color tint, float grow)
        {
            if (n >= s.maxCount) return; if (n == p.Length) Array.Resize(ref p, n * 2); uint seed = Next(); float u = s.loop ? t / Math.Max(1e-4f, s.length) % 1 : Math.Min(1, t / Math.Max(1e-4f, s.length)); ref var q = ref p[n]; q = default; q.seed = seed; q.total = q.life = Math.Max(1e-4f, s.life.At(u, R(seed, 1)));
            Vector3 pos = default, dir = new(0, 0, 1); if (s.shapeOn) Place(ref pos, ref dir); q.vel = dir * s.startSpeed.At(u, R(seed, 2)); q.pos = pos; float z = s.sx.At(u, R(seed, 3)); q.size = (s.size3 ? new Vector3(z, s.sy.At(u, R(seed, 3)), s.sz.At(u, R(seed, 3))) : new Vector3(z, z, z)) * grow;
            q.flip = s.flipRot > 0 && R(seed, 5) < s.flipRot ? -1 : 1; float rz = s.rz.At(u, R(seed, 4)); q.rot = (s.rot3 ? new Vector3(s.rx.At(u, R(seed, 4)), s.ry.At(u, R(seed, 4)), rz) : new Vector3(0, 0, rz)) * q.flip; q.col = s.startColor.At(u, R(seed, 6)) * tint;
            if (s.space != 0) { q.pos = Geo.Point(sys, q.pos); q.vel = rot * Vector3.Scale(q.vel, sc); q.size = Vector3.Scale(q.size, new(Math.Abs(sc.x), Math.Abs(sc.y), Math.Abs(sc.z))); if (!isSub && !first) q.pos += (lastPos - new Vector3(sys.m03, sys.m13, sys.m23)) * Math.Clamp(age / Math.Max(1e-4f, Player.Delta), 0, 1); }
            n++; if (age > 0) Advance(n - 1, age, sys, rot, sc); else q.move = q.vel;
        }
        static Vector3 Ball() { float z = Rnd() * 2 - 1, w = Rnd() * 2 * MathF.PI, r = MathF.Sqrt(Math.Max(0, 1 - z * z)); return new(r * MathF.Cos(w), r * MathF.Sin(w), z); }
        void Place(ref Vector3 pos, ref Vector3 dir)
        {
            float a = Rnd() * s.arc * Mathf.Deg2Rad, k = 1 - Math.Clamp(s.radThick, 0, 1), u = Rnd();
            switch (s.shape)
            {
                case 0: case 1: case 2: case 3: { dir = Ball(); if (s.arc < 360) { float r = MathF.Sqrt(dir.x * dir.x + dir.y * dir.y); dir.x = r * MathF.Cos(a); dir.y = r * MathF.Sin(a); } if (s.shape > 1) dir.z = Math.Abs(dir.z); float k3 = k * k * k; pos = dir * (s.radius * MathF.Cbrt(k3 + (1 - k3) * u)); break; }
                case 4: case 7: case 8: case 9: { float f = MathF.Sqrt(k * k + (1 - k * k) * u), t = s.angle * Mathf.Deg2Rad * f, c = MathF.Cos(a), v = MathF.Sin(a); pos = new Vector3(c, v, 0) * (s.radius * f); dir = new(c * MathF.Sin(t), v * MathF.Sin(t), MathF.Cos(t)); if (s.shape > 7) pos += dir * (s.shapeLen * Rnd()); break; }
                case 10: case 11: { float f = MathF.Sqrt(k * k + (1 - k * k) * u); dir = new(MathF.Cos(a), MathF.Sin(a), 0); pos = dir * (s.radius * f); break; }
                case 5: case 18: pos = new(Rnd() - .5f, Rnd() - .5f, s.shape == 18 ? 0 : Rnd() - .5f); break;
                case 15: { pos = new(Rnd() - .5f, Rnd() - .5f, Rnd() - .5f); int x = (int)(Rnd() * 3); pos[x] = pos[x] < 0 ? -.5f : .5f; break; }
                case 16: { pos = new(Rnd() - .5f, Rnd() - .5f, Rnd() - .5f); int x = (int)(Rnd() * 3); for (int i = 0; i < 3; i++) if (i != x) pos[i] = pos[i] < 0 ? -.5f : .5f; break; }
                case 12: pos = new((Rnd() * 2 - 1) * s.radius, 0, 0); dir = new(0, 1, 0); break;
                case 17: { var c = new Vector3(MathF.Cos(a), MathF.Sin(a), 0); float w = Rnd() * 2 * MathF.PI; dir = c * MathF.Cos(w) + new Vector3(0, 0, MathF.Sin(w)); pos = c * s.radius + dir * (s.donut * MathF.Sqrt(u)); break; }
            }
            var q = Quaternion.Euler(s.sRot); pos = q * Vector3.Scale(pos, s.sScale) + s.sPos; dir = q * dir; if (s.rndDir > 0) dir = Vector3.LerpUnclamped(dir, Ball(), s.rndDir); if (s.sphDir > 0 && pos.sqrMagnitude > 0) dir = Vector3.LerpUnclamped(dir, pos.normalized, s.sphDir); dir = dir.normalized; if (s.rndPos > 0) pos += Ball() * (s.rndPos * Rnd());
        }
        void Advance(int i, float dt, in Matrix4x4 sys, Quaternion rot, Vector3 sc)
        {
            ref var q = ref p[i]; float old = q.total - q.life; q.life -= dt; if (s.subOn) Subs(ref q, old, Math.Min(q.total, old + dt), dt, sys); if (q.life <= 0) { p[i] = p[--n]; return; }
            float t = 1 - q.life / q.total; bool local = s.space == 0; if (!s.gravity.Zero) { var g = new Vector3(0, -9.81f, 0) * (s.gravity.At(time / Math.Max(1e-4f, s.length) % 1, R(q.seed, 7)) * dt); q.vel += local ? Quaternion.Inverse(rot) * g : g; }
            if (s.forceOn) { float f = R(q.seed, 8); q.vel += Turn(new(s.fx.At(t, f), s.fy.At(t, f), s.fz.At(t, f)), s.forceWorld, local, rot, sc) * dt; }
            Vector3 add = default; float mod = 1; if (s.velOn)
            {
                float r = R(q.seed, 9); add = Turn(new(s.vx.At(t, r), s.vy.At(t, R(q.seed, 10)), s.vz.At(t, R(q.seed, 11))), s.velWorld, local, rot, sc); mod = s.speedMod.At(t, r); var w = new Vector3(s.ox.At(t, r), s.oy.At(t, r), s.oz.At(t, r)); float rad = s.radial.At(t, r);
                if (w.sqrMagnitude > 0 || rad != 0)
                {
                    var c = new Vector3(s.oox.At(t, r), s.ooy.At(t, r), s.ooz.At(t, r)); if (!local) { c = Geo.Point(sys, c); w = rot * w; } var d = q.pos - c; float m = w.magnitude, h = dt * mod;
                    if (m > 0 && h > 0) { var e = Quaternion.AngleAxis(m * h * Mathf.Rad2Deg, w / m) * d; add += (e - d) / h; d = e; } if (rad != 0 && d.sqrMagnitude > 0) add += d.normalized * rad;
                }
            }
            if (s.clampOn)
            {
                var v = q.vel + add; float k = 1 - MathF.Pow(1 - Math.Clamp(s.dampen, 0, 1), dt * 30), r = R(q.seed, 12); if (s.clampSep) { var m = new Vector3(s.cx.At(t, r), s.cy.At(t, r), s.cz.At(t, r)); for (int x = 0; x < 3; x++) if (Math.Abs(v[x]) > m[x]) v[x] = Mathf.LerpUnclamped(v[x], Math.Sign(v[x]) * m[x], k); } else { float g = v.magnitude, m = s.cmag.At(t, r); if (g > m && g > 0) v *= (g + (m - g) * k) / g; }
                if (!s.drag.Zero) { float d = s.drag.At(t, r), g = v.magnitude; if (s.dragSize) { float z = Math.Max(q.size.x, Math.Max(q.size.y, q.size.z)) / 2; d *= MathF.PI * z * z; } if (s.dragVel) d *= g; v *= Math.Max(0, 1 - d * dt); } q.vel = v - add;
            }
            q.move = (q.vel + add) * mod; q.pos += q.move * dt; if (s.rotOn) { float r = R(q.seed, 13), z = s.az.At(t, r); q.rot += (s.rotSep ? new Vector3(s.ax.At(t, r), s.ay.At(t, r), z) : new Vector3(0, 0, z)) * (dt * q.flip); }
        }
        static Vector3 Turn(Vector3 v, bool world, bool local, Quaternion rot, Vector3 sc) => world == !local ? v : world ? Quaternion.Inverse(rot) * v : rot * Vector3.Scale(v, sc);
        /// <summary>Lets the effects attached to a particle follow it, or go off when it ends.</summary>
        void Subs(ref Pt q, float a0, float a1, float dt, in Matrix4x4 sys)
        {
            foreach (var u in s.subs)
            {
                if (u.type is not (0 or 2) || u.type == 2 && q.life > 0) continue; var c = Of(u.ps); if (c == null || ReferenceEquals(c, this) || !c.go.active || !c.s.emitOn || u.chance < 1 && R(q.seed, 20) > u.chance) continue; c.isSub = true; if (!c.playing) { c.playing = true; c.n = 0; } c.emitting = false; if (!c.running) { c.running = true; Running.Add(c); }
                var at = s.space == 0 ? Geo.Point(sys, q.pos) : q.pos; float t = 1 - Math.Max(0, q.life) / q.total; var tint = (u.props & 1) != 0 ? Tint(q, t) : new Color(1, 1, 1, 1); float grow = (u.props & 2) != 0 ? Size(q, t).x : 1; var rot = c.go.tr.Rotation; var sc = c.Scale; var home = c.Sys; var m = home; m.m03 = at.x; m.m13 = at.y; m.m23 = at.z; int had = c.n;
                if (u.type == 2) { float zero = 0; c.Pour(0, 0, 0, ref zero, m, rot, sc, tint, grow); } else { float end = c.s.loop ? a1 : Math.Min(a1, c.s.length); if (end > a0) c.Pour(a0, end, dt, ref q.carry, m, rot, sc, tint, grow); }
                if (c.s.space == 0 && c.n > had) { var off = Geo.Point(Geo.Inverse(home), at); for (int i = had; i < c.n; i++) c.p[i].pos += off; }
            }
        }
        public Color Tint(in Pt q, float t) => s.colOn ? q.col * s.col.At(t, R(q.seed, 14)) : q.col;
        public Vector3 Size(in Pt q, float t) { if (!s.sizeOn) return q.size; float r = R(q.seed, 15), x = s.lx.At(t, r); return s.sizeSep ? new(q.size.x * x, q.size.y * s.ly.At(t, r), q.size.z * s.lz.At(t, r)) : q.size * x; }
        public Vector4 Custom(in Pt q, int i, float t) { if (!s.customOn || s.cMode[i] == 0) return default; float r = R(q.seed, 16 + (uint)i); if (s.cMode[i] == 2) return Props.V(s.cCol[i].At(t, r)); Vector4 v = default; for (int k = 0; k < s.cCount[i] && k < 4; k++) v[k] = s.cVec[i][k].At(t, r); return v; }
        /// <summary>The part of the picture a particle shows: lower left and size.</summary>
        public Vector4 Cell(in Pt q, float t, out NTex tex, out int frame)
        {
            tex = null; frame = 0; if (!s.uvOn) return new(0, 0, 1, 1); int all = s.uvMode == 1 ? s.sprites.Length : s.uvAnim == 1 ? s.tilesX : s.tilesX * s.tilesY; if (all < 1) return new(0, 0, 1, 1); float r = R(q.seed, 18), f = s.frame.At(t, r) * s.cycles + s.frame0.At(0, R(q.seed, 19)); frame = (int)MathF.Floor(f * all + 1e-4f) % all; if (frame < 0) frame += all;
            if (s.uvMode == 1) { var sp = NSprite.Of(s.sprites[frame]); if (sp == null) return new(0, 0, 1, 1); tex = sp.Tex; float x0 = 1, y0 = 1, x1 = 0, y1 = 0; foreach (var v in sp.uv) { x0 = Math.Min(x0, v.x); y0 = Math.Min(y0, v.y); x1 = Math.Max(x1, v.x); y1 = Math.Max(y1, v.y); } return new(x0, y0, x1 - x0, y1 - y0); }
            int cx = frame % s.tilesX, cy = s.uvAnim == 1 ? s.uvRowMode == 1 ? (int)(R(q.seed, 21) * s.tilesY) : s.uvRow : frame / s.tilesX; float w = 1f / s.tilesX, h = 1f / s.tilesY; return new(cx * w, 1 - (cy + 1) * h, w, h);
        }
    }

    [For("UnityEngine.ParticleSystem")]
    public static class ParticleCalls
    {
        internal static NParticles N(ParticleSystem p) => Table.Get<NParticles>(p) ?? throw new NullReferenceException();
        static void Each(ParticleSystem p, bool kids, Action<NParticles> a) { var n = N(p); a(n); if (kids) Walk(n.go.tr, a); } static void Walk(NTransform t, Action<NParticles> a) { foreach (var k in t.kids.ToArray()) { foreach (var c in k.go.comps.ToArray()) if (c is NParticles q) a(q); Walk(k, a); } }
        public static void Play(ParticleSystem p, bool kids) { Each(p, kids, n => n.MarkSubs()); Each(p, kids, n => { if (n.go.active) n.Play(); }); }
        public static void Pause(ParticleSystem p, bool kids) => Each(p, kids, n => { if (n.playing) n.paused = true; }); public static void Stop(ParticleSystem p, bool kids, ParticleSystemStopBehavior b) => Each(p, kids, n => n.Stop(b == ParticleSystemStopBehavior.StopEmittingAndClear)); public static void Clear(ParticleSystem p, bool kids) => Each(p, kids, n => n.n = 0);
        public static bool IsAlive(ParticleSystem p, bool kids) { bool b = false; Each(p, kids, n => b |= n.playing); return b; }
        public static bool get_isPlaying(ParticleSystem p) => N(p).playing && !N(p).paused; public static bool get_isEmitting(ParticleSystem p) => N(p).playing && N(p).emitting && !N(p).paused; public static bool get_isStopped(ParticleSystem p) => !N(p).playing; public static bool get_isPaused(ParticleSystem p) => N(p).paused; public static int get_particleCount(ParticleSystem p) => N(p).n;
        public static float get_time(ParticleSystem p) { var n = N(p); return n.s.loop && n.s.length > 0 ? n.time % n.s.length : Math.Min(n.time, n.s.length); } public static void set_time(ParticleSystem p, float v) => N(p).time = v;
        public static uint get_randomSeed(ParticleSystem p) => (uint)N(p).s.seed; public static void set_randomSeed(ParticleSystem p, uint v) => N(p).W.seed = (int)v; public static bool get_useAutoRandomSeed(ParticleSystem p) => N(p).s.autoSeed; public static void set_useAutoRandomSeed(ParticleSystem p, bool v) => N(p).W.autoSeed = v;
        public static void Simulate(ParticleSystem p, float t, bool kids, bool restart, bool fixedStep) => Each(p, kids, n => { if (restart) { n.Stop(true); n.Play(); } n.paused = false; for (float a = 0; a < t; a += 1 / 60f) n.Step(Math.Min(1 / 60f, t - a)); n.paused = true; });
        public static void Emit_Internal(ParticleSystem p, int count) { var n = N(p); if (!n.playing) { n.Play(); n.emitting = false; } for (int i = 0; i < count; i++) n.Emit(0, n.time, n.Sys, n.go.tr.Rotation, n.Scale, new(1, 1, 1, 1), 1); }
    }
    [For("UnityEngine.ParticleSystem/MainModule")]
    public static class ParticleMain
    {
        static NParticles N(ref ParticleSystem.MainModule m) => ParticleCalls.N(m.m_ParticleSystem);
        public static void get_startColor_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxGradient r) => r = N(ref m).s.startColor.Out(); public static void set_startColor_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxGradient v) => N(ref m).W.startColor = MG.In(v);
        public static float get_duration_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.length; public static void set_duration_Injected(ref ParticleSystem.MainModule m, float v) => N(ref m).W.length = v; public static bool get_loop_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.loop; public static void set_loop_Injected(ref ParticleSystem.MainModule m, bool v) => N(ref m).W.loop = v;
        public static bool get_playOnAwake_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.awake; public static void set_playOnAwake_Injected(ref ParticleSystem.MainModule m, bool v) => N(ref m).W.awake = v; public static float get_simulationSpeed_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.speed; public static void set_simulationSpeed_Injected(ref ParticleSystem.MainModule m, float v) => N(ref m).W.speed = v;
        public static bool get_useUnscaledTime_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.unscaled; public static void set_useUnscaledTime_Injected(ref ParticleSystem.MainModule m, bool v) => N(ref m).W.unscaled = v; public static int get_maxParticles_Injected(ref ParticleSystem.MainModule m) => N(ref m).s.maxCount; public static void set_maxParticles_Injected(ref ParticleSystem.MainModule m, int v) => N(ref m).W.maxCount = v;
        public static void get_startSize_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve r) => r = N(ref m).s.sx.Out(); public static void set_startSize_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve v) => N(ref m).W.sx = MM.In(v); public static void get_startSpeed_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve r) => r = N(ref m).s.startSpeed.Out(); public static void set_startSpeed_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve v) => N(ref m).W.startSpeed = MM.In(v);
        public static void get_startLifetime_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve r) => r = N(ref m).s.life.Out(); public static void set_startLifetime_Injected(ref ParticleSystem.MainModule m, ref ParticleSystem.MinMaxCurve v) => N(ref m).W.life = MM.In(v);
    }
    [For("UnityEngine.ParticleSystem/EmissionModule")]
    public static class ParticleEmission
    {
        static NParticles N(ref ParticleSystem.EmissionModule m) => ParticleCalls.N(m.m_ParticleSystem); public static bool get_enabled_Injected(ref ParticleSystem.EmissionModule m) => N(ref m).s.emitOn; public static void set_enabled_Injected(ref ParticleSystem.EmissionModule m, bool v) => N(ref m).W.emitOn = v;
        public static void get_rateOverTime_Injected(ref ParticleSystem.EmissionModule m, ref ParticleSystem.MinMaxCurve r) => r = N(ref m).s.rate.Out(); public static void set_rateOverTime_Injected(ref ParticleSystem.EmissionModule m, ref ParticleSystem.MinMaxCurve v) => N(ref m).W.rate = MM.In(v);
        public static int get_burstCount_Injected(ref ParticleSystem.EmissionModule m) => N(ref m).s.bursts.Length; public static void set_burstCount_Injected(ref ParticleSystem.EmissionModule m, int v) => Array.Resize(ref N(ref m).W.bursts, v);
        public static void SetBurst_Injected(ref ParticleSystem.EmissionModule m, int i, ref ParticleSystem.Burst b) { var w = N(ref m).W; if (i >= w.bursts.Length) Array.Resize(ref w.bursts, i + 1); w.bursts[i] = new PSet.Burst { time = b.m_Time, count = MM.In(b.m_Count), cycles = b.m_RepeatCount, every = b.m_RepeatInterval, chance = 1 - b.m_InvProbability }; }
        public static void GetBurst_Injected(ref ParticleSystem.EmissionModule m, int i, ref ParticleSystem.Burst r) { var b = N(ref m).s.bursts[i]; r = new ParticleSystem.Burst { m_Time = b.time, m_Count = b.count.Out(), m_RepeatCount = b.cycles, m_RepeatInterval = b.every, m_InvProbability = 1 - b.chance }; }
    }
    [For("UnityEngine.ParticleSystem/ShapeModule")]
    public static class ParticleShape
    {
        static NParticles N(ref ParticleSystem.ShapeModule m) => ParticleCalls.N(m.m_ParticleSystem); public static bool get_enabled_Injected(ref ParticleSystem.ShapeModule m) => N(ref m).s.shapeOn; public static void set_enabled_Injected(ref ParticleSystem.ShapeModule m, bool v) => N(ref m).W.shapeOn = v;
        public static float get_radius_Injected(ref ParticleSystem.ShapeModule m) => N(ref m).s.radius; public static void set_radius_Injected(ref ParticleSystem.ShapeModule m, float v) => N(ref m).W.radius = v;
        public static void get_scale_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 r) => r = N(ref m).s.sScale; public static void set_scale_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 v) => N(ref m).W.sScale = v; public static void get_position_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 r) => r = N(ref m).s.sPos; public static void set_position_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 v) => N(ref m).W.sPos = v; public static void get_rotation_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 r) => r = N(ref m).s.sRot; public static void set_rotation_Injected(ref ParticleSystem.ShapeModule m, ref Vector3 v) => N(ref m).W.sRot = v;
    }
}
