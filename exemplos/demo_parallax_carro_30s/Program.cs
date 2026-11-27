using System.Globalization;
using System.Text.Json;
using MasterCreateGpuHost;
using SkiaSharp;

namespace ParallaxCarro;

/// <summary>
/// Como o "carro de câmera" acompanha o mundo num take. Follow=1 gruda no carro; Follow=0 trava no ponto do carro em RefT;
/// RigSpeed fixa a velocidade do rig (m/s) a partir do início do take, para o carro poder ultrapassar a câmera.
/// </summary>
internal sealed record RigSpec(double Follow = 1.0, double RefT = 0.0, double? RigSpeed = null, double OffsetX = 0.0, double Aperture = 0.006);

/// <summary>Pedaço de uma camada plana, com os paths agrupados por tinta e a caixa em coordenadas locais (u, v) para culling.</summary>
internal sealed class Chunk
{
    public float U0 = float.MaxValue, U1 = float.MinValue, V0 = float.MaxValue, V1 = float.MinValue;
    public readonly SKPaint[] Paints;
    public readonly SKPath[] Paths;

    public Chunk(SKPaint[] order)
    {
        Paints = order;
        Paths = order.Select(_ => new SKPath()).ToArray();
    }

    public SKPath P(int paintIdx, float u0, float v0, float u1, float v1)
    {
        U0 = Math.Min(U0, Math.Min(u0, u1)); U1 = Math.Max(U1, Math.Max(u0, u1));
        V0 = Math.Min(V0, Math.Min(v0, v1)); V1 = Math.Max(V1, Math.Max(v0, v1));
        return Paths[paintIdx];
    }
}

/// <summary>
/// Camada plana do parallax: um plano no mundo (origem O, eixos A e B) desenhado com uma homografia da câmera.
/// Planos verticais = camadas do diagrama (fundo, meio, frente); plano do chão = pista.
/// </summary>
internal sealed class PlaneLayer
{
    public required V3 O { get; init; }
    public required V3 A { get; init; }
    public required V3 B { get; init; }
    public required double ChunkWidth { get; init; }
    public required SKPaint[] PaintOrder { get; init; }
    private readonly SortedDictionary<int, Chunk> _chunks = new();

    public SKPath Add(int paintIdx, double u0, double v0, double u1, double v1)
    {
        int key = (int)Math.Floor(Math.Min(u0, u1) / ChunkWidth);
        if (!_chunks.TryGetValue(key, out var ch)) { ch = new Chunk(PaintOrder); _chunks[key] = ch; }
        return ch.P(paintIdx, (float)u0, (float)v0, (float)u1, (float)v1);
    }

    public void Draw(SKCanvas c, in CamBasis b, int w, int h)
    {
        var m = Program.PlaneMatrix(b, O, A, B);
        c.SetMatrix(m);
        foreach (var ch in _chunks.Values)
        {
            if (!Program.QuadVisible(b, O, A, B, ch.U0, ch.V0, ch.U1, ch.V1, w, h)) continue;
            for (int i = 0; i < ch.Paints.Length; i++)
                if (!ch.Paths[i].IsEmpty) c.DrawPath(ch.Paths[i], ch.Paints[i]);
        }
        c.ResetMatrix();
    }
}

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double Duration = 30.0;

    // Profundidades das camadas (câmera olha para -Z; carro em Z = 0)
    private const double ZSun = -3000, ZFar = -420, ZMid = -75, ZBush = -9.2, ZRail = -3.7, ZFgGrass = 11.0, ZFgLamp = 11.6;
    private const double WheelR = 0.33, WheelBase = 1.42;

    private static MultiCamDirector _dir = null!;
    private static readonly Dictionary<string, RigSpec> _rigs = new();

    private static double[] _carX = Array.Empty<double>();
    private const double TableHz = 1200.0;
    private static double _seamX, _tBumpFront, _tBumpRear;
    private const double TBump = 11.30;

    private static PlaneLayer _far = null!, _mid = null!, _bush = null!, _rail = null!, _fgGrass = null!, _fgLamp = null!, _roadMarks = null!, _roadMarksNear = null!;
    private static readonly List<V3> _lampHeads = new();

    // Carro (coordenadas locais em metros, y para cima, origem no chão sob o centro)
    private static SKPath _body = null!, _archInner = null!, _glass = null!, _glassStreak = null!, _rocker = null!, _doorLines = null!,
        _handles = null!, _mirror = null!, _headHousing = null!, _tailLamp = null!, _bumperLine = null!, _roofRim = null!, _beam = null!, _drl = null!;

    // ============================== TINTAS ==============================
    private static SKPaint Fill(string hex, byte a = 255) => new() { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColor.Parse(hex).WithAlpha(a) };

    public static int Main(string[] args)
    {
        BuildTakes();
        BuildCarKinematics();
        BuildWorld();
        BuildCar();

        string mode = args.Length > 0 ? args[0] : "render";
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(Environment.ProcessPath ?? "."))!;
        switch (mode)
        {
            case "export":
            {
                string outDir = args.Length > 1 ? args[1] : baseDir;
                _dir.ExportCenasJson(Path.Combine(outDir, "cenas.json"));
                ExportTimeline(Path.Combine(outDir, "timeline.json"));
                Console.WriteLine($"[export] cenas.json + timeline.json -> {outDir}");
                return 0;
            }
            case "frames":
            {
                string outDir = args[1];
                Directory.CreateDirectory(outDir);
                var info = new SKImageInfo(W, H, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var surf = SKSurface.Create(info);
                foreach (var ts in args.Skip(2))
                {
                    double t = double.Parse(ts, CultureInfo.InvariantCulture);
                    DrawFrame(surf.Canvas, (int)Math.Round(t * FPS), t);
                    using var img = surf.Snapshot();
                    using var data = img.Encode(SKEncodedImageFormat.Png, 90);
                    string p = Path.Combine(outDir, $"t{t:00.00}.png".Replace(',', '.'));
                    File.WriteAllBytes(p, data.ToArray());
                    Console.WriteLine(p);
                }
                return 0;
            }
            default:
            {
                string outMp4 = args.Length > 1 ? args[1] : Path.Combine(baseDir, "parallax_carro_30s.mp4");
                string? audio = args.Length > 2 && args[2] != "-" ? args[2] : null;
                return GpuVideoHost.Render(outMp4, audio, W, H, FPS, Duration, DrawFrame);
            }
        }
    }

    // ============================== DIREÇÃO: 10 TAKES ==============================
    private static void BuildTakes()
    {
        var takes = new List<TakeSpec>
        {
            new("T01_aberto_chegada", 0.0, 3.5, ShotFraming.WideEstablishing, CameraMoveKind.TravellingLateral, TakeAnchorKind.FullBody,
                "O carro entra pela esquerda e cruza a cidade ao pôr do sol",
                "Carro ainda em movimento para a direita; o T02 o pega no mesmo passo",
                YawRad: 0, PitchRad: 0.05, DistMeters: 24, FocalMul: 0.95, ScreenCyRatio: 0.60, TargetOffset: new V3(0, 3.2, 0), MoveDelta: 7.0),
            new("T02_medio_farol_liga", 3.5, 6.5, ShotFraming.MediumAction, CameraMoveKind.TravellingLateral, TakeAnchorKind.FullBody,
                "O motorista liga os faróis",
                "O farol começa a piscar aqui (6.05s) e termina de acender no close do T03",
                YawRad: 0, PitchRad: 0.06, DistMeters: 10, FocalMul: 0.85, ScreenCyRatio: 0.58, TargetOffset: new V3(0.3, 0.4, 0), MoveDelta: -1.5),
            new("T03_close_olhar_farol", 6.5, 9.0, ShotFraming.CloseUpGaze, CameraMoveKind.DollyIn, TakeAnchorKind.Eyes,
                "O farol (o olhar do carro) termina de acender",
                "Recebe o acendimento já em curso do T02",
                YawRad: 0, PitchRad: 0.03, DistMeters: 2.4, FocalMul: 0.9, ScreenCyRatio: 0.50, TargetOffset: new V3(-0.25, 0.05, 0), MoveDelta: 1.0),
            new("T04_detalhe_roda", 9.0, 11.5, ShotFraming.DetailInsert, CameraMoveKind.Handheld, TakeAnchorKind.Foot,
                "A roda dianteira gira e bate na junta da pista",
                "A roda bate em 11.30s; o carro balança já no T05",
                YawRad: 0, PitchRad: 0.10, DistMeters: 1.7, FocalMul: 0.9, ScreenCyRatio: 0.55, TargetOffset: new V3(0.30, 0.05, 0), HandheldAmpMeters: 0.03),
            new("T05_contra_plongee", 11.5, 14.5, ShotFraming.LowAngleHero, CameraMoveKind.DollyOut, TakeAnchorKind.HeroLow,
                "A suspensão absorve o tranco e o carro segue imponente",
                "Continua o balanço iniciado no T04",
                YawRad: 0, PitchRad: -0.20, DistMeters: 3.4, FocalMul: 0.75, ScreenCyRatio: 0.66, TargetOffset: new V3(0.2, 0, 0), MoveDelta: 2.6),
            new("T06_aberto_alto_cidade", 14.5, 17.5, ShotFraming.WideEstablishing, CameraMoveKind.TravellingLateral, TakeAnchorKind.FullBody,
                "O carro atravessa a frente da cidade",
                "Carro sai pela direita do quadro; o T07 o encontra no plano médio",
                YawRad: 0, PitchRad: 0.15, DistMeters: 30, FocalMul: 1.0, ScreenCyRatio: 0.58, TargetOffset: new V3(0, 2.0, 0), MoveDelta: 6.0),
            new("T07_medio_acelera", 17.5, 20.5, ShotFraming.MediumAction, CameraMoveKind.Handheld, TakeAnchorKind.FullBody,
                "O motorista acelera e o carro arranca à frente da câmera",
                "A arrancada começa em 19.8s e continua no detalhe do T08",
                YawRad: 0, PitchRad: 0.04, DistMeters: 12, FocalMul: 0.85, ScreenCyRatio: 0.58, TargetOffset: new V3(0, 0.3, 0), HandheldAmpMeters: 0.05),
            new("T08_detalhe_escape", 20.5, 23.0, ShotFraming.DetailInsert, CameraMoveKind.DollyIn, TakeAnchorKind.HandObject,
                "O escapamento solta fumaça na aceleração",
                "Recebe a arrancada em curso do T07",
                YawRad: 0, PitchRad: 0.05, DistMeters: 2.0, FocalMul: 0.9, ScreenCyRatio: 0.52, TargetOffset: new V3(-0.15, 0.05, 0), MoveDelta: 0.6),
            new("T09_close_piscada", 23.0, 26.5, ShotFraming.CloseUpGaze, CameraMoveKind.TravellingLateral, TakeAnchorKind.Eyes,
                "O farol pisca o alto duas vezes, como uma piscadela",
                "O carro segue em velocidade; o T10 abre para a despedida",
                YawRad: 0, PitchRad: 0.02, DistMeters: 2.6, FocalMul: 0.9, ScreenCyRatio: 0.50, TargetOffset: new V3(-0.3, 0.05, 0), MoveDelta: 1.4),
            new("T10_aberto_despedida", 26.5, 30.0, ShotFraming.WideEstablishing, CameraMoveKind.TravellingLateral, TakeAnchorKind.FullBody,
                "O carro se afasta e sai pela direita do quadro",
                "Fim",
                YawRad: 0, PitchRad: 0.06, DistMeters: 22, FocalMul: 0.95, ScreenCyRatio: 0.60, TargetOffset: new V3(0, 3.0, 0), MoveDelta: 4.0),
        };
        _dir = new MultiCamDirector(takes);

        _rigs["T01_aberto_chegada"] = new RigSpec(Follow: 0, RefT: 2.9, Aperture: 0.003);
        _rigs["T02_medio_farol_liga"] = new RigSpec(Follow: 0.6, RefT: 5.0, Aperture: 0.007);
        _rigs["T03_close_olhar_farol"] = new RigSpec(Aperture: 0.012);
        _rigs["T04_detalhe_roda"] = new RigSpec(Aperture: 0.013);
        _rigs["T05_contra_plongee"] = new RigSpec(Aperture: 0.02);
        _rigs["T06_aberto_alto_cidade"] = new RigSpec(Follow: 0.55, RefT: 16.0, Aperture: 0.003);
        _rigs["T07_medio_acelera"] = new RigSpec(RigSpeed: 4.5, OffsetX: 5.0, Aperture: 0.03);
        _rigs["T08_detalhe_escape"] = new RigSpec(Aperture: 0.013);
        _rigs["T09_close_piscada"] = new RigSpec(Aperture: 0.02);
        _rigs["T10_aberto_despedida"] = new RigSpec(RigSpeed: 4.5, OffsetX: -2.0, Aperture: 0.003);
    }

    // ============================== CINEMÁTICA DO CARRO ==============================
    private static double S(double e0, double e1, double x)
    {
        double u = Math.Clamp((x - e0) / (e1 - e0), 0, 1);
        return u * u * (3 - 2 * u);
    }

    /// <summary>Cruzeiro 8 m/s, arrancada até 13 m/s (19.8-22.4s) e alívio para 9 m/s antes da piscada (22.6-23.8s).</summary>
    public static double Speed(double t) => 8.0 + 5.0 * S(19.8, 22.4, t) - 4.0 * S(22.6, 23.8, t);

    private static void BuildCarKinematics()
    {
        int n = (int)((Duration + 2) * TableHz);
        _carX = new double[n];
        double x = 0;
        for (int i = 0; i < n; i++) { _carX[i] = x; x += Speed(i / TableHz) / TableHz; }
        _seamX = CarX(TBump) + WheelBase;
        _tBumpFront = TBump;
        double target = CarX(TBump) + 2 * WheelBase;
        double tt = TBump;
        while (CarX(tt) < target) tt += 1.0 / TableHz;
        _tBumpRear = tt;
    }

    public static double CarX(double t)
    {
        double f = Math.Clamp(t, 0, Duration + 1.9) * TableHz;
        int i = (int)f;
        double a = f - i;
        return _carX[i] * (1 - a) + _carX[Math.Min(i + 1, _carX.Length - 1)] * a;
    }

    private static double Ring(double t, double t0) => t < t0 ? 0 : Math.Exp(-(t - t0) * 5.5) * Math.Sin((t - t0) * 2 * Math.PI * 2.3);

    private static (double bodyY, double bodyRot, double frontJolt, double rearJolt) Suspension(double t)
    {
        double ef = Ring(t, _tBumpFront), er = Ring(t, _tBumpRear);
        double accel = S(19.8, 20.6, t) * (1 - S(21.8, 22.8, t));
        double y = 0.045 * (ef + er) + 0.006 * Math.Sin(t * 9.1) * 0.5;
        double rot = 0.020 * (ef - er) - 0.014 * accel;
        double Jolt(double t0) => t >= t0 && t < t0 + 0.12 ? 0.03 * Math.Sin(Math.PI * (t - t0) / 0.12) : 0;
        return (y, rot, Jolt(_tBumpFront), Jolt(_tBumpRear));
    }

    /// <summary>Farol: pisca duas vezes e acende entre 6.05s e 6.85s (atravessa o corte de 6.5s).</summary>
    public static double Headlight(double t)
    {
        if (t < 6.05) return 0;
        if (t < 6.12) return 0.7;
        if (t < 6.20) return 0.1;
        if (t < 6.27) return 0.85;
        if (t < 6.36) return 0.25;
        return 0.25 + 0.75 * S(6.36, 6.85, t);
    }

    /// <summary>Piscada do farol alto (0..1) no T09.</summary>
    public static double HighBeam(double t) =>
        S(24.45, 24.62, t) * (1 - S(24.80, 24.97, t)) + S(25.10, 25.27, t) * (1 - S(25.45, 25.62, t));

    // ============================== CÂMERA ==============================
    private static Cam3D CameraAt(double t, out TakeSpec take, out RigSpec rig)
    {
        take = _dir.GetTakeAt(t);
        rig = _rigs[take.Id];
        double baseX = rig.RigSpeed is double v
            ? CarX(take.StartSec) + v * (t - take.StartSec)
            : CarX(rig.RefT) + rig.Follow * (CarX(t) - CarX(rig.RefT));
        baseX += rig.OffsetX;
        var anchors = new WorldAnchors(
            FullBody: new V3(baseX, 0.75, 0),
            UpperBody: new V3(baseX, 1.0, 0),
            Eyes: new V3(baseX + 2.2, 0.80, 0),
            Foot: new V3(baseX + WheelBase, WheelR, 0),
            HandObject: new V3(baseX - 2.05, 0.55, 0),
            HeroLow: new V3(baseX + 0.3, 1.0, 0));
        return _dir.EvaluateCamera(t, W, H, anchors, out take, out _);
    }

    // ============================== HOMOGRAFIA DE PLANO ==============================
    /// <summary>Matriz 3x3 (perspectiva) que leva (u, v) do plano O + u·A + v·B direto para pixels da câmera.</summary>
    public static SKMatrix PlaneMatrix(in CamBasis b, V3 o, V3 a, V3 bb)
    {
        V3 d = o - b.Eye;
        double f = b.Focal;
        double aF = V3.Dot(a, b.Fwd), bF = V3.Dot(bb, b.Fwd), dF = V3.Dot(d, b.Fwd);
        double aR = V3.Dot(a, b.Right), bR = V3.Dot(bb, b.Right), dR = V3.Dot(d, b.Right);
        double aU = V3.Dot(a, b.Up), bU = V3.Dot(bb, b.Up), dU = V3.Dot(d, b.Up);
        return new SKMatrix(
            (float)(f * aR + b.Cx * aF), (float)(f * bR + b.Cx * bF), (float)(f * dR + b.Cx * dF),
            (float)(-f * aU + b.Cy * aF), (float)(-f * bU + b.Cy * bF), (float)(-f * dU + b.Cy * dF),
            (float)aF, (float)bF, (float)dF);
    }

    private static double Depth(in CamBasis b, V3 p) => V3.Dot(p - b.Eye, b.Fwd);

    /// <summary>Retângulo (u0..u1, v0..v1) do plano está todo à frente da câmera e cruza a tela?</summary>
    public static bool QuadVisible(in CamBasis b, V3 o, V3 a, V3 bb, double u0, double v0, double u1, double v1, int w, int h)
    {
        Span<float> xs = stackalloc float[4];
        Span<float> ys = stackalloc float[4];
        int k = 0;
        foreach (var (u, v) in new[] { (u0, v0), (u1, v0), (u1, v1), (u0, v1) })
        {
            V3 p = o + a * u + bb * v;
            if (Depth(b, p) < 0.8) return false;
            b.Project(p, out xs[k], out ys[k], out _);
            k++;
        }
        float minX = Math.Min(Math.Min(xs[0], xs[1]), Math.Min(xs[2], xs[3])), maxX = Math.Max(Math.Max(xs[0], xs[1]), Math.Max(xs[2], xs[3]));
        float minY = Math.Min(Math.Min(ys[0], ys[1]), Math.Min(ys[2], ys[3])), maxY = Math.Max(Math.Max(ys[0], ys[1]), Math.Max(ys[2], ys[3]));
        return maxX > -60 && minX < w + 60 && maxY > -60 && minY < h + 60;
    }

    private static readonly V3 AxX = new(1, 0, 0), AxY = new(0, 1, 0), AxZ = new(0, 0, 1);

    // ============================== MUNDO (estático, montado 1x) ==============================
    private static void BuildWorld()
    {
        // ---- Fundo quase parado: skyline distante em névoa lilás ----
        var farBody = Fill("#7a5c91");
        farBody.Shader = SKShader.CreateLinearGradient(new SKPoint(0, -10), new SKPoint(0, 110),
            new[] { SKColor.Parse("#a8708a"), SKColor.Parse("#7f5f93"), SKColor.Parse("#6a5288") }, new[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp);
        _far = new PlaneLayer { O = new V3(0, 0, ZFar), A = AxX, B = AxY, ChunkWidth = 150, PaintOrder = new[] { farBody } };
        var rng = new Random(11);
        for (double x = -700; x < 1300; x += 150) _far.Add(0, x, -70, x + 150, 6).AddRect(new SKRect((float)x, -70, (float)x + 151, 6));
        for (double x = -700; x < 1300;)
        {
            double w = 14 + rng.NextDouble() * 46, h = 22 + Math.Pow(rng.NextDouble(), 1.3) * 95;
            var p = _far.Add(0, x, 0, x + w, h);
            p.AddRect(new SKRect((float)x, 0, (float)(x + w), (float)h));
            if (rng.NextDouble() < 0.3) p.AddRect(new SKRect((float)(x + w * 0.4), (float)h, (float)(x + w * 0.6), (float)(h + 14)));
            x += w + rng.NextDouble() * 9 - 3;
        }

        // ---- Meio (lento): prédios escuros com janelas acesas ----
        var midBody = Fill("#2a1e33");
        midBody.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 48),
            new[] { SKColor.Parse("#1a1322"), SKColor.Parse("#33253f"), SKColor.Parse("#45304e") }, new[] { 0f, 0.6f, 1f }, SKShaderTileMode.Clamp);
        var win1 = Fill("#ffd27a", 215); var win2 = Fill("#ffb25e", 190); var win3 = Fill("#fff0c2", 150);
        var rimMid = Fill("#ff9d6e", 120);
        _mid = new PlaneLayer { O = new V3(0, 0, ZMid), A = AxX, B = AxY, ChunkWidth = 40, PaintOrder = new[] { midBody, rimMid, win1, win2, win3 } };
        rng = new Random(23);
        for (double x = -200; x < 700;)
        {
            double w = 7 + rng.NextDouble() * 15;
            double h = 9 + Math.Pow(rng.NextDouble(), 1.4) * 26 + (rng.NextDouble() < 0.14 ? 14 : 0);
            _mid.Add(0, x, 0, x + w, h + 6).AddRect(new SKRect((float)x, 0, (float)(x + w), (float)h));
            double top = h;
            if (rng.NextDouble() < 0.35)
            {
                _mid.Add(0, x, 0, x + w, h + 3).AddRect(new SKRect((float)(x + w * 0.2), (float)h, (float)(x + w * 0.8), (float)(h + 2.6)));
                top = h + 2.6;
            }
            if (rng.NextDouble() < 0.28)
                _mid.Add(0, x, 0, x + w, h + 6).AddRect(new SKRect((float)(x + w * 0.5 - 0.09), (float)top, (float)(x + w * 0.5 + 0.09), (float)(top + 5.5)));
            // filete de luz quente do pôr do sol no topo
            _mid.Add(1, x, 0, x + w, h).AddRect(new SKRect((float)x, (float)(h - 0.25), (float)(x + w), (float)h));
            for (double wy = 2.0; wy < h - 1.8; wy += 2.8)
                for (double wx = x + 1.1; wx < x + w - 1.5; wx += 1.9)
                {
                    double r = rng.NextDouble();
                    if (r > 0.46) continue;
                    int pi = r < 0.26 ? 2 : r < 0.38 ? 3 : 4;
                    _mid.Add(pi, x, 0, x + w, h).AddRect(new SKRect((float)wx, (float)wy, (float)(wx + 0.9), (float)(wy + 1.35)));
                }
            x += w + 0.6 + rng.NextDouble() * 3.4;
        }

        // ---- Frente (rápida): arbustos e árvores ----
        var trunk = Fill("#1a1418");
        var bushBody = Fill("#132619");
        var bushHi = Fill("#24422a");
        var bushRim = Fill("#6f6a3c", 55);
        _bush = new PlaneLayer { O = new V3(0, 0, ZBush), A = AxX, B = AxY, ChunkWidth = 12, PaintOrder = new[] { trunk, bushBody, bushHi, bushRim } };
        rng = new Random(37);
        for (double x = -100; x < 620; x += 12) _bush.Add(1, x, 0, x + 12, 0.9).AddRect(new SKRect((float)x, 0, (float)x + 12.05f, 0.9f));
        for (double x = -100; x < 620;)
        {
            double r = 0.55 + rng.NextDouble() * 1.05;
            double cy = 0.45 + r * 0.55;
            _bush.Add(1, x - r, 0, x + r, cy + r).AddCircle((float)x, (float)cy, (float)r);
            _bush.Add(2, x - r, 0, x + r, cy + r).AddCircle((float)(x - r * 0.18), (float)(cy + r * 0.22), (float)(r * 0.62));
            _bush.Add(3, x - r, 0, x + r, cy + r).AddCircle((float)(x - r * 0.45), (float)(cy + r * 0.6), (float)(r * 0.12));
            x += 0.7 + rng.NextDouble() * 0.9;
        }
        for (double x = -90; x < 620;)
        {
            _bush.Add(0, x - 0.2, 0, x + 0.2, 3.2).AddRect(new SKRect((float)(x - 0.16), 0, (float)(x + 0.16), 3.2f));
            foreach (var (dx, dy, rr) in new[] { (0.0, 4.1, 1.7), (-1.1, 3.4, 1.25), (1.2, 3.5, 1.35), (0.2, 5.0, 1.1) })
            {
                _bush.Add(1, x + dx - rr, 0, x + dx + rr, dy + rr).AddCircle((float)(x + dx), (float)dy, (float)rr);
                _bush.Add(2, x + dx - rr, 0, x + dx + rr, dy + rr).AddCircle((float)(x + dx - rr * 0.2), (float)(dy + rr * 0.2), (float)(rr * 0.6));
            }
            _bush.Add(3, x - 1, 0, x + 1, 6).AddCircle((float)(x - 0.6), (float)5.7, 0.18f);
            x += 9 + rng.NextDouble() * 13;
        }

        // ---- Guarda-corpo (frente rápida, atrás da pista) ----
        var post = Fill("#2a2330");
        var rail = Fill("#4b3e4e");
        var railHi = Fill("#e0a283", 170);
        _rail = new PlaneLayer { O = new V3(0, 0, ZRail), A = AxX, B = AxY, ChunkWidth = 24, PaintOrder = new[] { post, rail, railHi } };
        for (double x = -100; x < 620; x += 24)
        {
            _rail.Add(1, x, 0, x + 24, 0.82).AddRect(new SKRect((float)x, 0.50f, (float)x + 24.02f, 0.60f));
            _rail.Add(1, x, 0, x + 24, 0.82).AddRect(new SKRect((float)x, 0.68f, (float)x + 24.02f, 0.80f));
            _rail.Add(2, x, 0, x + 24, 0.82).AddRect(new SKRect((float)x, 0.785f, (float)x + 24.02f, 0.81f));
            for (double px = x; px < x + 24; px += 2.4)
                _rail.Add(0, x, 0, x + 24, 0.86).AddRect(new SKRect((float)(px - 0.06), 0, (float)(px + 0.06), 0.86f));
        }

        // ---- Primeiro plano (o mais rápido): capim e postes de luz ----
        var grass = Fill("#0d1510");
        _fgGrass = new PlaneLayer { O = new V3(0, 0, ZFgGrass), A = AxX, B = AxY, ChunkWidth = 6, PaintOrder = new[] { grass } };
        rng = new Random(53);
        for (double x = -60; x < 560;)
        {
            double hgt = 0.18 + rng.NextDouble() * 0.42;
            double lean = (rng.NextDouble() - 0.5) * 0.12;
            var p = _fgGrass.Add(0, x, 0, x + 0.2, hgt);
            p.MoveTo((float)x, 0); p.LineTo((float)(x + 0.07 + lean), (float)hgt); p.LineTo((float)(x + 0.15), 0); p.Close();
            x += 0.05 + rng.NextDouble() * 0.16;
        }
        var pole = Fill("#16121a");
        var lampHead = Fill("#ffe2a8");
        _fgLamp = new PlaneLayer { O = new V3(0, 0, ZFgLamp), A = AxX, B = AxY, ChunkWidth = 10, PaintOrder = new[] { pole, lampHead } };
        for (double x = 18; x < 560; x += 41)
        {
            _fgLamp.Add(0, x - 0.1, 0, x + 1.4, 6.6).AddRect(new SKRect((float)(x - 0.08), 0, (float)(x + 0.08), 6.5f));
            _fgLamp.Add(0, x - 0.1, 0, x + 1.4, 6.6).AddRect(new SKRect((float)x, 6.35f, (float)(x + 1.3), 6.48f));
            _fgLamp.Add(0, x - 0.1, 0, x + 1.4, 6.6).AddRoundRect(new SKRect((float)(x + 0.95), 6.18f, (float)(x + 1.45), 6.42f), 0.08f, 0.08f);
            _fgLamp.Add(1, x - 0.1, 0, x + 1.4, 6.6).AddRect(new SKRect((float)(x + 1.0), 6.16f, (float)(x + 1.4), 6.22f));
            _lampHeads.Add(new V3(x + 1.2, 6.15, ZFgLamp));
        }

        // ---- Marcas da pista (plano do chão: u = x, v = z) ----
        var line = Fill("#d9d0cc", 225);
        var joint = Fill("#3a303d");
        var curb = Fill("#9a7f88");
        var seam = Fill("#121016");
        var seamHi = Fill("#b39a9a", 200);
        // Longe (atrás do carro, z <= 0.9) e perto (z > 0.9) em camadas separadas: nos closes a câmera fica em z ~1.3-2.6
        // e só a parte de perto sai de quadro; a faixa tracejada e a junta continuam visíveis.
        _roadMarks = new PlaneLayer { O = V3.Zero, A = AxX, B = AxZ, ChunkWidth = 15, PaintOrder = new[] { line, joint, curb, seam, seamHi } };
        _roadMarksNear = new PlaneLayer { O = V3.Zero, A = AxX, B = AxZ, ChunkWidth = 15, PaintOrder = new[] { line, joint, curb, seam, seamHi } };
        for (double x = -100; x < 620; x += 15)
        {
            for (double dx = 0; dx < 15; dx += 6)
                _roadMarks.Add(0, x, -3.3, x + 15, -1.6).AddRect(new SKRect((float)(x + dx), -1.76f, (float)(x + dx + 3), -1.62f));
            _roadMarks.Add(0, x, -3.3, x + 15, -1.6).AddRect(new SKRect((float)x, -3.24f, (float)x + 15.02f, -3.12f));
            _roadMarksNear.Add(0, x, 2.0, x + 15, 3.3).AddRect(new SKRect((float)x, 2.02f, (float)x + 15.02f, 2.15f));
            _roadMarksNear.Add(2, x, 2.0, x + 15, 3.3).AddRect(new SKRect((float)x, 2.38f, (float)x + 15.02f, 2.46f));
            for (double dx = 0; dx < 15; dx += 1.6)
                _roadMarksNear.Add(1, x, 2.0, x + 15, 3.3).AddRect(new SKRect((float)(x + dx), 2.46f, (float)(x + dx + 0.04), 3.3f));
        }
        foreach (var (layer, z0, z1) in new[] { (_roadMarks, -3.4f, 0.9f), (_roadMarksNear, 0.9f, 2.4f) })
        {
            layer.Add(3, _seamX - 0.1, z0, _seamX + 0.1, z1).AddRect(new SKRect((float)(_seamX - 0.07), z0, (float)(_seamX + 0.07), z1));
            layer.Add(4, _seamX - 0.1, z0, _seamX + 0.1, z1).AddRect(new SKRect((float)(_seamX - 0.075), z0, (float)(_seamX - 0.055), z1));
        }
    }

    // ============================== CARRO (perfil vetorial) ==============================
    private static SKPath Poly(params (double x, double y)[] pts)
    {
        var p = new SKPath();
        p.MoveTo((float)pts[0].x, (float)pts[0].y);
        for (int i = 1; i < pts.Length; i++) p.LineTo((float)pts[i].x, (float)pts[i].y);
        p.Close();
        return p;
    }

    private static SKPath Rounded(SKPath p, float r)
    {
        using var fx = SKPathEffect.CreateCorner(r);
        using var paint = new SKPaint { PathEffect = fx, Style = SKPaintStyle.Fill };
        var outp = new SKPath();
        paint.GetFillPath(p, outp);
        return outp;
    }

    private static void BuildCar()
    {
        var body = Rounded(Poly(
            (-2.30, 0.40), (-2.37, 0.56), (-2.37, 0.84), (-2.27, 0.98), (-1.48, 1.04), (-1.02, 1.37), (-0.66, 1.48),
            (0.22, 1.49), (0.52, 1.43), (1.06, 1.08), (1.96, 0.99), (2.30, 0.89), (2.40, 0.71), (2.38, 0.50), (2.28, 0.40)), 0.11f);
        using (var arches = new SKPath())
        {
            arches.AddCircle((float)WheelBase, (float)WheelR, 0.43f);
            arches.AddCircle((float)-WheelBase, (float)WheelR, 0.43f);
            _body = body.Op(arches, SKPathOp.Difference)!;
            using var bodyBand = new SKPath();
            bodyBand.AddRect(new SKRect(-2.5f, 0.40f, 2.5f, 0.9f));
            _archInner = arches.Op(bodyBand, SKPathOp.Intersect)!;
        }
        _glass = Rounded(Poly((-1.36, 1.06), (-0.97, 1.35), (-0.66, 1.43), (0.20, 1.44), (0.47, 1.38), (0.95, 1.08)), 0.05f);
        _glassStreak = Poly((-0.55, 1.07), (-0.25, 1.43), (-0.05, 1.43), (-0.35, 1.07));
        _glassStreak.AddPoly(new[] { new SKPoint(0.10f, 1.07f), new SKPoint(0.35f, 1.40f), new SKPoint(0.42f, 1.38f), new SKPoint(0.18f, 1.07f) });
        using (var rockerRect = new SKPath())
        {
            rockerRect.AddRect(new SKRect(-2.5f, 0.38f, 2.5f, 0.53f));
            _rocker = _body.Op(rockerRect, SKPathOp.Intersect)!;
        }
        _doorLines = new SKPath();
        _doorLines.AddRect(new SKRect(-0.29f, 0.50f, -0.27f, 1.07f));
        _doorLines.AddRect(new SKRect(0.93f, 0.55f, 0.95f, 1.08f));
        _doorLines.AddRect(new SKRect(-1.32f, 0.62f, -1.30f, 1.06f));
        _doorLines.AddRect(new SKRect(-2.30f, 0.66f, 2.36f, 0.675f));
        _handles = new SKPath();
        _handles.AddRoundRect(new SKRect(0.50f, 0.90f, 0.70f, 0.94f), 0.02f, 0.02f);
        _handles.AddRoundRect(new SKRect(-0.85f, 0.90f, -0.65f, 0.94f), 0.02f, 0.02f);
        _mirror = Rounded(Poly((0.90, 1.07), (1.10, 1.08), (1.14, 1.17), (0.98, 1.19)), 0.03f);
        _headHousing = Rounded(Poly((2.00, 0.885), (2.27, 0.865), (2.37, 0.76), (2.35, 0.725), (2.05, 0.765)), 0.025f);
        _drl = new SKPath();
        _drl.MoveTo(2.06f, 0.855f); _drl.LineTo(2.25f, 0.842f); _drl.LineTo(2.32f, 0.77f);
        _tailLamp = Rounded(Poly((-2.37, 0.95), (-2.20, 0.975), (-2.18, 0.83), (-2.37, 0.81)), 0.02f);
        _bumperLine = new SKPath();
        _bumperLine.AddRect(new SKRect(1.92f, 0.56f, 2.39f, 0.575f));
        _bumperLine.AddRect(new SKRect(-2.37f, 0.58f, -1.90f, 0.595f));
        _roofRim = new SKPath();
        _roofRim.MoveTo(-1.48f, 1.04f); _roofRim.LineTo(-1.02f, 1.37f); _roofRim.LineTo(-0.66f, 1.48f);
        _roofRim.LineTo(0.22f, 1.49f); _roofRim.LineTo(0.52f, 1.43f);
        _roofRim.MoveTo(1.06f, 1.08f); _roofRim.LineTo(1.96f, 0.99f); _roofRim.LineTo(2.30f, 0.89f);
        _roofRim.MoveTo(-2.27f, 0.98f); _roofRim.LineTo(-1.48f, 1.04f);
        _beam = Poly((2.30, 0.84), (11.5, 1.75), (11.5, -0.05), (2.30, 0.76));
    }

    // Tintas do carro (estáticas)
    private static readonly SKPaint PBody = MakeBodyPaint();
    private static SKPaint MakeBodyPaint()
    {
        var p = Fill("#5f97cf");
        p.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0.40f), new SKPoint(0, 1.49f),
            new[] { SKColor.Parse("#2c5a88"), SKColor.Parse("#5d95cd"), SKColor.Parse("#8cbde9"), SKColor.Parse("#a9cdee") },
            new[] { 0f, 0.42f, 0.62f, 1f }, SKShaderTileMode.Clamp);
        return p;
    }
    private static readonly SKPaint PArch = Fill("#0c0a0f");
    private static readonly SKPaint PRocker = Fill("#1f4166", 235);
    private static readonly SKPaint PDoor = Fill("#2a5279", 200);
    private static readonly SKPaint PHandle = Fill("#c9dff2");
    private static readonly SKPaint PGlass = MakeGlassPaint();
    private static SKPaint MakeGlassPaint()
    {
        var p = Fill("#1c2638");
        p.Shader = SKShader.CreateLinearGradient(new SKPoint(-1.3f, 1.06f), new SKPoint(0.9f, 1.44f),
            new[] { SKColor.Parse("#141b2b"), SKColor.Parse("#2b3150"), SKColor.Parse("#5a3f5d") }, null, SKShaderTileMode.Clamp);
        return p;
    }
    private static readonly SKPaint PStreak = Fill("#ffb59a", 60);
    private static readonly SKPaint PRim = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.014f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = new SKColor(255, 196, 150, 190) };
    private static readonly SKPaint PBumper = Fill("#244a72", 220);
    private static readonly SKPaint PTire = Fill("#15131a");
    private static readonly SKPaint PSidewall = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.02f, Color = SKColor.Parse("#2e2a35") };
    private static readonly SKPaint PDisc = Fill("#5e626c");
    private static readonly SKPaint PHub = Fill("#e6ebf1");
    private static readonly SKPaint PRimFill = MakeRimPaint();
    private static SKPaint MakeRimPaint()
    {
        var p = Fill("#b9c2cc");
        p.Shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 0.215f,
            new[] { SKColor.Parse("#e6ebf0"), SKColor.Parse("#a5afbb"), SKColor.Parse("#727c88") }, new[] { 0f, 0.75f, 1f }, SKShaderTileMode.Clamp);
        return p;
    }

    // ============================== FRAME ==============================
    private static readonly SKPaint PFarGround = Fill("#231a26");
    private static readonly SKPaint PVerge = Fill("#1a271e");
    private static readonly SKPaint PRoad = Fill("#2e2a35");
    private static readonly SKPaint PSidewalk = Fill("#4a3f4c");
    private static readonly SKPaint PNearGrass = Fill("#151f18");

    public static void DrawFrame(SKCanvas c, int frameIdx, double t)
    {
        var cam = CameraAt(t, out var take, out var rig);
        var b = Camera3D.Prepare(cam);
        c.ResetMatrix();
        c.Clear(SKColors.Black);

        double focus = Depth(b, new V3(cam.At.X, cam.At.Y, 0));
        // Câmera um frame à frente (ou atrás, se o próximo frame já for outro take) para medir a velocidade de cada camada na tela
        double tn = _dir.GetTakeAt(t + 1.0 / FPS).Id == take.Id ? t + 1.0 / FPS : t - 1.0 / FPS;
        var b2 = Camera3D.Prepare(CameraAt(tn, out _, out _));
        double Dof(double z) => Math.Min(14, rig.Aperture * b.Focal * Math.Abs(1.0 / Math.Max(0.3, Depth(b, new V3(cam.At.X, cam.At.Y, z))) - 1.0 / focus));
        // Obturador de 180°: o borrão acompanha o deslocamento da camada em meio frame
        (double, double) Blur(double z)
        {
            var p = new V3(cam.At.X, cam.At.Y, z);
            double mv = 0;
            if (Depth(b, p) > 0.5 && Depth(b2, p) > 0.5 && b.Project(p, out float x1, out _, out _) && b2.Project(p, out float x2, out _, out _))
                mv = Math.Min(60, Math.Abs(x2 - x1)) * 0.5 * 0.45;
            double d = Dof(z);
            return (Math.Sqrt(d * d + mv * mv), d);
        }

        DrawSky(c, b);
        DrawSun(c, b);
        WithBlur(c, Blur(ZFar), () => _far.Draw(c, b, W, H));
        DrawHaze(c, b);

        // Chão (de trás para frente); objetos verticais em pé sobre ele vêm depois
        WithBlur(c, Blur(-30), () => GroundRect(c, b, -80, ZBush + 0.05, PFarGround));
        WithBlur(c, Blur(-6), () => GroundRect(c, b, ZBush, -3.4, PVerge));
        WithBlur(c, Blur(-0.5), () =>
        {
            GroundRect(c, b, -3.4, 2.4, PRoad);
            _roadMarks.Draw(c, b, W, H);
            _roadMarksNear.Draw(c, b, W, H);
            DrawGroundFx(c, b, t);
        });
        WithBlur(c, Blur(3.5), () =>
        {
            GroundRect(c, b, 2.4, 3.3, PSidewalk);
            GroundRect(c, b, 3.3, 80, PNearGrass);
        });

        WithBlur(c, Blur(ZMid), () => _mid.Draw(c, b, W, H));
        WithBlur(c, Blur(ZBush), () => _bush.Draw(c, b, W, H));
        WithBlur(c, Blur(ZRail), () => _rail.Draw(c, b, W, H));

        DrawCar(c, b, t);

        if (Depth(b, new V3(cam.At.X, 0, ZFgGrass)) > 0.6)
            WithBlur(c, Blur(ZFgGrass), () => { _fgGrass.Draw(c, b, W, H); _fgLamp.Draw(c, b, W, H); });

        DrawGlows(c, b, t);
        DrawVignette(c);
    }

    private static void WithBlur(SKCanvas c, (double X, double Y) sigma, Action draw)
    {
        if (sigma.X < 0.6 && sigma.Y < 0.6) { draw(); return; }
        using var filter = SKImageFilter.CreateBlur((float)Math.Max(0.01, sigma.X), (float)Math.Max(0.01, sigma.Y));
        using var p = new SKPaint { ImageFilter = filter };
        c.SaveLayer(p);
        draw();
        c.Restore();
    }

    /// <summary>Faixa do chão z0..z1 limitada à parte que fica à frente da câmera (a profundidade é linear em x e z).</summary>
    private static void GroundRect(SKCanvas c, in CamBasis b, double z0, double z1, SKPaint paint)
    {
        // Largura só do que a lente enxerga na borda mais distante da faixa: um quad muito largo põe um canto
        // quase no plano da câmera, e a GPU desenha esse quad degenerado por cima do céu.
        double far = Math.Max(1.0, b.Eye.Z - z0);
        double cxShift = b.Fwd.Z < -1e-6 ? b.Fwd.X / -b.Fwd.Z * far : 0;
        double halfW = far * (b.Cx / b.Focal) * 1.35 + 4.0;
        double x0 = b.Eye.X + cxShift - halfW, x1 = b.Eye.X + cxShift + halfW;
        const double eps = 0.8;
        if (b.Fwd.Z < -1e-6)
        {
            foreach (double x in new[] { x0, x1 })
            {
                double a = (x - b.Eye.X) * b.Fwd.X - b.Eye.Y * b.Fwd.Y;
                z1 = Math.Min(z1, b.Eye.Z + (eps - a) / b.Fwd.Z);
            }
        }
        if (z1 <= z0) return;
        c.SetMatrix(PlaneMatrix(b, V3.Zero, AxX, AxZ));
        c.DrawRect(new SKRect((float)x0, (float)z0, (float)x1, (float)z1), paint);
        c.ResetMatrix();
    }

    private static double ElevRow(in CamBasis b, double elevDeg)
    {
        V3 p = b.Eye + new V3(0, Math.Tan(elevDeg * Math.PI / 180) * 1e5, -1e5);
        b.Project(p, out _, out float sy, out _);
        return sy;
    }

    private static void DrawSky(SKCanvas c, in CamBasis b)
    {
        (double e, string col)[] stops =
        {
            (48, "#1f2149"), (26, "#4c4282"), (15, "#93709f"), (8.5, "#d9918c"), (4.5, "#f3a46f"), (1.5, "#f6833f"), (-1.5, "#de5a2e"), (-14, "#7d3431"),
        };
        float y0 = (float)ElevRow(b, stops[0].e), y1 = (float)ElevRow(b, stops[^1].e);
        var cols = stops.Select(s => SKColor.Parse(s.col)).ToArray();
        var pos = new float[stops.Length];
        for (int i = 0; i < stops.Length; i++) pos[i] = (float)Math.Clamp((ElevRow(b, stops[i].e) - y0) / (y1 - y0), 0, 1);
        using var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, y0), new SKPoint(0, y1), cols, pos, SKShaderTileMode.Clamp) };
        c.DrawRect(0, 0, W, H, p);
    }

    private static void DrawSun(SKCanvas c, in CamBasis b)
    {
        var center = new V3(250, 520, ZSun);
        if (Depth(b, center) < 1) return;
        c.SetMatrix(PlaneMatrix(b, new V3(0, 0, ZSun), AxX, AxY));
        using (var glow = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus })
        {
            glow.Shader = SKShader.CreateRadialGradient(new SKPoint(250, 520), 1300,
                new[] { new SKColor(255, 190, 120, 120), new SKColor(255, 140, 90, 40), new SKColor(255, 120, 80, 0) }, new[] { 0f, 0.35f, 1f }, SKShaderTileMode.Clamp);
            c.DrawCircle(250, 520, 1300, glow);
        }
        using (var disc = new SKPaint { IsAntialias = true })
        {
            disc.Shader = SKShader.CreateRadialGradient(new SKPoint(250, 520), 125,
                new[] { SKColor.Parse("#fff6dc"), SKColor.Parse("#ffe2a6"), new SKColor(255, 196, 120, 0) }, new[] { 0f, 0.82f, 1f }, SKShaderTileMode.Clamp);
            c.DrawCircle(250, 520, 125, disc);
        }
        c.ResetMatrix();
    }

    private static void DrawHaze(SKCanvas c, in CamBasis b)
    {
        float yTop = (float)ElevRow(b, 10), yH = (float)ElevRow(b, 0.3), yLow = (float)ElevRow(b, -4);
        if (yLow <= yTop) return;
        using var p = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, yTop), new SKPoint(0, yLow),
                new[] { new SKColor(255, 170, 130, 0), new SKColor(255, 165, 120, 70), new SKColor(240, 120, 90, 40) },
                new[] { 0f, Math.Clamp((yH - yTop) / (yLow - yTop), 0.05f, 0.95f), 1f }, SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, W, H, p);
    }

    /// <summary>Sombra do carro e mancha do farol na pista.</summary>
    private static void DrawGroundFx(SKCanvas c, in CamBasis b, double t)
    {
        double cx = CarX(t);
        if (Depth(b, new V3(cx, 0, 1.2)) < 0.4) return;
        c.SetMatrix(PlaneMatrix(b, V3.Zero, AxX, AxZ));
        c.Save();
        c.Translate((float)cx, 0); c.Scale(2.7f, 1.05f);
        using (var sh = new SKPaint { IsAntialias = true })
        {
            sh.Shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1,
                new[] { new SKColor(8, 4, 12, 190), new SKColor(8, 4, 12, 120), new SKColor(8, 4, 12, 0) }, new[] { 0f, 0.6f, 1f }, SKShaderTileMode.Clamp);
            c.DrawCircle(0, 0, 1, sh);
        }
        c.Restore();
        double hl = Headlight(t) * (1 + 0.8 * HighBeam(t));
        if (hl > 0.01)
        {
            c.Save();
            c.Translate((float)(cx + 6.5), 0.1f); c.Scale(4.8f, 1.5f);
            using var pool = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
            pool.Shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1,
                new[] { new SKColor(255, 236, 190, (byte)Math.Min(255, 110 * hl)), new SKColor(255, 210, 150, 0) }, null, SKShaderTileMode.Clamp);
            c.DrawCircle(0, 0, 1, pool);
            c.Restore();
        }
        c.ResetMatrix();
    }

    private static void DrawCar(SKCanvas c, in CamBasis b, double t)
    {
        double cx = CarX(t);
        var (by, brot, jf, jr) = Suspension(t);
        double hl = Headlight(t);
        double hb = HighBeam(t);
        var m = PlaneMatrix(b, V3.Zero, AxX, AxY);

        // Fumaça do escapamento (fica no ar, atrás do carro)
        c.SetMatrix(m);
        using (var puff = new SKPaint { IsAntialias = true })
        {
            for (double te = 19.6; te < 23.6; te += 0.055)
            {
                double age = t - te;
                if (age < 0 || age > 1.1) continue;
                double v0 = Speed(te) - 2.5, tau = 0.35;
                double px = CarX(te) - 2.48 + v0 * tau * (1 - Math.Exp(-age / tau));
                double py = 0.40 + 0.55 * age + 0.04 * Math.Sin(te * 37);
                double r = 0.06 + 0.38 * age;
                byte a = (byte)(170 * Math.Pow(1 - age / 1.1, 1.4));
                puff.Shader = SKShader.CreateRadialGradient(new SKPoint((float)px, (float)py), (float)r,
                    new[] { new SKColor(196, 180, 192, a), new SKColor(196, 180, 192, 0) }, null, SKShaderTileMode.Clamp);
                c.DrawCircle((float)px, (float)py, (float)r, puff);
                puff.Shader?.Dispose();
            }
        }

        // Carroceria (balança na suspensão; rodas ficam no chão)
        c.Save();
        c.Translate((float)cx, (float)by);
        c.RotateRadians((float)brot, 0, 0.7f);
        using (var exhaust = Fill("#26222c")) c.DrawRoundRect(new SKRect(-2.50f, 0.36f, -2.10f, 0.43f), 0.03f, 0.03f, exhaust);
        using (var tip = Fill("#0b090e")) c.DrawOval(-2.495f, 0.395f, 0.012f, 0.03f, tip);
        c.DrawPath(_archInner, PArch);
        c.DrawPath(_body, PBody);
        c.DrawPath(_rocker, PRocker);
        c.DrawPath(_doorLines, PDoor);
        c.DrawPath(_bumperLine, PBumper);
        c.DrawPath(_glass, PGlass);
        c.Save(); c.ClipPath(_glass, SKClipOperation.Intersect, true); c.DrawPath(_glassStreak, PStreak); c.Restore();
        using (var pillar = Fill("#3f74a6")) c.DrawRect(new SKRect(-0.31f, 1.06f, -0.23f, 1.45f), pillar);
        c.DrawPath(_handles, PHandle);
        using (var mir = Fill("#4a82b9")) c.DrawPath(_mirror, mir);
        c.DrawPath(_roofRim, PRim);

        // Farol: o "olhar" do carro
        using (var housing = new SKPaint { IsAntialias = true })
        {
            var off0 = SKColor.Parse("#d3dae2"); var off1 = SKColor.Parse("#7d8794");
            var on0 = SKColor.Parse("#fff1d2"); var on1 = SKColor.Parse("#f2c983");
            housing.Shader = SKShader.CreateLinearGradient(new SKPoint(2.0f, 0.88f), new SKPoint(2.36f, 0.73f),
                new[] { Lerp(off0, on0, hl), Lerp(off1, on1, hl) }, null, SKShaderTileMode.Clamp);
            c.DrawPath(_headHousing, housing);
        }
        using (var lens = Fill("#2b3442")) c.DrawCircle(2.20f, 0.808f, 0.034f, lens);
        using (var lensHot = Fill("#ffffff", (byte)(255 * Math.Min(1, hl * 1.1)))) c.DrawCircle(2.20f, 0.808f, 0.018f, lensHot);
        using (var glint = Fill("#ffffff", 220)) c.DrawCircle(2.19f, 0.818f, 0.008f, glint);
        using (var drl = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.011f, StrokeCap = SKStrokeCap.Round, Color = Lerp(SKColor.Parse("#8f9aa6"), SKColor.Parse("#f2fbff"), hl) })
            c.DrawPath(_drl, drl);
        using (var tail = Fill("#8f1f28")) { tail.Color = Lerp(SKColor.Parse("#7d1a23"), SKColor.Parse("#ff3b45"), hl); c.DrawPath(_tailLamp, tail); }
        c.Restore();

        // Rodas com borrão de movimento (obturador de 180°: 5 amostras dentro de meio frame)
        double dtShutter = 0.5 / FPS;
        foreach (var (wx, jolt) in new[] { (WheelBase, jf), (-WheelBase, jr) })
        {
            c.Save();
            c.Translate((float)(cx + wx), (float)(WheelR + jolt));
            c.DrawCircle(0, 0, (float)WheelR, PTire);
            c.DrawCircle(0, 0, 0.30f, PSidewall);
            c.DrawCircle(0, 0, 0.215f, PRimFill);
            c.DrawCircle(0, 0, 0.165f, PDisc);
            const int K = 5;
            using var spoke = new SKPaint { IsAntialias = true, Color = new SKColor(200, 208, 218, 95) };
            for (int k = 0; k < K; k++)
            {
                double ang = -CarX(t + k * dtShutter / K) / WheelR;
                for (int s = 0; s < 5; s++)
                {
                    double a = ang + s * Math.PI * 2 / 5;
                    float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                    using var sp = new SKPath();
                    sp.MoveTo(ca * 0.05f - sa * 0.022f, sa * 0.05f + ca * 0.022f);
                    sp.LineTo(ca * 0.205f - sa * 0.04f, sa * 0.205f + ca * 0.04f);
                    sp.LineTo(ca * 0.205f + sa * 0.04f, sa * 0.205f - ca * 0.04f);
                    sp.LineTo(ca * 0.05f + sa * 0.022f, sa * 0.05f - ca * 0.022f);
                    sp.Close();
                    c.DrawPath(sp, spoke);
                }
            }
            c.DrawCircle(0, 0, 0.055f, PHub);
            c.Restore();
        }

        // Facho do farol no ar da tarde
        double beam = hl * (1 + 1.3 * hb);
        if (beam > 0.01)
        {
            c.Save();
            c.Translate((float)cx, (float)by);
            using var bp = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
            bp.Shader = SKShader.CreateLinearGradient(new SKPoint(2.3f, 0), new SKPoint(11.5f, 0),
                new[] { new SKColor(255, 240, 205, (byte)Math.Min(255, 48 * beam)), new SKColor(255, 225, 170, 0) }, null, SKShaderTileMode.Clamp);
            c.DrawPath(_beam, bp);
            c.Restore();
        }
        c.ResetMatrix();
    }

    private static SKColor Lerp(SKColor a, SKColor b, double k)
    {
        k = Math.Clamp(k, 0, 1);
        return new SKColor((byte)(a.Red + (b.Red - a.Red) * k), (byte)(a.Green + (b.Green - a.Green) * k),
            (byte)(a.Blue + (b.Blue - a.Blue) * k), (byte)(a.Alpha + (b.Alpha - a.Alpha) * k));
    }

    private static void ScreenGlow(SKCanvas c, float x, float y, float r, SKColor core, double intensity)
    {
        if (intensity <= 0.01 || r < 1) return;
        using var p = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
        p.Shader = SKShader.CreateRadialGradient(new SKPoint(x, y), r,
            new[] { core.WithAlpha((byte)Math.Min(255, core.Alpha * intensity)), core.WithAlpha((byte)Math.Min(255, core.Alpha * intensity * 0.25)), core.WithAlpha(0) },
            new[] { 0f, 0.3f, 1f }, SKShaderTileMode.Clamp);
        c.DrawCircle(x, y, r, p);
    }

    private static void DrawGlows(SKCanvas c, in CamBasis b, double t)
    {
        double cx = CarX(t);
        var (by, _, _, _) = Suspension(t);
        double hl = Headlight(t);
        double hb = HighBeam(t);
        double I = hl * (1 + 1.4 * hb);

        if (b.Project(new V3(cx + 2.24, 0.81 + by, 0), out float hx, out float hy, out double hz) && I > 0.01)
        {
            float ppm = (float)(b.Focal / hz);
            ScreenGlow(c, hx, hy, Math.Min(0.40f * ppm, 70f), new SKColor(255, 244, 220, 210), I);
            ScreenGlow(c, hx, hy, Math.Min(1.4f * ppm, 330f), new SKColor(255, 214, 160, 70), I);
            // estria anamórfica
            using var st = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Plus };
            float sw = Math.Min(W * 0.55f, 3.0f * ppm), sh = Math.Max(2.5f, Math.Min(0.03f * ppm, 9f));
            st.Shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1,
                new[] { new SKColor(190, 220, 255, (byte)Math.Min(255, 80 * I)), new SKColor(150, 190, 255, 0) }, null, SKShaderTileMode.Clamp);
            c.Save(); c.Translate(hx, hy); c.Scale(sw, sh); c.DrawCircle(0, 0, 1, st); c.Restore();
        }
        if (b.Project(new V3(cx - 2.30, 0.89 + by, 0), out float tx, out float ty, out double tz) && hl > 0.01)
        {
            float ppm = (float)(b.Focal / tz);
            ScreenGlow(c, tx, ty, Math.Min(0.5f * ppm, 160f), new SKColor(255, 50, 60, 150), hl);
        }
        foreach (var lh in _lampHeads)
        {
            if (Depth(b, lh) < 0.6) continue;
            if (!b.Project(lh, out float lx, out float ly, out double lz)) continue;
            if (lx < -300 || lx > W + 300) continue;
            float ppm = (float)(b.Focal / lz);
            ScreenGlow(c, lx, ly, 1.3f * ppm, new SKColor(255, 214, 150, 150), 1);
        }
    }

    private static void DrawVignette(SKCanvas c)
    {
        using var p = new SKPaint();
        p.Shader = SKShader.CreateRadialGradient(new SKPoint(W / 2f, H / 2f), W * 0.75f,
            new[] { new SKColor(0, 0, 0, 0), new SKColor(0, 0, 0, 0), new SKColor(10, 4, 16, 120) }, new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp);
        c.DrawRect(0, 0, W, H, p);
    }

    // ============================== TIMELINE PARA O ÁUDIO ==============================
    private static void ExportTimeline(string path)
    {
        const double hz = 120;
        int n = (int)(Duration * hz);
        var rows = new List<double[]>(n);
        for (int i = 0; i < n; i++)
        {
            double t = i / hz;
            var cam = CameraAt(t, out var take, out _);
            var b = Camera3D.Prepare(cam);
            var car = new V3(CarX(t), 0.75, 0);
            b.Project(car, out float sx, out _, out _);
            double pan = Math.Clamp((sx - W / 2.0) / (W / 2.0), -1.5, 1.5);
            double dist = (car - cam.Eye).Length;
            rows.Add(new[] { Math.Round(t, 4), Math.Round(Speed(t), 3), Math.Round(pan, 3), Math.Round(dist, 3), Math.Round(Headlight(t), 3), Math.Round(HighBeam(t), 3) });
        }
        var payload = new
        {
            hz,
            colunas = new[] { "t", "vel", "pan", "dist", "farol", "alto" },
            linhas = rows,
            cortes = _dir.Takes.Skip(1).Select(tk => tk.StartSec).ToArray(),
            batidas = new[] { _tBumpFront, _tBumpRear },
        };
        File.WriteAllText(path, JsonSerializer.Serialize(payload));
    }
}
