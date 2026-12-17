using System; using System.Text;
namespace Rcg
{
    /// <summary>The name table of the sound banks: text split into pieces that are shared by all names starting the same way.</summary>
    public static class StringTree
    {
        public static void Read(byte[] d, Action<string, Guid> give)
        {
            if (d.Length < 32) return; int n = BitConverter.ToUInt16(d, 4) >> 1, nodes = 8, ids = nodes + n * 8, text = 0; ids += 4; text = ids + (BitConverter.ToUInt16(d, ids - 4) >> 1) * 16 + 2;
            void Go(int i, string before, int depth)
            {
                uint a = BitConverter.ToUInt32(d, nodes + i * 8), b = BitConverter.ToUInt32(d, nodes + i * 8 + 4); int s = (int)(a & 0xffffff), first = (int)(b & 0xffffff), count = (int)(b >> 24); if (depth > 200) throw new Exception("damaged name table");
                if (s != 0xffffff) { int e = Array.IndexOf(d, (byte)0, text + s); before += Encoding.UTF8.GetString(d, text + s, e - text - s); } if (count == 0) { give(before, new Guid(d.AsSpan(ids + first * 16, 16))); return; } for (int k = 0; k < count; k++) Go(first + k, before, depth + 1);
            }
            if (n > 0) Go(0, "", 0);
        }
    }
}
