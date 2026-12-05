# Makes print-ready copies of binary STL files:
#  -Flip rotates 180 deg about X (x, -y, -z); a rotation keeps triangle winding valid.
#  The part is then centred in X/Y and its lowest point moved to Z = 0.
param([string]$In, [string]$Out, [switch]$Flip, [switch]$YDown)
#  -YDown rotates -90 deg about X (x, z, -y): the part's +Y face (the bolt's grip face) lands on the bed.
Add-Type -TypeDefinition @'
using System; using System.IO;
public static class StlOrient {
    // rotation applied to (x, y, z): flip = (x, -y, -z); ydown = (x, z, -y); none = identity
    static float[] Rot(float x, float y, float z, int mode) {
        if (mode == 1) return new float[] { x, -y, -z };
        if (mode == 2) return new float[] { x, z, -y };
        return new float[] { x, y, z };
    }
    static float[] P(byte[] b, int q) { return new float[] { BitConverter.ToSingle(b, q), BitConverter.ToSingle(b, q + 4), BitConverter.ToSingle(b, q + 8) }; }
    public static string Run(string input, string output, bool flip, bool ydown) {
        byte[] b = File.ReadAllBytes(input);
        uint n = BitConverter.ToUInt32(b, 80);
        int mode = ydown ? 2 : (flip ? 1 : 0);
        float[] mn = { 1e9f, 1e9f, 1e9f }, mx = { -1e9f, -1e9f, -1e9f };
        for (int i = 0; i < n; i++) for (int k = 0; k < 3; k++) {
            float[] s = P(b, 84 + i * 50 + 12 + k * 12);
            float[] p = Rot(s[0], s[1], s[2], mode);
            for (int a = 0; a < 3; a++) { mn[a] = Math.Min(mn[a], p[a]); mx[a] = Math.Max(mx[a], p[a]); }
        }
        float[] off = { -(mn[0] + mx[0]) / 2, -(mn[1] + mx[1]) / 2, -mn[2] };
        byte[] o = (byte[])b.Clone();
        for (int i = 0; i < n; i++) {
            int t = 84 + i * 50;
            float[] nv = P(b, t); float[] nr = Rot(nv[0], nv[1], nv[2], mode);
            for (int a = 0; a < 3; a++) Put(o, t + a * 4, nr[a]);
            for (int k = 0; k < 3; k++) {
                int q = t + 12 + k * 12;
                float[] s = P(b, q); float[] r = Rot(s[0], s[1], s[2], mode);
                for (int a = 0; a < 3; a++) Put(o, q + a * 4, r[a] + off[a]);
            }
        }
        File.WriteAllBytes(output, o);
        return string.Format("{0}: {1} triangles, {2:F1} x {3:F1} x {4:F1} mm, orientation={5}",
            Path.GetFileName(output), n, mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2], mode == 2 ? "grip face down" : (mode == 1 ? "flipped" : "as modelled"));
    }
    static void Put(byte[] o, int at, float v) { Array.Copy(BitConverter.GetBytes(v), 0, o, at, 4); }
}
'@ -ErrorAction SilentlyContinue
[StlOrient]::Run($In, $Out, [bool]$Flip, [bool]$YDown)
