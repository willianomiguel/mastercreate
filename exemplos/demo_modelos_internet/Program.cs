using System;
using System.Diagnostics;
using System.IO;
using MasterCreateGpuHost;
using SkiaSharp;

namespace DemoInternet;

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double DurationSec = 9.0;

    private static SKTypeface _tfBold = null!;
    private static SKTypeface _tfReg = null!;

    private sealed record CardItem(
        string Title,
        string SourceBadge,
        string FilePath,
        WorldTheme Theme,
        double TargetScale,
        double CamDist,
        double CamPitch);

    private static CardItem[] _items = Array.Empty<CardItem>();
    private static RigNode[] _rigs = Array.Empty<RigNode>();

    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        Directory.CreateDirectory(outDir);
        string masterRoot = @"D:\Desktop\MASTER CREATE";
        string acervoRoot = Path.Combine(masterRoot, "acervo", "modelos");

        string fontBold = Path.Combine(masterRoot, "motor", "csharp_master", "fonts", "montserrat-v31-latin_latin-ext-800.ttf");
        string fontReg = Path.Combine(masterRoot, "motor", "csharp_master", "fonts", "inter-v20-latin_latin-ext-700.ttf");
        _tfBold = File.Exists(fontBold) ? SKTypeface.FromFile(fontBold) : SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        _tfReg = File.Exists(fontReg) ? SKTypeface.FromFile(fontReg) : SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal);

        _items = new[]
        {
            new CardItem(
                "Kenney Sedan Sports (CC0)",
                "shorepine/kenney · .glb + colormap.png · 840 faces",
                Path.Combine(acervoRoot, "veiculos", "kenney_sedan_sports.m3d.json"),
                WorldThemes.EstudioPastel, 1.30, 4.1, 0.30),
            new CardItem(
                "Quaternius Fox (CC0)",
                "trebeljahr/quaternius-showcase · .glb · 876 faces",
                Path.Combine(acervoRoot, "personagens", "quaternius_raposa.m3d.json"),
                WorldThemes.MaqueteEditorial, 1.15, 3.8, 0.30),
            new CardItem(
                "NASA Ingenuity Mars Helicopter",
                "nasa/NASA-3D-Resources · Draco .glb dizimado · 836 faces",
                Path.Combine(acervoRoot, "veiculos", "nasa_ingenuity.m3d.json"),
                WorldThemes.IndustrialForja, 1.10, 3.9, 0.32),
            new CardItem(
                "ToxSam Park Bench (CC0)",
                "ToxSam/open-source-3D-assets · .glb sem BlackOutline · 236 faces",
                Path.Combine(acervoRoot, "objetos", "toxsam_banco_parque.m3d.json"),
                WorldThemes.BlueprintClaro, 0.72, 4.2, 0.34),
            new CardItem(
                "Poly Haven Barrel 02 (CC0)",
                "api.polyhaven.com · .gltf 1k + jpg dizimado · 598 faces",
                Path.Combine(acervoRoot, "objetos", "polyhaven_barril.m3d.json"),
                WorldThemes.OceanoAbissal, 1.10, 3.7, 0.28),
            new CardItem(
                "Bootstrap Icon Rocket 3D (MIT)",
                "twbs/icons · rocket-takeoff-fill.svg extrudado · 223 faces",
                Path.Combine(acervoRoot, "engenharia", "svg_foguete_icone.m3d.json"),
                WorldThemes.CosmosDeep, 1.05, 3.6, 0.26),
        };

        var sw = Stopwatch.StartNew();
        _rigs = new RigNode[_items.Length];
        for (int i = 0; i < _items.Length; i++)
        {
            _rigs[i] = MeshAssetIO.LoadM3dJson(_items[i].FilePath);
            _rigs[i].Scale = new V3(_items[i].TargetScale, _items[i].TargetScale, _items[i].TargetScale);
        }
        sw.Stop();
        Console.WriteLine($"[Acervo Internet] {_items.Length} modelos reais carregados em {sw.Elapsed.TotalMilliseconds:F1} ms");

        string pranchaPath = Path.Combine(outDir, "prancha_6_fontes_internet.png");
        RenderContactSheet(pranchaPath);
        Console.WriteLine($"[OK] Prancha 6 fontes salva: {pranchaPath}");

        string mp4Path = Path.Combine(outDir, "demo_modelos_internet_9s.mp4");
        GpuVideoHost.Render(mp4Path, null, W, H, FPS, DurationSec, DrawVideoFrame);
        return 0;
    }

    private static void DrawTile(SKCanvas c, int idx, int w, int h, double t)
    {
        var it = _items[idx];
        var rig = _rigs[idx];
        StageRenderer.DrawWorldBackground(c, w, h, it.Theme, t);

        V3 at = new(0, 0.58, 0);
        V3 eye = Camera3D.Orbit(at, -0.75 + t * 0.55, it.CamPitch, it.CamDist);
        var cam = new Cam3D(eye, at, Focal: w * 0.78, Cx: w * 0.5, Cy: h * 0.56);

        StageRenderer.DrawWorldFloor(c, cam, it.Theme, t, radiusMeters: 3.2);
        StageRenderer.DrawEllipticalShadow(c, cam, V3.Zero, 0.72, 0.72, 0.0, 1.0, it.Theme.ShadowColor, 0.14f, 0.38f);

        rig.Position = V3.Zero;
        rig.RotYDeg = -25.0 + t * 42.0;

        var batch = new Scene3DBatch();
        batch.SubmitRig(rig, it.Theme, Mat4.Identity);
        batch.Render(c, cam, it.Theme);

        float scale = w / 640f;
        using var tPaint = new SKPaint { Typeface = _tfBold, TextSize = 20f * scale, Color = it.Theme.TextPrimary, IsAntialias = true };
        using var sPaint = new SKPaint { Typeface = _tfReg, TextSize = 13f * scale, Color = it.Theme.TextMuted, IsAntialias = true };
        c.DrawText(it.Title, 22f * scale, 34f * scale, tPaint);
        c.DrawText(it.SourceBadge, 22f * scale, 56f * scale, sPaint);
    }

    private static void RenderContactSheet(string outPng)
    {
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info)!;
        var c = surface.Canvas;
        c.Clear(SKColors.Black);

        int cw = W / 3;
        int ch = H / 2;
        for (int i = 0; i < 6; i++)
        {
            using var sub = SKSurface.Create(new SKImageInfo(cw, ch, SKColorType.Bgra8888, SKAlphaType.Premul))!;
            DrawTile(sub.Canvas, i, cw, ch, t: 0.45);
            using var img = sub.Snapshot();
            c.DrawImage(img, (i % 3) * cw, (i / 3) * ch);
            using var bd = new SKPaint { Color = new SKColor(255, 255, 255, 45), Style = SKPaintStyle.Stroke, StrokeWidth = 2f };
            c.DrawRect(new SKRect((i % 3) * cw, (i / 3) * ch, (i % 3 + 1) * cw, (i / 3 + 1) * ch), bd);
        }

        using var snap = surface.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 95);
        using var fs = File.OpenWrite(outPng);
        data.SaveTo(fs);
    }

    private static void DrawVideoFrame(SKCanvas c, int frameIdx, double t)
    {
        int pairIdx = Math.Clamp((int)(t / (DurationSec / 3.0)), 0, 2);
        var left = _items[pairIdx * 2];
        var right = _items[pairIdx * 2 + 1];
        var theme = left.Theme;

        StageRenderer.DrawWorldBackground(c, W, H, theme, t);

        V3 at = new(0, 0.72, 0);
        V3 eye = Camera3D.Orbit(at, -0.30 + t * 0.28, 0.28, 5.2);
        var cam = new Cam3D(eye, at, Focal: W * 0.72, Cx: W * 0.5, Cy: H * 0.56);

        StageRenderer.DrawWorldFloor(c, cam, theme, t, radiusMeters: 5.5);
        StageRenderer.DrawEllipticalShadow(c, cam, new V3(-1.35, 0, 0), 0.78, 0.78, 0.0, 1.0, theme.ShadowColor, 0.14f, 0.36f);
        StageRenderer.DrawEllipticalShadow(c, cam, new V3(1.35, 0, 0), 0.78, 0.78, 0.0, 1.0, theme.ShadowColor, 0.14f, 0.36f);

        var rL = _rigs[pairIdx * 2];
        rL.Position = new V3(-1.35, 0, 0);
        rL.RotYDeg = -20.0 + t * 50.0;

        var rR = _rigs[pairIdx * 2 + 1];
        rR.Position = new V3(1.35, 0, 0);
        rR.RotYDeg = 20.0 + t * 50.0;

        var batch = new Scene3DBatch();
        batch.SubmitRig(rL, theme, Mat4.Identity);
        batch.SubmitRig(rR, theme, Mat4.Identity);
        batch.Render(c, cam, theme);

        using var hPaint = new SKPaint { Typeface = _tfBold, TextSize = 36f, Color = theme.TextPrimary, IsAntialias = true };
        using var sPaint = new SKPaint { Typeface = _tfReg, TextSize = 20f, Color = theme.TextMuted, IsAntialias = true };
        using var tagP = new SKPaint { Typeface = _tfBold, TextSize = 22f, Color = theme.Accent, IsAntialias = true };
        c.DrawText("ACERVO EXTERNO CC0 / DOMÍNIO PÚBLICO · 6 FONTES REAIS NA GPU", 64, 58, tagP);
        c.DrawText($"Tema: {theme.DisplayName}  ({theme.Style})", 64, 102, hPaint);
        c.DrawText(left.Title, 180, H - 105, hPaint);
        c.DrawText(left.SourceBadge, 180, H - 72, sPaint);
        c.DrawText(right.Title, W * 0.54f, H - 105, hPaint);
        c.DrawText(right.SourceBadge, W * 0.54f, H - 72, sPaint);
    }
}
