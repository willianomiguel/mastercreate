using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace MasterCreateGpuHost;

// ============================================================================
// 1. ÁLGEBRA 3D E TRANSFORMAÇÕES HIERÁRQUICAS (Mat4)
// ============================================================================

public readonly struct Mat4
{
    public readonly double M00, M01, M02, M03;
    public readonly double M10, M11, M12, M13;
    public readonly double M20, M21, M22, M23;
    public readonly double M30, M31, M32, M33;

    public static readonly Mat4 Identity = new(
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 1, 0,
        0, 0, 0, 1);

    public Mat4(
        double m00, double m01, double m02, double m03,
        double m10, double m11, double m12, double m13,
        double m20, double m21, double m22, double m23,
        double m30, double m31, double m32, double m33)
    {
        M00 = m00; M01 = m01; M02 = m02; M03 = m03;
        M10 = m10; M11 = m11; M12 = m12; M13 = m13;
        M20 = m20; M21 = m21; M22 = m22; M23 = m23;
        M30 = m30; M31 = m31; M32 = m32; M33 = m33;
    }

    public static Mat4 Translation(double x, double y, double z) => new(
        1, 0, 0, x,
        0, 1, 0, y,
        0, 0, 1, z,
        0, 0, 0, 1);

    public static Mat4 Scale(double x, double y, double z) => new(
        x, 0, 0, 0,
        0, y, 0, 0,
        0, 0, z, 0,
        0, 0, 0, 1);

    public static Mat4 RotationX(double rad)
    {
        double c = Math.Cos(rad), s = Math.Sin(rad);
        return new(1, 0, 0, 0, 0, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1);
    }

    public static Mat4 RotationY(double rad)
    {
        double c = Math.Cos(rad), s = Math.Sin(rad);
        return new(c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, 0, 0, 0, 1);
    }

    public static Mat4 RotationZ(double rad)
    {
        double c = Math.Cos(rad), s = Math.Sin(rad);
        return new(c, -s, 0, 0, s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
    }

    public static Mat4 operator *(in Mat4 a, in Mat4 b) => new(
        a.M00 * b.M00 + a.M01 * b.M10 + a.M02 * b.M20 + a.M03 * b.M30,
        a.M00 * b.M01 + a.M01 * b.M11 + a.M02 * b.M21 + a.M03 * b.M31,
        a.M00 * b.M02 + a.M01 * b.M12 + a.M02 * b.M22 + a.M03 * b.M32,
        a.M00 * b.M03 + a.M01 * b.M13 + a.M02 * b.M23 + a.M03 * b.M33,

        a.M10 * b.M00 + a.M11 * b.M10 + a.M12 * b.M20 + a.M13 * b.M30,
        a.M10 * b.M01 + a.M11 * b.M11 + a.M12 * b.M21 + a.M13 * b.M31,
        a.M10 * b.M02 + a.M11 * b.M12 + a.M12 * b.M22 + a.M13 * b.M32,
        a.M10 * b.M03 + a.M11 * b.M13 + a.M12 * b.M23 + a.M13 * b.M33,

        a.M20 * b.M00 + a.M21 * b.M10 + a.M22 * b.M20 + a.M23 * b.M30,
        a.M20 * b.M01 + a.M21 * b.M11 + a.M22 * b.M21 + a.M23 * b.M31,
        a.M20 * b.M02 + a.M21 * b.M12 + a.M22 * b.M22 + a.M23 * b.M32,
        a.M20 * b.M03 + a.M21 * b.M13 + a.M22 * b.M23 + a.M23 * b.M33,

        a.M30 * b.M00 + a.M31 * b.M10 + a.M32 * b.M20 + a.M33 * b.M30,
        a.M30 * b.M01 + a.M31 * b.M11 + a.M32 * b.M21 + a.M33 * b.M31,
        a.M30 * b.M02 + a.M31 * b.M12 + a.M32 * b.M22 + a.M33 * b.M32,
        a.M30 * b.M03 + a.M31 * b.M13 + a.M32 * b.M23 + a.M33 * b.M33);

    public V3 TransformPoint(V3 p) => new(
        M00 * p.X + M01 * p.Y + M02 * p.Z + M03,
        M10 * p.X + M11 * p.Y + M12 * p.Z + M13,
        M20 * p.X + M21 * p.Y + M22 * p.Z + M23);

    public V3 TransformVector(V3 v) => new(
        M00 * v.X + M01 * v.Y + M02 * v.Z,
        M10 * v.X + M11 * v.Y + M12 * v.Z,
        M20 * v.X + M21 * v.Y + M22 * v.Z);
}

// ============================================================================
// 2. MALHA 3D E RIG ARTICULADO COM PIVÔS NOMEADOS
// ============================================================================

public sealed class MeshData
{
    public V3[] Verts { get; }
    public Face3D[] Faces { get; }
    public bool DoubleSided { get; set; }
    public V3 BoundsCenter { get; }
    public double BoundsRadius { get; }

    public MeshData(V3[] verts, Face3D[] faces, bool doubleSided = false)
    {
        Verts = verts;
        Faces = faces;
        DoubleSided = doubleSided;
        if (verts.Length > 0)
        {
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                V3 v = verts[i];
                if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
                if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
                if (v.Z < minZ) minZ = v.Z; if (v.Z > maxZ) maxZ = v.Z;
            }
            BoundsCenter = new V3((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
            double r2 = 0.0;
            for (int i = 0; i < verts.Length; i++)
            {
                double dx = verts[i].X - BoundsCenter.X;
                double dy = verts[i].Y - BoundsCenter.Y;
                double dz = verts[i].Z - BoundsCenter.Z;
                double d2 = dx * dx + dy * dy + dz * dz;
                if (d2 > r2) r2 = d2;
            }
            BoundsRadius = Math.Sqrt(r2);
        }
    }

    public MeshData WithColor(SKColor col, SKColor? accentCol = null)
    {
        var f = new Face3D[Faces.Length];
        for (int i = 0; i < Faces.Length; i++)
        {
            var src = Faces[i];
            f[i] = new Face3D(src.Indices, src.Normal, src.IsAccentFace && accentCol.HasValue ? accentCol.Value : col, src.IsAccentFace);
        }
        return new MeshData(Verts, f, DoubleSided);
    }

    public MeshData Transformed(in Mat4 m)
    {
        var nv = new V3[Verts.Length];
        for (int i = 0; i < Verts.Length; i++) nv[i] = m.TransformPoint(Verts[i]);
        var nf = new Face3D[Faces.Length];
        for (int i = 0; i < Faces.Length; i++)
        {
            var fc = Faces[i];
            V3 n = ComputeOutwardNormal(nv, fc.Indices);
            if (n.Length < 1e-8) n = m.TransformVector(fc.Normal).Unit();
            nf[i] = new Face3D(fc.Indices, n, fc.BaseColor, fc.IsAccentFace);
        }
        return new MeshData(nv, nf, DoubleSided);
    }

    public static V3 ComputeOutwardNormal(V3[] verts, int[] idx)
    {
        if (idx.Length < 3) return V3.Up;
        // Método de Newell (robusto para N-gons e triângulos)
        double nx = 0, ny = 0, nz = 0;
        for (int i = 0; i < idx.Length; i++)
        {
            V3 a = verts[idx[i]];
            V3 b = verts[idx[(i + 1) % idx.Length]];
            nx += (a.Y - b.Y) * (a.Z + b.Z);
            ny += (a.Z - b.Z) * (a.X + b.X);
            nz += (a.X - b.X) * (a.Y + b.Y);
        }
        var n = new V3(nx, ny, nz);
        return n.Length > 1e-9 ? n.Unit() : V3.Up;
    }
}

public sealed class RigMeshSlot
{
    public MeshData Mesh { get; set; }
    public string ColorRole { get; set; } = "primary"; // primary, secondary, accent, dark, metal, glass, glow
    public SKColor? OverrideColor { get; set; }
    public bool DoubleSided { get; set; }

    public RigMeshSlot(MeshData mesh, string colorRole = "primary", SKColor? overrideColor = null, bool doubleSided = false)
    {
        Mesh = mesh;
        ColorRole = colorRole;
        OverrideColor = overrideColor;
        DoubleSided = doubleSided;
    }
}

/// <summary>
/// Nó hierárquico articulado com pivô local nomeado. Permite animar rotores, rodas, pernas, braços e tampas em 1 linha.
/// </summary>
public sealed class RigNode
{
    public string Name { get; }
    public V3 Position { get; set; } = V3.Zero;
    public V3 Pivot { get; set; } = V3.Zero;
    public double RotXDeg { get; set; }
    public double RotYDeg { get; set; }
    public double RotZDeg { get; set; }
    public V3 Scale { get; set; } = new(1, 1, 1);
    public bool Visible { get; set; } = true;

    public List<RigMeshSlot> Meshes { get; } = new();
    public List<RigNode> Children { get; } = new();

    public RigNode(string name) => Name = name;

    public RigNode AddMesh(MeshData mesh, string role = "primary", SKColor? overrideColor = null, bool doubleSided = false)
    {
        Meshes.Add(new RigMeshSlot(mesh, role, overrideColor, doubleSided));
        return this;
    }

    public RigNode AddChild(RigNode child)
    {
        Children.Add(child);
        return this;
    }

    public RigNode? Find(string name)
    {
        if (string.Equals(Name, name, StringComparison.OrdinalIgnoreCase)) return this;
        foreach (var ch in Children)
        {
            var hit = ch.Find(name);
            if (hit != null) return hit;
        }
        return null;
    }

    public Mat4 GetLocalMatrix()
    {
        const double d2r = Math.PI / 180.0;
        var tPos = Mat4.Translation(Position.X, Position.Y, Position.Z);
        var tPiv = Mat4.Translation(Pivot.X, Pivot.Y, Pivot.Z);
        var tInvPiv = Mat4.Translation(-Pivot.X, -Pivot.Y, -Pivot.Z);
        var r = Mat4.RotationY(RotYDeg * d2r) * Mat4.RotationX(RotXDeg * d2r) * Mat4.RotationZ(RotZDeg * d2r);
        var s = Mat4.Scale(Scale.X, Scale.Y, Scale.Z);
        return tPos * tPiv * r * s * tInvPiv;
    }
}

// ============================================================================
// 3. CONSTRUTORES PARAMÉTRICOS 3D (Primitivas, Lathe, SweepTube, Extrusão 2D/SVG)
// ============================================================================

public static class MeshBuilder
{
    public static MeshData Combine(params MeshData[] parts)
    {
        int totalV = parts.Sum(p => p.Verts.Length);
        int totalF = parts.Sum(p => p.Faces.Length);
        var verts = new V3[totalV];
        var faces = new Face3D[totalF];
        int vOff = 0, fOff = 0;
        foreach (var part in parts)
        {
            Array.Copy(part.Verts, 0, verts, vOff, part.Verts.Length);
            foreach (var fc in part.Faces)
            {
                var idx = new int[fc.Indices.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = fc.Indices[i] + vOff;
                faces[fOff++] = new Face3D(idx, fc.Normal, fc.BaseColor, fc.IsAccentFace);
            }
            vOff += part.Verts.Length;
        }
        return new MeshData(verts, faces);
    }

    public static MeshData Box(V3 centerBase, double sx, double sy, double sz, SKColor col, SKColor? topCol = null)
    {
        double hx = sx * 0.5, hz = sz * 0.5;
        double x0 = centerBase.X - hx, x1 = centerBase.X + hx;
        double y0 = centerBase.Y, y1 = centerBase.Y + sy;
        double z0 = centerBase.Z - hz, z1 = centerBase.Z + hz;
        var v = new V3[]
        {
            new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1),
            new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1),
        };
        SKColor tc = topCol ?? col;
        // Winding CCW olhando de fora para dentro -> Newell aponta para fora!
        var faces = new Face3D[]
        {
            new(new[] { 0, 1, 2, 3 }, new V3(0, -1, 0), col, false),
            new(new[] { 7, 6, 5, 4 }, new V3(0,  1, 0), tc, true),
            new(new[] { 0, 4, 5, 1 }, new V3(0,  0, -1), col, false),
            new(new[] { 2, 6, 7, 3 }, new V3(0,  0,  1), col, false),
            new(new[] { 1, 5, 6, 2 }, new V3(1,  0,  0), col, false),
            new(new[] { 3, 7, 4, 0 }, new V3(-1, 0,  0), col, false),
        };
        return new MeshData(v, faces);
    }

    public static MeshData Cylinder(V3 centerBase, double radiusBottom, double radiusTop, double height, int segments, SKColor col, bool capBottom = true, bool capTop = true)
    {
        var profile = new List<(double r, double y)>();
        if (capBottom && radiusBottom > 1e-5) profile.Add((0.0, 0.0));
        profile.Add((Math.Max(1e-5, radiusBottom), 0.0));
        profile.Add((Math.Max(1e-5, radiusTop), height));
        if (capTop && radiusTop > 1e-5) profile.Add((0.0, height));
        return Lathe(profile.ToArray(), segments, col).Transformed(Mat4.Translation(centerBase.X, centerBase.Y, centerBase.Z));
    }

    public static MeshData Cone(V3 centerBase, double radius, double height, int segments, SKColor col) =>
        Cylinder(centerBase, radius, 0.0001, height, segments, col, capBottom: true, capTop: false);

    public static MeshData Sphere(V3 center, double radius, int slices, int stacks, SKColor col)
    {
        var profile = new (double r, double y)[stacks + 1];
        for (int i = 0; i <= stacks; i++)
        {
            double phi = -Math.PI * 0.5 + Math.PI * (i / (double)stacks);
            profile[i] = (Math.Max(0.0, Math.Cos(phi) * radius), Math.Sin(phi) * radius);
        }
        return Lathe(profile, slices, col).Transformed(Mat4.Translation(center.X, center.Y, center.Z));
    }

    public static MeshData Capsule(V3 centerBase, double radius, double totalHeight, int slices, SKColor col)
    {
        double cylH = Math.Max(0.0, totalHeight - 2.0 * radius);
        var pts = new List<(double r, double y)>();
        int halfStacks = 4;
        for (int i = 0; i <= halfStacks; i++)
        {
            double a = -Math.PI * 0.5 + (Math.PI * 0.5) * (i / (double)halfStacks);
            pts.Add((Math.Cos(a) * radius, radius + Math.Sin(a) * radius));
        }
        for (int i = 0; i <= halfStacks; i++)
        {
            double a = (Math.PI * 0.5) * (i / (double)halfStacks);
            pts.Add((Math.Cos(a) * radius, radius + cylH + Math.Sin(a) * radius));
        }
        return Lathe(pts.ToArray(), slices, col).Transformed(Mat4.Translation(centerBase.X, centerBase.Y, centerBase.Z));
    }

    /// <summary>
    /// Torno de Revolução 360°: recebe perfil 2D (raio, altura) de baixo para cima e gera sólido fechado com normais externas exatas.
    /// </summary>
    public static MeshData Lathe((double r, double y)[] profile, int segments, SKColor col, int[]? accentRingIndices = null)
    {
        segments = Math.Max(3, segments);
        var accentSet = accentRingIndices != null ? new HashSet<int>(accentRingIndices) : new HashSet<int>();
        var verts = new List<V3>();
        var faces = new List<Face3D>();

        int rings = profile.Length;
        int[,] grid = new int[rings, segments];

        for (int j = 0; j < rings; j++)
        {
            double r = Math.Max(0.0, profile[j].r);
            double y = profile[j].y;
            if (r < 1e-6)
            {
                int poleIdx = verts.Count;
                verts.Add(new V3(0, y, 0));
                for (int i = 0; i < segments; i++) grid[j, i] = poleIdx;
            }
            else
            {
                for (int i = 0; i < segments; i++)
                {
                    double ang = i * Math.PI * 2.0 / segments;
                    grid[j, i] = verts.Count;
                    verts.Add(new V3(Math.Cos(ang) * r, y, Math.Sin(ang) * r));
                }
            }
        }

        var vArr = verts.ToArray();
        for (int j = 0; j < rings - 1; j++)
        {
            bool r0Zero = profile[j].r < 1e-6;
            bool r1Zero = profile[j + 1].r < 1e-6;
            if (r0Zero && r1Zero) continue;

            bool isAcc = accentSet.Contains(j);
            for (int i = 0; i < segments; i++)
            {
                int iNext = (i + 1) % segments;
                int a = grid[j, i];
                int b = grid[j, iNext];
                int c = grid[j + 1, iNext];
                int d = grid[j + 1, i];

                int[] idx;
                if (r0Zero) idx = new[] { a, c, d };
                else if (r1Zero) idx = new[] { a, b, c };
                else idx = new[] { a, b, c, d };

                // Garante normal externa em relação ao eixo central Y do torno
                V3 n = MeshData.ComputeOutwardNormal(vArr, idx);
                double dy = profile[j + 1].y - profile[j].y;
                double dr = profile[j + 1].r - profile[j].r;
                if (Math.Abs(dy) < 1e-5 && Math.Abs(dr) > 1e-5)
                {
                    // Tampa horizontal: se raio cresce (0 -> R) aponta para baixo (-Y); se decresce (R -> 0) aponta para cima (+Y)
                    bool wantUp = dr < 0;
                    if ((wantUp && n.Y < 0) || (!wantUp && n.Y > 0))
                    {
                        Array.Reverse(idx);
                        n = n * -1.0;
                    }
                }
                else
                {
                    V3 mid = V3.Zero;
                    foreach (int k in idx) mid += vArr[k];
                    mid *= 1.0 / idx.Length;
                    V3 radial = new(mid.X, 0, mid.Z);
                    if (radial.Length > 1e-5 && V3.Dot(n, radial) < 0)
                    {
                        Array.Reverse(idx);
                        n = n * -1.0;
                    }
                }
                faces.Add(new Face3D(idx, n, col, isAcc));
            }
        }

        return new MeshData(vArr, faces.ToArray());
    }

    /// <summary>
    /// Torus (anel 3D espesso — ótimo para pneus, escotilhas, turbinas, anéis planetários).
    /// </summary>
    public static MeshData Torus(V3 center, double majorR, double minorR, int majorSegs, int minorSegs, SKColor col)
    {
        var verts = new V3[majorSegs * minorSegs];
        for (int i = 0; i < majorSegs; i++)
        {
            double u = i * Math.PI * 2.0 / majorSegs;
            double cu = Math.Cos(u), su = Math.Sin(u);
            for (int j = 0; j < minorSegs; j++)
            {
                double v = j * Math.PI * 2.0 / minorSegs;
                double cv = Math.Cos(v), sv = Math.Sin(v);
                double r = majorR + minorR * cv;
                verts[i * minorSegs + j] = new V3(center.X + r * cu, center.Y + minorR * sv, center.Z + r * su);
            }
        }

        var faces = new List<Face3D>(majorSegs * minorSegs);
        for (int i = 0; i < majorSegs; i++)
        {
            int inx = (i + 1) % majorSegs;
            double uMid = (i + 0.5) * Math.PI * 2.0 / majorSegs;
            V3 ringCenter = center + new V3(Math.Cos(uMid) * majorR, 0, Math.Sin(uMid) * majorR);

            for (int j = 0; j < minorSegs; j++)
            {
                int jnx = (j + 1) % minorSegs;
                var idx = new[]
                {
                    i * minorSegs + j,
                    inx * minorSegs + j,
                    inx * minorSegs + jnx,
                    i * minorSegs + jnx,
                };
                V3 mid = (verts[idx[0]] + verts[idx[1]] + verts[idx[2]] + verts[idx[3]]) * 0.25;
                V3 n = MeshData.ComputeOutwardNormal(verts, idx);
                if (V3.Dot(n, mid - ringCenter) < 0) { Array.Reverse(idx); n = n * -1.0; }
                faces.Add(new Face3D(idx, n, col, false));
            }
        }
        return new MeshData(verts, faces.ToArray());
    }

    /// <summary>
    /// Extrude tubo/cabo/braço ao longo de uma polilinha 3D (SweepTube).
    /// </summary>
    public static MeshData SweepTube(V3[] path, double radius, int radialSegs, SKColor col, bool closeCaps = true)
    {
        if (path.Length < 2) return Box(V3.Zero, radius, radius, radius, col);
        var verts = new List<V3>();
        int nPts = path.Length;
        var rings = new int[nPts, radialSegs];

        V3 prevTangent = (path[1] - path[0]).Unit();
        V3 refUp = Math.Abs(prevTangent.Y) < 0.9 ? V3.Up : new V3(1, 0, 0);
        V3 normal = V3.Cross(prevTangent, refUp).Unit();

        for (int p = 0; p < nPts; p++)
        {
            V3 tan = p == 0 ? (path[1] - path[0]).Unit()
                   : p == nPts - 1 ? (path[^1] - path[^2]).Unit()
                   : (path[p + 1] - path[p - 1]).Unit();

            // Transporte paralelo simples de frame para não torcer o tubo
            normal = (normal - tan * V3.Dot(normal, tan));
            if (normal.Length < 1e-5) normal = V3.Cross(tan, Math.Abs(tan.Y) < 0.9 ? V3.Up : new V3(1, 0, 0));
            normal = normal.Unit();
            V3 binormal = V3.Cross(tan, normal).Unit();

            for (int s = 0; s < radialSegs; s++)
            {
                double a = s * Math.PI * 2.0 / radialSegs;
                V3 offset = (normal * Math.Cos(a) + binormal * Math.Sin(a)) * radius;
                rings[p, s] = verts.Count;
                verts.Add(path[p] + offset);
            }
        }

        var vArr = verts.ToArray();
        var faces = new List<Face3D>();
        for (int p = 0; p < nPts - 1; p++)
        {
            V3 segCenter = (path[p] + path[p + 1]) * 0.5;
            for (int s = 0; s < radialSegs; s++)
            {
                int sn = (s + 1) % radialSegs;
                var idx = new[] { rings[p, s], rings[p, sn], rings[p + 1, sn], rings[p + 1, s] };
                V3 mid = (vArr[idx[0]] + vArr[idx[1]] + vArr[idx[2]] + vArr[idx[3]]) * 0.25;
                V3 n = MeshData.ComputeOutwardNormal(vArr, idx);
                if (V3.Dot(n, mid - segCenter) < 0) { Array.Reverse(idx); n = n * -1.0; }
                faces.Add(new Face3D(idx, n, col, false));
            }
        }

        if (closeCaps)
        {
            var c0 = new int[radialSegs];
            var c1 = new int[radialSegs];
            for (int s = 0; s < radialSegs; s++) { c0[s] = rings[0, s]; c1[s] = rings[nPts - 1, s]; }
            V3 t0 = (path[0] - path[1]).Unit();
            V3 n0 = MeshData.ComputeOutwardNormal(vArr, c0);
            if (V3.Dot(n0, t0) < 0) { Array.Reverse(c0); n0 = n0 * -1.0; }
            faces.Add(new Face3D(c0, n0, col, false));

            V3 t1 = (path[^1] - path[^2]).Unit();
            V3 n1 = MeshData.ComputeOutwardNormal(vArr, c1);
            if (V3.Dot(n1, t1) < 0) { Array.Reverse(c1); n1 = n1 * -1.0; }
            faces.Add(new Face3D(c1, n1, col, false));
        }

        return new MeshData(vArr, faces.ToArray());
    }

    /// <summary>
    /// Extrusão 3D com triangulação automática (Ear Clipping) de qualquer polígono 2D (inclusive côncavo!).
    /// Ideal para logos, ícones SVG, engrenagens, setas, silhuetas de avião/mapa.
    /// </summary>
    public static MeshData ExtrudePolygon2D(IReadOnlyList<(double x, double y)> poly2D, double depth, SKColor col, SKColor? frontColor = null, bool centerZ = true)
    {
        if (poly2D.Count < 3) return Box(V3.Zero, 0.2, 0.2, depth, col);

        // Garante orientação CCW no plano 2D (x direita, y cima)
        var pts = poly2D.ToList();
        if (SignedArea2D(pts) < 0) pts.Reverse();

        int n = pts.Count;
        double z0 = centerZ ? -depth * 0.5 : 0.0;
        double z1 = z0 + depth;

        var verts = new V3[n * 2];
        for (int i = 0; i < n; i++)
        {
            verts[i] = new V3(pts[i].x, pts[i].y, z1);     // Frente (+Z)
            verts[n + i] = new V3(pts[i].x, pts[i].y, z0); // Trás (-Z)
        }

        var tris = TriangulateEarClipping(pts);
        var faces = new List<Face3D>(tris.Count * 2 + n);
        SKColor fcCol = frontColor ?? col;

        // Tampas frontais (+Z) e traseiras (-Z) trianguladas para nunca falhar em Painter's Algorithm!
        foreach (var (a, b, c) in tris)
        {
            faces.Add(new Face3D(new[] { a, b, c }, new V3(0, 0, 1), fcCol, true));
            faces.Add(new Face3D(new[] { n + a, n + c, n + b }, new V3(0, 0, -1), col, false));
        }

        // Paredes laterais
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var idx = new[] { i, n + i, n + j, j };
            V3 edge = new(pts[j].x - pts[i].x, pts[j].y - pts[i].y, 0);
            // Para polígono CCW, normal externa lateral é (dy, -dx, 0)
            V3 outN = new V3(edge.Y, -edge.X, 0).Unit();
            V3 computed = MeshData.ComputeOutwardNormal(verts, idx);
            if (V3.Dot(computed, outN) < 0) Array.Reverse(idx);
            faces.Add(new Face3D(idx, outN, col, false));
        }

        return new MeshData(verts, faces.ToArray());
    }

    /// <summary>
    /// Gera engrenagem 3D paramétrica extrudada pronta (exemplo clássico difícil de fazer à mão).
    /// </summary>
    public static MeshData Gear(double outerRadius, double rootRadius, double holeRadius, int teeth, double thickness, SKColor col, SKColor? faceCol = null)
    {
        var pts = new List<(double x, double y)>(teeth * 4);
        double step = Math.PI * 2.0 / teeth;
        for (int i = 0; i < teeth; i++)
        {
            double a0 = i * step;
            double a1 = a0 + step * 0.18;
            double a2 = a0 + step * 0.30;
            double a3 = a0 + step * 0.56;
            double a4 = a0 + step * 0.68;
            pts.Add((Math.Cos(a0) * rootRadius, Math.Sin(a0) * rootRadius));
            pts.Add((Math.Cos(a1) * rootRadius, Math.Sin(a1) * rootRadius));
            pts.Add((Math.Cos(a2) * outerRadius, Math.Sin(a2) * outerRadius));
            pts.Add((Math.Cos(a3) * outerRadius, Math.Sin(a3) * outerRadius));
            pts.Add((Math.Cos(a4) * rootRadius, Math.Sin(a4) * rootRadius));
        }
        var body = ExtrudePolygon2D(pts, thickness, col, faceCol ?? col, centerZ: true);
        if (holeRadius > 0.01)
        {
            var hub = Cylinder(new V3(0, 0, -thickness * 0.62), holeRadius * 1.45, holeRadius * 1.45, thickness * 1.24, 16, col)
                .Transformed(Mat4.RotationX(Math.PI * 0.5));
            return Combine(body, hub);
        }
        return body;
    }

    /// <summary>
    /// Converte string SVG Path (M, L, H, V, C aproximado, Z) em sólido 3D extrudado normalizado!
    /// </summary>
    public static MeshData FromSvgPath(string svgPathData, double targetSizeMeters, double depthMeters, SKColor col, SKColor? frontCol = null)
    {
        var poly = ParseSimpleSvgPath(svgPathData);
        if (poly.Count < 3) return Box(V3.Zero, targetSizeMeters, targetSizeMeters, depthMeters, col);

        double minX = poly.Min(p => p.x), maxX = poly.Max(p => p.x);
        double minY = poly.Min(p => p.y), maxY = poly.Max(p => p.y);
        double span = Math.Max(1e-5, Math.Max(maxX - minX, maxY - minY));
        double cx = (minX + maxX) * 0.5;
        double cy = (minY + maxY) * 0.5;

        // Inverte Y do SVG (que aponta para baixo) para Y do mundo 3D (que aponta para cima)
        var norm = poly.Select(p => (
            (p.x - cx) / span * targetSizeMeters,
            -(p.y - cy) / span * targetSizeMeters
        )).ToList();

        return ExtrudePolygon2D(norm, depthMeters, col, frontCol, centerZ: true);
    }

    private static List<(double x, double y)> ParseSimpleSvgPath(string d)
    {
        var pts = new List<(double x, double y)>();
        if (string.IsNullOrWhiteSpace(d)) return pts;

        var tokens = new List<string>();
        var sb = new StringBuilder();
        foreach (char ch in d)
        {
            if (char.IsLetter(ch))
            {
                if (sb.Length > 0) { tokens.Add(sb.ToString()); sb.Clear(); }
                tokens.Add(ch.ToString());
            }
            else if (ch == ',' || char.IsWhiteSpace(ch))
            {
                if (sb.Length > 0) { tokens.Add(sb.ToString()); sb.Clear(); }
            }
            else if (ch == '-' && sb.Length > 0 && sb[^1] != 'e' && sb[^1] != 'E')
            {
                tokens.Add(sb.ToString());
                sb.Clear();
                sb.Append('-');
            }
            else
            {
                sb.Append(ch);
            }
        }
        if (sb.Length > 0) tokens.Add(sb.ToString());

        double cx = 0, cy = 0;
        char cmd = 'M';
        int i = 0;
        bool TryNum(out double v)
        {
            v = 0;
            if (i >= tokens.Count) return false;
            if (double.TryParse(tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                i++;
                return true;
            }
            return false;
        }

        while (i < tokens.Count)
        {
            if (tokens[i].Length == 1 && char.IsLetter(tokens[i][0]))
            {
                cmd = tokens[i][0];
                i++;
                if (cmd is 'Z' or 'z') break;
                continue;
            }

            switch (cmd)
            {
                case 'M':
                case 'L':
                    if (TryNum(out double x) && TryNum(out double y))
                    {
                        cx = x; cy = y;
                        pts.Add((cx, cy));
                        if (cmd == 'M') cmd = 'L';
                    }
                    else i++;
                    break;
                case 'm':
                case 'l':
                    if (TryNum(out double dx) && TryNum(out double dy))
                    {
                        cx += dx; cy += dy;
                        pts.Add((cx, cy));
                        if (cmd == 'm') cmd = 'l';
                    }
                    else i++;
                    break;
                case 'H':
                    if (TryNum(out double hx)) { cx = hx; pts.Add((cx, cy)); } else i++;
                    break;
                case 'h':
                    if (TryNum(out double hdx)) { cx += hdx; pts.Add((cx, cy)); } else i++;
                    break;
                case 'V':
                    if (TryNum(out double vy)) { cy = vy; pts.Add((cx, cy)); } else i++;
                    break;
                case 'v':
                    if (TryNum(out double vdy)) { cy += vdy; pts.Add((cx, cy)); } else i++;
                    break;
                case 'C':
                    if (TryNum(out double c1x) && TryNum(out double c1y) &&
                        TryNum(out double c2x) && TryNum(out double c2y) &&
                        TryNum(out double ex) && TryNum(out double ey))
                    {
                        double sx = cx, sy = cy;
                        for (int s = 1; s <= 4; s++)
                        {
                            double u = s / 4.0, iu = 1.0 - u;
                            double bx = iu * iu * iu * sx + 3 * iu * iu * u * c1x + 3 * iu * u * u * c2x + u * u * u * ex;
                            double by = iu * iu * iu * sy + 3 * iu * iu * u * c1y + 3 * iu * u * u * c2y + u * u * u * ey;
                            pts.Add((bx, by));
                        }
                        cx = ex; cy = ey;
                    }
                    else i++;
                    break;
                default:
                    i++;
                    break;
            }
        }

        // Remove ponto final duplicado do início
        if (pts.Count > 2)
        {
            var f = pts[0];
            var l = pts[^1];
            if (Math.Abs(f.x - l.x) < 1e-4 && Math.Abs(f.y - l.y) < 1e-4)
                pts.RemoveAt(pts.Count - 1);
        }
        return pts;
    }

    private static double SignedArea2D(List<(double x, double y)> pts)
    {
        double area = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            area += (a.x * b.y - b.x * a.y);
        }
        return area * 0.5;
    }

    private static List<(int a, int b, int c)> TriangulateEarClipping(List<(double x, double y)> pts)
    {
        var tris = new List<(int, int, int)>();
        int n = pts.Count;
        if (n < 3) return tris;
        var idx = Enumerable.Range(0, n).ToList();

        int guard = 0;
        while (idx.Count > 3 && guard++ < n * n + 10)
        {
            bool clipped = false;
            for (int k = 0; k < idx.Count; k++)
            {
                int iPrev = idx[(k - 1 + idx.Count) % idx.Count];
                int iCurr = idx[k];
                int iNext = idx[(k + 1) % idx.Count];

                var a = pts[iPrev];
                var b = pts[iCurr];
                var c = pts[iNext];
                double cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (cross <= 1e-9) continue;

                bool containsAny = false;
                foreach (int m in idx)
                {
                    if (m == iPrev || m == iCurr || m == iNext) continue;
                    if (PointInTriangle(pts[m], a, b, c)) { containsAny = true; break; }
                }
                if (containsAny) continue;

                tris.Add((iPrev, iCurr, iNext));
                idx.RemoveAt(k);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (idx.Count == 3) tris.Add((idx[0], idx[1], idx[2]));
        return tris;
    }

    private static bool PointInTriangle((double x, double y) p, (double x, double y) a, (double x, double y) b, (double x, double y) c)
    {
        double d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        double d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        double d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool hasNeg = (d1 < 0) || (d2 < 0) || (d3 < 0);
        bool hasPos = (d1 > 0) || (d2 > 0) || (d3 > 0);
        return !(hasNeg && hasPos);
    }
}

// ============================================================================
// 4. IMPORTADOR NATIVO .OBJ / .M3D.JSON (Com Normalização Automática)
// ============================================================================

public static class MeshAssetIO
{
    public sealed class M3dDocument
    {
        [JsonPropertyName("nome")] public string Nome { get; set; } = "";
        [JsonPropertyName("categoria")] public string Categoria { get; set; } = "";
        [JsonPropertyName("altura_m")] public double AlturaM { get; set; } = 1.0;
        [JsonPropertyName("partes")] public List<M3dPart> Partes { get; set; } = new();
    }

    public sealed class M3dPart
    {
        [JsonPropertyName("nome")] public string Nome { get; set; } = "corpo";
        [JsonPropertyName("pai")] public string Pai { get; set; } = "";
        [JsonPropertyName("role")] public string Role { get; set; } = "primary";
        [JsonPropertyName("cor")] public string Cor { get; set; } = "";
        [JsonPropertyName("pivot")] public double[] Pivot { get; set; } = { 0, 0, 0 };
        [JsonPropertyName("pos")] public double[] Pos { get; set; } = { 0, 0, 0 };
        [JsonPropertyName("double_sided")] public bool DoubleSided { get; set; }
        [JsonPropertyName("verts")] public List<double[]> Verts { get; set; } = new();
        [JsonPropertyName("faces")] public List<int[]> Faces { get; set; } = new();
    }

    public static MeshData LoadObj(string objPath, double normalizeHeight = 1.0, bool centerBaseOnOrigin = true, SKColor? defaultColor = null)
    {
        var rawVerts = new List<V3>();
        var rawFaces = new List<(int[] idx, SKColor col)>();
        SKColor curCol = defaultColor ?? new SKColor(148, 175, 210);
        var matPalette = new Dictionary<string, SKColor>(StringComparer.OrdinalIgnoreCase)
        {
            ["metal"] = new SKColor(168, 182, 200),
            ["dark"] = new SKColor(45, 55, 72),
            ["solar"] = new SKColor(37, 99, 235),
            ["gold"] = new SKColor(245, 180, 55),
            ["accent"] = new SKColor(56, 189, 248),
            ["glass"] = new SKColor(125, 211, 252),
            ["red"] = new SKColor(239, 68, 68),
            ["orange"] = new SKColor(249, 115, 22),
            ["green"] = new SKColor(34, 197, 94),
        };

        foreach (string rawLine in File.ReadLines(objPath))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            if (parts[0] == "v" && parts.Length >= 4)
            {
                double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
                double y = double.Parse(parts[2], CultureInfo.InvariantCulture);
                double z = double.Parse(parts[3], CultureInfo.InvariantCulture);
                rawVerts.Add(new V3(x, y, z));
            }
            else if (parts[0] == "usemtl" && parts.Length >= 2)
            {
                string mtl = parts[1];
                if (mtl.StartsWith('#') && SKColor.TryParse(mtl, out var hexC)) curCol = hexC;
                else
                {
                    foreach (var kv in matPalette)
                    {
                        if (mtl.Contains(kv.Key, StringComparison.OrdinalIgnoreCase)) { curCol = kv.Value; break; }
                    }
                }
            }
            else if (parts[0] == "f" && parts.Length >= 4)
            {
                var idx = new int[parts.Length - 1];
                bool ok = true;
                for (int k = 1; k < parts.Length; k++)
                {
                    string tok = parts[k].Split('/')[0];
                    if (!int.TryParse(tok, out int vi)) { ok = false; break; }
                    idx[k - 1] = vi > 0 ? vi - 1 : rawVerts.Count + vi;
                }
                if (ok) rawFaces.Add((idx, curCol));
            }
        }

        if (rawVerts.Count == 0 || rawFaces.Count == 0)
            return MeshBuilder.Box(V3.Zero, 0.5, normalizeHeight, 0.5, curCol);

        double minX = rawVerts.Min(v => v.X), maxX = rawVerts.Max(v => v.X);
        double minY = rawVerts.Min(v => v.Y), maxY = rawVerts.Max(v => v.Y);
        double minZ = rawVerts.Min(v => v.Z), maxZ = rawVerts.Max(v => v.Z);
        double height = Math.Max(1e-5, maxY - minY);
        double scale = normalizeHeight > 0 ? normalizeHeight / height : 1.0;
        double cx = (minX + maxX) * 0.5;
        double cz = (minZ + maxZ) * 0.5;
        double baseY = centerBaseOnOrigin ? minY : (minY + maxY) * 0.5;

        var normVerts = rawVerts.Select(v => new V3((v.X - cx) * scale, (v.Y - baseY) * scale, (v.Z - cz) * scale)).ToArray();
        var faces = new Face3D[rawFaces.Count];
        for (int i = 0; i < rawFaces.Count; i++)
        {
            var (idx, col) = rawFaces[i];
            V3 n = MeshData.ComputeOutwardNormal(normVerts, idx);
            faces[i] = new Face3D(idx, n, col, false);
        }
        return new MeshData(normVerts, faces);
    }

    public static RigNode LoadM3dJson(string jsonPath)
    {
        var doc = JsonSerializer.Deserialize<M3dDocument>(File.ReadAllText(jsonPath, Encoding.UTF8))
            ?? throw new InvalidOperationException($"M3D inválido: {jsonPath}");
        var root = new RigNode(string.IsNullOrWhiteSpace(doc.Nome) ? "root" : doc.Nome);
        var map = new Dictionary<string, RigNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in doc.Partes)
        {
            var verts = p.Verts.Select(v => new V3(v[0], v[1], v[2])).ToArray();
            SKColor? ov = (!string.IsNullOrWhiteSpace(p.Cor) && SKColor.TryParse(p.Cor, out var parsed)) ? parsed : null;
            SKColor baseCol = ov ?? new SKColor(148, 175, 210);
            var faces = p.Faces.Select(idx => new Face3D(idx, MeshData.ComputeOutwardNormal(verts, idx), baseCol, p.Role == "accent")).ToArray();
            var mesh = new MeshData(verts, faces, p.DoubleSided);

            var node = new RigNode(p.Nome)
            {
                Pivot = p.Pivot.Length >= 3 ? new V3(p.Pivot[0], p.Pivot[1], p.Pivot[2]) : V3.Zero,
                Position = p.Pos.Length >= 3 ? new V3(p.Pos[0], p.Pos[1], p.Pos[2]) : V3.Zero,
            };
            node.AddMesh(mesh, p.Role, ov, p.DoubleSided);
            map[p.Nome] = node;
        }

        foreach (var p in doc.Partes)
        {
            var node = map[p.Nome];
            if (!string.IsNullOrWhiteSpace(p.Pai) && map.TryGetValue(p.Pai, out var parent))
                parent.AddChild(node);
            else
                root.AddChild(node);
        }
        return root;
    }
}

// ============================================================================
// 5. MOTOR ANTI-MESMICE: TEMAS DE MUNDO, PISOS 3D E ESTILOS DE MALHA
// ============================================================================

public enum FloorType { Grid, MillimeterPaper, PedestalDisc, TerrainLowPoly, WaterWaves, CleanShadowPlane }
public enum MeshStyle { LambertClean, CelOutline, BlueprintWire, FlatEditorial }

public sealed record WorldTheme(
    string Id,
    string DisplayName,
    bool IsDark,
    SKColor BgTop,
    SKColor BgMid,
    SKColor BgBottom,
    SKColor GlowA,
    SKColor GlowB,
    FloorType Floor,
    SKColor FloorPrimary,
    SKColor FloorSecondary,
    SKColor ShadowColor,
    MeshStyle Style,
    SKColor OutlineColor,
    V3 LightDir,
    SKColor TextPrimary,
    SKColor TextMuted,
    SKColor Accent,
    SKColor[] Palette)
{
    public SKColor ResolveRoleColor(string role) => role.ToLowerInvariant() switch
    {
        "primary" => Palette[0],
        "secondary" => Palette[1],
        "accent" => Accent,
        "dark" => Palette[2],
        "metal" => Palette[3],
        "glass" => Palette[4],
        "glow" => Accent,
        _ => Palette[0],
    };
}

public static class WorldThemes
{
    public static readonly WorldTheme BlueprintClaro = new(
        Id: "blueprint_claro",
        DisplayName: "Papel Técnico & Nanquim CAD",
        IsDark: false,
        BgTop: SKColor.Parse("#f6f3ec"),
        BgMid: SKColor.Parse("#efeae0"),
        BgBottom: SKColor.Parse("#e5dfd2"),
        GlowA: new SKColor(29, 78, 216, 16),
        GlowB: new SKColor(217, 119, 6, 12),
        Floor: FloorType.MillimeterPaper,
        FloorPrimary: SKColor.Parse("#1d4ed8"),
        FloorSecondary: SKColor.Parse("#94a3b8"),
        ShadowColor: new SKColor(15, 23, 42),
        Style: MeshStyle.CelOutline,
        OutlineColor: SKColor.Parse("#0f172a"),
        LightDir: new(-0.55, 0.85, 0.45),
        TextPrimary: SKColor.Parse("#0f172a"),
        TextMuted: SKColor.Parse("#475569"),
        Accent: SKColor.Parse("#ea580c"),
        Palette: new[]
        {
            SKColor.Parse("#f8fafc"), // primary branco técnico
            SKColor.Parse("#2563eb"), // secondary azul cobalto
            SKColor.Parse("#1e293b"), // dark grafite
            SKColor.Parse("#94a3b8"), // metal aço claro
            SKColor.Parse("#38bdf8"), // glass
        });

    public static readonly WorldTheme MaqueteEditorial = new(
        Id: "maquete_editorial",
        DisplayName: "Maquete Editorial Terracota & Sálvia",
        IsDark: false,
        BgTop: SKColor.Parse("#fbf7f0"),
        BgMid: SKColor.Parse("#f3eadb"),
        BgBottom: SKColor.Parse("#e7dac5"),
        GlowA: new SKColor(234, 88, 12, 20),
        GlowB: new SKColor(16, 185, 129, 16),
        Floor: FloorType.PedestalDisc,
        FloorPrimary: SKColor.Parse("#d6c7b2"),
        FloorSecondary: SKColor.Parse("#b8a68e"),
        ShadowColor: new SKColor(68, 48, 30),
        Style: MeshStyle.FlatEditorial,
        OutlineColor: SKColor.Parse("#451a03"),
        LightDir: new(0.62, 0.82, 0.40),
        TextPrimary: SKColor.Parse("#292524"),
        TextMuted: SKColor.Parse("#78716c"),
        Accent: SKColor.Parse("#d9534f"),
        Palette: new[]
        {
            SKColor.Parse("#e07a5f"), // terracota
            SKColor.Parse("#3d5a80"), // azul ardósia
            SKColor.Parse("#2f3e46"), // verde escuro
            SKColor.Parse("#81b29a"), // sálvia
            SKColor.Parse("#f2cc8f"), // areia dourada
        });

    public static readonly WorldTheme IndustrialForja = new(
        Id: "industrial_forja",
        DisplayName: "Forja Industrial Grafite & Âmbar",
        IsDark: true,
        BgTop: SKColor.Parse("#18181b"),
        BgMid: SKColor.Parse("#111215"),
        BgBottom: SKColor.Parse("#09090b"),
        GlowA: new SKColor(249, 115, 22, 34),
        GlowB: new SKColor(250, 204, 21, 22),
        Floor: FloorType.TerrainLowPoly,
        FloorPrimary: SKColor.Parse("#3f3f46"),
        FloorSecondary: SKColor.Parse("#f97316"),
        ShadowColor: new SKColor(0, 0, 0),
        Style: MeshStyle.CelOutline,
        OutlineColor: SKColor.Parse("#09090b"),
        LightDir: new(-0.65, 0.72, 0.55),
        TextPrimary: SKColor.Parse("#fafafa"),
        TextMuted: SKColor.Parse("#a1a1aa"),
        Accent: SKColor.Parse("#f97316"),
        Palette: new[]
        {
            SKColor.Parse("#e4e4e7"), // aço claro
            SKColor.Parse("#f59e0b"), // amarelo industrial
            SKColor.Parse("#27272a"), // chumbo
            SKColor.Parse("#71717a"), // titânio
            SKColor.Parse("#fb923c"), // visor âmbar
        });

    public static readonly WorldTheme OceanoAbissal = new(
        Id: "oceano_abissal",
        DisplayName: "Oceano Submerso & Batimetria",
        IsDark: true,
        BgTop: SKColor.Parse("#0b3a53"),
        BgMid: SKColor.Parse("#052033"),
        BgBottom: SKColor.Parse("#020e18"),
        GlowA: new SKColor(45, 212, 191, 36),
        GlowB: new SKColor(56, 189, 248, 28),
        Floor: FloorType.WaterWaves,
        FloorPrimary: SKColor.Parse("#2dd4bf"),
        FloorSecondary: SKColor.Parse("#0284c7"),
        ShadowColor: new SKColor(1, 10, 18),
        Style: MeshStyle.LambertClean,
        OutlineColor: SKColor.Parse("#082f49"),
        LightDir: new(0.25, 0.94, 0.35),
        TextPrimary: SKColor.Parse("#f0fdfa"),
        TextMuted: SKColor.Parse("#7dd3fc"),
        Accent: SKColor.Parse("#2dd4bf"),
        Palette: new[]
        {
            SKColor.Parse("#facc15"), // amarelo submarino pesquisa
            SKColor.Parse("#0ea5e9"), // azul oceano
            SKColor.Parse("#1e293b"), // casco escuro
            SKColor.Parse("#cbd5e1"), // metal inox
            SKColor.Parse("#67e8f9"), // domo vidro ciano
        });

    public static readonly WorldTheme CosmosDeep = new(
        Id: "cosmos_deep",
        DisplayName: "Cosmos Deep & Wireframe Orbital",
        IsDark: true,
        BgTop: SKColor.Parse("#0d1e36"),
        BgMid: SKColor.Parse("#060e1c"),
        BgBottom: SKColor.Parse("#030710"),
        GlowA: new SKColor(56, 189, 248, 34),
        GlowB: new SKColor(168, 85, 247, 26),
        Floor: FloorType.Grid,
        FloorPrimary: SKColor.Parse("#38bdf8"),
        FloorSecondary: SKColor.Parse("#818cf8"),
        ShadowColor: new SKColor(2, 6, 14),
        Style: MeshStyle.BlueprintWire,
        OutlineColor: SKColor.Parse("#38bdf8"),
        LightDir: new(-0.48, 0.86, 0.54),
        TextPrimary: SKColor.Parse("#ffffff"),
        TextMuted: SKColor.Parse("#94a3b8"),
        Accent: SKColor.Parse("#38bdf8"),
        Palette: new[]
        {
            SKColor.Parse("#1e3a5f"),
            SKColor.Parse("#0284c7"),
            SKColor.Parse("#0f172a"),
            SKColor.Parse("#64748b"),
            SKColor.Parse("#7dd3fc"),
        });

    public static readonly WorldTheme EstudioPastel = new(
        Id: "estudio_pastel",
        DisplayName: "Estúdio Claro Minimalista",
        IsDark: false,
        BgTop: SKColor.Parse("#f8fafc"),
        BgMid: SKColor.Parse("#eef2f6"),
        BgBottom: SKColor.Parse("#dce3ec"),
        GlowA: new SKColor(99, 102, 241, 18),
        GlowB: new SKColor(236, 72, 153, 14),
        Floor: FloorType.CleanShadowPlane,
        FloorPrimary: SKColor.Parse("#94a3b8"),
        FloorSecondary: SKColor.Parse("#cbd5e1"),
        ShadowColor: new SKColor(30, 41, 59),
        Style: MeshStyle.LambertClean,
        OutlineColor: SKColor.Parse("#334155"),
        LightDir: new(0.45, 0.88, 0.50),
        TextPrimary: SKColor.Parse("#0f172a"),
        TextMuted: SKColor.Parse("#64748b"),
        Accent: SKColor.Parse("#6366f1"),
        Palette: new[]
        {
            SKColor.Parse("#ffffff"),
            SKColor.Parse("#6366f1"),
            SKColor.Parse("#334155"),
            SKColor.Parse("#cbd5e1"),
            SKColor.Parse("#38bdf8"),
        });

    public static readonly WorldTheme[] All =
    {
        BlueprintClaro, MaqueteEditorial, IndustrialForja, OceanoAbissal, CosmosDeep, EstudioPastel
    };

    public static WorldTheme GetById(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? BlueprintClaro;
}

// ============================================================================
// 6. RENDERIZADOR UNIFICADO DE CENA 3D (Scene3DBatch) + PALCO ANTI-MESMICE
// ============================================================================

public sealed class Scene3DBatch
{
    private readonly struct SubmittedMesh
    {
        public readonly MeshData Mesh;
        public readonly Mat4 World;
        public readonly SKColor BaseColor;
        public readonly bool UseRawColor;
        public readonly bool IsPrimaryRole;
        public readonly bool DoubleSided;

        public SubmittedMesh(MeshData mesh, in Mat4 world, SKColor baseColor, bool useRawColor, bool isPrimaryRole, bool doubleSided)
        {
            Mesh = mesh;
            World = world;
            BaseColor = baseColor;
            UseRawColor = useRawColor;
            IsPrimaryRole = isPrimaryRole;
            DoubleSided = doubleSided;
        }
    }

    private readonly struct DrawTri
    {
        public readonly float X0, Y0, X1, Y1, X2, Y2;
        public readonly float AvgZ, MaxZ;
        public readonly SKColor Col;

        public DrawTri(float x0, float y0, float x1, float y1, float x2, float y2, float avgZ, float maxZ, SKColor col)
        {
            X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; X2 = x2; Y2 = y2;
            AvgZ = avgZ; MaxZ = maxZ; Col = col;
        }
    }

    private readonly struct DrawPoly
    {
        public readonly float X0, Y0, X1, Y1, X2, Y2, X3, Y3;
        public readonly byte Cnt;
        public readonly bool IsAccent;
        public readonly float AvgZ, MaxZ;
        public readonly SKColor Col;
        public readonly SKPoint[]? Extra;

        public DrawPoly(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, byte cnt, bool isAccent, float avgZ, float maxZ, SKColor col, SKPoint[]? extra)
        {
            X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; X3 = x3; Y3 = y3;
            Cnt = cnt; IsAccent = isAccent; AvgZ = avgZ; MaxZ = maxZ; Col = col; Extra = extra;
        }
    }

    private sealed class WorkerScratch
    {
        public V3[] WorldVerts = new V3[512];
        public float[] ProjX = new float[512];
        public float[] ProjY = new float[512];
        public double[] ProjZ = new double[512];
        public bool[] ProjVis = new bool[512];

        public void EnsureCapacity(int n)
        {
            if (WorldVerts.Length >= n) return;
            int cap = Math.Max(n, WorldVerts.Length * 2);
            WorldVerts = new V3[cap];
            ProjX = new float[cap];
            ProjY = new float[cap];
            ProjZ = new double[cap];
            ProjVis = new bool[cap];
        }
    }

    [ThreadStatic]
    private static WorkerScratch? t_scratch;

    private readonly List<SubmittedMesh> _chunks = new(128);
    private readonly List<SubmittedMesh> _visible = new(128);
    private DrawTri[] _triBuf = new DrawTri[4096];
    private readonly List<DrawPoly> _polyBuf = new(1024);

    public void Clear()
    {
        _chunks.Clear();
    }

    public void SubmitMesh(MeshData mesh, in Mat4 worldMat, SKColor? overrideColor = null)
    {
        _chunks.Add(new SubmittedMesh(
            mesh,
            worldMat,
            overrideColor ?? SKColors.White,
            useRawColor: !overrideColor.HasValue,
            isPrimaryRole: false,
            doubleSided: mesh.DoubleSided));
    }

    public void SubmitRig(RigNode root, WorldTheme theme, in Mat4 parentWorld)
    {
        if (!root.Visible) return;
        Mat4 world = parentWorld * root.GetLocalMatrix();

        foreach (var slot in root.Meshes)
        {
            bool useRaw = slot.ColorRole == "raw" && !slot.OverrideColor.HasValue;
            SKColor col = slot.OverrideColor ?? theme.ResolveRoleColor(slot.ColorRole);
            bool ds = slot.DoubleSided || slot.Mesh.DoubleSided;
            _chunks.Add(new SubmittedMesh(
                slot.Mesh,
                world,
                col,
                useRawColor: useRaw,
                isPrimaryRole: slot.ColorRole == "primary",
                doubleSided: ds));
        }

        foreach (var child in root.Children)
            SubmitRig(child, theme, world);
    }

    private static void ProjectChunkTriangles(
        in SubmittedMesh sm,
        in CamBasis basis,
        in V3 lightDir,
        MeshStyle style,
        SKColor themeAccent,
        List<DrawTri> outTris)
    {
        var mesh = sm.Mesh;
        int vLen = mesh.Verts.Length;
        if (vLen == 0 || mesh.Faces.Length == 0) return;

        var sc = t_scratch ??= new WorkerScratch();
        sc.EnsureCapacity(vLen);

        var wv = sc.WorldVerts;
        var px = sc.ProjX;
        var py = sc.ProjY;
        var pz = sc.ProjZ;
        var pv = sc.ProjVis;

        ref readonly Mat4 m = ref sm.World;
        for (int i = 0; i < vLen; i++)
        {
            V3 p = mesh.Verts[i];
            double wx = m.M00 * p.X + m.M01 * p.Y + m.M02 * p.Z + m.M03;
            double wy = m.M10 * p.X + m.M11 * p.Y + m.M12 * p.Z + m.M13;
            double wz = m.M20 * p.X + m.M21 * p.Y + m.M22 * p.Z + m.M23;
            V3 wp = new(wx, wy, wz);
            wv[i] = wp;
            pv[i] = basis.Project(in wp, out px[i], out py[i], out pz[i]);
        }

        bool isFlat = style == MeshStyle.FlatEditorial;
        bool isCel = style == MeshStyle.CelOutline;
        var faces = mesh.Faces;

        for (int f = 0; f < faces.Length; f++)
        {
            ref readonly Face3D fc = ref faces[f];
            int[] idx = fc.Indices;
            int cnt = idx.Length;
            if (cnt < 3) continue;

            double sumZ = 0.0, maxZ = double.MinValue;
            double cx = 0.0, cy = 0.0, cz = 0.0;
            bool allVis = true;
            for (int i = 0; i < cnt; i++)
            {
                int vi = idx[i];
                if (!pv[vi]) { allVis = false; break; }
                double z = pz[vi];
                sumZ += z;
                if (z > maxZ) maxZ = z;
                V3 wpt = wv[vi];
                cx += wpt.X; cy += wpt.Y; cz += wpt.Z;
            }
            if (!allVis) continue;

            double inv = 1.0 / cnt;
            cx *= inv; cy *= inv; cz *= inv;

            V3 a = wv[idx[0]], b = wv[idx[1]], d = wv[idx[2]];
            double abx = b.X - a.X, aby = b.Y - a.Y, abz = b.Z - a.Z;
            double adx = d.X - a.X, ady = d.Y - a.Y, adz = d.Z - a.Z;
            double nx = aby * adz - abz * ady;
            double ny = abz * adx - abx * adz;
            double nz = abx * ady - aby * adx;
            double nLen2 = nx * nx + ny * ny + nz * nz;

            V3 n;
            if (nLen2 > 1e-14)
            {
                double invN = 1.0 / Math.Sqrt(nLen2);
                n = new V3(nx * invN, ny * invN, nz * invN);
            }
            else if (cnt > 3)
            {
                n = MeshData.ComputeOutwardNormal(wv, idx);
                if (n.Length < 1e-8) n = m.TransformVector(fc.Normal).Unit();
            }
            else
            {
                n = m.TransformVector(fc.Normal).Unit();
            }

            double dotEye = n.X * (basis.Eye.X - cx) + n.Y * (basis.Eye.Y - cy) + n.Z * (basis.Eye.Z - cz);
            if (!sm.DoubleSided && dotEye <= 0.0) continue;
            if (dotEye < 0.0) n = new V3(-n.X, -n.Y, -n.Z);

            double ndl = Math.Max(0.0, n.X * lightDir.X + n.Y * lightDir.Y + n.Z * lightDir.Z);
            double shade = isCel
                ? (ndl > 0.68 ? 1.0 : (ndl > 0.25 ? 0.78 : 0.54))
                : (isFlat ? (0.68 + 0.32 * ndl) : (0.46 + 0.54 * ndl));

            SKColor baseCol = sm.UseRawColor ? fc.BaseColor
                : (fc.IsAccentFace && sm.IsPrimaryRole ? themeAccent : sm.BaseColor);

            byte r = (byte)Math.Clamp((int)(baseCol.Red * shade + 0.5), 0, 255);
            byte g = (byte)Math.Clamp((int)(baseCol.Green * shade + 0.5), 0, 255);
            byte bl = (byte)Math.Clamp((int)(baseCol.Blue * shade + 0.5), 0, 255);
            var col = new SKColor(r, g, bl, baseCol.Alpha);

            float avgZf = (float)(sumZ * inv);
            float maxZf = (float)maxZ;
            int i0 = idx[0];
            float x0 = px[i0], y0 = py[i0];
            for (int t = 1; t < cnt - 1; t++)
            {
                int it = idx[t], it1 = idx[t + 1];
                outTris.Add(new DrawTri(x0, y0, px[it], py[it], px[it1], py[it1], avgZf, maxZf, col));
            }
        }
    }

    private static void ProjectChunkPolys(
        in SubmittedMesh sm,
        in CamBasis basis,
        in V3 lightDir,
        MeshStyle style,
        SKColor themeAccent,
        List<DrawPoly> outPolys)
    {
        var mesh = sm.Mesh;
        int vLen = mesh.Verts.Length;
        if (vLen == 0 || mesh.Faces.Length == 0) return;

        var sc = t_scratch ??= new WorkerScratch();
        sc.EnsureCapacity(vLen);

        var wv = sc.WorldVerts;
        var px = sc.ProjX;
        var py = sc.ProjY;
        var pz = sc.ProjZ;
        var pv = sc.ProjVis;

        ref readonly Mat4 m = ref sm.World;
        for (int i = 0; i < vLen; i++)
        {
            V3 p = mesh.Verts[i];
            V3 wp = new(
                m.M00 * p.X + m.M01 * p.Y + m.M02 * p.Z + m.M03,
                m.M10 * p.X + m.M11 * p.Y + m.M12 * p.Z + m.M13,
                m.M20 * p.X + m.M21 * p.Y + m.M22 * p.Z + m.M23);
            wv[i] = wp;
            pv[i] = basis.Project(in wp, out px[i], out py[i], out pz[i]);
        }

        bool isWire = style == MeshStyle.BlueprintWire;
        var faces = mesh.Faces;

        for (int f = 0; f < faces.Length; f++)
        {
            ref readonly Face3D fc = ref faces[f];
            int[] idx = fc.Indices;
            int cnt = idx.Length;
            if (cnt < 3) continue;

            double sumZ = 0.0, maxZ = double.MinValue;
            double cx = 0.0, cy = 0.0, cz = 0.0;
            bool allVis = true;
            for (int i = 0; i < cnt; i++)
            {
                int vi = idx[i];
                if (!pv[vi]) { allVis = false; break; }
                double z = pz[vi];
                sumZ += z;
                if (z > maxZ) maxZ = z;
                V3 wpt = wv[vi];
                cx += wpt.X; cy += wpt.Y; cz += wpt.Z;
            }
            if (!allVis) continue;

            double inv = 1.0 / cnt;
            cx *= inv; cy *= inv; cz *= inv;

            V3 n = MeshData.ComputeOutwardNormal(wv, idx);
            if (n.Length < 1e-8) n = m.TransformVector(fc.Normal).Unit();

            double dotEye = n.X * (basis.Eye.X - cx) + n.Y * (basis.Eye.Y - cy) + n.Z * (basis.Eye.Z - cz);
            if (!sm.DoubleSided && dotEye <= 0.0) continue;
            if (dotEye < 0.0) n = new V3(-n.X, -n.Y, -n.Z);

            double ndl = Math.Max(0.0, n.X * lightDir.X + n.Y * lightDir.Y + n.Z * lightDir.Z);
            double shade = isWire
                ? (0.58 + 0.42 * ndl)
                : (ndl > 0.68 ? 1.0 : (ndl > 0.25 ? 0.78 : 0.54));

            SKColor baseCol = sm.UseRawColor ? fc.BaseColor
                : (fc.IsAccentFace && sm.IsPrimaryRole ? themeAccent : sm.BaseColor);

            byte r = (byte)Math.Clamp((int)(baseCol.Red * shade + 0.5), 0, 255);
            byte g = (byte)Math.Clamp((int)(baseCol.Green * shade + 0.5), 0, 255);
            byte bl = (byte)Math.Clamp((int)(baseCol.Blue * shade + 0.5), 0, 255);
            var col = new SKColor(r, g, bl, isWire ? (byte)130 : baseCol.Alpha);

            float avgZf = (float)(sumZ * inv);
            float maxZf = (float)maxZ;

            if (cnt <= 4)
            {
                float x3 = cnt == 4 ? px[idx[3]] : 0f;
                float y3 = cnt == 4 ? py[idx[3]] : 0f;
                outPolys.Add(new DrawPoly(
                    px[idx[0]], py[idx[0]], px[idx[1]], py[idx[1]], px[idx[2]], py[idx[2]], x3, y3,
                    (byte)cnt, fc.IsAccentFace, avgZf, maxZf, col, null));
            }
            else
            {
                var extra = new SKPoint[cnt];
                for (int i = 0; i < cnt; i++) extra[i] = new SKPoint(px[idx[i]], py[idx[i]]);
                outPolys.Add(new DrawPoly(0, 0, 0, 0, 0, 0, 0, 0, (byte)Math.Min(255, cnt), fc.IsAccentFace, avgZf, maxZf, col, extra));
            }
        }
    }

    public void Render(SKCanvas canvas, in Cam3D cam, WorldTheme theme)
    {
        if (_chunks.Count == 0) return;

        CamBasis basis = Camera3D.Prepare(cam);
        V3 L = theme.LightDir.Unit();

        // 1) Frustum culling por esfera envolvente (descarta malhas inteiras fora da câmera antes de tocar em vértices)
        _visible.Clear();
        for (int i = 0; i < _chunks.Count; i++)
        {
            var sm = _chunks[i];
            ref readonly Mat4 m = ref sm.World;
            V3 wc = m.TransformPoint(sm.Mesh.BoundsCenter);
            double s0 = m.M00 * m.M00 + m.M10 * m.M10 + m.M20 * m.M20;
            double s1 = m.M01 * m.M01 + m.M11 * m.M11 + m.M21 * m.M21;
            double s2 = m.M02 * m.M02 + m.M12 * m.M12 + m.M22 * m.M22;
            double maxScale = Math.Sqrt(Math.Max(s0, Math.Max(s1, s2)));
            double rWorld = sm.Mesh.BoundsRadius * maxScale;

            double dx = wc.X - basis.Eye.X;
            double dy = wc.Y - basis.Eye.Y;
            double dz = wc.Z - basis.Eye.Z;
            double zc = dx * basis.Fwd.X + dy * basis.Fwd.Y + dz * basis.Fwd.Z;
            if (zc + rWorld < 0.05) continue;

            if (zc > 0.05)
            {
                double xr = dx * basis.Right.X + dy * basis.Right.Y + dz * basis.Right.Z;
                if (Math.Abs(xr) > zc * basis.HalfTanX + rWorld * 1.65) continue;
                double yu = dx * basis.Up.X + dy * basis.Up.Y + dz * basis.Up.Z;
                if (Math.Abs(yu) > zc * basis.HalfTanY + rWorld * 1.65) continue;
            }
            _visible.Add(sm);
        }

        if (_visible.Count == 0) return;

        using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColors.White };

        // Caminho ultra-rápido por triângulos (LambertClean e FlatEditorial)
        if (theme.Style == MeshStyle.LambertClean || theme.Style == MeshStyle.FlatEditorial)
        {
            int totalTris = 0;
            if (_visible.Count <= 4)
            {
                var local = new List<DrawTri>(256);
                for (int i = 0; i < _visible.Count; i++)
                    ProjectChunkTriangles(_visible[i], in basis, in L, theme.Style, theme.Accent, local);
                totalTris = local.Count;
                if (totalTris == 0) return;
                if (_triBuf.Length < totalTris) _triBuf = new DrawTri[totalTris * 2];
                local.CopyTo(0, _triBuf, 0, totalTris);
            }
            else
            {
                int nChunks = _visible.Count;
                var perChunk = new List<DrawTri>[nChunks];
                SKColor accent = theme.Accent;
                MeshStyle style = theme.Style;
                Parallel.For(0, nChunks, i =>
                {
                    var list = new List<DrawTri>(Math.Max(16, _visible[i].Mesh.Faces.Length));
                    ProjectChunkTriangles(_visible[i], in basis, in L, style, accent, list);
                    perChunk[i] = list;
                    Interlocked.Add(ref totalTris, list.Count);
                });
                if (totalTris == 0) return;
                if (_triBuf.Length < totalTris) _triBuf = new DrawTri[totalTris * 2];
                int off = 0;
                for (int i = 0; i < nChunks; i++)
                {
                    var list = perChunk[i];
                    if (list.Count > 0)
                    {
                        list.CopyTo(0, _triBuf, off, list.Count);
                        off += list.Count;
                    }
                }
            }

            Array.Sort(_triBuf, 0, totalTris, Comparer<DrawTri>.Create(static (a, b) =>
            {
                int cmp = b.AvgZ.CompareTo(a.AvgZ);
                return cmp != 0 ? cmp : b.MaxZ.CompareTo(a.MaxZ);
            }));

            int vCount = totalTris * 3;
            var vPos = new SKPoint[vCount];
            var vCol = new SKColor[vCount];
            for (int i = 0, k = 0; i < totalTris; i++, k += 3)
            {
                ref readonly DrawTri t = ref _triBuf[i];
                vPos[k] = new SKPoint(t.X0, t.Y0);
                vPos[k + 1] = new SKPoint(t.X1, t.Y1);
                vPos[k + 2] = new SKPoint(t.X2, t.Y2);
                vCol[k] = t.Col;
                vCol[k + 1] = t.Col;
                vCol[k + 2] = t.Col;
            }
            using var verts = SKVertices.CreateCopy(SKVertexMode.Triangles, vPos, vCol);
            canvas.DrawVertices(verts, SKBlendMode.Modulate, fillPaint);
            return;
        }

        // CelOutline e BlueprintWire (preserva contorno exato do polígono sem diagonal interna)
        _polyBuf.Clear();
        if (_visible.Count <= 4)
        {
            for (int i = 0; i < _visible.Count; i++)
                ProjectChunkPolys(_visible[i], in basis, in L, theme.Style, theme.Accent, _polyBuf);
        }
        else
        {
            int nChunks = _visible.Count;
            var perChunk = new List<DrawPoly>[nChunks];
            SKColor accent = theme.Accent;
            MeshStyle style = theme.Style;
            Parallel.For(0, nChunks, i =>
            {
                var list = new List<DrawPoly>(Math.Max(16, _visible[i].Mesh.Faces.Length));
                ProjectChunkPolys(_visible[i], in basis, in L, style, accent, list);
                perChunk[i] = list;
            });
            for (int i = 0; i < nChunks; i++)
                if (perChunk[i].Count > 0) _polyBuf.AddRange(perChunk[i]);
        }

        if (_polyBuf.Count == 0) return;

        _polyBuf.Sort(static (a, b) =>
        {
            int cmp = b.AvgZ.CompareTo(a.AvgZ);
            return cmp != 0 ? cmp : b.MaxZ.CompareTo(a.MaxZ);
        });

        if (theme.Style == MeshStyle.CelOutline)
        {
            var vPos = new List<SKPoint>(_polyBuf.Count * 3);
            var vCol = new List<SKColor>(_polyBuf.Count * 3);
            for (int i = 0; i < _polyBuf.Count; i++)
            {
                var dp = _polyBuf[i];
                if (dp.Extra == null)
                {
                    vPos.Add(new SKPoint(dp.X0, dp.Y0));
                    vPos.Add(new SKPoint(dp.X1, dp.Y1));
                    vPos.Add(new SKPoint(dp.X2, dp.Y2));
                    vCol.Add(dp.Col); vCol.Add(dp.Col); vCol.Add(dp.Col);
                    if (dp.Cnt == 4)
                    {
                        vPos.Add(new SKPoint(dp.X0, dp.Y0));
                        vPos.Add(new SKPoint(dp.X2, dp.Y2));
                        vPos.Add(new SKPoint(dp.X3, dp.Y3));
                        vCol.Add(dp.Col); vCol.Add(dp.Col); vCol.Add(dp.Col);
                    }
                }
                else
                {
                    for (int t = 1; t < dp.Extra.Length - 1; t++)
                    {
                        vPos.Add(dp.Extra[0]); vPos.Add(dp.Extra[t]); vPos.Add(dp.Extra[t + 1]);
                        vCol.Add(dp.Col); vCol.Add(dp.Col); vCol.Add(dp.Col);
                    }
                }
            }
            if (vPos.Count >= 3)
            {
                using var verts = SKVertices.CreateCopy(SKVertexMode.Triangles, vPos.ToArray(), vCol.ToArray());
                canvas.DrawVertices(verts, SKBlendMode.Modulate, fillPaint);
            }
        }

        using var wirePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, StrokeJoin = SKStrokeJoin.Round };
        using var path = new SKPath();
        for (int i = 0; i < _polyBuf.Count; i++)
        {
            var dp = _polyBuf[i];
            path.Rewind();
            if (dp.Extra == null)
            {
                path.MoveTo(dp.X0, dp.Y0);
                path.LineTo(dp.X1, dp.Y1);
                path.LineTo(dp.X2, dp.Y2);
                if (dp.Cnt == 4) path.LineTo(dp.X3, dp.Y3);
            }
            else
            {
                path.MoveTo(dp.Extra[0]);
                for (int j = 1; j < dp.Extra.Length; j++) path.LineTo(dp.Extra[j]);
            }
            path.Close();

            if (theme.Style == MeshStyle.BlueprintWire)
            {
                fillPaint.Color = dp.Col;
                canvas.DrawPath(path, fillPaint);
                wirePaint.Color = dp.IsAccent ? theme.Accent : theme.OutlineColor.WithAlpha(205);
                wirePaint.StrokeWidth = dp.IsAccent ? 2.1f : 1.35f;
                canvas.DrawPath(path, wirePaint);
            }
            else
            {
                wirePaint.Color = theme.OutlineColor.WithAlpha(125);
                wirePaint.StrokeWidth = 1.0f;
                canvas.DrawPath(path, wirePaint);
            }
        }
    }
}

public static class StageRenderer
{
    public static void DrawWorldBackground(SKCanvas canvas, int w, int h, WorldTheme theme, double t)
    {
        using var bgSh = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(0, h),
            new[] { theme.BgTop, theme.BgMid, theme.BgBottom },
            new[] { 0f, 0.55f, 1f },
            SKShaderTileMode.Clamp);
        using var bgP = new SKPaint { Shader = bgSh };
        canvas.DrawRect(new SKRect(0, 0, w, h), bgP);

        float drift = (float)Math.Sin(t * 0.4) * 45f;
        using var g1 = SKShader.CreateRadialGradient(
            new SKPoint(w * 0.28f + drift, h * 0.30f), w * 0.45f,
            new[] { theme.GlowA, theme.GlowA.WithAlpha(0) },
            null, SKShaderTileMode.Clamp);
        using var gp = new SKPaint { Shader = g1 };
        canvas.DrawRect(new SKRect(0, 0, w, h), gp);

        using var g2 = SKShader.CreateRadialGradient(
            new SKPoint(w * 0.78f - drift, h * 0.72f), w * 0.42f,
            new[] { theme.GlowB, theme.GlowB.WithAlpha(0) },
            null, SKShaderTileMode.Clamp);
        gp.Shader = g2;
        canvas.DrawRect(new SKRect(0, 0, w, h), gp);

        // Estrelas somente no tema cosmos_deep; nos outros temas entram elementos compatíveis
        if (theme.Id == "cosmos_deep")
        {
            using var sp = new SKPaint { IsAntialias = true };
            for (int i = 0; i < 42; i++)
            {
                float sx = (float)(((i * 317.3) % 1.0) * w);
                float sy = (float)(((i * 193.7) % 0.72) * h);
                float tw = 0.55f + 0.45f * (float)Math.Sin(t * 2.3 + i);
                sp.Color = new SKColor(226, 232, 240, (byte)(120 * tw));
                canvas.DrawCircle(sx, sy, 1.4f, sp);
            }
        }
        else if (theme.Id == "oceano_abissal")
        {
            using var bp = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f };
            for (int i = 0; i < 18; i++)
            {
                float bx = (float)(((i * 0.137) % 1.0) * w + Math.Sin(t + i) * 14f);
                float by = (float)(h - ((t * 48.0 + i * 73.0) % (h * 0.85)));
                bp.Color = theme.Accent.WithAlpha(68);
                canvas.DrawCircle(bx, by, 3f + (i % 4) * 1.8f, bp);
            }
        }
    }

    public static void DrawWorldFloor(SKCanvas canvas, in Cam3D cam, WorldTheme theme, double t, double radiusMeters = 6.0)
    {
        switch (theme.Floor)
        {
            case FloorType.Grid:
                Camera3D.DrawFloorGrid(canvas, cam, halfLines: 7, stepMeters: 0.9, groundY: 0.0, lineColor: theme.FloorPrimary, maxAlpha: 0.25f, strokeWidth: 1.8f);
                break;

            case FloorType.MillimeterPaper:
                Camera3D.DrawFloorGrid(canvas, cam, halfLines: 12, stepMeters: 0.45, groundY: 0.0, lineColor: theme.FloorSecondary, maxAlpha: 0.22f, strokeWidth: 0.9f);
                Camera3D.DrawFloorGrid(canvas, cam, halfLines: 4, stepMeters: 1.35, groundY: 0.002, lineColor: theme.FloorPrimary, maxAlpha: 0.36f, strokeWidth: 1.8f);
                break;

            case FloorType.PedestalDisc:
                DrawPedestalFloor(canvas, cam, theme, radiusMeters * 0.48);
                break;

            case FloorType.TerrainLowPoly:
                DrawLowPolyTerrain(canvas, cam, theme, halfExt: 5.4, steps: 8);
                break;

            case FloorType.WaterWaves:
                DrawWaterWaves(canvas, cam, theme, t, halfExt: 6.0, steps: 10);
                break;

            case FloorType.CleanShadowPlane:
                // Anel sutil de escala + linha de horizonte mínima, deixando 100% foco no modelo e sombra
                DrawStudioRing(canvas, cam, theme, 1.9);
                break;
        }
    }

    private static void DrawPedestalFloor(SKCanvas canvas, in Cam3D cam, WorldTheme theme, double rad)
    {
        // Disco chanfrado único via Lathe (sem faces coplanares sobrepostas -> zero Z-fighting!)
        var disc = MeshBuilder.Lathe(new[]
        {
            (rad * 1.03, -0.26),
            (rad * 1.03, -0.06),
            (rad * 0.98,  0.00),
            (0.0,         0.00),
        }, 32, theme.FloorPrimary);
        var batch = new Scene3DBatch();
        batch.SubmitMesh(disc, Mat4.Identity, theme.FloorPrimary);
        batch.Render(canvas, cam, theme with { Style = MeshStyle.FlatEditorial });
    }

    public static void DrawEllipticalShadow(
        SKCanvas canvas,
        in Cam3D cam,
        V3 groundCenter,
        double radiusX,
        double radiusZ,
        double heightAboveGround,
        double referenceDropHeight,
        SKColor shadowColor,
        float minAlpha = 0.08f,
        float maxAlpha = 0.36f)
    {
        double norm = referenceDropHeight > 1e-4 ? Math.Clamp(heightAboveGround / referenceDropHeight, 0.0, 1.0) : 0.0;
        double near = 1.0 - norm;
        double spread = 1.0 + 0.35 * norm;
        double rx = radiusX * spread;
        double rz = radiusZ * spread;

        // Duas camadas concêntricas simulam penumbra suave sem precisar de MaskFilter Blur (3x mais rápido na GPU)
        for (int layer = 0; layer < 2; layer++)
        {
            double sc = layer == 0 ? 1.18 : 0.78;
            float layerMul = layer == 0 ? 0.45f : 0.75f;
            using var path = new SKPath();
            const int segs = 24;
            bool ok = true;
            for (int i = 0; i <= segs; i++)
            {
                double a = i * Math.PI * 2.0 / segs;
                var pr = Camera3D.Project(cam, new V3(groundCenter.X + Math.Cos(a) * rx * sc, groundCenter.Y + 0.003, groundCenter.Z + Math.Sin(a) * rz * sc));
                if (!pr.Visible) { ok = false; break; }
                if (i == 0) path.MoveTo(pr.X, pr.Y);
                else path.LineTo(pr.X, pr.Y);
            }
            if (!ok) continue;
            path.Close();
            byte alpha = (byte)Math.Clamp((minAlpha + (maxAlpha - minAlpha) * near) * layerMul * 255.0, 0.0, 255.0);
            using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = shadowColor.WithAlpha(alpha) };
            canvas.DrawPath(path, paint);
        }
    }

    private static void DrawLowPolyTerrain(SKCanvas canvas, in Cam3D cam, WorldTheme theme, double halfExt, int steps)
    {
        double step = (halfExt * 2.0) / steps;
        using var fillP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var lineP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = theme.FloorSecondary.WithAlpha(70) };

        for (int ix = 0; ix < steps; ix++)
        {
            for (int iz = 0; iz < steps; iz++)
            {
                double x0 = -halfExt + ix * step, x1 = x0 + step;
                double z0 = -halfExt + iz * step, z1 = z0 + step;
                double H(double x, double z)
                {
                    double d = Math.Sqrt(x * x + z * z);
                    if (d < 1.8) return 0.0; // Área central plana para pouso/apoio perfeito!
                    double k = Math.Clamp((d - 1.8) / 2.2, 0, 1);
                    return k * (0.28 * Math.Sin(x * 0.9 + 0.5) * Math.Cos(z * 0.8) + 0.16 * Math.Cos((x + z) * 0.7));
                }
                var pts = new[]
                {
                    Camera3D.Project(cam, new V3(x0, H(x0, z0), z0)),
                    Camera3D.Project(cam, new V3(x1, H(x1, z0), z0)),
                    Camera3D.Project(cam, new V3(x1, H(x1, z1), z1)),
                    Camera3D.Project(cam, new V3(x0, H(x0, z1), z1)),
                };
                if (pts.Any(p => !p.Visible)) continue;
                using var path = new SKPath();
                path.MoveTo(pts[0].X, pts[0].Y);
                path.LineTo(pts[1].X, pts[1].Y);
                path.LineTo(pts[2].X, pts[2].Y);
                path.LineTo(pts[3].X, pts[3].Y);
                path.Close();
                byte shade = (byte)(36 + ((ix + iz) % 2) * 8);
                fillP.Color = new SKColor(shade, shade, (byte)(shade + 4), 175);
                canvas.DrawPath(path, fillP);
                canvas.DrawPath(path, lineP);
            }
        }
    }

    private static void DrawWaterWaves(SKCanvas canvas, in Cam3D cam, WorldTheme theme, double t, double halfExt, int steps)
    {
        double step = (halfExt * 2.0) / steps;
        using var lineP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f };
        for (int iz = 0; iz <= steps; iz++)
        {
            double z = -halfExt + iz * step;
            using var path = new SKPath();
            bool started = false;
            for (int ix = 0; ix <= steps * 2; ix++)
            {
                double x = -halfExt + ix * (step * 0.5);
                double y = 0.06 * Math.Sin(x * 1.4 + t * 2.2) * Math.Cos(z * 1.1 - t * 1.4);
                var pr = Camera3D.Project(cam, new V3(x, y, z));
                if (!pr.Visible) { started = false; continue; }
                if (!started) { path.MoveTo(pr.X, pr.Y); started = true; }
                else path.LineTo(pr.X, pr.Y);
            }
            float alpha = 0.35f * (1f - Math.Abs(iz - steps * 0.5f) / (steps * 0.7f));
            lineP.Color = theme.FloorPrimary.WithAlpha((byte)Math.Clamp(alpha * 255f, 15, 160));
            if (started) canvas.DrawPath(path, lineP);
        }
    }

    private static void DrawStudioRing(SKCanvas canvas, in Cam3D cam, WorldTheme theme, double rad)
    {
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.0f, Color = theme.FloorPrimary.WithAlpha(95) };
        using var path = new SKPath();
        for (int i = 0; i <= 48; i++)
        {
            double a = i * Math.PI * 2.0 / 48.0;
            var pr = Camera3D.Project(cam, new V3(Math.Cos(a) * rad, 0.002, Math.Sin(a) * rad));
            if (i == 0) path.MoveTo(pr.X, pr.Y); else path.LineTo(pr.X, pr.Y);
        }
        canvas.DrawPath(path, p);
    }
}

// ============================================================================
// 7. FÁBRICA DE FAMÍLIAS DE RIGS PARAMÉTRICOS REUTILIZÁVEIS
// ============================================================================

public static class AcervoRigs
{
    public static RigNode CreateHelicopter(double scale = 1.0)
    {
        var root = new RigNode("helicoptero") { Scale = new(scale, scale, scale) };

        // Fuselagem principal (Lathe alongado + cabine)
        var body = new RigNode("fuselagem") { Position = new(0, 0.56, 0) };
        var hull = MeshBuilder.Lathe(new[]
        {
            (0.0, -0.95), (0.28, -0.78), (0.44, -0.35), (0.46, 0.22), (0.34, 0.65), (0.14, 0.90), (0.0, 0.98)
        }, 14, SKColors.White).Transformed(Mat4.RotationX(Math.PI * 0.5));
        var cabinGlass = MeshBuilder.Sphere(V3.Zero, 0.33, 12, 8, SKColors.Cyan)
            .Transformed(Mat4.Translation(0, 0.13, 0.34) * Mat4.Scale(1.02, 0.82, 1.10));
        var engineTop = MeshBuilder.Box(new V3(0, 0.34, -0.10), 0.38, 0.24, 0.78, SKColors.Gray);
        body.AddMesh(hull, "primary");
        body.AddMesh(cabinGlass, "glass");
        body.AddMesh(engineTop, "secondary");

        // Cauda + estabilizador
        var tail = new RigNode("cauda") { Position = new(0, 0.08, -0.92) };
        tail.AddMesh(MeshBuilder.Cylinder(V3.Zero, 0.16, 0.07, 1.25, 10, SKColors.White).Transformed(Mat4.RotationX(-Math.PI * 0.5)), "secondary");
        tail.AddMesh(MeshBuilder.Box(new V3(0, 0.02, -1.15), 0.06, 0.42, 0.24, SKColors.Orange), "accent");
        body.AddChild(tail);

        // Esquis de pouso (base em y = 0 do mundo!)
        var skids = new RigNode("esquis");
        foreach (double sx in new[] { -0.42, 0.42 })
        {
            skids.AddMesh(MeshBuilder.SweepTube(new[]
            {
                new V3(sx, 0.04, 0.72), new V3(sx, 0.04, -0.65)
            }, 0.035, 8, SKColors.DarkGray), "metal");
            skids.AddMesh(MeshBuilder.SweepTube(new[]
            {
                new V3(sx, 0.04, 0.34), new V3(sx * 0.7, 0.32, 0.28)
            }, 0.026, 8, SKColors.DarkGray), "metal");
            skids.AddMesh(MeshBuilder.SweepTube(new[]
            {
                new V3(sx, 0.04, -0.32), new V3(sx * 0.7, 0.32, -0.28)
            }, 0.026, 8, SKColors.DarkGray), "metal");
        }
        root.AddChild(skids);
        root.AddChild(body);

        // Rotor principal (pivô no topo do motor)
        var mainRotor = new RigNode("rotor_principal") { Position = new(0, 1.18, -0.05) };
        mainRotor.AddMesh(MeshBuilder.Cylinder(new V3(0, -0.10, 0), 0.08, 0.08, 0.16, 10, SKColors.Gray), "metal");
        for (int b = 0; b < 4; b++)
        {
            var blade = MeshBuilder.Box(new V3(0, 0.02, 0), 0.11, 0.02, 1.48, SKColors.DarkGray)
                .Transformed(Mat4.RotationY(b * Math.PI * 0.5) * Mat4.Translation(0, 0, 0.78));
            mainRotor.AddMesh(blade, b % 2 == 0 ? "dark" : "accent", doubleSided: true);
        }
        root.AddChild(mainRotor);

        // Rotor de cauda
        var tailRotor = new RigNode("rotor_cauda") { Position = new(0.09, 0.78, -2.06) };
        for (int b = 0; b < 2; b++)
        {
            var tb = MeshBuilder.Box(new V3(0, -0.22, 0), 0.02, 0.44, 0.07, SKColors.Orange)
                .Transformed(Mat4.RotationX(b * Math.PI * 0.5));
            tailRotor.AddMesh(tb, "accent", doubleSided: true);
        }
        root.AddChild(tailRotor);

        return root;
    }

    public static RigNode CreateRocket(double scale = 1.0)
    {
        var root = new RigNode("foguete") { Scale = new(scale, scale, scale) };

        // Corpo via Lathe (base em y = 0.22 para as pernas tocarem y = 0)
        var body = MeshBuilder.Lathe(new[]
        {
            (0.0, 0.22), (0.24, 0.22), (0.28, 0.42), (0.28, 1.85), (0.30, 1.98), (0.26, 2.30), (0.14, 2.62), (0.0, 2.78)
        }, 16, SKColors.White, accentRingIndices: new[] { 4 });
        root.AddMesh(body, "primary");

        // Bocal motor
        var nozzle = MeshBuilder.Cylinder(new V3(0, 0.06, 0), 0.18, 0.10, 0.20, 12, SKColors.DarkGray);
        root.AddMesh(nozzle, "dark");

        // 4 Pernas articuladas no pivô da base (abrem com RotX!)
        for (int i = 0; i < 4; i++)
        {
            double ang = i * 90.0;
            var legMount = new RigNode($"perna_mount_{i}") { Position = new(0, 0.34, 0), RotYDeg = ang };
            var leg = new RigNode($"perna_{i}") { Position = new(0, 0, 0.26), Pivot = V3.Zero };
            leg.AddMesh(MeshBuilder.SweepTube(new[]
            {
                new V3(0, 0.18, 0), new V3(0, -0.34, 0.34)
            }, 0.045, 6, SKColors.DarkGray), "dark");
            leg.AddMesh(MeshBuilder.Box(new V3(0, -0.35, 0.34), 0.16, 0.05, 0.16, SKColors.Orange), "accent");
            legMount.AddChild(leg);
            root.AddChild(legMount);
        }

        // Aletas de grade (Grid Fins) no topo
        for (int i = 0; i < 4; i++)
        {
            double ang = i * 90.0 + 45.0;
            var finMount = new RigNode($"aleta_{i}") { Position = new(0, 1.95, 0), RotYDeg = ang };
            finMount.AddMesh(MeshBuilder.Box(new V3(0, 0, 0.38), 0.16, 0.03, 0.24, SKColors.Gray), "metal", doubleSided: true);
            root.AddChild(finMount);
        }

        // Chama animável (escala Y muda com potência!)
        var flame = new RigNode("chama") { Position = new(0, 0.06, 0), Pivot = V3.Zero };
        flame.AddMesh(MeshBuilder.Cone(new V3(0, 0, 0), 0.16, -0.65, 10, SKColors.OrangeRed), "glow");
        root.AddChild(flame);

        return root;
    }

    public static RigNode CreateSubmarine(double scale = 1.0)
    {
        var root = new RigNode("submarino") { Scale = new(scale, scale, scale) };

        // Rotaciona primeiro (X=90° alinha eixo do torno ao eixo Z) e depois translada para Y=0.45
        var hull = MeshBuilder.Lathe(new[]
        {
            (0.0, -1.05), (0.20, -0.90), (0.38, -0.45), (0.42, 0.15), (0.39, 0.65), (0.22, 0.96), (0.0, 1.06)
        }, 16, SKColors.Yellow).Transformed(Mat4.Translation(0, 0.45, 0) * Mat4.RotationX(Math.PI * 0.5));
        root.AddMesh(hull, "primary");

        // Domo frontal de vidro encaixado no nariz do casco
        root.AddMesh(MeshBuilder.Sphere(new V3(0, 0.45, 0.86), 0.24, 12, 8, SKColors.Cyan), "glass");

        // Vela (Torre) conectada ao topo do casco (y = 0.82) + periscópio articulado
        root.AddMesh(MeshBuilder.Cylinder(new V3(0, 0.78, 0.08), 0.22, 0.17, 0.42, 12, SKColors.DarkGray), "secondary");
        var periscope = new RigNode("periscopio") { Position = new(0, 1.18, 0.10) };
        periscope.AddMesh(MeshBuilder.SweepTube(new[]
        {
            new V3(0, 0, 0), new V3(0, 0.26, 0), new V3(0, 0.26, 0.12)
        }, 0.035, 8, SKColors.Silver), "metal");
        root.AddChild(periscope);

        // Hélice traseira giratória com cubo central conectado à popa
        var prop = new RigNode("helice") { Position = new(0, 0.45, -1.06) };
        prop.AddMesh(MeshBuilder.Cylinder(new V3(0, 0, -0.06), 0.08, 0.08, 0.14, 10, SKColors.Silver).Transformed(Mat4.RotationX(Math.PI * 0.5)), "metal");
        for (int i = 0; i < 4; i++)
        {
            var blade = MeshBuilder.Box(new V3(0, 0.04, 0), 0.09, 0.24, 0.025, SKColors.Orange)
                .Transformed(Mat4.RotationZ(i * Math.PI * 0.5) * Mat4.RotationY(0.42));
            prop.AddMesh(blade, "accent", doubleSided: true);
        }
        root.AddChild(prop);

        return root;
    }

    public static RigNode CreateRobot(double scale = 1.0)
    {
        var root = new RigNode("robo") { Scale = new(scale, scale, scale) };

        // Pernas (base dos pés em y = 0)
        foreach (var (name, sx) in new[] { ("perna_esq", -0.20), ("perna_dir", 0.20) })
        {
            var leg = new RigNode(name) { Position = new(sx, 0.72, 0), Pivot = V3.Zero };
            leg.AddMesh(MeshBuilder.Box(new V3(0, -0.62, 0), 0.18, 0.62, 0.20, SKColors.SlateGray), "secondary");
            leg.AddMesh(MeshBuilder.Box(new V3(0, -0.72, 0.05), 0.22, 0.12, 0.32, SKColors.DarkGray), "dark");
            root.AddChild(leg);
        }

        // Tronco
        var torso = new RigNode("tronco") { Position = new(0, 0.74, 0) };
        torso.AddMesh(MeshBuilder.Box(V3.Zero, 0.62, 0.72, 0.36, SKColors.White), "primary");
        torso.AddMesh(MeshBuilder.Box(new V3(0, 0.24, 0.19), 0.32, 0.22, 0.04, SKColors.Cyan), "accent");

        // Cabeça articulada
        var head = new RigNode("cabeca") { Position = new(0, 0.76, 0), Pivot = V3.Zero };
        head.AddMesh(MeshBuilder.Box(new V3(0, 0.06, 0), 0.44, 0.38, 0.36, SKColors.White), "primary");
        head.AddMesh(MeshBuilder.Box(new V3(0, 0.18, 0.19), 0.32, 0.14, 0.04, SKColors.Cyan), "glass");
        head.AddMesh(MeshBuilder.Cylinder(new V3(0, 0.44, 0), 0.03, 0.02, 0.18, 8, SKColors.Orange), "accent");
        torso.AddChild(head);

        // Braços articulados nos ombros
        foreach (var (name, sx) in new[] { ("braco_esq", -0.44), ("braco_dir", 0.44) })
        {
            var arm = new RigNode(name) { Position = new(sx, 0.62, 0), Pivot = V3.Zero };
            arm.AddMesh(MeshBuilder.Capsule(new V3(0, -0.58, 0), 0.09, 0.62, 10, SKColors.Gray), "metal");
            torso.AddChild(arm);
        }

        root.AddChild(torso);
        return root;
    }

    public static RigNode CreateSvgGearAssembly(double scale = 1.0)
    {
        var root = new RigNode("mecanismo_engrenagens") { Scale = new(scale, scale, scale) };

        var g1 = new RigNode("engrenagem_maior") { Position = new(-0.22, 0.85, 0) };
        g1.AddMesh(MeshBuilder.Gear(0.66, 0.52, 0.14, 12, 0.18, SKColors.SteelBlue, SKColors.LightSteelBlue), "primary");

        var g2 = new RigNode("engrenagem_menor") { Position = new(0.65, 1.32, 0) };
        g2.AddMesh(MeshBuilder.Gear(0.42, 0.32, 0.10, 8, 0.18, SKColors.Orange, SKColors.Gold), "accent");

        // Raio/ícone extrudado diretamente de SVG Path 2D!
        var badge = new RigNode("icone_svg") { Position = new(-0.22, 0.85, 0.22) };
        const string lightningSvg = "M 13 2 L 3 14 L 11 14 L 9 22 L 21 10 L 13 10 Z";
        badge.AddMesh(MeshBuilder.FromSvgPath(lightningSvg, 0.46, 0.08, SKColors.Gold), "accent");

        root.AddChild(g1);
        root.AddChild(g2);
        root.AddChild(badge);
        return root;
    }
}
