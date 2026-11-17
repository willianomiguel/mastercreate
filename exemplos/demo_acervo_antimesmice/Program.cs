using System.Diagnostics;
using SkiaSharp;
using MasterCreateGpuHost;

namespace DemoAcervo;

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double DurationSec = 12.0;

    private static SKTypeface _tfBold = null!;
    private static SKTypeface _tfReg = null!;

    private static RigNode _heli = null!;
    private static RigNode _rocket = null!;
    private static RigNode _gears = null!;
    private static RigNode _wrench = null!;
    private static RigNode _sub = null!;
    private static RigNode _sat = null!;
    private static RigNode _robot = null!;

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        string acervoDir = @"D:\Desktop\MASTER CREATE\acervo";
        string fontBold = @"D:\Desktop\MASTER CREATE\motor\csharp_master\fonts\montserrat-v31-latin_latin-ext-800.ttf";
        string fontReg = @"D:\Desktop\MASTER CREATE\motor\csharp_master\fonts\inter-v20-latin_latin-ext-700.ttf";
        _tfBold = File.Exists(fontBold) ? SKTypeface.FromFile(fontBold) : SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        _tfReg = File.Exists(fontReg) ? SKTypeface.FromFile(fontReg) : SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal);

        var swInit = Stopwatch.StartNew();
        _heli = AcervoRigs.CreateHelicopter(1.15);
        _rocket = AcervoRigs.CreateRocket(0.95);
        _gears = AcervoRigs.CreateSvgGearAssembly(1.0);
        _wrench = MeshAssetIO.LoadM3dJson(Path.Combine(acervoDir, "modelos", "engenharia", "chave_tecnica.m3d.json"));
        _wrench.Position = new V3(1.15, 0.25, 0.25);
        _wrench.Scale = new V3(1.15, 1.15, 1.15);
        _sub = AcervoRigs.CreateSubmarine(1.15);
        _sat = MeshAssetIO.LoadM3dJson(Path.Combine(acervoDir, "modelos", "veiculos", "satelite_orbital.m3d.json"));
        _sat.Position = new V3(0, 0.72, 0);
        _sat.Scale = new V3(1.65, 1.65, 1.65);
        _robot = AcervoRigs.CreateRobot(1.18);
        swInit.Stop();
        Console.WriteLine($"[Acervo 3D] 7 Rigs/Assets carregados em {swInit.Elapsed.TotalMilliseconds:F1} ms!");

        // 1. Gera prancha comparativa 3x2 com os 6 Mundos x 6 Modelos x 6 Pisos x 4 Estilos
        string pranchaPath = Path.Combine(outDir, "prancha_6_mundos.png");
        RenderContactSheet(pranchaPath);
        Console.WriteLine($"[OK] Prancha 6 Mundos -> {pranchaPath}");

        // 2. Renderiza vídeo 12s 1080p60 na GPU GTX 1660 (4x MSAA + h264_nvenc)
        string mp4Path = Path.Combine(outDir, "demo_acervo_antimesmice_12s.mp4");
        GpuVideoHost.Render(mp4Path, null, W, H, FPS, DurationSec, DrawVideoFrame);

        // 3. Salva 3 quadros-chave para inspeção visual
        SaveSingleFrame(Path.Combine(outDir, "frame_01_blueprint.png"), 60);
        SaveSingleFrame(Path.Combine(outDir, "frame_02_maquete.png"), 180);
        SaveSingleFrame(Path.Combine(outDir, "frame_03_oceano.png"), 420);
        return 0;
    }

    private static void AnimateAndDrawWorld(SKCanvas c, int worldIdx, int w, int h, double localT, double globalT, bool drawLabels)
    {
        var theme = WorldThemes.All[worldIdx % WorldThemes.All.Length];
        StageRenderer.DrawWorldBackground(c, w, h, theme, globalT);

        // Câmera orbital suave própria de cada mundo (3/4 heroico)
        double yaw = -0.78 + globalT * 0.45 + worldIdx * 0.25;
        double pitch = worldIdx switch
        {
            0 => 0.28,
            1 => 0.34,
            2 => 0.32,
            3 => 0.24,
            4 => 0.30,
            _ => 0.26,
        };
        double dist = worldIdx == 1 ? 5.1 : (worldIdx == 4 ? 4.7 : 4.4);
        V3 at = new(0, 0.92, 0);
        V3 eye = Camera3D.Orbit(at, yaw, pitch, dist);
        var cam = new Cam3D(eye, at, Focal: w * 0.72, Cx: w * 0.5, Cy: h * 0.55);

        StageRenderer.DrawWorldFloor(c, cam, theme, globalT, radiusMeters: 4.8);

        var batch = new Scene3DBatch();

        switch (worldIdx)
        {
            case 0: // Blueprint Claro + Helicóptero Articulado
            {
                double hoverY = 0.22 + 0.08 * Math.Sin(globalT * 2.6);
                _heli.Position = new V3(0, hoverY, 0);
                _heli.RotXDeg = 4.5 * Math.Sin(globalT * 1.4);
                _heli.Find("rotor_principal")!.RotYDeg = globalT * 520.0;
                _heli.Find("rotor_cauda")!.RotXDeg = globalT * 840.0;
                StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 0.85, 1.25, hoverY, 1.2, theme.ShadowColor, 0.10f, 0.34f);
                batch.SubmitRig(_heli, theme, Mat4.Identity);
                break;
            }
            case 1: // Maquete Editorial + Foguete Lathe com pernas abrindo
            {
                double p = Math.Clamp(localT / 1.4, 0.0, 1.0);
                double lift = (1.0 - Moves.EaseOut(p)) * 1.15;
                _rocket.Position = new V3(0, lift, 0);
                double legOpen = Moves.EaseOut(Math.Clamp((localT - 0.15) / 0.85, 0.0, 1.0));
                double legDeg = -45.0 * (1.0 - legOpen);
                for (int i = 0; i < 4; i++) _rocket.Find($"perna_{i}")!.RotXDeg = legDeg;
                var flame = _rocket.Find("chama")!;
                flame.Scale = new V3(1, Math.Max(0.05, (1.0 - p) * (0.9 + 0.2 * Math.Sin(globalT * 35.0))), 1);
                flame.Visible = p < 0.94;
                StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 0.72, 0.72, lift, 1.2, theme.ShadowColor, 0.10f, 0.36f);
                batch.SubmitRig(_rocket, theme, Mat4.Identity);
                break;
            }
            case 2: // Industrial Forja + Engrenagens + Chave SVG 3D
            {
                _gears.Find("engrenagem_maior")!.RotZDeg = globalT * 55.0;
                _gears.Find("engrenagem_menor")!.RotZDeg = -globalT * 55.0 * (12.0 / 8.0);
                _gears.Find("icone_svg")!.RotYDeg = Math.Sin(globalT * 2.0) * 18.0;
                _wrench.RotYDeg = globalT * 45.0;
                _wrench.RotZDeg = -18.0 + 8.0 * Math.Sin(globalT * 2.2);
                StageRenderer.DrawEllipticalShadow(c, cam, new V3(0.25, 0.0, 0.1), 1.25, 0.60, 0.15, 1.0, theme.ShadowColor, 0.18f, 0.45f);
                batch.SubmitRig(_gears, theme, Mat4.Identity);
                batch.SubmitRig(_wrench, theme, Mat4.Identity);
                break;
            }
            case 3: // Oceano Abissal + Submarino com hélice giratória
            {
                double bob = 0.14 + 0.07 * Math.Sin(globalT * 2.1);
                _sub.Position = new V3(0, bob, 0);
                _sub.RotXDeg = 3.5 * Math.Cos(globalT * 2.1);
                _sub.Find("helice")!.RotZDeg = globalT * 480.0;
                _sub.Find("periscopio")!.RotYDeg = 32.0 * Math.Sin(globalT * 1.5);
                StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 0.65, 1.25, bob, 1.0, theme.ShadowColor, 0.12f, 0.34f);
                batch.SubmitRig(_sub, theme, Mat4.Identity);
                break;
            }
            case 4: // Cosmos Deep + Satélite .OBJ importado em órbita
            {
                _sat.Position = new V3(0, 0.78 + 0.08 * Math.Sin(globalT * 2.0), 0);
                _sat.RotYDeg = globalT * 36.0;
                _sat.RotZDeg = 12.0 * Math.Sin(globalT * 1.2);
                StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 1.35, 0.60, 0.78, 1.2, theme.ShadowColor, 0.12f, 0.30f);
                batch.SubmitRig(_sat, theme, Mat4.Identity);
                break;
            }
            case 5: // Estúdio Pastel + Robô Articulado acenando
            {
                double walk = Math.Sin(globalT * 4.5);
                _robot.Position = new V3(0, 0.03 * Math.Abs(walk), 0);
                _robot.Find("cabeca")!.RotYDeg = 18.0 * Math.Sin(globalT * 2.2);
                _robot.Find("braco_dir")!.RotZDeg = 135.0 + 18.0 * Math.Sin(globalT * 6.0);
                _robot.Find("braco_esq")!.RotXDeg = 22.0 * walk;
                _robot.Find("perna_esq")!.RotXDeg = -14.0 * walk;
                _robot.Find("perna_dir")!.RotXDeg = 14.0 * walk;
                StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 0.56, 0.48, 0.05, 1.0, theme.ShadowColor, 0.18f, 0.34f);
                batch.SubmitRig(_robot, theme, Mat4.Identity);
                break;
            }
        }

        batch.Render(c, cam, theme);

        if (drawLabels)
        {
            float scale = w / 1920f;
            string tag = $"TEMA {worldIdx + 1}/6 · {theme.Id.ToUpperInvariant()} · {theme.Floor} · {theme.Style}";
            using var tagP = new SKPaint { Typeface = _tfBold, TextSize = Math.Max(11.5f, 21f * scale), Color = theme.Accent, IsAntialias = true };
            using var titleP = new SKPaint { Typeface = _tfBold, TextSize = Math.Max(18f, 42f * scale), Color = theme.TextPrimary, IsAntialias = true };
            using var subP = new SKPaint { Typeface = _tfReg, TextSize = Math.Max(11f, 22f * scale), Color = theme.TextMuted, IsAntialias = true };

            float pad = w * 0.042f;
            float kickerY = pad + tagP.TextSize;
            float titleY = kickerY + titleP.TextSize * 1.18f;
            c.DrawText(tag, pad, kickerY, tagP);
            c.DrawText(theme.DisplayName, pad, titleY, titleP);
            string modelName = worldIdx switch
            {
                0 => "Rig Paramétrico: Helicóptero (Lathe + SweepTube + Pivôs Rotores)",
                1 => "Rig Paramétrico: Foguete Orbital (Lathe + Pernas Articuláveis)",
                2 => "SVG->3D + Engrenagem (Ear-Clipping Triangulation automática)",
                3 => "Rig Paramétrico: Submarino (Lathe + Hélice + Periscópio)",
                4 => "Importador .OBJ -> .M3D.JSON: Satélite Multi-Material",
                _ => "Rig Humanoide: 6 Pivôs Nomeados (Cabeça, Braços, Pernas)",
            };
            c.DrawText(modelName, pad, h - pad * 0.52f, subP);
        }
    }

    private static void RenderContactSheet(string outPng)
    {
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info)!;
        var c = surface.Canvas;
        c.Clear(SKColors.Black);

        int cellW = W / 3;
        int cellH = H / 2;

        for (int i = 0; i < 6; i++)
        {
            int col = i % 3;
            int row = i / 3;
            using var subSurf = SKSurface.Create(new SKImageInfo(cellW, cellH, SKColorType.Bgra8888, SKAlphaType.Premul))!;
            AnimateAndDrawWorld(subSurf.Canvas, i, cellW, cellH, localT: 1.15, globalT: 1.15 + i * 0.7, drawLabels: true);
            using var img = subSurf.Snapshot();
            c.DrawImage(img, col * cellW, row * cellH);

            using var bd = new SKPaint { Color = new SKColor(255, 255, 255, 40), Style = SKPaintStyle.Stroke, StrokeWidth = 2f };
            c.DrawRect(new SKRect(col * cellW, row * cellH, (col + 1) * cellW, (row + 1) * cellH), bd);
        }

        using var snap = surface.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 95);
        using var fs = File.OpenWrite(outPng);
        data.SaveTo(fs);
    }

    private static void DrawVideoFrame(SKCanvas c, int frameIdx, double t)
    {
        // 6 mundos de 2.0s cada = 12.0s com transição wipe suave de 0.24s entre mundos
        double segDur = 2.0;
        int worldIdx = Math.Clamp((int)(t / segDur), 0, 5);
        double localT = t - worldIdx * segDur;

        AnimateAndDrawWorld(c, worldIdx, W, H, localT, t, drawLabels: true);

        // Barra de progresso discreta
        var theme = WorldThemes.All[worldIdx];
        using var bgB = new SKPaint { Color = theme.TextMuted.WithAlpha(45) };
        using var fgB = new SKPaint { Color = theme.Accent };
        c.DrawRect(new SKRect(0, H - 6, W, H), bgB);
        c.DrawRect(new SKRect(0, H - 6, (float)(W * (t / DurationSec)), H), fgB);
    }

    private static void SaveSingleFrame(string path, int frameIdx)
    {
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surf = SKSurface.Create(info)!;
        DrawVideoFrame(surf.Canvas, frameIdx, frameIdx / (double)FPS);
        using var snap = surf.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 92);
        using var fs = File.OpenWrite(path);
        data.SaveTo(fs);
    }
}
