using System; using System.IO; using System.IO.Compression; using System.Linq; using System.Text; using System.Runtime.InteropServices;
/// <summary>A hidden window with an OpenGL context, so drawing can be tested on this PC.</summary>
static unsafe class GlWindow
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr w);
    [StructLayout(LayoutKind.Sequential)] struct PFD { public short size, ver; public int flags; public byte type, color; fixed byte a[12]; public byte accum; fixed byte b[4]; public byte depth, stencil, aux, layer, res; public int m1, m2, m3; }
    [DllImport("gdi32")] static extern int ChoosePixelFormat(IntPtr dc, ref PFD p);
    [DllImport("gdi32")] static extern bool SetPixelFormat(IntPtr dc, int f, ref PFD p);
    [DllImport("opengl32")] static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32")] static extern bool wglMakeCurrent(IntPtr dc, IntPtr c);
    [DllImport("opengl32", CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string n);
    public static void Open()
    {
        var w = CreateWindowExW(0, "STATIC", "rcg", unchecked((int)0x80000000), 0, 0, 64, 64, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); var dc = GetDC(w);
        var p = new PFD { size = 40, ver = 1, flags = 4 | 32 | 1, color = 32, depth = 24, stencil = 8 }; SetPixelFormat(dc, ChoosePixelFormat(dc, ref p), ref p); var c = wglCreateContext(dc); if (c == IntPtr.Zero || !wglMakeCurrent(dc, c)) throw new Exception("no OpenGL here");
        var lib = NativeLibrary.Load("opengl32"); Rcg.Gl.Load(n => { var a = wglGetProcAddress(n); return (long)a is >= 0 and <= 3 or -1 ? NativeLibrary.TryGetExport(lib, n, out a) ? a : IntPtr.Zero : a; });
    }
}

static class Png
{
    static readonly uint[] T = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; return c; }).ToArray();
    /// <summary>Saves RGBA pixels whose first row is the bottom of the picture.</summary>
    public static void Save(string path, byte[] px, int w, int h)
    {
        var raw = new byte[h * (w * 3 + 1)]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 3; c++) raw[y * (w * 3 + 1) + 1 + x * 3 + c] = px[((h - 1 - y) * w + x) * 4 + c];
        using var f = File.Create(path); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); void Chunk(string n, byte[] d) { var b = Encoding.ASCII.GetBytes(n).Concat(d).ToArray(); uint c = 0xFFFFFFFF; foreach (byte v in b) c = T[(c ^ v) & 255] ^ c >> 8; f.Write(BE(d.Length)); f.Write(b); f.Write(BE((int)~c)); } static byte[] BE(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        Chunk("IHDR", BE(w).Concat(BE(h)).Concat(new byte[] { 8, 2, 0, 0, 0 }).ToArray()); var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Fastest, true)) z.Write(raw); Chunk("IDAT", m.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }
}
