using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MasterCreateGpuHost;
using SkiaSharp;

namespace DemoStickmanCidade;

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double DurationSec = 30.0;

    // Tema urbano claro (manhã ensolarada editorial) — quebra 100% a mesmice de fundo escuro
    private static readonly WorldTheme UrbanMorningTheme = new(
        Id: "manha_urbana",
        DisplayName: "Manhã Urbana Editorial",
        IsDark: false,
        BgTop: SKColor.Parse("#7ec8f2"),
        BgMid: SKColor.Parse("#c7e7fa"),
        BgBottom: SKColor.Parse("#f4efe4"),
        GlowA: new SKColor(255, 244, 214, 70),
        GlowB: new SKColor(56, 189, 248, 28),
        Floor: FloorType.CleanShadowPlane,
        FloorPrimary: SKColor.Parse("#d8d2c7"),
        FloorSecondary: SKColor.Parse("#94a3b8"),
        ShadowColor: new SKColor(15, 23, 42),
        Style: MeshStyle.LambertClean,
        OutlineColor: SKColor.Parse("#0f172a"),
        LightDir: new V3(-0.48, 0.88, -0.45),
        TextPrimary: SKColor.Parse("#0f172a"),
        TextMuted: SKColor.Parse("#475569"),
        Accent: SKColor.Parse("#f97316"),
        Palette: new[]
        {
            SKColor.Parse("#1e293b"),
            SKColor.Parse("#3b82f6"),
            SKColor.Parse("#0f172a"),
            SKColor.Parse("#94a3b8"),
            SKColor.Parse("#38bdf8"),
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

    // Modelos CC0 carregados do acervo
    private static RigNode[] _buildings = Array.Empty<RigNode>();
    private static RigNode[] _cars = Array.Empty<RigNode>();
    private static RigNode _tree = null!;
    private static RigNode _lamp = null!;
    private static RigNode _bench = null!;

    private static StickmanRig _hero = null!;
    private static PedState[] _peds = Array.Empty<PedState>();
    private static CarState[] _carTraffic = Array.Empty<CarState>();
    private static BuildingSlot[] _cityBlock = Array.Empty<BuildingSlot>();
    private static PropSlot[] _cityProps = Array.Empty<PropSlot>();

    private const double BlockSpan = 48.0;
    private const double HeroSpeed = -1.75; // Caminha da esquerda para a direita na tela (-X no mundo, 52.5m em 30s)
    private static readonly Scene3DBatch _batch = new();

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        bool previewOnly = args.Any(a => a == "--preview-only");
        Directory.CreateDirectory(outDir);

        string acervoRoot = Path.Combine(MasterPaths.Acervo, "modelos");
        var sw = Stopwatch.StartNew();

        // 1) Carrega prédios, postes, árvores, bancos e carros CC0 direto do acervo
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

        // 2) Constrói o Stickman protagonista + 6 pedestres articulados
        _hero = BuildStickmanRig(
            limbColor: SKColor.Parse("#18181b"),
            headColor: SKColor.Parse("#ffffff"),
            accentColor: SKColor.Parse("#f97316"), // cachecol/tênis laranja vibrante
            shoeColor: SKColor.Parse("#ea580c"),
            heightScale: 1.0,
            hasBackpack: false,
            hasCap: false);

        _peds = new[]
        {
            // Pedestre 1: na mesma calçada que o herói (mais próximo do meio-fio), vindo em sentido contrário (+X), cruza ~t=13s
            new PedState(
                BuildStickmanRig(SKColor.Parse("#1e293b"), SKColor.Parse("#f8fafc"), SKColor.Parse("#2563eb"), SKColor.Parse("#1d4ed8"), 0.96, hasBackpack: true, hasCap: false),
                BaseX: -43.0, Speed: 1.55, Z: -1.78, PhaseOffset: 0.4, StrideAmp: 0.95),
            // Pedestre 2: calçada oposta caminhando para -X (mesmo sentido que o herói)
            new PedState(
                BuildStickmanRig(SKColor.Parse("#334155"), SKColor.Parse("#f1f5f9"), SKColor.Parse("#10b981"), SKColor.Parse("#047857"), 0.94, hasBackpack: false, hasCap: true),
                BaseX: 4.0, Speed: -1.45, Z: 5.55, PhaseOffset: 1.7, StrideAmp: 0.90),
            // Pedestre 3: calçada oposta caminhando rápido para +X
            new PedState(
                BuildStickmanRig(SKColor.Parse("#1f2937"), SKColor.Parse("#fef3c7"), SKColor.Parse("#e11d48"), SKColor.Parse("#9f1239"), 1.02, hasBackpack: true, hasCap: false),
                BaseX: -60.0, Speed: 1.95, Z: 6.20, PhaseOffset: 2.9, StrideAmp: 1.05),
            // Pedestre 4: calçada oposta passeando para -X mais adiante
            new PedState(
                BuildStickmanRig(SKColor.Parse("#27272a"), SKColor.Parse("#f8fafc"), SKColor.Parse("#8b5cf6"), SKColor.Parse("#6d28d9"), 0.92, hasBackpack: false, hasCap: true),
                BaseX: -22.0, Speed: -1.25, Z: 5.80, PhaseOffset: 4.1, StrideAmp: 0.85),
            // Pedestre 5: calçada oposta caminhando para +X no início do vídeo
            new PedState(
                BuildStickmanRig(SKColor.Parse("#0f172a"), SKColor.Parse("#fffbeb"), SKColor.Parse("#0ea5e9"), SKColor.Parse("#0284c7"), 0.98, hasBackpack: false, hasCap: false),
                BaseX: -26.0, Speed: 1.65, Z: 5.35, PhaseOffset: 5.2, StrideAmp: 0.95),
            // Pedestre 6: mesma calçada bem mais adiante, indo para -X (herói alcança aos poucos)
            new PedState(
                BuildStickmanRig(SKColor.Parse("#3f3f46"), SKColor.Parse("#f8fafc"), SKColor.Parse("#eab308"), SKColor.Parse("#ca8a04"), 0.95, hasBackpack: true, hasCap: true),
                BaseX: -14.0, Speed: -1.20, Z: -3.20, PhaseOffset: 2.2, StrideAmp: 0.82),
        };

        // 3) Monta quarteirão modular denso de 48m (repete em loop contínuo ao longo da avenida)
        _cityBlock = new[]
        {
            // Primeira fileira de fachadas (Z = 10.6..11.4), espaçamento ~6m para formar rua urbana contínua
            new BuildingSlot(3.0,  0, 4.9, 7.4,  10.6, 180),
            new BuildingSlot(9.2,  3, 5.1, 13.8, 11.1, 180),
            new BuildingSlot(15.4, 1, 4.8, 8.6,  10.6, 180),
            new BuildingSlot(21.6, 4, 5.3, 15.2, 11.2, 180),
            new BuildingSlot(27.8, 2, 4.8, 9.4,  10.6, 180),
            new BuildingSlot(34.0, 0, 5.0, 8.0,  10.7, 180),
            new BuildingSlot(40.2, 3, 5.2, 12.6, 11.0, 180),
            new BuildingSlot(45.8, 1, 4.7, 9.0,  10.6, 180),
            // Segunda fileira de arranha-céus ao fundo (Z = 18.8..20.5) para preencher o horizonte
            new BuildingSlot(5.5,  4, 6.4, 21.0, 19.2, 180),
            new BuildingSlot(14.5, 3, 6.2, 18.5, 19.8, 180),
            new BuildingSlot(24.5, 4, 6.8, 22.5, 19.5, 180),
            new BuildingSlot(34.5, 3, 6.2, 19.0, 20.0, 180),
            new BuildingSlot(43.5, 4, 6.4, 20.5, 19.2, 180),
        };

        // Mobiliário urbano todo na calçada oposta (Z = +4.85..+6.85) — zero obstrução entre câmera e herói!
        _cityProps = new[]
        {
            new PropSlot(2.0,  1, 4.85, 180, 4.4),
            new PropSlot(7.5,  0, 6.65, 0,   3.7),
            new PropSlot(12.5, 2, 6.25, 180, 0.55),
            new PropSlot(18.0, 1, 4.85, 180, 4.4),
            new PropSlot(23.5, 0, 6.65, 45,  4.0),
            new PropSlot(29.0, 2, 6.25, 180, 0.55),
            new PropSlot(34.0, 1, 4.85, 180, 4.4),
            new PropSlot(39.5, 0, 6.65, 120, 3.6),
            new PropSlot(44.5, 2, 6.25, 180, 0.55),
        };

        // 4) Frota de carros em escala realista (1.15m-1.35m) passando nas 2 faixas ao fundo
        // No Kenney Car Kit, frente = +Z: RotY = +90 aponta para +X, -90 aponta para -X
        _carTraffic = new[]
        {
            // Faixa próxima (Z = +0.55, indo para -X: esquerda -> direita)
            new CarState(1, BaseX: 6.0,   Speed: -7.6, Z: 0.55, Scale: 1.18, FacingDeg: -90.0, WheelRadius: 0.32), // Táxi
            new CarState(0, BaseX: 34.0,  Speed: -9.8, Z: 0.55, Scale: 1.14, FacingDeg: -90.0, WheelRadius: 0.30), // Sedan Esportivo
            new CarState(2, BaseX: -24.0, Speed: -8.1, Z: 0.55, Scale: 1.22, FacingDeg: -90.0, WheelRadius: 0.33), // SUV
            // Faixa distante (Z = +2.85, indo para +X: direita -> esquerda)
            new CarState(3, BaseX: -48.0, Speed: 6.9,  Z: 2.85, Scale: 1.24, FacingDeg: 90.0,  WheelRadius: 0.33), // Van
            new CarState(0, BaseX: -18.0, Speed: 9.2,  Z: 2.85, Scale: 1.14, FacingDeg: 90.0,  WheelRadius: 0.30), // Sedan Esportivo
        };

        sw.Stop();
        Console.WriteLine($"[Cidade Stickman] Acervo urbano carregado em {sw.Elapsed.TotalMilliseconds:F1} ms");

        // Salva 4 frames de inspeção (02s, 10s, 18s, 27s)
        double[] checkTimes = { 2.0, 10.0, 18.0, 27.0 };
        for (int i = 0; i < checkTimes.Length; i++)
        {
            string png = Path.Combine(outDir, $"frame_city_{i + 1:D2}.png");
            SaveSingleFrame(png, checkTimes[i]);
            Console.WriteLine($"[Preview] {png}");
        }

        if (previewOnly)
            return 0;

        string mp4Path = Path.Combine(outDir, "stickman_cidade_30s.mp4");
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
        bool hasCap)
    {
        // Stickman erguido para frente em +Z (altura ~1.72m)
        var root = new RigNode("stickman_root") { Scale = new V3(heightScale, heightScale, heightScale) };
        var pelvis = new RigNode("pelvis") { Pivot = new V3(0, 0.86, 0) };
        pelvis.AddMesh(MeshBuilder.Sphere(new V3(0, 0.86, 0), 0.068, 10, 6, limbColor), "raw", limbColor);
        root.AddChild(pelvis);

        // Tronco slim estilo Stickman (y=0.86 -> 1.38)
        var torso = new RigNode("torso") { Pivot = new V3(0, 0.88, 0) };
        torso.AddMesh(MeshBuilder.Capsule(new V3(0, 0.86, 0), 0.056, 0.56, 10, limbColor), "raw", limbColor);
        // Cachecol / faixa de cor vibrante no pescoço + nó atrás para silhueta marcante
        torso.AddMesh(MeshBuilder.Torus(new V3(0, 1.38, 0), 0.065, 0.028, 12, 6, accentColor), "raw", accentColor);
        torso.AddMesh(MeshBuilder.Box(new V3(0, 1.30, -0.06), 0.05, 0.14, 0.04, accentColor), "raw", accentColor);
        if (hasBackpack)
        {
            torso.AddMesh(MeshBuilder.Box(new V3(0, 1.04, -0.10), 0.22, 0.28, 0.12, accentColor), "raw", accentColor);
        }
        pelvis.AddChild(torso);

        // Cabeça branca/creme estilo Stickman + olhinhos escuros voltados para +Z
        var head = new RigNode("head") { Pivot = new V3(0, 1.43, 0) };
        head.AddMesh(MeshBuilder.Sphere(new V3(0, 1.57, 0), 0.145, 14, 8, headColor), "raw", headColor);
        head.AddMesh(MeshBuilder.Sphere(new V3(-0.052, 1.58, 0.128), 0.021, 8, 5, limbColor), "raw", limbColor);
        head.AddMesh(MeshBuilder.Sphere(new V3(0.052, 1.58, 0.128), 0.021, 8, 5, limbColor), "raw", limbColor);
        if (hasCap)
        {
            head.AddMesh(MeshBuilder.Cylinder(new V3(0, 1.66, 0), 0.145, 0.115, 0.085, 12, accentColor), "raw", accentColor);
            head.AddMesh(MeshBuilder.Box(new V3(0, 1.655, 0.12), 0.21, 0.025, 0.14, accentColor), "raw", accentColor);
        }
        torso.AddChild(head);

        // Braços articulados
        (RigNode sh, RigNode el) MakeArm(string side, double xOff)
        {
            var sh = new RigNode($"shoulder_{side}") { Pivot = new V3(xOff, 1.35, 0) };
            sh.AddMesh(MeshBuilder.Sphere(new V3(xOff, 1.35, 0), 0.045, 8, 5, limbColor), "raw", limbColor);
            sh.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 1.11, 0), 0.036, 0.038, 0.24, 8, limbColor), "raw", limbColor);

            var el = new RigNode($"elbow_{side}") { Pivot = new V3(xOff, 1.11, 0) };
            el.AddMesh(MeshBuilder.Sphere(new V3(xOff, 1.11, 0), 0.036, 8, 5, limbColor), "raw", limbColor);
            el.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.87, 0), 0.030, 0.034, 0.24, 8, limbColor), "raw", limbColor);
            el.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.85, 0), 0.044, 8, 5, headColor), "raw", headColor);
            sh.AddChild(el);
            torso.AddChild(sh);
            return (sh, el);
        }
        var (shL, elL) = MakeArm("l", -0.105);
        var (shR, elR) = MakeArm("r", 0.105);

        // Pernas articuladas
        (RigNode hip, RigNode kn) MakeLeg(string side, double xOff)
        {
            var hip = new RigNode($"hip_{side}") { Pivot = new V3(xOff, 0.84, 0) };
            hip.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.84, 0), 0.048, 8, 5, limbColor), "raw", limbColor);
            hip.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.46, 0), 0.040, 0.044, 0.38, 8, limbColor), "raw", limbColor);

            var kn = new RigNode($"knee_{side}") { Pivot = new V3(xOff, 0.46, 0) };
            kn.AddMesh(MeshBuilder.Sphere(new V3(xOff, 0.46, 0), 0.042, 8, 5, limbColor), "raw", limbColor);
            kn.AddMesh(MeshBuilder.Cylinder(new V3(xOff, 0.07, 0), 0.035, 0.039, 0.39, 8, limbColor), "raw", limbColor);
            kn.AddMesh(MeshBuilder.Box(new V3(xOff, 0.0, 0.05), 0.095, 0.078, 0.21, shoeColor), "raw", shoeColor);
            hip.AddChild(kn);
            pelvis.AddChild(hip);
            return (hip, kn);
        }
        var (hipL, knL) = MakeLeg("l", -0.072);
        var (hipR, knR) = MakeLeg("r", 0.072);

        return new StickmanRig
        {
            Root = root,
            Pelvis = pelvis,
            Torso = torso,
            Head = head,
            ShoulderL = shL,
            ElbowL = elL,
            ShoulderR = shR,
            ElbowR = elR,
            HipL = hipL,
            KneeL = knL,
            HipR = hipR,
            KneeR = knR,
        };
    }

    private static void AnimateStickmanWalk(StickmanRig rig, double worldX, double z, double speed, double t, double phaseOffset, double strideAmp, bool isHero)
    {
        double dirDeg = speed >= 0 ? 90.0 : -90.0;
        double phase = Math.Abs(speed) * t * 3.15 + phaseOffset;

        double sL = Math.Sin(phase);
        double sR = Math.Sin(phase + Math.PI);
        double bounce = 0.042 * Math.Abs(Math.Sin(phase));

        rig.Root.Position = new V3(worldX, 0.0, z);
        rig.Root.RotYDeg = dirDeg;
        rig.Pelvis.Position = new V3(0, bounce, 0);
        rig.Pelvis.RotYDeg = Math.Sin(phase) * 4.5;

        double swingL = sL * 32.0 * strideAmp;
        double swingR = sR * 32.0 * strideAmp;

        rig.HipL.RotXDeg = -swingL;
        rig.HipR.RotXDeg = -swingR;

        double kneeBendL = Math.Max(4.0, (Math.Cos(phase) > 0 ? Math.Cos(phase) * 46.0 : 6.0) * strideAmp);
        double kneeBendR = Math.Max(4.0, (Math.Cos(phase + Math.PI) > 0 ? Math.Cos(phase + Math.PI) * 46.0 : 6.0) * strideAmp);
        rig.KneeL.RotXDeg = kneeBendL;
        rig.KneeR.RotXDeg = kneeBendR;

        rig.Torso.RotXDeg = 5.5;
        rig.Torso.RotYDeg = -Math.Sin(phase) * 7.5;

        rig.ShoulderL.RotXDeg = swingR * 0.85;
        rig.ShoulderR.RotXDeg = swingL * 0.85;
        rig.ElbowL.RotXDeg = -22.0 - 12.0 * Math.Max(0, sR);
        rig.ElbowR.RotXDeg = -22.0 - 12.0 * Math.Max(0, sL);

        if (isHero)
        {
            double lookTraffic = SmoothBump(t, 6.5, 10.5) * -28.0;
            double lookPed = SmoothBump(t, 12.2, 15.2) * 32.0;
            double lookUp = SmoothBump(t, 21.5, 25.5) * -14.0;
            rig.Head.RotYDeg = lookTraffic + lookPed + Math.Sin(t * 0.9) * 5.0;
            rig.Head.RotXDeg = lookUp + 3.0 * Math.Sin(phase * 2.0);

            double wave = SmoothBump(t, 12.8, 14.8);
            if (wave > 0.01)
            {
                rig.ShoulderR.RotXDeg = rig.ShoulderR.RotXDeg + (-118.0 - rig.ShoulderR.RotXDeg) * wave;
                rig.ShoulderR.RotZDeg = wave * (-22.0 + 14.0 * Math.Sin(t * 16.0));
                rig.ElbowR.RotXDeg = rig.ElbowR.RotXDeg + (-45.0 - rig.ElbowR.RotXDeg) * wave;
            }
            else
            {
                rig.ShoulderR.RotZDeg = 0;
            }
        }
        else
        {
            rig.Head.RotYDeg = Math.Sin(t * 0.8 + phaseOffset) * 8.0;
            rig.Head.RotXDeg = 2.0;
            rig.ShoulderR.RotZDeg = 0;
        }
    }

    private static double SmoothBump(double t, double tStart, double tEnd)
    {
        if (t <= tStart || t >= tEnd) return 0.0;
        double u = (t - tStart) / (tEnd - tStart);
        return Math.Sin(u * Math.PI);
    }

    private static double WrapCarX(double baseX, double speed, double t, double camCenterX)
    {
        const double loopLen = 92.0;
        double raw = baseX + speed * t;
        double rel = ((raw - (camCenterX - loopLen * 0.5)) % loopLen + loopLen) % loopLen;
        return (camCenterX - loopLen * 0.5) + rel;
    }

    private static void DrawVideoFrame(SKCanvas c, int frameIdx, double t)
    {
        double heroX = HeroSpeed * t;

        // Câmera contínua Catmull-Rom orbitando ao redor de yaw=PI (lado -Z olhando para +Z)
        // delta > 0 posiciona a câmera um pouco à frente (-X, direita da tela) mostrando 3/4 frontal do Stickman
        double camYaw = Math.PI + Camera3D.Spline(t,
            (0.0,   0.30),
            (7.5,   0.14),
            (15.0, -0.18),
            (22.5, -0.28),
            (30.0,  0.18));
        double camPitch = Camera3D.Spline(t,
            (0.0,  0.11),
            (8.0,  0.13),
            (16.0, 0.16),
            (24.0, 0.10),
            (30.0, 0.12));
        double camDist = Camera3D.Spline(t,
            (0.0,  10.2),
            (8.0,  10.8),
            (16.0, 11.4),
            (24.0, 10.6),
            (30.0, 11.8));
        double lookLeadX = Camera3D.Spline(t,
            (0.0,  -1.15),
            (10.0, -1.35),
            (20.0, -0.85),
            (30.0, -1.25));
        double lookY = Camera3D.Spline(t,
            (0.0,  1.05),
            (15.0, 1.15),
            (30.0, 1.10));

        V3 at = new(heroX + lookLeadX, lookY, 0.35);
        V3 eye = Camera3D.Orbit(at, camYaw, camPitch, camDist);
        var cam = new Cam3D(eye, at, Focal: W * 0.72, Cx: W * 0.5, Cy: H * 0.58);

        // 1) Céu urbano + sol suave
        StageRenderer.DrawWorldBackground(c, W, H, UrbanMorningTheme, t);
        DrawUrbanSunAndClouds(c, t);

        // 2) Rua, calçadas, meio-fio e faixas em perspectiva 3D
        DrawCityRoadSurface(c, cam, heroX);

        // 3) Popula a janela visível de prédios, mobiliário, carros e Stickmen
        _batch.Clear();
        var batch = _batch;
        double minVisX = heroX - 42.0;
        double maxVisX = heroX + 34.0;

        int firstBlock = (int)Math.Floor(minVisX / BlockSpan);
        int lastBlock = (int)Math.Floor(maxVisX / BlockSpan);

        for (int blk = firstBlock; blk <= lastBlock; blk++)
        {
            double bx = blk * BlockSpan;
            foreach (var b in _cityBlock)
            {
                double wx = bx + b.OffsetX;
                if (wx < minVisX - 8.0 || wx > maxVisX + 8.0) continue;
                var rig = _buildings[b.AssetIdx];
                rig.Position = new V3(wx, 0.0, b.Z);
                rig.Scale = new V3(b.ScaleXZ, b.ScaleY, b.ScaleXZ);
                rig.RotYDeg = b.RotY;
                batch.SubmitRig(rig, UrbanMorningTheme, Mat4.Identity);
            }

            foreach (var p in _cityProps)
            {
                double wx = bx + p.OffsetX;
                if (wx < minVisX - 4.0 || wx > maxVisX + 4.0) continue;
                RigNode rig = p.Kind switch
                {
                    0 => _tree,
                    1 => _lamp,
                    _ => _bench,
                };
                rig.Position = new V3(wx, 0.0, p.Z);
                rig.Scale = new V3(p.Scale, p.Scale, p.Scale);
                rig.RotYDeg = p.RotY;
                StageRenderer.DrawEllipticalShadow(c, cam, new V3(wx, 0, p.Z), p.Kind == 0 ? 1.1 : 0.65, p.Kind == 0 ? 1.1 : 0.45, 0.0, 1.0, UrbanMorningTheme.ShadowColor, 0.12f, 0.28f);
                batch.SubmitRig(rig, UrbanMorningTheme, Mat4.Identity);
            }
        }

        // Carros trafegando no fundo + rotação real das rodas
        foreach (var car in _carTraffic)
        {
            double cx = WrapCarX(car.BaseX, car.Speed, t, heroX - 4.0);
            if (cx < minVisX - 5.0 || cx > maxVisX + 5.0) continue;
            var rig = _cars[car.AssetIdx];
            rig.Position = new V3(cx, 0.015 * Math.Sin(t * 9.0 + car.BaseX), car.Z);
            rig.Scale = new V3(car.Scale, car.Scale, car.Scale);
            rig.RotYDeg = car.FacingDeg;
            SpinCarWheels(rig, (Math.Abs(car.Speed) * t / car.WheelRadius) * (180.0 / Math.PI));
            StageRenderer.DrawEllipticalShadow(c, cam, new V3(cx, 0, car.Z), 1.15, 0.68, 0.0, 1.0, UrbanMorningTheme.ShadowColor, 0.20f, 0.40f);
            batch.SubmitRig(rig, UrbanMorningTheme, Mat4.Identity);
        }

        // Outros pedestres Stickman
        foreach (var ped in _peds)
        {
            double px = WrapCarX(ped.BaseX, ped.Speed, t, heroX - 3.0);
            if (px < minVisX - 2.0 || px > maxVisX + 2.0) continue;
            AnimateStickmanWalk(ped.Rig, px, ped.Z, ped.Speed, t, ped.PhaseOffset, ped.StrideAmp, isHero: false);
            StageRenderer.DrawEllipticalShadow(c, cam, new V3(px, 0, ped.Z), 0.36, 0.32, 0.0, 1.0, UrbanMorningTheme.ShadowColor, 0.16f, 0.34f);
            batch.SubmitRig(ped.Rig.Root, UrbanMorningTheme, Mat4.Identity);
        }

        // Protagonista Stickman em destaque
        AnimateStickmanWalk(_hero, heroX, -2.20, HeroSpeed, t, phaseOffset: 0.0, strideAmp: 1.0, isHero: true);
        StageRenderer.DrawEllipticalShadow(c, cam, new V3(heroX, 0, -2.20), 0.42, 0.35, 0.0, 1.0, UrbanMorningTheme.ShadowColor, 0.22f, 0.42f);
        batch.SubmitRig(_hero.Root, UrbanMorningTheme, Mat4.Identity);

        batch.Render(c, cam, UrbanMorningTheme);
    }

    private static void SpinCarWheels(RigNode carRoot, double angleDeg)
    {
        foreach (var ch in carRoot.Children)
        {
            if (ch.Name.StartsWith("wheel", StringComparison.OrdinalIgnoreCase))
                ch.RotXDeg = angleDeg;
        }
    }

    private static void DrawUrbanSunAndClouds(SKCanvas c, double t)
    {
        using var sunPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(W * 0.82f, H * 0.16f), 260f,
                new[] { new SKColor(255, 250, 224, 175), new SKColor(255, 240, 195, 45), new SKColor(255, 240, 195, 0) },
                new[] { 0f, 0.42f, 1f }, SKShaderTileMode.Clamp),
        };
        c.DrawCircle(W * 0.82f, H * 0.16f, 260f, sunPaint);

        using var cloudP = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 115) };
        for (int i = 0; i < 4; i++)
        {
            float cx = (float)(((W * 1.3 + i * 480.0 - t * (12.0 + i * 2.5)) % (W * 1.3)) - 180.0);
            float cy = 95f + (i % 2) * 55f;
            c.DrawOval(cx, cy, 130f, 28f, cloudP);
            c.DrawOval(cx - 55f, cy + 8f, 75f, 22f, cloudP);
            c.DrawOval(cx + 60f, cy + 10f, 80f, 20f, cloudP);
        }
    }

    private static void DrawCityRoadSurface(SKCanvas c, in Cam3D cam, double heroX)
    {
        Cam3D camLocal = cam;
        double x0 = heroX - 48.0;
        double x1 = heroX + 40.0;

        void DrawStrip(double zA, double zB, SKColor col, double y = 0.0)
        {
            const int segs = 14;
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
                path.MoveTo(p0.X, p0.Y);
                path.LineTo(p1.X, p1.Y);
                path.LineTo(p2.X, p2.Y);
                path.LineTo(p3.X, p3.Y);
                path.Close();
                c.DrawPath(path, p);
            }
        }

        // Fundo de quarteirão sob os prédios (nivelado em y=0 para encostar perfeitamente na base das fachadas)
        DrawStrip(7.4, 28.0, SKColor.Parse("#b8c0cc"), y: -0.002);
        // Calçada oposta
        DrawStrip(4.3, 7.4, SKColor.Parse("#d8d2c7"), y: 0.0);
        // Asfalto da avenida (2 faixas)
        DrawStrip(-1.25, 4.3, SKColor.Parse("#334155"), y: -0.005);
        // Meio-fio sutil (borda da calçada principal)
        DrawStrip(-1.38, -1.25, SKColor.Parse("#94a3b8"), y: 0.004);
        // Calçada principal onde o Stickman caminha
        DrawStrip(-6.0, -1.38, SKColor.Parse("#e5dfd3"), y: 0.0);

        double step = 3.0;
        double startGrid = Math.Floor(x0 / step) * step;
        using var jointP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = new SKColor(120, 113, 108, 70) };
        using var dashP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColor.Parse("#facc15") };
        using var zebraP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(248, 250, 252, 225) };

        for (double gx = startGrid; gx <= x1; gx += step)
        {
            // Junta da calçada principal
            var j0 = Camera3D.Project(cam, new V3(gx, 0.002, -5.6));
            var j1 = Camera3D.Project(cam, new V3(gx, 0.002, -1.38));
            if (j0.Visible && j1.Visible)
                c.DrawLine(j0.X, j0.Y, j1.X, j1.Y, jointP);

            // Faixa tracejada amarela no meio da pista
            var d0 = Camera3D.Project(cam, new V3(gx + 0.3, 0.0, 1.56));
            var d1 = Camera3D.Project(cam, new V3(gx + 1.85, 0.0, 1.56));
            var d2 = Camera3D.Project(cam, new V3(gx + 1.85, 0.0, 1.72));
            var d3 = Camera3D.Project(cam, new V3(gx + 0.3, 0.0, 1.72));
            if (d0.Visible && d1.Visible && d2.Visible && d3.Visible)
            {
                using var dp = new SKPath();
                dp.MoveTo(d0.X, d0.Y); dp.LineTo(d1.X, d1.Y); dp.LineTo(d2.X, d2.Y); dp.LineTo(d3.X, d3.Y); dp.Close();
                c.DrawPath(dp, dashP);
            }

            // Faixa de pedestres a cada 24m
            if (Math.Abs((gx % 24.0 + 24.0) % 24.0) < 0.01)
            {
                for (int b = 0; b < 5; b++)
                {
                    double zb0 = -0.8 + b * 1.0;
                    double zb1 = zb0 + 0.52;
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
