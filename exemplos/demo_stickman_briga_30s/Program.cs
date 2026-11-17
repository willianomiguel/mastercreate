using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MasterCreateGpuHost;
using SkiaSharp;

namespace DemoStickmanBriga;

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double DurationSec = 30.0;

    // Tema Anti-Mesmice: Fim de Tarde Dourado Urbano (contraste alto p/ leitura dos golpes em 360°)
    private static readonly WorldTheme SunsetUrbanTheme = new(
        Id: "entardecer_urbano",
        DisplayName: "Entardecer Dourado Urbano",
        IsDark: false,
        BgTop: SKColor.Parse("#1e295b"),
        BgMid: SKColor.Parse("#d97757"),
        BgBottom: SKColor.Parse("#fde68a"),
        GlowA: new SKColor(251, 146, 60, 95),
        GlowB: new SKColor(244, 63, 94, 42),
        Floor: FloorType.CleanShadowPlane,
        FloorPrimary: SKColor.Parse("#d6ccc2"),
        FloorSecondary: SKColor.Parse("#64748b"),
        ShadowColor: new SKColor(24, 14, 34),
        Style: MeshStyle.LambertClean,
        OutlineColor: SKColor.Parse("#0f172a"),
        LightDir: new V3(-0.55, 0.70, -0.45),
        TextPrimary: SKColor.Parse("#0f172a"),
        TextMuted: SKColor.Parse("#475569"),
        Accent: SKColor.Parse("#f97316"),
        Palette: new[]
        {
            SKColor.Parse("#1e293b"),
            SKColor.Parse("#ef4444"),
            SKColor.Parse("#0f172a"),
            SKColor.Parse("#94a3b8"),
            SKColor.Parse("#fbbf24"),
        });

    private sealed class StickmanRig
    {
        public required RigNode Root { get; init; }
        public required RigNode Pelvis { get; init; }
        public required RigNode Torso { get; init; }
        public required RigNode Head { get; init; }
        public required RigNode ShoulderL { get; init; }
        public required RigNode ElbowL { get; init; }
        public required RigNode ShoulderR { get; init; }
        public required RigNode ElbowR { get; init; }
        public required RigNode HipL { get; init; }
        public required RigNode KneeL { get; init; }
        public required RigNode HipR { get; init; }
        public required RigNode KneeR { get; init; }
    }

    private sealed record BuildingSlot(double OffsetX, int AssetIdx, double ScaleXZ, double ScaleY, double Z, double RotY);
    private sealed record PropSlot(double OffsetX, int Kind, double Z, double RotY, double Scale);
    private sealed record CarState(int AssetIdx, double BaseX, double Speed, double Z, double Scale, double FacingDeg, double WheelRadius);
    private sealed record PedState(StickmanRig Rig, double BaseX, double Speed, double Z, double PhaseOffset, double StrideAmp);

    private sealed record StrikeImpact(
        double Time,
        double HitstopDur,
        double Intensity,
        double DirX,
        double ContactXOffset,
        double ContactY,
        SKColor Color,
        bool IsBlock);

    private static RigNode[] _buildings = Array.Empty<RigNode>();
    private static RigNode[] _cars = Array.Empty<RigNode>();
    private static RigNode _tree = null!;
    private static RigNode _lamp = null!;
    private static RigNode _bench = null!;

    private static StickmanRig _fighterA = null!; // Faixa/luvas laranja
    private static StickmanRig _fighterB = null!; // Faixa/luvas azul-ciano
    private static PedState[] _peds = Array.Empty<PedState>();
    private static CarState[] _carTraffic = Array.Empty<CarState>();
    private static BuildingSlot[] _cityBlock = Array.Empty<BuildingSlot>();
    private static PropSlot[] _cityProps = Array.Empty<PropSlot>();
    private static StrikeImpact[] _impacts = Array.Empty<StrikeImpact>();

    private static readonly Scene3DBatch _batch = new();
    private const double BlockSpan = 48.0;
    private const double ArenaZ = -2.25; // Centro livre do calçadão: câmera orbita raio 4.7..6.0m sem bater em carros (+3.8..+8.2) nem em prédios (-12.8..)!

    private static double _fightCenterX;

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        bool previewOnly = args.Any(a => a == "--preview-only");
        Directory.CreateDirectory(outDir);

        string acervoRoot = Path.Combine(MasterPaths.Acervo, "modelos");
        var sw = Stopwatch.StartNew();

        // 1) Carrega cidade CC0 já existente no acervo (0 downloads)
        _buildings = new[]
        {
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_predio_c.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_predio_d.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_predio_e.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_arranhaceu_d.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_arranhaceu_e.m3d.json")),
        };
        _cars = new[]
        {
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "veiculos", "kenney_sedan_sports.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "veiculos", "kenney_taxi.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "veiculos", "kenney_suv.m3d.json")),
            MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "veiculos", "kenney_van.m3d.json")),
        };
        _tree = MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "natureza", "kenney_arvore_urbana.m3d.json"));
        _lamp = MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "arquitetura", "kenney_poste_curvo.m3d.json"));
        _bench = MeshAssetIO.LoadM3dJson(Path.Combine(acervoRoot, "objetos", "toxsam_banco_parque.m3d.json"));

        // 2) Os 2 lutadores Stickman com faixas e luvas de boxe/luta
        _fighterA = BuildStickmanRig(
            limbColor: SKColor.Parse("#18181b"),
            headColor: SKColor.Parse("#ffffff"),
            accentColor: SKColor.Parse("#f97316"),
            shoeColor: SKColor.Parse("#ea580c"),
            heightScale: 1.02,
            hasBackpack: false,
            hasCap: false,
            hasHeadband: true);

        _fighterB = BuildStickmanRig(
            limbColor: SKColor.Parse("#1e293b"),
            headColor: SKColor.Parse("#f8fafc"),
            accentColor: SKColor.Parse("#06b6d4"),
            shoeColor: SKColor.Parse("#0284c7"),
            heightScale: 1.0,
            hasBackpack: false,
            hasCap: false,
            hasHeadband: true);

        // 3) 6 pedestres nas duas calçadas externas (Z = +9.1..+10.5 e Z = -9.6..-10.6 -> fora da órbita da câmera!)
        _peds = new[]
        {
            new PedState(BuildStickmanRig(SKColor.Parse("#27272a"), SKColor.Parse("#f8fafc"), SKColor.Parse("#eab308"), SKColor.Parse("#ca8a04"), 0.94, true, true, false),
                BaseX: -26.0, Speed: 1.55, Z: 9.25, PhaseOffset: 0.2, StrideAmp: 0.92),
            new PedState(BuildStickmanRig(SKColor.Parse("#334155"), SKColor.Parse("#f1f5f9"), SKColor.Parse("#10b981"), SKColor.Parse("#047857"), 0.96, false, true, false),
                BaseX: 30.0, Speed: -1.45, Z: 9.75, PhaseOffset: 1.4, StrideAmp: 0.90),
            new PedState(BuildStickmanRig(SKColor.Parse("#1f2937"), SKColor.Parse("#fef3c7"), SKColor.Parse("#e11d48"), SKColor.Parse("#9f1239"), 1.00, true, false, false),
                BaseX: -12.0, Speed: 1.85, Z: 10.20, PhaseOffset: 2.3, StrideAmp: 1.0),
            new PedState(BuildStickmanRig(SKColor.Parse("#0f172a"), SKColor.Parse("#f8fafc"), SKColor.Parse("#8b5cf6"), SKColor.Parse("#6d28d9"), 0.92, false, true, false),
                BaseX: 20.0, Speed: -1.35, Z: 10.55, PhaseOffset: 3.7, StrideAmp: 0.88),
            new PedState(BuildStickmanRig(SKColor.Parse("#3f3f46"), SKColor.Parse("#fffbeb"), SKColor.Parse("#3b82f6"), SKColor.Parse("#1d4ed8"), 0.97, true, false, false),
                BaseX: -30.0, Speed: 1.40, Z: -9.85, PhaseOffset: 4.8, StrideAmp: 0.92),
            new PedState(BuildStickmanRig(SKColor.Parse("#18181b"), SKColor.Parse("#f8fafc"), SKColor.Parse("#ec4899"), SKColor.Parse("#be185d"), 0.93, false, false, false),
                BaseX: 12.0, Speed: -1.65, Z: -10.30, PhaseOffset: 0.9, StrideAmp: 0.95),
        };

        // 4) Quarteirão urbano DOS DOIS LADOS da rua (+Z e -Z) para que a câmera 360° sempre veja cidade viva!
        _cityBlock = new[]
        {
            // Lado Norte (+Z = 14.5..24.0, olhando -Z)
            new BuildingSlot(3.0,  0, 4.9, 7.6,  14.8, 180),
            new BuildingSlot(9.2,  3, 5.1, 14.2, 15.2, 180),
            new BuildingSlot(15.4, 1, 4.8, 8.8,  14.8, 180),
            new BuildingSlot(21.6, 4, 5.3, 15.6, 15.3, 180),
            new BuildingSlot(27.8, 2, 4.8, 9.6,  14.8, 180),
            new BuildingSlot(34.0, 0, 5.0, 8.2,  14.9, 180),
            new BuildingSlot(40.2, 3, 5.2, 12.8, 15.1, 180),
            new BuildingSlot(45.8, 1, 4.7, 9.2,  14.8, 180),
            new BuildingSlot(5.5,  4, 6.4, 21.5, 23.2, 180),
            new BuildingSlot(14.5, 3, 6.2, 19.0, 23.8, 180),
            new BuildingSlot(24.5, 4, 6.8, 23.0, 23.5, 180),
            new BuildingSlot(34.5, 3, 6.2, 19.5, 24.0, 180),
            new BuildingSlot(43.5, 4, 6.4, 21.0, 23.2, 180),

            // Lado Sul (-Z = -13.8..-22.5, olhando +Z) -> fundo rico quando a câmera dá a volta de 180°!
            new BuildingSlot(4.0,  1, 4.8, 8.8,  -14.2, 0),
            new BuildingSlot(11.0, 4, 5.2, 15.0, -14.8, 0),
            new BuildingSlot(18.0, 2, 4.9, 9.4,  -14.2, 0),
            new BuildingSlot(25.0, 0, 5.0, 8.0,  -14.2, 0),
            new BuildingSlot(32.0, 3, 5.1, 13.8, -14.6, 0),
            new BuildingSlot(39.0, 1, 4.8, 9.2,  -14.2, 0),
            new BuildingSlot(45.5, 4, 5.2, 14.5, -14.8, 0),
            new BuildingSlot(8.0,  3, 6.2, 19.5, -22.5, 0),
            new BuildingSlot(21.0, 4, 6.6, 22.0, -22.8, 0),
            new BuildingSlot(35.0, 3, 6.3, 20.0, -22.5, 0),
        };

        // Mobiliário urbano nas bordas externas (Z >= +9.0 ou Z <= -9.2 -> ZERO colisão com a órbita da câmera!)
        _cityProps = new[]
        {
            // Calçada Norte (+Z)
            new PropSlot(2.0,  1, 9.05, 180, 4.4),
            new PropSlot(7.5,  0, 10.9, 0,   3.7),
            new PropSlot(12.5, 2, 10.5, 180, 0.55),
            new PropSlot(18.0, 1, 9.05, 180, 4.4),
            new PropSlot(23.5, 0, 10.9, 45,  4.0),
            new PropSlot(29.0, 2, 10.5, 180, 0.55),
            new PropSlot(34.0, 1, 9.05, 180, 4.4),
            new PropSlot(39.5, 0, 10.9, 120, 3.6),
            new PropSlot(44.5, 2, 10.5, 180, 0.55),
            // Calçada Sul (-Z)
            new PropSlot(5.5,  1, -9.25, 0,  4.4),
            new PropSlot(11.5, 0, -10.8, 30, 3.8),
            new PropSlot(17.5, 2, -10.2, 0,  0.55),
            new PropSlot(24.0, 1, -9.25, 0,  4.4),
            new PropSlot(30.5, 0, -10.8, 90, 3.7),
            new PropSlot(36.5, 2, -10.2, 0,  0.55),
            new PropSlot(42.5, 1, -9.25, 0,  4.4),
        };

        // 5) Carros em escala realista passando na avenida (Z = +4.95 e +7.25 -> fora do raio da câmera!)
        _carTraffic = new[]
        {
            new CarState(1, BaseX: 12.0,  Speed: -6.8, Z: 4.95, Scale: 1.18, FacingDeg: -90.0, WheelRadius: 0.32),
            new CarState(0, BaseX: 38.0,  Speed: -6.8, Z: 4.95, Scale: 1.14, FacingDeg: -90.0, WheelRadius: 0.30),
            new CarState(2, BaseX: -14.0, Speed: -6.8, Z: 4.95, Scale: 1.22, FacingDeg: -90.0, WheelRadius: 0.33),
            new CarState(3, BaseX: -28.0, Speed: 6.2,  Z: 7.25, Scale: 1.24, FacingDeg: 90.0,  WheelRadius: 0.33),
            new CarState(2, BaseX: 11.0,  Speed: 6.2,  Z: 7.25, Scale: 1.20, FacingDeg: 90.0,  WheelRadius: 0.33),
        };

        // 6) Impactos físicos reais (hitstop + clarão localizado + sparks direcionais)
        _impacts = new[]
        {
            new StrikeImpact(2.70, 0.05, 0.45, -1.0,  0.00, 1.44, SKColor.Parse("#fef08a"), IsBlock: true),
            new StrikeImpact(3.60, 0.08, 0.90, -1.0, -0.32, 1.54, SKColor.Parse("#fb923c"), IsBlock: false),
            new StrikeImpact(5.25, 0.08, 0.85,  1.0,  0.28, 1.48, SKColor.Parse("#38bdf8"), IsBlock: false),
            new StrikeImpact(8.15, 0.05, 0.45, -1.0, -0.05, 1.42, SKColor.Parse("#fef08a"), IsBlock: true),
            new StrikeImpact(8.62, 0.08, 0.95, -1.0, -0.30, 1.53, SKColor.Parse("#f97316"), IsBlock: false),
            new StrikeImpact(10.30,0.09, 1.00,  1.0,  0.20, 0.98, SKColor.Parse("#06b6d4"), IsBlock: false),
            new StrikeImpact(12.70,0.09, 1.05, -1.0, -0.26, 1.24, SKColor.Parse("#f97316"), IsBlock: false),
            new StrikeImpact(15.40,0.05, 0.65, -1.0, -0.22, 1.48, SKColor.Parse("#fb923c"), IsBlock: false),
            new StrikeImpact(15.95,0.05, 0.65,  1.0,  0.22, 1.48, SKColor.Parse("#38bdf8"), IsBlock: false),
            new StrikeImpact(16.50,0.05, 0.50, -1.0,  0.00, 1.44, SKColor.Parse("#fef08a"), IsBlock: true),
            new StrikeImpact(17.15,0.07, 0.85,  1.0,  0.24, 1.50, SKColor.Parse("#0ea5e9"), IsBlock: false),
            new StrikeImpact(18.40,0.10, 1.15, -1.0, -0.25, 1.55, SKColor.Parse("#facc15"), IsBlock: false),
            new StrikeImpact(22.80,0.09, 1.10,  1.0,  0.22, 1.12, SKColor.Parse("#06b6d4"), IsBlock: false),
            new StrikeImpact(25.25,0.08, 0.72,  0.0,  0.00, 1.41, SKColor.Parse("#f43f5e"), IsBlock: false),
        };

        sw.Stop();
        Console.WriteLine($"[Briga 360] Acervo urbano bilateral carregado em {sw.Elapsed.TotalMilliseconds:F1} ms");

        // Preview em 6 ângulos bem distintos ao longo da volta 360°+ (frontal, lateral avenida, costas/oposto, ângulo baixo, ângulo alto, cross-counter)
        double[] checkTimes = { 3.60, 6.20, 10.30, 14.20, 19.35, 25.25 };
        for (int i = 0; i < checkTimes.Length; i++)
        {
            string png = Path.Combine(outDir, $"frame_briga_{i + 1:D2}.png");
            SaveSingleFrame(png, checkTimes[i]);
            Console.WriteLine($"[Preview] {png}");
        }

        if (previewOnly)
            return 0;

        string mp4Path = Path.Combine(outDir, "stickman_briga_30s.mp4");
        GpuVideoHost.Render(mp4Path, null, W, H, FPS, DurationSec, DrawVideoFrame);
        return 0;
    }

    private static StickmanRig BuildStickmanRig(
        SKColor limbColor,
        SKColor headColor,
        SKColor accentColor,
        SKColor shoeColor,
        double heightScale,
        bool hasBackpack,
        bool hasCap,
        bool hasHeadband)
    {
        var root = new RigNode("stickman_root") { Scale = new V3(heightScale, heightScale, heightScale) };
        var pelvis = new RigNode("pelvis") { Pivot = new V3(0, 0.86, 0) };
        pelvis.AddMesh(MeshBuilder.Sphere(new V3(0, 0.86, 0), 0.068, 8, 5, limbColor), "raw", limbColor);
        root.AddChild(pelvis);

        var torso = new RigNode("torso") { Pivot = new V3(0, 0.88, 0) };
        torso.AddMesh(MeshBuilder.Capsule(new V3(0, 0.86, 0), 0.056, 0.56, 8, limbColor), "raw", limbColor);
        torso.AddMesh(MeshBuilder.Torus(new V3(0, 1.37, 0), 0.064, 0.025, 10, 5, accentColor), "raw", accentColor);
        if (hasBackpack)
            torso.AddMesh(MeshBuilder.Box(new V3(0, 1.04, -0.10), 0.22, 0.28, 0.12, accentColor), "raw", accentColor);
        pelvis.AddChild(torso);

        var head = new RigNode("head") { Pivot = new V3(0, 1.43, 0) };
        head.AddMesh(MeshBuilder.Sphere(new V3(0, 1.57, 0), 0.145, 12, 7, headColor), "raw", headColor);
        head.AddMesh(MeshBuilder.Sphere(new V3(-0.052, 1.58, 0.128), 0.021, 7, 4, limbColor), "raw", limbColor);
        head.AddMesh(MeshBuilder.Sphere(new V3(0.052, 1.58, 0.128), 0.021, 7, 4, limbColor), "raw", limbColor);
        if (hasCap)
        {
            head.AddMesh(MeshBuilder.Cylinder(new V3(0, 1.66, 0), 0.145, 0.115, 0.085, 10, accentColor), "raw", accentColor);
            head.AddMesh(MeshBuilder.Box(new V3(0, 1.655, 0.12), 0.21, 0.025, 0.14, accentColor), "raw", accentColor);
        }
        if (hasHeadband)
        {
            head.AddMesh(MeshBuilder.Torus(new V3(0, 1.62, 0), 0.132, 0.022, 12, 5, accentColor), "raw", accentColor);
            head.AddMesh(MeshBuilder.Box(new V3(0, 1.56, -0.148), 0.045, 0.09, 0.022, accentColor), "raw", accentColor);
        }
        torso.AddChild(head);

        (RigNode sh, RigNode el) MakeArm(string side, double xOff)
        {
            var sh = new RigNode($"shoulder_{side}") { Pivot = new V3(xOff, 1.35, 0) };
            sh.AddMesh(MeshBuilder.Sphere(new V3(xOff, 1.35, 0), 0.044, 7, 5, limbColor), "raw", limbColor);
            sh.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 1.11, 0), 0.036, 0.038, 0.24, 7, limbColor), "raw", limbColor);

            var el = new RigNode($"elbow_{side}") { Pivot = new V3(xOff, 1.11, 0) };
            el.AddMesh(MeshBuilder.Sphere(new V3(xOff, 1.11, 0), 0.036, 7, 5, limbColor), "raw", limbColor);
            el.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.87, 0), 0.030, 0.034, 0.24, 7, limbColor), "raw", limbColor);
            el.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.85, 0), 0.062, 8, 5, hasHeadband ? accentColor : headColor), "raw", hasHeadband ? accentColor : headColor);
            sh.AddChild(el);
            torso.AddChild(sh);
            return (sh, el);
        }
        var (shL, elL) = MakeArm("l", -0.105);
        var (shR, elR) = MakeArm("r", 0.105);

        (RigNode hip, RigNode kn) MakeLeg(string side, double xOff)
        {
            var hip = new RigNode($"hip_{side}") { Pivot = new V3(xOff, 0.84, 0) };
            hip.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.84, 0), 0.048, 7, 5, limbColor), "raw", limbColor);
            hip.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.46, 0), 0.040, 0.044, 0.38, 7, limbColor), "raw", limbColor);

            var kn = new RigNode($"knee_{side}") { Pivot = new V3(xOff, 0.46, 0) };
            kn.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.46, 0), 0.042, 7, 5, limbColor), "raw", limbColor);
            kn.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.07, 0), 0.035, 0.039, 0.39, 7, limbColor), "raw", limbColor);
            kn.AddMesh(MeshBuilder.Box(new V3(xOff, 0.0, 0.05), 0.095, 0.078, 0.21, shoeColor), "raw", shoeColor);
            hip.AddChild(kn);
            pelvis.AddChild(hip);
            return (hip, kn);
        }
        var (hipL, knL) = MakeLeg("l", -0.072);
        var (hipR, knR) = MakeLeg("r", 0.072);

        return new StickmanRig
        {
            Root = root, Pelvis = pelvis, Torso = torso, Head = head,
            ShoulderL = shL, ElbowL = elL, ShoulderR = shR, ElbowR = elR,
            HipL = hipL, KneeL = knL, HipR = hipR, KneeR = knR,
        };
    }

    private static (double windup, double strike, double react) StrikeEnv(
        double t, double impactT, double windupDur, double snapDur, double hitstopDur, double recoverDur)
    {
        double tSnapStart = impactT - snapDur;
        double tWindStart = tSnapStart - windupDur;
        double tHitEnd = impactT + hitstopDur;
        double tEnd = tHitEnd + recoverDur;

        if (t <= tWindStart || t >= tEnd)
            return (0.0, 0.0, 0.0);

        if (t < tSnapStart)
        {
            double u = (t - tWindStart) / windupDur;
            double ease = u * u * (3.0 - 2.0 * u);
            return (ease, 0.0, 0.0);
        }
        if (t < impactT)
        {
            double u = (t - tSnapStart) / snapDur;
            double snap = u * u * u;
            return (1.0 - snap, snap, 0.0);
        }
        if (t <= tHitEnd)
            return (0.0, 1.0, 1.0);

        double r = (t - tHitEnd) / recoverDur;
        return (0.0, Math.Pow(1.0 - r, 2.2), Math.Pow(1.0 - r, 1.5));
    }

    private static void ResetFighterPose(StickmanRig rig, double bounce)
    {
        rig.Root.RotXDeg = 0; rig.Root.RotZDeg = 0;
        rig.Pelvis.Position = new V3(0, bounce, 0);
        rig.Pelvis.RotXDeg = 0; rig.Pelvis.RotYDeg = 0; rig.Pelvis.RotZDeg = 0;
        rig.Torso.RotXDeg = 14.0; rig.Torso.RotYDeg = 0; rig.Torso.RotZDeg = 0;
        rig.Head.RotXDeg = -6.0; rig.Head.RotYDeg = 0; rig.Head.RotZDeg = 0;

        rig.ShoulderL.RotXDeg = -62.0; rig.ShoulderL.RotYDeg = 0; rig.ShoulderL.RotZDeg = 10.0;
        rig.ElbowL.RotXDeg = -84.0;
        rig.ShoulderR.RotXDeg = -66.0; rig.ShoulderR.RotYDeg = 0; rig.ShoulderR.RotZDeg = -10.0;
        rig.ElbowR.RotXDeg = -88.0;

        rig.HipL.RotXDeg = -22.0; rig.KneeL.RotXDeg = 28.0;
        rig.HipR.RotXDeg = 20.0;  rig.KneeR.RotXDeg = 18.0;
    }

    private static void AnimateFightChoreography(double t)
    {
        double xA = Camera3D.Spline(t,
            (0.0,  2.10),
            (2.2,  0.35),
            (2.70, 0.32),
            (3.60, 0.31),
            (4.30, 0.38),
            (5.25, 0.36),
            (6.00, 0.78),
            (7.40, 0.35),
            (8.15, 0.32),
            (8.62, 0.30),
            (9.45, 0.34),
            (10.30,0.27),
            (11.45,1.15),
            (12.25,0.44),
            (12.70,0.36),
            (14.50,0.34),
            (15.40,0.32),
            (16.50,0.31),
            (17.15,0.39),
            (18.40,0.31),
            (19.60,0.45),
            (21.80,0.42),
            (22.80,0.42),
            (23.95,1.16),
            (25.25,0.41),
            (26.80,0.92),
            (28.20,0.82),
            (30.00,0.75));

        double xB = Camera3D.Spline(t,
            (0.0, -2.10),
            (2.2, -0.35),
            (2.70,-0.32),
            (3.60,-0.36),
            (4.30,-0.68),
            (5.25,-0.29),
            (6.00,-0.36),
            (7.40,-0.35),
            (8.15,-0.32),
            (8.62,-0.37),
            (9.45,-0.55),
            (10.30,-0.29),
            (11.45,-0.35),
            (12.25,-0.45),
            (12.70,-0.50),
            (13.85,-1.20),
            (14.65,-0.34),
            (15.40,-0.32),
            (16.50,-0.31),
            (17.15,-0.28),
            (18.40,-0.31),
            (19.35,-0.92),
            (20.60,-0.92),
            (21.80,-0.48),
            (22.80,-0.42),
            (23.95,-1.16),
            (25.25,-0.41),
            (26.80,-0.92),
            (28.20,-0.82),
            (30.00,-0.75));

        _fightCenterX = (xA + xB) * 0.5;

        if (t < 2.2)
        {
            AnimateStickmanWalk(_fighterA, xA, ArenaZ, -1.1, t, 0.0, 0.85);
            AnimateStickmanWalk(_fighterB, xB, ArenaZ, 1.1, t, 1.2, 0.85);
            double readyBlend = Math.Clamp((t - 1.65) / 0.55, 0.0, 1.0);
            _fighterA.ShoulderL.RotXDeg += (-62.0 - _fighterA.ShoulderL.RotXDeg) * readyBlend;
            _fighterA.ElbowL.RotXDeg += (-84.0 - _fighterA.ElbowL.RotXDeg) * readyBlend;
            _fighterB.ShoulderR.RotXDeg += (-66.0 - _fighterB.ShoulderR.RotXDeg) * readyBlend;
            _fighterB.ElbowR.RotXDeg += (-88.0 - _fighterB.ElbowR.RotXDeg) * readyBlend;
            return;
        }

        double bobA = 0.032 * Math.Abs(Math.Sin(t * 7.6)) - 0.065;
        double bobB = 0.032 * Math.Abs(Math.Sin(t * 7.9 + 1.1)) - 0.065;

        double flyUpB = 0.0;
        if (t >= 18.30 && t <= 19.30)
        {
            double u = (t - 18.30) / 1.00;
            flyUpB = Math.Sin(u * Math.PI) * 0.50;
        }
        var (_, flyKickA, _) = StrikeEnv(t, 12.70, 0.16, 0.14, 0.09, 0.24);
        double clashJump = 0.0;
        if (t >= 24.55 && t <= 26.15)
        {
            double u = (t - 24.55) / 1.60;
            clashJump = Math.Sin(u * Math.PI) * 0.28;
        }

        _fighterA.Root.Position = new V3(xA, flyKickA * 0.22 + clashJump, ArenaZ);
        _fighterA.Root.RotYDeg = -90.0;

        _fighterB.Root.Position = new V3(xB, flyUpB + clashJump, ArenaZ);
        _fighterB.Root.RotYDeg = 90.0;

        ResetFighterPose(_fighterA, bobA);
        ResetFighterPose(_fighterB, bobB);

        double swayA = Math.Sin(t * 6.8);
        double swayB = Math.Sin(t * 7.1 + 1.4);
        _fighterA.Torso.RotYDeg = swayA * 10.0;
        _fighterB.Torso.RotYDeg = swayB * 10.0;

        // 1) t=2.70s: Jab bloqueado
        {
            var (w, s, r) = StrikeEnv(t, 2.70, 0.18, 0.08, 0.05, 0.26);
            if (w + s + r > 0)
            {
                _fighterA.Torso.RotYDeg += 18.0 * w - 28.0 * s;
                _fighterA.ShoulderL.RotXDeg = -62.0 + 25.0 * w - 34.0 * s;
                _fighterA.ElbowL.RotXDeg = -84.0 - 20.0 * w + 78.0 * s;
                _fighterB.ShoulderL.RotXDeg = -85.0 * s - 62.0 * (1 - s);
                _fighterB.ElbowL.RotXDeg = -105.0 * s - 84.0 * (1 - s);
                _fighterB.Torso.RotXDeg -= 12.0 * r;
            }
        }

        // 2) t=3.60s: Direto de direita no queixo de B
        {
            var (w, s, r) = StrikeEnv(t, 3.60, 0.24, 0.09, 0.08, 0.42);
            if (w + s + r > 0)
            {
                _fighterA.Torso.RotYDeg += -26.0 * w + 38.0 * s;
                _fighterA.Torso.RotXDeg += 18.0 * s;
                _fighterA.ShoulderR.RotXDeg = -66.0 + 36.0 * w - 34.0 * s;
                _fighterA.ElbowR.RotXDeg = -88.0 - 22.0 * w + 84.0 * s;
                double shake = Math.Sin((t - 3.60) * 90.0) * 6.0 * r;
                _fighterB.Torso.RotXDeg -= 38.0 * r;
                _fighterB.Head.RotXDeg = -36.0 * r + shake;
                _fighterB.ShoulderL.RotZDeg += 35.0 * r;
                _fighterB.ShoulderR.RotZDeg -= 35.0 * r;
            }
        }

        // 3) t=5.25s: Gancho de esquerda de B em A
        {
            var (w, s, r) = StrikeEnv(t, 5.25, 0.25, 0.09, 0.08, 0.45);
            if (w + s + r > 0)
            {
                _fighterB.Torso.RotYDeg += 28.0 * w - 42.0 * s;
                _fighterB.Torso.RotXDeg += 16.0 * s;
                _fighterB.ShoulderL.RotXDeg = -62.0 + 30.0 * w - 34.0 * s;
                _fighterB.ElbowL.RotXDeg = -84.0 - 20.0 * w + 76.0 * s;
                _fighterB.ShoulderL.RotZDeg += 26.0 * s;
                double shake = Math.Sin((t - 5.25) * 95.0) * 6.0 * r;
                _fighterA.Torso.RotXDeg -= 36.0 * r;
                _fighterA.Head.RotXDeg = -32.0 * r + shake;
                _fighterA.Head.RotYDeg = -28.0 * r;
            }
        }

        // 4) t=8.15s & 8.62s: Combo 1-2 de A
        {
            var (w1, s1, r1) = StrikeEnv(t, 8.15, 0.16, 0.07, 0.05, 0.22);
            if (w1 + s1 + r1 > 0)
            {
                _fighterA.Torso.RotYDeg -= 26.0 * s1;
                _fighterA.ShoulderL.RotXDeg = -96.0 * s1 - 62.0 * (1 - s1);
                _fighterA.ElbowL.RotXDeg = -6.0 * s1 - 84.0 * (1 - s1);
                _fighterB.ShoulderR.RotXDeg = -90.0 * s1 - 66.0 * (1 - s1);
                _fighterB.Torso.RotXDeg -= 10.0 * r1;
            }

            var (w2, s2, r2) = StrikeEnv(t, 8.62, 0.18, 0.08, 0.08, 0.45);
            if (w2 + s2 + r2 > 0)
            {
                _fighterA.Torso.RotYDeg += -20.0 * w2 + 40.0 * s2;
                _fighterA.Torso.RotXDeg += 18.0 * s2;
                _fighterA.ShoulderR.RotXDeg = -98.0 * s2 - 66.0 * (1 - s2);
                _fighterA.ElbowR.RotXDeg = -4.0 * s2 - 88.0 * (1 - s2);
                double shake = Math.Sin((t - 8.62) * 95.0) * 7.0 * r2;
                _fighterB.Torso.RotXDeg -= 40.0 * r2;
                _fighterB.Head.RotXDeg = -38.0 * r2 + shake;
                _fighterB.Head.RotYDeg = 28.0 * r2;
            }
        }

        // 5) t=10.30s: Joelhada de B no estômago de A
        {
            var (w, s, r) = StrikeEnv(t, 10.30, 0.24, 0.09, 0.09, 0.55);
            if (w + s + r > 0)
            {
                _fighterB.ShoulderL.RotXDeg = -95.0 * s - 62.0 * (1 - s);
                _fighterB.ShoulderR.RotXDeg = -95.0 * s - 66.0 * (1 - s);
                _fighterB.ElbowL.RotXDeg = -35.0; _fighterB.ElbowR.RotXDeg = -35.0;
                _fighterB.HipR.RotXDeg = 20.0 + 35.0 * w - 122.0 * s;
                _fighterB.KneeR.RotXDeg = 18.0 + 82.0 * s;
                _fighterB.Torso.RotXDeg -= 18.0 * s;
                _fighterA.Torso.RotXDeg += 46.0 * r;
                _fighterA.Head.RotXDeg += 22.0 * r;
                _fighterA.Pelvis.Position = new V3(0, bobA - 0.06 * r, 0);
                _fighterA.ShoulderL.RotXDeg = -42.0 * r - 62.0 * (1 - r);
                _fighterA.ShoulderR.RotXDeg = -42.0 * r - 66.0 * (1 - r);
            }
        }

        // 6) t=12.70s: Voadora / Chute lateral de A em B
        {
            var (w, s, r) = StrikeEnv(t, 12.70, 0.22, 0.12, 0.09, 0.50);
            if (w + s + r > 0)
            {
                _fighterA.Torso.RotXDeg = -26.0 * s + 14.0 * (1 - s);
                _fighterA.HipR.RotXDeg = 20.0 + 25.0 * w - 115.0 * s;
                _fighterA.KneeR.RotXDeg = 18.0 + 60.0 * w - 14.0 * s;
                _fighterA.HipL.RotXDeg = -35.0 * s - 22.0 * (1 - s);
                _fighterA.KneeL.RotXDeg = 72.0 * s + 28.0 * (1 - s);
                _fighterB.Torso.RotXDeg -= 42.0 * r;
                _fighterB.Head.RotXDeg = -28.0 * r;
                _fighterB.ShoulderL.RotZDeg += 48.0 * r;
                _fighterB.ShoulderR.RotZDeg -= 48.0 * r;
            }
        }

        // 7) t=15.0..17.6s: Troca frenética
        {
            var (w1, s1, r1) = StrikeEnv(t, 15.40, 0.12, 0.07, 0.05, 0.20);
            if (w1 + s1 + r1 > 0)
            {
                _fighterA.Torso.RotYDeg += 32.0 * s1;
                _fighterA.ShoulderR.RotXDeg = -96.0 * s1 - 66.0 * (1 - s1);
                _fighterA.ElbowR.RotXDeg = -6.0 * s1 - 88.0 * (1 - s1);
                _fighterB.Head.RotXDeg -= 24.0 * r1;
                _fighterB.Torso.RotXDeg -= 18.0 * r1;
            }
            var (w2, s2, r2) = StrikeEnv(t, 15.95, 0.12, 0.07, 0.05, 0.20);
            if (w2 + s2 + r2 > 0)
            {
                _fighterB.Torso.RotYDeg -= 34.0 * s2;
                _fighterB.ShoulderL.RotXDeg = -96.0 * s2 - 62.0 * (1 - s2);
                _fighterB.ElbowL.RotXDeg = -6.0 * s2 - 84.0 * (1 - s2);
                _fighterA.Head.RotXDeg -= 24.0 * r2;
                _fighterA.Torso.RotXDeg -= 18.0 * r2;
            }
            var (w3, s3, r3) = StrikeEnv(t, 16.50, 0.12, 0.07, 0.05, 0.20);
            if (w3 + s3 + r3 > 0)
            {
                _fighterA.ShoulderL.RotXDeg = -94.0 * s3 - 62.0 * (1 - s3);
                _fighterA.ElbowL.RotXDeg = -10.0 * s3 - 84.0 * (1 - s3);
                _fighterB.ShoulderR.RotXDeg = -92.0 * s3 - 66.0 * (1 - s3);
            }
            var (w4, s4, r4) = StrikeEnv(t, 17.15, 0.14, 0.08, 0.07, 0.30);
            if (w4 + s4 + r4 > 0)
            {
                _fighterB.Torso.RotYDeg += 34.0 * s4;
                _fighterB.ShoulderR.RotXDeg = -98.0 * s4 - 66.0 * (1 - s4);
                _fighterB.ElbowR.RotXDeg = -6.0 * s4 - 88.0 * (1 - s4);
                _fighterA.Head.RotXDeg -= 28.0 * r4;
                _fighterA.Torso.RotXDeg -= 24.0 * r4;
            }
        }

        // 8) t=18.40s: Uppercut + Knockdown de costas
        {
            var (w, s, r) = StrikeEnv(t, 18.40, 0.26, 0.09, 0.10, 0.48);
            if (w + s + r > 0)
            {
                _fighterA.Pelvis.Position = new V3(0, bobA - 0.18 * w + 0.04 * s, 0);
                _fighterA.HipL.RotXDeg -= 32.0 * w; _fighterA.KneeL.RotXDeg += 45.0 * w;
                _fighterA.Torso.RotYDeg += -24.0 * w + 34.0 * s;
                _fighterA.Torso.RotXDeg += 16.0 * w - 18.0 * s;
                _fighterA.ShoulderR.RotXDeg = -66.0 + 48.0 * w - 68.0 * s;
                _fighterA.ElbowR.RotXDeg = -88.0 - 20.0 * w + 36.0 * s;
            }

            if (t >= 18.38 && t <= 21.45)
            {
                double fallBlend = Camera3D.Spline(t,
                    (18.38, 0.0),
                    (18.55, 0.25),
                    (19.25, 1.0),
                    (20.10, 1.0),
                    (20.95, 0.35),
                    (21.45, 0.0));

                _fighterB.Root.RotZDeg = -84.0 * fallBlend;
                _fighterB.Pelvis.Position = new V3(0, bobB * (1 - fallBlend) - 0.36 * fallBlend, 0);
                _fighterB.Torso.RotXDeg = 14.0 * (1 - fallBlend) - 12.0 * fallBlend;
                _fighterB.Head.RotXDeg = -45.0 * Math.Max(r, fallBlend * 0.4);
                _fighterB.ShoulderL.RotZDeg = 10.0 + 52.0 * fallBlend;
                _fighterB.ShoulderR.RotZDeg = -10.0 - 52.0 * fallBlend;
                _fighterB.HipL.RotXDeg = -22.0 * (1 - fallBlend) - 25.0 * fallBlend;
                _fighterB.KneeL.RotXDeg = 28.0 + 35.0 * fallBlend;
            }
        }

        // 9) t=22.80s: Chute giratório 360° de B
        {
            var (w, s, r) = StrikeEnv(t, 22.80, 0.28, 0.12, 0.09, 0.45);
            if (t >= 22.35 && t <= 23.00)
            {
                double spin = Math.Clamp((t - 22.35) / 0.45, 0.0, 1.0);
                _fighterB.Root.RotYDeg = 90.0 + 360.0 * spin;
            }
            if (w + s + r > 0)
            {
                _fighterB.HipR.RotXDeg = -102.0 * s + 20.0 * (1 - s);
                _fighterB.KneeR.RotXDeg = 6.0 * s + 18.0 * (1 - s);
                _fighterB.Torso.RotXDeg = -24.0 * s + 14.0 * (1 - s);
                double shake = Math.Sin((t - 22.80) * 100.0) * 8.0 * r;
                _fighterA.Torso.RotXDeg -= 38.0 * r;
                _fighterA.Torso.RotZDeg += 22.0 * r;
                _fighterA.Head.RotXDeg = -34.0 * r + shake;
                _fighterA.Head.RotYDeg = 32.0 * r;
            }
        }

        // 10) t=25.25s: Cross-counter duplo no ar
        {
            var (w, s, r) = StrikeEnv(t, 25.25, 0.30, 0.14, 0.08, 0.62);
            if (w + s + r > 0)
            {
                _fighterA.Torso.RotYDeg += 38.0 * s;
                _fighterA.Torso.RotXDeg += 12.0 * s - 28.0 * r * (1 - s);
                _fighterA.ShoulderR.RotXDeg = -96.0 * s - 66.0 * (1 - s);
                _fighterA.ElbowR.RotXDeg = -4.0 * s - 88.0 * (1 - s);
                _fighterA.HipL.RotXDeg = -48.0 * s - 22.0 * (1 - s);
                _fighterA.KneeL.RotXDeg = 68.0 * s + 28.0 * (1 - s);

                _fighterB.Torso.RotYDeg -= 38.0 * s;
                _fighterB.Torso.RotXDeg += 12.0 * s - 28.0 * r * (1 - s);
                _fighterB.ShoulderL.RotXDeg = -96.0 * s - 62.0 * (1 - s);
                _fighterB.ElbowL.RotXDeg = -4.0 * s - 84.0 * (1 - s);
                _fighterB.HipR.RotXDeg = -48.0 * s + 20.0 * (1 - s);
                _fighterB.KneeR.RotXDeg = 68.0 * s + 18.0 * (1 - s);
            }
        }

        // 11) t=27.0..30.0s: Encarada ofegante
        if (t > 26.8)
        {
            double breath = Math.Sin(t * 5.8);
            _fighterA.Torso.RotXDeg = 18.0 + 5.0 * breath;
            _fighterB.Torso.RotXDeg = 18.0 - 5.0 * breath;
        }
    }

    private static void AnimateStickmanWalk(StickmanRig rig, double worldX, double z, double speed, double t, double phaseOffset, double strideAmp)
    {
        double dirDeg = speed >= 0 ? 90.0 : -90.0;
        double phase = Math.Abs(speed) * t * 3.15 + phaseOffset;

        double sL = Math.Sin(phase);
        double sR = Math.Sin(phase + Math.PI);
        double bounce = 0.042 * Math.Abs(Math.Sin(phase));

        rig.Root.Position = new V3(worldX, 0.0, z);
        rig.Root.RotYDeg = dirDeg;
        rig.Root.RotXDeg = 0; rig.Root.RotZDeg = 0;
        rig.Pelvis.Position = new V3(0, bounce, 0);
        rig.Pelvis.RotYDeg = Math.Sin(phase) * 4.5;

        double swingL = sL * 32.0 * strideAmp;
        double swingR = sR * 32.0 * strideAmp;

        rig.HipL.RotXDeg = -swingL;
        rig.HipR.RotXDeg = -swingR;
        rig.KneeL.RotXDeg = Math.Max(4.0, (Math.Cos(phase) > 0 ? Math.Cos(phase) * 46.0 : 6.0) * strideAmp);
        rig.KneeR.RotXDeg = Math.Max(4.0, (Math.Cos(phase + Math.PI) > 0 ? Math.Cos(phase + Math.PI) * 46.0 : 6.0) * strideAmp);

        rig.Torso.RotXDeg = 5.5;
        rig.Torso.RotYDeg = -Math.Sin(phase) * 7.5;
        rig.Torso.RotZDeg = 0;

        rig.ShoulderL.RotXDeg = swingR * 0.85;
        rig.ShoulderR.RotXDeg = swingL * 0.85;
        rig.ElbowL.RotXDeg = -22.0 - 12.0 * Math.Max(0, sR);
        rig.ElbowR.RotXDeg = -22.0 - 12.0 * Math.Max(0, sL);

        double distToArena = Math.Abs(worldX);
        double glance = distToArena < 7.0 ? (1.0 - distToArena / 7.0) * 32.0 * (z > ArenaZ ? 1.0 : -1.0) : 0.0;
        rig.Head.RotYDeg = Math.Sin(t * 0.8 + phaseOffset) * 7.0 + glance;
        rig.Head.RotXDeg = 2.0;
        rig.ShoulderR.RotZDeg = 0;
        rig.ShoulderL.RotZDeg = 0;
    }

    private static double WrapLoopX(double baseX, double speed, double t)
    {
        const double loopLen = 96.0;
        double raw = baseX + speed * t;
        double rel = ((raw + loopLen * 0.5) % loopLen + loopLen) % loopLen;
        return -loopLen * 0.5 + rel;
    }

    private static void DrawVideoFrame(SKCanvas c, int frameIdx, double t)
    {
        AnimateFightChoreography(t);

        // CÂMERA ORBITAL 360° MULTI-ÂNGULO CONTÍNUA (360° exatos: +191° -> -169°, ~12°/s suaves!)
        // Os cruzamentos pelo eixo da avenida (±90°) caem nas pausas neutras (~7,8s e ~21,6s),
        // garantindo que TODOS os 14 golpes e bloqueios tenham silhueta aberta em 3/4 ou perfil!
        double camYaw = Camera3D.Spline(t,
            (0.0,   Math.PI * 1.06),   // +191° (frente ligeiramente à esquerda)
            (3.6,   Math.PI * 0.80),   // +144° (diagonal 3/4 no cruzado)
            (7.8,   Math.PI * 0.50),   // +90°  (corredor da avenida na pausa neutra)
            (10.3,  Math.PI * 0.31),   // +56°  (diagonal oposta na joelhada)
            (14.2,  Math.PI * 0.02),   // +4°   (180° oposto — visão da calçada sul p/ avenida)
            (18.4, -Math.PI * 0.29),   // -52°  (diagonal oposta no uppercut)
            (21.6, -Math.PI * 0.50),   // -90°  (outro corredor da avenida na pausa de recuperação)
            (25.25,-Math.PI * 0.70),   // -126° (diagonal 3/4 no cross-counter aéreo)
            (30.0, -Math.PI * 0.94));  // -169° (360° completos ao redor dos lutadores!)

        // Varia altura/ângulo da câmera suavemente (baixo heroico -> alto tático -> nível constante no final)
        double camPitch = Camera3D.Spline(t,
            (0.0,  0.14),
            (6.2,  0.11),
            (10.3, 0.08),  // ângulo baixo heroico na joelhada!
            (14.2, 0.13),
            (19.35,0.22),  // ângulo alto olhando o knockdown no chão!
            (23.2, 0.14),
            (30.0, 0.14));

        // Raio suave e controlado (5.2m..6.5m em torno de ArenaZ = -2.25 -> zero colisão com carros/prédios)
        double camDist = Camera3D.Spline(t,
            (0.0,  6.5),
            (3.6,  5.7),
            (7.8,  5.5),
            (10.3, 5.2),
            (14.2, 5.5),
            (19.35,5.9),
            (23.2, 5.8),
            (30.0, 6.1));

        double targetY = Camera3D.Spline(t,
            (0.0,  1.00),
            (16.8, 1.00),
            (19.35,0.88),
            (22.8, 1.00),
            (30.0, 1.00));

        V3 at = new(_fightCenterX * 0.35, targetY, ArenaZ);
        V3 eye = Camera3D.Orbit(at, camYaw, camPitch, camDist);
        var cam = new Cam3D(eye, at, Focal: W * 0.72, Cx: W * 0.5, Cy: H * 0.58);

        // 1) Céu 360° + Sol ancorado no mundo 3D (gira corretamente conforme a câmera orbita!)
        StageRenderer.DrawWorldBackground(c, W, H, SunsetUrbanTheme, t);
        DrawWorldAnchoredSunAndClouds(c, cam, t);

        // 2) Chão urbano contínuo em 360° (calçadão central + avenida + calçada oposta)
        DrawCityRoadSurface360(c, cam);

        // 3) Popula cidade nos dois lados da avenida reutilizando _batch
        _batch.Clear();
        const double minVisX = -62.0;
        const double maxVisX = 62.0;

        for (int blk = -2; blk <= 1; blk++)
        {
            double bx = blk * BlockSpan;
            foreach (var b in _cityBlock)
            {
                double wx = bx + b.OffsetX;
                if (wx < minVisX || wx > maxVisX) continue;
                var rig = _buildings[b.AssetIdx];
                rig.Position = new V3(wx, 0.0, b.Z);
                rig.Scale = new V3(b.ScaleXZ, b.ScaleY, b.ScaleXZ);
                rig.RotYDeg = b.RotY;
                _batch.SubmitRig(rig, SunsetUrbanTheme, Mat4.Identity);
            }

            foreach (var p in _cityProps)
            {
                double wx = bx + p.OffsetX;
                if (wx < minVisX || wx > maxVisX) continue;
                RigNode rig = p.Kind switch { 0 => _tree, 1 => _lamp, _ => _bench };
                rig.Position = new V3(wx, 0.0, p.Z);
                rig.Scale = new V3(p.Scale, p.Scale, p.Scale);
                rig.RotYDeg = p.RotY;
                StageRenderer.DrawEllipticalShadow(c, cam, new V3(wx, 0, p.Z), p.Kind == 0 ? 1.1 : 0.65, p.Kind == 0 ? 1.1 : 0.45, 0.0, 1.0, SunsetUrbanTheme.ShadowColor, 0.12f, 0.28f);
                _batch.SubmitRig(rig, SunsetUrbanTheme, Mat4.Identity);
            }
        }

        foreach (var car in _carTraffic)
        {
            double cx = WrapLoopX(car.BaseX, car.Speed, t);
            if (cx < minVisX || cx > maxVisX) continue;
            var rig = _cars[car.AssetIdx];
            rig.Position = new V3(cx, 0.015 * Math.Sin(t * 9.0 + car.BaseX), car.Z);
            rig.Scale = new V3(car.Scale, car.Scale, car.Scale);
            rig.RotYDeg = car.FacingDeg;
            SpinCarWheels(rig, (Math.Abs(car.Speed) * t / car.WheelRadius) * (180.0 / Math.PI));
            StageRenderer.DrawEllipticalShadow(c, cam, new V3(cx, 0, car.Z), 1.15, 0.68, 0.0, 1.0, SunsetUrbanTheme.ShadowColor, 0.20f, 0.40f);
            _batch.SubmitRig(rig, SunsetUrbanTheme, Mat4.Identity);
        }

        foreach (var ped in _peds)
        {
            double px = WrapLoopX(ped.BaseX, ped.Speed, t);
            if (px < minVisX || px > maxVisX) continue;
            AnimateStickmanWalk(ped.Rig, px, ped.Z, ped.Speed, t, ped.PhaseOffset, ped.StrideAmp);
            StageRenderer.DrawEllipticalShadow(c, cam, new V3(px, 0, ped.Z), 0.36, 0.32, 0.0, 1.0, SunsetUrbanTheme.ShadowColor, 0.16f, 0.34f);
            _batch.SubmitRig(ped.Rig.Root, SunsetUrbanTheme, Mat4.Identity);
        }

        // Os 2 lutadores no centro do calçadão
        StageRenderer.DrawEllipticalShadow(c, cam, new V3(_fighterA.Root.Position.X, 0, _fighterA.Root.Position.Z), 0.48, 0.40, _fighterA.Root.Position.Y, 1.0, SunsetUrbanTheme.ShadowColor, 0.22f, 0.48f);
        StageRenderer.DrawEllipticalShadow(c, cam, new V3(_fighterB.Root.Position.X, 0, _fighterB.Root.Position.Z), 0.48, 0.40, _fighterB.Root.Position.Y, 1.0, SunsetUrbanTheme.ShadowColor, 0.22f, 0.48f);
        _batch.SubmitRig(_fighterA.Root, SunsetUrbanTheme, Mat4.Identity);
        _batch.SubmitRig(_fighterB.Root, SunsetUrbanTheme, Mat4.Identity);

        _batch.Render(c, cam, SunsetUrbanTheme);

        // 4) FX físicos de impacto no ponto exato do contato
        DrawPhysicalImpactFX(c, cam, t);
    }

    private static void DrawPhysicalImpactFX(SKCanvas c, in Cam3D cam, double t)
    {
        foreach (var imp in _impacts)
        {
            double dt = t - imp.Time;
            if (dt < 0.0 || dt > 0.26) continue;
            double p = dt / 0.26;
            double cx = _fightCenterX + imp.ContactXOffset;
            var pr = Camera3D.Project(cam, new V3(cx, imp.ContactY, ArenaZ));
            if (!pr.Visible) continue;

            byte alpha = (byte)(255 * Math.Pow(1.0 - p, 1.4));
            float scale = pr.S * (float)imp.Intensity;

            if (dt < 0.08)
            {
                float flashR = (float)((0.07 + dt * 0.65) * scale);
                using var flashP = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateRadialGradient(
                        new SKPoint(pr.X, pr.Y), flashR,
                        new[] { SKColors.White.WithAlpha(210), imp.Color.WithAlpha(140), imp.Color.WithAlpha(0) },
                        new[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp),
                };
                c.DrawCircle(pr.X, pr.Y, flashR, flashP);
            }

            float ringR = (float)((0.06 + 0.26 * Math.Sqrt(p)) * scale);
            using var ringP = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(2f, (float)(3.6 * (1.0 - p))),
                Color = (imp.IsBlock ? SKColors.White : imp.Color).WithAlpha(alpha),
            };
            c.DrawCircle(pr.X, pr.Y, ringR, ringP);

            int sparkCount = imp.IsBlock ? 6 : 10;
            using var sparkP = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeCap = SKStrokeCap.Round,
                StrokeWidth = Math.Max(1.8f, 2.8f * (float)(1.0 - p)),
                Color = SKColors.White.WithAlpha(alpha),
            };
            using var sparkCoreP = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeCap = SKStrokeCap.Round,
                StrokeWidth = Math.Max(1.4f, 2.0f * (float)(1.0 - p)),
                Color = imp.Color.WithAlpha(alpha),
            };
            for (int i = 0; i < sparkCount; i++)
            {
                double baseAng = (i / (double)sparkCount) * Math.PI * 2.0 + imp.Time * 3.1;
                double dx = Math.Cos(baseAng) + imp.DirX * 0.55;
                double dy = Math.Sin(baseAng);
                double len = Math.Sqrt(dx * dx + dy * dy);
                dx /= len; dy /= len;
                float d0 = (float)((0.04 + 0.24 * p) * scale);
                float d1 = d0 + (float)((0.10 + 0.12 * (1.0 - p)) * scale);
                c.DrawLine(pr.X + (float)dx * d0, pr.Y + (float)dy * d0, pr.X + (float)dx * d1, pr.Y + (float)dy * d1, i % 2 == 0 ? sparkP : sparkCoreP);
            }
        }
    }

    private static void SpinCarWheels(RigNode carRoot, double angleDeg)
    {
        foreach (var ch in carRoot.Children)
        {
            if (ch.Name.StartsWith("wheel", StringComparison.OrdinalIgnoreCase))
                ch.RotXDeg = angleDeg;
        }
    }

    // Sol e nuvens ancorados no espaço 3D distante (giram corretamente com a câmera 360°!)
    private static void DrawWorldAnchoredSunAndClouds(SKCanvas c, in Cam3D cam, double t)
    {
        // Sol baixo na direção do pôr-do-sol (-X, +Y leve, +Z leve — acima da linha dos prédios!)
        V3 sunWorld = cam.Eye + new V3(-160.0, 40.0, 26.0);
        var sp = Camera3D.Project(cam, sunWorld);
        if (sp.Visible && sp.X > -350 && sp.X < W + 350)
        {
            using var sunPaint = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(sp.X, sp.Y), 260f,
                    new[] { new SKColor(254, 240, 138, 155), new SKColor(251, 146, 60, 65), new SKColor(251, 146, 60, 0) },
                    new[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp),
            };
            c.DrawCircle(sp.X, sp.Y, 260f, sunPaint);
        }

        // Anel de 6 nuvens ao redor do céu 360°
        using var cloudP = new SKPaint { IsAntialias = true, Color = new SKColor(255, 237, 213, 95) };
        for (int i = 0; i < 6; i++)
        {
            double ang = i * (Math.PI * 2.0 / 6.0) + t * 0.012;
            V3 cw = cam.Eye + new V3(Math.Cos(ang) * 140.0, 32.0 + (i % 2) * 8.0, Math.Sin(ang) * 140.0);
            var cp = Camera3D.Project(cam, cw);
            if (!cp.Visible || cp.X < -250 || cp.X > W + 250) continue;
            c.DrawOval(cp.X, cp.Y, 125f, 26f, cloudP);
            c.DrawOval(cp.X - 50f, cp.Y + 8f, 72f, 20f, cloudP);
            c.DrawOval(cp.X + 55f, cp.Y + 10f, 75f, 18f, cloudP);
        }
    }

    private static void DrawCityRoadSurface360(SKCanvas c, in Cam3D cam)
    {
        Cam3D camLocal = cam;

        // Calcula linha exata do horizonte para pintar a base da calçada e evitar qualquer fresta em 360°!
        V3 dv = cam.At - cam.Eye;
        double dl = Math.Max(1e-6, Math.Sqrt(dv.X * dv.X + dv.Y * dv.Y + dv.Z * dv.Z));
        V3 horPt = new(cam.Eye.X + (dv.X / dl) * 1000.0, 0.0, cam.Eye.Z + (dv.Z / dl) * 1000.0);
        var hp = Camera3D.Project(cam, horPt);
        float horizonY = hp.Visible ? hp.Y : H * 0.42f;
        using (var groundFill = new SKPaint { Style = SKPaintStyle.Fill, Color = SKColor.Parse("#dcd2c6") })
            c.DrawRect(0, Math.Clamp(horizonY, 0, H), W, H, groundFill);

        const double x0 = -64.0;
        const double x1 = 64.0;

        void DrawStrip(double zA, double zB, SKColor col, double y = 0.0)
        {
            const int segs = 32; // segmentos de 4m para não desaparecerem quando passam perto da lente!
            using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = col };
            for (int s = 0; s < segs; s++)
            {
                double sx0 = x0 + (x1 - x0) * (s / (double)segs);
                double sx1 = x0 + (x1 - x0) * ((s + 1) / (double)segs);
                var p0 = Camera3D.Project(camLocal, new V3(sx0, y, zA));
                var p1 = Camera3D.Project(camLocal, new V3(sx1, y, zA));
                var p2 = Camera3D.Project(camLocal, new V3(sx1, y, zB));
                var p3 = Camera3D.Project(camLocal, new V3(sx0, y, zB));
                if (!p0.Visible || !p1.Visible || !p2.Visible || !p3.Visible) continue;
                using var path = new SKPath();
                path.MoveTo(p0.X, p0.Y); path.LineTo(p1.X, p1.Y); path.LineTo(p2.X, p2.Y); path.LineTo(p3.X, p3.Y); path.Close();
                c.DrawPath(path, p);
            }
        }

        // Base quarteirões Norte (+Z) e Sul (-Z)
        DrawStrip(11.6, 28.0, SKColor.Parse("#b8b2ba"), y: -0.002);
        DrawStrip(-28.0, -11.4, SKColor.Parse("#b8b2ba"), y: -0.002);
        // Calçada Norte (+Z)
        DrawStrip(8.4, 11.6, SKColor.Parse("#d6ccc2"), y: 0.0);
        // Avenida de 2 faixas (+3.8 .. +8.4)
        DrawStrip(3.8, 8.4, SKColor.Parse("#2d3348"), y: -0.004);
        // Meio-fio Norte do calçadão
        DrawStrip(3.65, 3.8, SKColor.Parse("#94a3b8"), y: 0.004);
        // Grande Calçadão / Praça Central onde os dois lutam (-8.4 .. +3.65)
        DrawStrip(-8.4, 3.65, SKColor.Parse("#e3d8cb"), y: 0.0);
        // Faixa de destaque sob a arena dos lutadores (-3.4 .. -1.1) para leitura perfeita da rotação 360°
        DrawStrip(-3.55, -0.95, SKColor.Parse("#d6c7b7"), y: 0.001);
        // Calçada Sul (-Z)
        DrawStrip(-11.4, -8.4, SKColor.Parse("#d6ccc2"), y: 0.0);

        using var jointP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = new SKColor(100, 90, 85, 75) };
        using var dashP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColor.Parse("#fbbf24") };
        using var zebraP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(248, 250, 252, 225) };

        for (double gx = -60.0; gx <= 60.0; gx += 3.0)
        {
            // Juntas do piso no calçadão (dão sensação forte de paralaxe quando a câmera gira!)
            var j0 = Camera3D.Project(cam, new V3(gx, 0.002, -8.2));
            var j1 = Camera3D.Project(cam, new V3(gx, 0.002, 3.6));
            if (j0.Visible && j1.Visible) c.DrawLine(j0.X, j0.Y, j1.X, j1.Y, jointP);

            // Tracejado amarelo central da avenida (Z = 6.02..6.18)
            var d0 = Camera3D.Project(cam, new V3(gx + 0.3, 0.0, 6.02));
            var d1 = Camera3D.Project(cam, new V3(gx + 1.85, 0.0, 6.02));
            var d2 = Camera3D.Project(cam, new V3(gx + 1.85, 0.0, 6.18));
            var d3 = Camera3D.Project(cam, new V3(gx + 0.3, 0.0, 6.18));
            if (d0.Visible && d1.Visible && d2.Visible && d3.Visible)
            {
                using var dp = new SKPath();
                dp.MoveTo(d0.X, d0.Y); dp.LineTo(d1.X, d1.Y); dp.LineTo(d2.X, d2.Y); dp.LineTo(d3.X, d3.Y); dp.Close();
                c.DrawPath(dp, dashP);
            }

            // Faixas de pedestres a cada 24m na avenida
            if (Math.Abs((gx % 24.0 + 24.0) % 24.0) < 0.01)
            {
                for (int b = 0; b < 4; b++)
                {
                    double zb0 = 4.35 + b * 0.95, zb1 = zb0 + 0.50;
                    var z0 = Camera3D.Project(cam, new V3(gx - 1.1, 0.001, zb0));
                    var z1 = Camera3D.Project(cam, new V3(gx + 1.1, 0.001, zb0));
                    var z2 = Camera3D.Project(cam, new V3(gx + 1.1, 0.001, zb1));
                    var z3 = Camera3D.Project(cam, new V3(gx - 1.1, 0.001, zb1));
                    if (z0.Visible && z1.Visible && z2.Visible && z3.Visible)
                    {
                        using var zp = new SKPath();
                        zp.MoveTo(z0.X, z0.Y); zp.LineTo(z1.X, z1.Y); zp.LineTo(z2.X, z2.Y); zp.LineTo(z3.X, z3.Y); zp.Close();
                        c.DrawPath(zp, zebraP);
                    }
                }
            }
        }
    }

    private static void SaveSingleFrame(string path, double t)
    {
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surf = SKSurface.Create(info)!;
        DrawVideoFrame(surf.Canvas, (int)Math.Round(t * FPS), t);
        using var snap = surf.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 94);
        using var fs = File.OpenWrite(path);
        data.SaveTo(fs);
    }
}
