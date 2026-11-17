using System.Globalization;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace MasterCreateGpuHost;

/// <summary>
/// Vetor 3D leve (unidades do mundo em metros/milímetros; Y aponta para cima no mundo).
/// Portado e expandido de sirioberati/showhow (MIT) para renderização nativa GPU Skia 4x MSAA.
/// </summary>
public readonly record struct V3(double X, double Y, double Z)
{
    public static readonly V3 Zero = new(0, 0, 0);
    public static readonly V3 Up = new(0, 1, 0);

    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator *(V3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public static V3 operator *(double k, V3 a) => new(a.X * k, a.Y * k, a.Z * k);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public V3 Unit()
    {
        double n = Length;
        return n > 1e-9 ? new V3(X / n, Y / n, Z / n) : new V3(0, 0, 1);
    }

    public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static V3 Cross(V3 a, V3 b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X);

    public static V3 Lerp(V3 a, V3 b, double t) => a + (b - a) * t;
}

/// <summary>
/// Câmera Pinhole 3D: Eye (posição), At (alvo), Focal (distância focal em pixels), Cx/Cy (centro óptico na tela).
/// </summary>
public readonly record struct Cam3D(V3 Eye, V3 At, double Focal, double Cx, double Cy);

/// <summary>
/// Ponto projetado na tela: X/Y em pixels, Z = profundidade p/ ordenação, S = pixels por metro naquela profundidade.
/// </summary>
public readonly record struct Projected(float X, float Y, double Z, float S, bool Visible);

/// <summary>
/// Face poligonal 3D com índices de vértices, normal externa, cor base e flag de destaque.
/// </summary>
public readonly record struct Face3D(int[] Indices, V3 Normal, SKColor BaseColor, bool IsAccentFace = false);

/// <summary>
/// Base ortonormal pré-calculada da câmera (1× por frame) para projeção em lote sem recomputar Unit/Cross por vértice.
/// </summary>
public readonly struct CamBasis
{
    public readonly V3 Eye, Fwd, Right, Up;
    public readonly double Focal, Cx, Cy;
    public readonly double HalfTanX, HalfTanY;

    public CamBasis(in Cam3D c)
    {
        Eye = c.Eye;
        Fwd = (c.At - c.Eye).Unit();
        V3 right = V3.Cross(Fwd, V3.Up);
        Right = right.Length < 1e-6 ? new V3(1, 0, 0) : right.Unit();
        Up = V3.Cross(Right, Fwd);
        Focal = c.Focal;
        Cx = c.Cx;
        Cy = c.Cy;
        HalfTanX = (c.Cx * 2.0) / Math.Max(1.0, c.Focal);
        HalfTanY = (c.Cy * 2.0) / Math.Max(1.0, c.Focal);
    }

    public bool Project(in V3 p, out float sx, out float sy, out double z)
    {
        double dx = p.X - Eye.X;
        double dy = p.Y - Eye.Y;
        double dz = p.Z - Eye.Z;
        double zRaw = dx * Fwd.X + dy * Fwd.Y + dz * Fwd.Z;
        if (zRaw <= 0.05)
        {
            sx = 0; sy = 0; z = 0.05;
            return false;
        }
        z = zRaw;
        double s = Focal / zRaw;
        sx = (float)(Cx + (dx * Right.X + dy * Right.Y + dz * Right.Z) * s);
        sy = (float)(Cy - (dx * Up.X + dy * Up.Y + dz * Up.Z) * s);
        return true;
    }
}

/// <summary>
/// Motor 3D Pinhole + Splines Catmull-Rom ponderadas por intervalo real de frames.
/// </summary>
public static class Camera3D
{
    public static CamBasis Prepare(in Cam3D c) => new(c);

    public static Projected Project(in Cam3D c, V3 p)
    {
        V3 fwd = (c.At - c.Eye).Unit();
        V3 right = V3.Cross(fwd, V3.Up);
        if (right.Length < 1e-6) right = new V3(1, 0, 0);
        else right = right.Unit();
        V3 up = V3.Cross(right, fwd);

        V3 d = p - c.Eye;
        double zRaw = V3.Dot(d, fwd);
        bool visible = zRaw > 0.05;
        double z = Math.Max(0.05, zRaw);
        double s = c.Focal / z;

        float sx = (float)(c.Cx + V3.Dot(d, right) * s);
        float sy = (float)(c.Cy - V3.Dot(d, up) * s);
        return new Projected(sx, sy, z, (float)s, visible);
    }

    /// <summary>
    /// Posiciona a câmera orbitando ao redor de 'at' (yaw e pitch em radianos, dist em metros).
    /// </summary>
    public static V3 Orbit(V3 at, double yaw, double pitch, double dist) => new(
        at.X + dist * Math.Cos(pitch) * Math.Sin(yaw),
        at.Y + dist * Math.Sin(pitch),
        at.Z + dist * Math.Cos(pitch) * Math.Cos(yaw));

    /// <summary>
    /// Curva Catmull-Rom contínua em velocidade: passa por todas as chaves (frame, valor) sem parar nas intermediárias
    /// e escala as tangentes pelo intervalo real de frames para nunca dar tranco em espaçamentos desiguais.
    /// </summary>
    public static double Spline(double f, params (double frame, double val)[] keys)
    {
        if (keys == null || keys.Length == 0) return 0.0;
        if (keys.Length == 1 || f <= keys[0].frame) return keys[0].val;
        var last = keys[^1];
        if (f >= last.frame) return last.val;

        int i = 0;
        while (i + 1 < keys.Length - 1 && f > keys[i + 1].frame) i++;

        var (f0, v0) = keys[Math.Max(0, i - 1)];
        var (f1, v1) = keys[i];
        var (f2, v2) = keys[i + 1];
        var (f3, v3) = keys[Math.Min(keys.Length - 1, i + 2)];

        double span = Math.Max(1e-6, f2 - f1);
        double t = Math.Clamp((f - f1) / span, 0.0, 1.0);

        double m1 = i == 0 ? 0.0 : ((v2 - v0) / Math.Max(1e-6, f2 - f0)) * span;
        double m2 = i + 2 >= keys.Length ? 0.0 : ((v3 - v1) / Math.Max(1e-6, f3 - f1)) * span;

        double t2 = t * t;
        double t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * v1
             + (t3 - 2 * t2 + t) * m1
             + (-2 * t3 + 3 * t2) * v2
             + (t3 - t2) * m2;
    }

    public static V3 SplineV3(double f, params (double frame, V3 val)[] keys)
    {
        var kx = new (double, double)[keys.Length];
        var ky = new (double, double)[keys.Length];
        var kz = new (double, double)[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            kx[i] = (keys[i].frame, keys[i].val.X);
            ky[i] = (keys[i].frame, keys[i].val.Y);
            kz[i] = (keys[i].frame, keys[i].val.Z);
        }
        return new V3(Spline(f, kx), Spline(f, ky), Spline(f, kz));
    }

    /// <summary>
    /// Desenha grade de piso em perspectiva (y = groundY) com atenuação suave por distância.
    /// </summary>
    public static void DrawFloorGrid(
        SKCanvas canvas,
        in Cam3D cam,
        int halfLines = 7,
        double stepMeters = 1.0,
        double groundY = 0.0,
        SKColor? lineColor = null,
        float maxAlpha = 0.20f,
        float strokeWidth = 1.8f)
    {
        SKColor baseCol = lineColor ?? new SKColor(148, 190, 255);
        double ext = halfLines * stepMeters;
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeCap = SKStrokeCap.Round,
        };

        for (int i = -halfLines; i <= halfLines; i++)
        {
            double pos = i * stepMeters;
            float fade = Math.Max(0.02f, maxAlpha * (1f - Math.Abs(i) / (float)(halfLines + 1.5f)));
            paint.Color = baseCol.WithAlpha((byte)Math.Clamp(fade * 255f, 0f, 255f));

            DrawSegment3D(canvas, cam, new V3(pos, groundY, -ext), new V3(pos, groundY, ext), paint);
            DrawSegment3D(canvas, cam, new V3(-ext, groundY, pos), new V3(ext, groundY, pos), paint);
        }
    }

    public static void DrawSegment3D(SKCanvas canvas, in Cam3D cam, V3 a, V3 b, SKPaint paint)
    {
        // Subdivide levemente para evitar distorção quando um extremo cruza perto da câmera
        const int steps = 6;
        using var path = new SKPath();
        bool started = false;
        for (int s = 0; s <= steps; s++)
        {
            V3 p = V3.Lerp(a, b, s / (double)steps);
            var pr = Project(cam, p);
            if (!pr.Visible) { started = false; continue; }
            if (!started) { path.MoveTo(pr.X, pr.Y); started = true; }
            else path.LineTo(pr.X, pr.Y);
        }
        if (started) canvas.DrawPath(path, paint);
    }

    /// <summary>
    /// Sombra de contato física no solo: cresce em nitidez/densidade conforme o objeto se aproxima de y = groundY.
    /// </summary>
    public static void DrawContactShadow(
        SKCanvas canvas,
        in Cam3D cam,
        V3 groundCenter,
        double halfSizeX,
        double halfSizeZ,
        double heightAboveGround,
        double referenceDropHeight,
        float minAlpha = 0.14f,
        float maxAlpha = 0.56f)
    {
        double norm = referenceDropHeight > 1e-4 ? Math.Clamp(heightAboveGround / referenceDropHeight, 0.0, 1.0) : 0.0;
        double near = 1.0 - norm;
        double spread = 1.0 + 0.38 * norm;
        double hx = halfSizeX * spread;
        double hz = halfSizeZ * spread;
        double y = groundCenter.Y;

        Span<V3> corners = stackalloc V3[4]
        {
            new(groundCenter.X - hx, y, groundCenter.Z - hz),
            new(groundCenter.X + hx, y, groundCenter.Z - hz),
            new(groundCenter.X + hx, y, groundCenter.Z + hz),
            new(groundCenter.X - hx, y, groundCenter.Z + hz),
        };

        using var path = new SKPath();
        for (int i = 0; i < 4; i++)
        {
            var pr = Project(cam, corners[i]);
            if (i == 0) path.MoveTo(pr.X, pr.Y);
            else path.LineTo(pr.X, pr.Y);
        }
        path.Close();

        byte alpha = (byte)Math.Clamp((minAlpha + (maxAlpha - minAlpha) * near) * 255.0, 0.0, 255.0);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(2, 6, 14, alpha),
        };
        canvas.DrawPath(path, paint);
    }

    /// <summary>
    /// Cria vértices (8) e faces (6) de um bloco/prisma retangular apoiado em baseCenter (y = base do bloco).
    /// </summary>
    public static (V3[] Verts, Face3D[] Faces) BuildBox(
        V3 baseCenter,
        double sizeX,
        double sizeY,
        double sizeZ,
        SKColor bodyColor,
        SKColor? topColor = null)
    {
        double hx = sizeX * 0.5;
        double hz = sizeZ * 0.5;
        double y0 = baseCenter.Y;
        double y1 = y0 + sizeY;
        double cx = baseCenter.X;
        double cz = baseCenter.Z;

        var v = new V3[]
        {
            new(cx - hx, y0, cz - hz), new(cx + hx, y0, cz - hz),
            new(cx + hx, y0, cz + hz), new(cx - hx, y0, cz + hz),
            new(cx - hx, y1, cz - hz), new(cx + hx, y1, cz - hz),
            new(cx + hx, y1, cz + hz), new(cx - hx, y1, cz + hz),
        };

        SKColor topCol = topColor ?? bodyColor;
        var faces = new Face3D[]
        {
            new(new[] { 0, 1, 2, 3 }, new V3(0, -1, 0), bodyColor, false),
            new(new[] { 4, 5, 6, 7 }, new V3(0,  1, 0), topCol, true),
            new(new[] { 0, 1, 5, 4 }, new V3(0,  0, -1), bodyColor, false),
            new(new[] { 2, 3, 7, 6 }, new V3(0,  0,  1), bodyColor, false),
            new(new[] { 1, 2, 6, 5 }, new V3(1,  0,  0), bodyColor, false),
            new(new[] { 3, 0, 4, 7 }, new V3(-1, 0,  0), bodyColor, false),
        };
        return (v, faces);
    }

    /// <summary>
    /// Renderiza malha convexa/sólida com Backface Culling, ordenação de profundidade (Painter's Algorithm),
    /// iluminação Lambertiana direcional e overlay opcional na face de destaque.
    /// </summary>
    public static List<Face3D> DrawSolidMesh(
        SKCanvas canvas,
        in Cam3D cam,
        V3[] verts,
        Face3D[] faces,
        V3 lightDir,
        SKColor? accentOverlay = null,
        double accentAlpha = 0.0,
        double edgeTraceProgress = 0.0,
        SKColor? traceColor = null,
        float traceWidth = 4.2f)
    {
        V3 L = lightDir.Unit();
        var proj = new Projected[verts.Length];
        for (int i = 0; i < verts.Length; i++) proj[i] = Project(cam, verts[i]);

        var visibleFaces = new List<(Face3D face, double maxZ)>(faces.Length);
        foreach (var fc in faces)
        {
            V3 center = V3.Zero;
            bool allVis = true;
            double maxZ = double.MinValue;
            foreach (int idx in fc.Indices)
            {
                center = center + verts[idx];
                if (!proj[idx].Visible) allVis = false;
                if (proj[idx].Z > maxZ) maxZ = proj[idx].Z;
            }
            if (!allVis) continue;
            center = center * (1.0 / fc.Indices.Length);
            V3 toEye = cam.Eye - center;
            if (V3.Dot(fc.Normal, toEye) > 0.0)
                visibleFaces.Add((fc, maxZ));
        }

        visibleFaces.Sort((a, b) => b.maxZ.CompareTo(a.maxZ));

        using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var seamPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.1f,
            StrokeJoin = SKStrokeJoin.Round,
        };

        var drawnList = new List<Face3D>(visibleFaces.Count);
        foreach (var (fc, _) in visibleFaces)
        {
            drawnList.Add(fc);
            double lambert = 0.48 + 0.52 * Math.Max(0.0, V3.Dot(fc.Normal.Unit(), L));
            byte r = (byte)Math.Clamp(Math.Round(fc.BaseColor.Red * lambert), 0, 255);
            byte g = (byte)Math.Clamp(Math.Round(fc.BaseColor.Green * lambert), 0, 255);
            byte b = (byte)Math.Clamp(Math.Round(fc.BaseColor.Blue * lambert), 0, 255);
            var shaded = new SKColor(r, g, b, fc.BaseColor.Alpha);

            using var path = new SKPath();
            for (int j = 0; j < fc.Indices.Length; j++)
            {
                var p = proj[fc.Indices[j]];
                if (j == 0) path.MoveTo(p.X, p.Y);
                else path.LineTo(p.X, p.Y);
            }
            path.Close();

            fillPaint.Color = shaded;
            seamPaint.Color = shaded; // evita micro-fresta de subpixel entre faces adjacentes
            canvas.DrawPath(path, fillPaint);
            canvas.DrawPath(path, seamPaint);

            if (fc.IsAccentFace && accentOverlay.HasValue && accentAlpha > 0.001)
            {
                var ac = accentOverlay.Value;
                fillPaint.Color = ac.WithAlpha((byte)Math.Clamp(accentAlpha * 255.0, 0.0, 255.0));
                canvas.DrawPath(path, fillPaint);
            }
        }

        if (edgeTraceProgress > 0.001 && traceColor.HasValue && drawnList.Count > 0)
        {
            var uniqueEdges = new List<(int a, int b)>();
            var seenKeys = new HashSet<long>();
            foreach (var fc in drawnList)
            {
                for (int j = 0; j < fc.Indices.Length; j++)
                {
                    int a = fc.Indices[j];
                    int b = fc.Indices[(j + 1) % fc.Indices.Length];
                    int lo = Math.Min(a, b), hi = Math.Max(a, b);
                    long key = ((long)lo << 32) | (uint)hi;
                    if (seenKeys.Add(key)) uniqueEdges.Add((a, b));
                }
            }

            using var edgePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                Color = traceColor.Value,
                StrokeWidth = traceWidth,
                StrokeCap = SKStrokeCap.Round,
            };

            for (int e = 0; e < uniqueEdges.Count; e++)
            {
                double k = Math.Clamp(edgeTraceProgress * uniqueEdges.Count - e, 0.0, 1.0);
                if (k <= 0.0) continue;
                var (ia, ib) = uniqueEdges[e];
                var pa = proj[ia];
                var pb = proj[ib];
                float ex = pa.X + (pb.X - pa.X) * (float)k;
                float ey = pa.Y + (pb.Y - pa.Y) * (float)k;
                canvas.DrawLine(pa.X, pa.Y, ex, ey, edgePaint);
            }
        }

        return drawnList;
    }
}

/// <summary>
/// Verbos de movimento determinísticos por frame (60 fps) e cinemática física reversa.
/// Portado de sirioberati/showhow (moves.ts + BlockWorld.tsx).
/// </summary>
public static class Moves
{
    private static readonly double RIn = -Math.Log(0.81); // tau ~ 78ms a 60fps; 90% em ~11 frames sem overshoot
    private static readonly double ROut = Math.Log(1.45); // aceleração exponencial limpa na saída

    public static Func<double, double> ArriveEase(double durFrames)
    {
        double k = RIn * Math.Max(1.0, durFrames);
        double d = 1.0 - Math.Exp(-k);
        return t => (1.0 - Math.Exp(-k * t)) / d;
    }

    public static Func<double, double> LeaveEase(double durFrames)
    {
        double k = ROut * Math.Max(1.0, durFrames);
        double d = Math.Exp(k) - 1.0;
        return t => (Math.Exp(k * t) - 1.0) / d;
    }

    public static double EaseOut(double t) => 1.0 - Math.Pow(1.0 - t, 3.0);
    public static double EaseIn(double t) => t * t * t;
    public static double EaseInOut(double t) => t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) / 2.0;
    public static double EaseOutHard(double t) => t >= 1.0 ? 1.0 : 1.0 - Math.Pow(2.0, -10.0 * t);
    public static double EaseBack(double t)
    {
        const double c1 = 1.6;
        const double c3 = c1 + 1.0;
        return 1.0 + c3 * Math.Pow(t - 1.0, 3.0) + c1 * Math.Pow(t - 1.0, 2.0);
    }

    public static double Prog(double f, double startFrame, double durFrames, Func<double, double>? ease = null)
    {
        double t = Math.Clamp((f - startFrame) / Math.Max(1.0, durFrames), 0.0, 1.0);
        return (ease ?? EaseOut)(t);
    }

    public static double Arrive(double f, double startFrame, double durFrames = 24.0) =>
        Prog(f, startFrame, durFrames, ArriveEase(durFrames));

    public static double Leave(double f, double startFrame, double durFrames = 11.0) =>
        Prog(f, startFrame, durFrames, LeaveEase(durFrames));

    public static double CountTo(double f, double startFrame, double durFrames, double from, double to) =>
        f >= startFrame + durFrames ? to : from + (to - from) * Prog(f, startFrame, durFrames, EaseOutHard);

    public static int Jitter(double f, double landedFrame, double amp, int everyFrames = 5)
    {
        if (f < landedFrame) return 0;
        int k = (int)Math.Floor((f - landedFrame) / Math.Max(1, everyFrames));
        return (int)Math.Round(Math.Sin(k * 12.9898) * amp);
    }

    public static double Stagger(double startFrame, int index, double stepFrames = 6.0) =>
        startFrame + index * stepFrames;

    public static SKColor MixColor(SKColor a, SKColor b, double progress)
    {
        double p = Math.Clamp(progress, 0.0, 1.0);
        return new SKColor(
            (byte)Math.Round(a.Red + (b.Red - a.Red) * p),
            (byte)Math.Round(a.Green + (b.Green - a.Green) * p),
            (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * p),
            (byte)Math.Round(a.Alpha + (b.Alpha - a.Alpha) * p));
    }

    /// <summary>
    /// Altura inicial exata (em metros) para um corpo solto do repouso em startFrame sob gravidade real (9,81 m/s²)
    /// tocar o solo (y = 0) cravado em landFrame (ex.: Cue("impacto")).
    /// </summary>
    public static double FreeFallDropMeters(double startFrame, double landFrame, double fps = 60.0, double g = 9.81)
    {
        double gPerFrame2 = g / (fps * fps);
        double df = Math.Max(0.0, landFrame - startFrame);
        return 0.5 * gPerFrame2 * df * df;
    }

    public static double FreeFallLiftMeters(double f, double startFrame, double landFrame, double fps = 60.0, double g = 9.81)
    {
        double drop = FreeFallDropMeters(startFrame, landFrame, fps, g);
        if (f <= startFrame) return drop;
        if (f >= landFrame) return 0.0;
        double gPerFrame2 = g / (fps * fps);
        double df = f - startFrame;
        return Math.Max(0.0, drop - 0.5 * gPerFrame2 * df * df);
    }
}

/// <summary>
/// Linha do tempo ancorada na palavra falada (Cue("palavra") -> frame exato).
/// Aceita tanto palavras.json da MASTER CREATE ([{'w','ini','fim','cena'}]) quanto words.json do showhow.
/// </summary>
public sealed class WordTimeline
{
    public readonly record struct WordEntry(string Text, string Normalized, double StartSec, double EndSec, string? SceneId);

    private readonly List<WordEntry> _words;
    public double Fps { get; }
    public IReadOnlyList<WordEntry> Words => _words;

    private WordTimeline(List<WordEntry> words, double fps)
    {
        _words = words;
        Fps = fps;
    }

    public static WordTimeline Load(string jsonPath, double fps = 60.0)
    {
        var list = new List<WordEntry>();
        if (!File.Exists(jsonPath))
            return new WordTimeline(list, fps);

        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath, Encoding.UTF8));
        JsonElement root = doc.RootElement;
        JsonElement arr = root.ValueKind == JsonValueKind.Array
            ? root
            : (root.TryGetProperty("palavras", out var p1) ? p1
              : root.TryGetProperty("words", out var p2) ? p2 : default);

        if (arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var el in arr.EnumerateArray())
            {
                string txt = el.TryGetProperty("w", out var wEl) ? (wEl.GetString() ?? "")
                           : el.TryGetProperty("palavra", out var pEl) ? (pEl.GetString() ?? "") : "";
                double ini = el.TryGetProperty("ini", out var iEl) ? iEl.GetDouble()
                           : el.TryGetProperty("t", out var tEl) ? tEl.GetDouble() : 0.0;
                double fim = el.TryGetProperty("fim", out var fEl) ? fEl.GetDouble()
                           : el.TryGetProperty("e", out var eEl) ? eEl.GetDouble() : ini + 0.18;
                string? cena = el.TryGetProperty("cena", out var cEl) ? cEl.GetString()
                             : el.TryGetProperty("f", out var fcEl) ? fcEl.GetString() : null;

                string norm = NormalizeToken(txt);
                if (!string.IsNullOrEmpty(norm))
                    list.Add(new WordEntry(txt, norm, ini, fim, cena));
            }
        }
        return new WordTimeline(list, fps);
    }

    /// <summary>
    /// Retorna o frame exato em que a palavra começa a ser pronunciada (ignorando acentos, caixa e pontuação).
    /// </summary>
    public double Cue(string wordQuery, int occurrence = 1, string? sceneId = null, double fallbackSec = 0.0)
    {
        var hit = FindWord(wordQuery, occurrence, sceneId);
        return hit.HasValue ? hit.Value.StartSec * Fps : fallbackSec * Fps;
    }

    /// <summary>
    /// Retorna o frame exato em que a palavra termina de ser pronunciada.
    /// </summary>
    public double CueEnd(string wordQuery, int occurrence = 1, string? sceneId = null, double fallbackSec = 0.0)
    {
        var hit = FindWord(wordQuery, occurrence, sceneId);
        return hit.HasValue ? hit.Value.EndSec * Fps : fallbackSec * Fps;
    }

    /// <summary>
    /// Retorna o frame de início para que um movimento de duração durFrames pouse cravado no início da palavra.
    /// </summary>
    public double EndsOn(string wordQuery, double durFrames, int occurrence = 1, string? sceneId = null, double fallbackSec = 0.0) =>
        Math.Max(0.0, Cue(wordQuery, occurrence, sceneId, fallbackSec) - durFrames);

    private WordEntry? FindWord(string query, int occurrence, string? sceneId)
    {
        string q = NormalizeToken(query);
        int seen = 0;
        // 1ª passagem: match exato normalizado
        foreach (var w in _words)
        {
            if (sceneId != null && !string.Equals(w.SceneId, sceneId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (w.Normalized == q)
            {
                seen++;
                if (seen == occurrence) return w;
            }
        }
        // 2ª passagem: prefixo/substring (>= 4 letras) caso haja plural/flexão
        if (q.Length >= 4)
        {
            seen = 0;
            foreach (var w in _words)
            {
                if (sceneId != null && !string.Equals(w.SceneId, sceneId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (w.Normalized.StartsWith(q, StringComparison.Ordinal) || q.StartsWith(w.Normalized, StringComparison.Ordinal))
                {
                    seen++;
                    if (seen == occurrence) return w;
                }
            }
        }
        return null;
    }

    public static string NormalizeToken(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string formD = raw.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (char c in formD)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }
}
