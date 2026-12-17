using System; using System.IO; using System.Runtime.InteropServices; using UnityEngine;
namespace Rcg
{
    /// <summary>A film played by Android's media player. Its pictures arrive in a special texture and are copied into a normal one.</summary>
    public sealed unsafe class AndroidFilm : IFilm
    {
        const string H = "rcghost"; [DllImport(H)] static extern int film_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, long at, long size, int texture); [DllImport(H)] static extern int film_get(int id, int what); [DllImport(H)] static extern void film_act(int id, int what, float value); [DllImport(H)] static extern int film_frame(int id, float* matrix);
        const uint External = 0x8D65; static uint program; static int matrix; readonly int id; uint outer; NTex into; float volume = -1;
        public static IFilm Open(string url)
        {
            url = Player.Where(url); int z = url.IndexOf("!/", StringComparison.Ordinal); string path = url; long at = 0, size; if (z >= 0) { path = url[(url.IndexOf("file://", StringComparison.Ordinal) + 7)..z]; using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1); (at, size) = Bundle.Entry(f, url[(z + 2)..]); } else size = new FileInfo(path).Length;
            uint t = Gl.Gen(1); Gl.ActiveTexture(0x84C0); Gl.BindTexture(External, t); foreach (var (p, v) in new[] { (0x2801u, 0x2601), (0x2800u, 0x2601), (0x2802u, 0x812F), (0x2803u, 0x812F) }) Gl.TexParameteri(External, p, v); int id = film_open(path, at, size, (int)t); if (id < 0) { Gl.DeleteTextures(1, &t); return null; } return new AndroidFilm(id, t);
        }
        AndroidFilm(int i, uint t) { id = i; outer = t; }
        int State => film_get(id, 0); public bool Ready => (State & 1) != 0; public bool Ended => (State & 2) != 0; public int Width => film_get(id, 1); public int Height => film_get(id, 2); public double Length => film_get(id, 3) / 1000.0; public double Time => film_get(id, 4) / 1000.0;
        public void Play() => film_act(id, 0, 0); public void Pause() => film_act(id, 1, 0); public void Volume(float v) { if (v != volume) film_act(id, 2, volume = v); }
        public NTex Frame()
        {
            float* m = stackalloc float[16]; if (film_frame(id, m) == 0) return (State & 8) != 0 ? into : null; if (program == 0) Make(); Draw.Flush();
            if (into == null) { var r = (RenderTexture)Life.Blank(typeof(RenderTexture)); RenderTextureCalls.Internal_Create(r); into = Table.Get<NTex>(r); into.name = "Film"; into.w = Math.Max(16, Width); into.h = Math.Max(16, Height); into.depthBits = 0; into.Create(); }
            Gl.BindFramebuffer(0x8D40, into.fbo); Gl.Viewport(0, 0, into.w, into.h); foreach (uint c in new[] { 0xBE2u, 0xB44u, 0xB71u, 0xB90u, 0xC11u, 0x8037u }) Gl.Disable(c); Gl.ColorMask(1, 1, 1, 1); Gl.UseProgram(program); Gl.ActiveTexture(0x84C0); Gl.BindSampler(0, 0); Gl.BindTexture(External, outer);
            Gl.UniformMatrix4fv(matrix, 1, 0, m); Gl.DrawArrays(4, 0, 3); Gl.BindTexture(External, 0); Draw.TargetChanged(); return into;
        }
        static void Make()
        {
            program = Gl.Link(Gl.Compile(0x8B31, "#version 300 es\nuniform mat4 m; out vec2 uv; void main(){ vec2 p = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.; uv = (m * vec4(p, 0., 1.)).xy; gl_Position = vec4(p * 2. - 1., 0., 1.); }"),
                Gl.Compile(0x8B30, "#version 300 es\n#extension GL_OES_EGL_image_external_essl3 : require\nprecision highp float; uniform samplerExternalOES t; in vec2 uv; out vec4 c; void main(){ c = vec4(texture(t, uv).rgb, 1.); }")); matrix = Gl.GetUniformLocation(program, "m");
        }
        public void Dispose() { film_act(id, 3, 0); fixed (uint* p = &outer) Gl.DeleteTextures(1, p); if (into != null) { into.Release(); into = null; } }
    }
}
