using SkiaSharp;
using MasterCreateGpuHost;

namespace TesteAbShowhow;

internal static class Program
{
    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double DurationSec = 10.0;

    private static WordTimeline _tl = null!;
    private static SKTypeface _tfBold = null!;
    private static SKTypeface _tfMono = null!;

    // Frames exatos extraídos de palavras.json via Cue("palavra")
    private static double _fSolto;
    private static double _fBloco;
    private static double _fAcelera;
    private static double _fGravidade;
    private static double _fImpacto;
    private static double _fToque;
    private static double _fCamera;
    private static double _fOrbita;
    private static double _fOnda;
    private static double _fEnergia;

    public static int Main(string[] args)
    {
        string baseDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        string audioWav = Path.Combine(baseDir, "mix_master.wav");
        string palavrasJson = Path.Combine(baseDir, "palavras.json");

        string fontBoldPath = @"D:\Desktop\MASTER CREATE\motor\csharp_master\fonts\montserrat-v31-latin_latin-ext-800.ttf";
        string fontRegPath = @"D:\Desktop\MASTER CREATE\motor\csharp_master\fonts\inter-v20-latin_latin-ext-700.ttf";
        _tfBold = File.Exists(fontBoldPath) ? SKTypeface.FromFile(fontBoldPath) : SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        _tfMono = File.Exists(fontRegPath) ? SKTypeface.FromFile(fontRegPath) : SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold);

        _tl = WordTimeline.Load(palavrasJson, FPS);
        _fSolto     = _tl.Cue("solto", fallbackSec: 0.32);
        _fBloco     = _tl.Cue("bloco", fallbackSec: 1.85);
        _fAcelera   = _tl.Cue("acelera", fallbackSec: 2.61);
        _fGravidade = _tl.Cue("gravidade", fallbackSec: 3.21);
        _fImpacto   = _tl.Cue("impacto", fallbackSec: 3.95);
        _fToque     = _tl.Cue("toque", fallbackSec: 5.35);
        _fCamera    = _tl.Cue("camera", fallbackSec: 6.41);
        _fOrbita    = _tl.Cue("orbita", fallbackSec: 6.78);
        _fOnda      = _tl.Cue("onda", fallbackSec: 7.74);
        _fEnergia   = _tl.Cue("energia", fallbackSec: 8.13);

        Console.WriteLine($"[Cues Carregados] Solto={_fSolto:F0}f | Acelera={_fAcelera:F0}f | Impacto={_fImpacto:F0}f ({_fImpacto/FPS:F2}s) | Orbita={_fOrbita:F0}f ({_fOrbita/FPS:F2}s) | Onda={_fOnda:F0}f");

        string mp4Antes = Path.Combine(baseDir, "antes_2d_fixo_10s.mp4");
        string mp4Depois = Path.Combine(baseDir, "depois_showhow_3d_10s.mp4");

        Console.WriteLine("\n>>> Renderizando [1/2] ANTES (2D chapado, tempos fixos chutados e corte seco)...");
        GpuVideoHost.Render(mp4Antes, audioWav, W, H, FPS, DurationSec, DrawAntes2D);

        Console.WriteLine("\n>>> Renderizando [2/2] DEPOIS (ShowhowEngine: Pinhole 3D + Spline + Cue por Palavra + Queda Real)...");
        GpuVideoHost.Render(mp4Depois, audioWav, W, H, FPS, DurationSec, DrawDepoisShowhow3D);

        return 0;
    }

    // =========================================================================
    // VÍDEO 1: ANTES — 2D chapado, tempos chutados (desalinhados da fala),
    // corte seco brusco no meio (t = 5.0s) e transição espremida em 6 frames.
    // =========================================================================
    private static void DrawAntes2D(SKCanvas c, int frameIdx, double t)
    {
        if (t < 5.0)
        {
            // Cena 1 chapada: fundo azul escuro estático
            c.Clear(new SKColor(11, 17, 30));

            using var floorPaint = new SKPaint { Color = new SKColor(55, 75, 110), StrokeWidth = 4f, IsAntialias = true };
            c.DrawLine(180, 830, 1740, 830, floorPaint);

            // Queda linear/cúbica chutada de 0.4s a 2.6s (bate 1,35s ANTES da palavra "impacto"!)
            double pQueda = Math.Clamp((t - 0.4) / 2.2, 0.0, 1.0);
            float boxSize = 180f;
            float yTop = (float)(180.0 + (830.0 - boxSize - 180.0) * pQueda);

            using var boxFill = new SKPaint { Color = new SKColor(92, 118, 156), Style = SKPaintStyle.Fill, IsAntialias = true };
            using var boxStroke = new SKPaint { Color = new SKColor(170, 200, 240), Style = SKPaintStyle.Stroke, StrokeWidth = 3f, IsAntialias = true };
            var rect = new SKRect(W * 0.5f - boxSize * 0.5f, yTop, W * 0.5f + boxSize * 0.5f, yTop + boxSize);
            c.DrawRect(rect, boxFill);
            c.DrawRect(rect, boxStroke);

            using var titlePaint = new SKPaint { Typeface = _tfBold, TextSize = 38f, Color = new SKColor(215, 226, 245), IsAntialias = true };
            c.DrawText("MODO ANTIGO: CÂMERA 2D ESTÁTICA (TEMPO CHUTADO)", 120, 100, titlePaint);

            using var subPaint = new SKPaint { Typeface = _tfMono, TextSize = 26f, Color = new SKColor(255, 135, 115), IsAntialias = true };
            string aviso = t >= 2.6 && t < 3.95
                ? $"[DESALINHADO] Já bateu em 2.60s, mas a voz só diz 'IMPACTO' em 3.95s! (t={t:F2}s)"
                : $"Vista chapada sem perspectiva 3D | t = {t:F2}s";
            c.DrawText(aviso, 120, 148, subPaint);
        }
        else
        {
            // CORTE SECO BRUSCO em t = 5.00s para outra tela + chicote espremido em 6 frames!
            c.Clear(new SKColor(24, 30, 48));
            double pSnap = Math.Clamp((t - 5.0) / 0.10, 0.0, 1.0); // 6 frames apenas -> transição espremida!
            float scale = (float)(0.25 + 0.75 * pSnap);

            c.Save();
            c.Translate(W * 0.5f, H * 0.52f);
            c.Scale(scale);

            // "Onda" 2D chapada vista de cima após corte duro
            for (int r = 1; r <= 3; r++)
            {
                float rad = (float)(130 * r + ((t - 5.0) * 95.0) % 160.0);
                using var ringP = new SKPaint
                {
                    Color = new SKColor(80, 195, 255, (byte)Math.Clamp(190 - r * 45, 30, 200)),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 4f,
                    IsAntialias = true,
                };
                c.DrawCircle(0, 0, rad, ringP);
            }

            using var topFill = new SKPaint { Color = new SKColor(70, 140, 195), Style = SKPaintStyle.Fill, IsAntialias = true };
            c.DrawRect(new SKRect(-110, -110, 110, 110), topFill);
            c.Restore();

            using var titlePaint = new SKPaint { Typeface = _tfBold, TextSize = 38f, Color = new SKColor(235, 240, 250), IsAntialias = true };
            c.DrawText("CORTE SECO EM 5.00s -> 'VISTA DE CIMA' 2D CHAPADA", 120, 100, titlePaint);
            using var subPaint = new SKPaint { Typeface = _tfMono, TextSize = 26f, Color = new SKColor(255, 145, 120), IsAntialias = true };
            c.DrawText("Sem continuidade espacial (CUT + zoom espremido em 6 frames)", 120, 148, subPaint);
        }
    }

    // =========================================================================
    // VÍDEO 2: DEPOIS — Mundo 3D Contínuo (ShowhowEngine.cs):
    // - Câmera Pinhole 3D + Órbita Catmull-Rom (Spline ponderado por frames)
    // - Queda Livre Reversa (9,81 m/s²) pousando CRAVADO no frame de Cue("impacto")
    // - Sombra de contato física + Traçado de arestas + Onda 3D em Cue("onda")
    // =========================================================================
    private static void DrawDepoisShowhow3D(SKCanvas c, int frameIdx, double t)
    {
        double f = frameIdx;

        // Fundo espacial profundo com gradiente radial suave (rápido na GPU, zero CreateBlur!)
        c.Clear(new SKColor(7, 11, 20));
        using (var bgPaint = new SKPaint())
        using (var shader = SKShader.CreateRadialGradient(
            new SKPoint(W * 0.5f, H * 0.45f),
            980f,
            new[] { new SKColor(18, 30, 54), new SKColor(7, 11, 20) },
            null,
            SKShaderTileMode.Clamp))
        {
            bgPaint.Shader = shader;
            c.DrawRect(new SKRect(0, 0, W, H), bgPaint);
        }

        // Física Reversa Real (g = 9,81 m/s²):
        // Parte do repouso no frame exato de Cue("solto") (~frame 19) ou janela de queda calibrada:
        // De fStart = _fImpacto - 88 (~2.48s, logo antes de "acelera", altura = 10.55m) ou fStart = _fSolto?
        // Vamos soltar em fRelease = _fImpacto - 78 (altura inicial real = 0.5 * (9.81/3600) * 78^2 = 8.29 m!)
        // Antes de fRelease, garras magnéticas seguram o bloco no alto da torre e abrem em Cue("solto") -> queda real!
        // Melhor ainda: se usarmos g = 9.81 m/s² partindo exatamente de _fAcelera - 22 (frame 135, "titânio", 102 frames de queda = 14.17m)
        // e a câmera acompanhar a descida via Spline de At.Y, o bloco fica 100% no quadro desde o frame 0 E cai 14,2 metros reais!
        double fRelease = _tl.CueEnd("repouso", fallbackSec: 1.29); // Solta assim que termina "Solto do repouso" (1.29s -> frame 78)
        double totalDropMeters = Moves.FreeFallDropMeters(fRelease, _fImpacto, FPS, 9.81);
        double yLift = Moves.FreeFallLiftMeters(f, fRelease, _fImpacto, FPS, 9.81);

        // Micro-compressão elástica sutil do piso no frame do impacto (2 frames) sem fazer o bloco flutuar
        double impactPulse = f >= _fImpacto ? Math.Exp(-(f - _fImpacto) / 18.0) : 0.0;

        // Alvo da câmera acompanha 100% o centro do bloco na queda (com folga superior generosa) e pousa suave no solo
        const double blockSize = 1.25; // metros
        double followY = yLift + blockSize * 0.5;
        double settleBlend = Moves.Prog(f, _fImpacto, 26, Moves.EaseOut);
        double camAtY = followY * (1.0 - settleBlend) + (blockSize * 0.52) * settleBlend;

        // Trajetória 3D contínua da câmera ancorada nas palavras faladas
        double yaw = 0.22 * t + Camera3D.Spline(f,
            (-60, -0.15),
            (0, 0.15),
            (fRelease, 0.55),
            (_fImpacto, 0.95),
            (_fToque, 1.35),
            (_fCamera, 1.72),
            (_fOrbita, 2.15),
            (_fOnda, 2.75),
            (600, 3.25),
            (660, 3.60));

        double pitch = Camera3D.Spline(f,
            (0, 0.14),
            (fRelease, 0.21),
            (_fImpacto, 0.26),
            (_fCamera, 0.36),
            (_fOrbita, 0.50),
            (_fOnda, 0.68),
            (600, 0.74));

        double dist = Camera3D.Spline(f,
            (0, 8.2),
            (fRelease, 7.4),
            (_fImpacto, 6.4),
            (_fCamera, 5.9),
            (_fOrbita, 5.5),
            (600, 5.15));

        var at = new V3(0, camAtY, 0);
        var cam = new Cam3D(Camera3D.Orbit(at, yaw, pitch, dist), at, Focal: 1380.0, Cx: W * 0.5, Cy: H * 0.50);

        // 0. Partículas espaciais 3D reais projetadas pela câmera Pinhole (dá paralaxe 3D real no ar e no solo!)
        DrawSpatialField3D(c, cam, totalDropMeters + 4.0);

        // 1. Piso 3D em perspectiva + Anéis de referência 3D ao longo do túnel de queda!
        Camera3D.DrawFloorGrid(c, cam, halfLines: 9, stepMeters: 1.0, groundY: 0.0,
            lineColor: new SKColor(96, 155, 235), maxAlpha: 0.34f, strokeWidth: 2.1f);

        double towerFade = 1.0 - Moves.Prog(f, _fImpacto + 18, 36, Moves.EaseInOut);
        if (towerFade > 0.01)
        {
            DrawHeightTower3D(c, cam, totalDropMeters, towerFade);
            // Anéis horizontais do túnel de queda (dão sensação brutal de velocidade vertical durante a descida!)
            for (double ry = 4.0; ry <= totalDropMeters + 1.0; ry += 4.5)
            {
                DrawTunnelRing3D(c, cam, ry, radiusMeters: 2.35,
                    color: new SKColor(75, 155, 245, (byte)Math.Round(92 * towerFade)), strokeWidth: 2.0f);
            }
        }

        // 2. Ondas de choque 3D concêntricas no solo:
        //    - 1ª onda física de impacto cravada em Cue("impacto")
        //    - Onda tripla de energia cravada em Cue("onda") -> Cue("energia")
        if (f >= _fImpacto)
        {
            for (int ri = 0; ri < 2; ri++)
            {
                double stImp = _fImpacto + ri * 14;
                if (f < stImp) continue;
                double pImp = Moves.Prog(f, stImp, 68, Moves.EaseOut);
                DrawGroundRing3D(c, cam, radiusMeters: 0.8 + 5.2 * pImp,
                    color: new SKColor(56, 215, 255, (byte)Math.Round((1.0 - pImp) * 225)), strokeWidth: 4.2f);
            }
        }

        if (f >= _fOnda - 6)
        {
            for (int r = 0; r < 4; r++)
            {
                double st = Moves.Stagger(_fOnda - 6, r, stepFrames: 14);
                if (f < st) continue;
                double pWave = Moves.Prog(f, st, 82, Moves.EaseOut);
                byte aWave = (byte)Math.Round((1.0 - pWave) * (235 - r * 30));
                SKColor colWave = r % 2 == 0 ? new SKColor(0, 230, 255, aWave) : new SKColor(255, 190, 64, aWave);
                DrawGroundRing3D(c, cam, radiusMeters: 0.75 + 6.2 * pWave, color: colWave, strokeWidth: 4.5f - r * 0.6f);
            }
        }

        // 3. Sombra de contato física no solo (y = 0)
        Camera3D.DrawContactShadow(c, cam, new V3(0, 0, 0),
            halfSizeX: blockSize * 0.54, halfSizeZ: blockSize * 0.54,
            heightAboveGround: yLift, referenceDropHeight: Math.Max(4.0, totalDropMeters),
            minAlpha: 0.10f, maxAlpha: 0.62f);

        // 4. Garras eletromagnéticas + anel de retenção no topo antes da soltura em fRelease
        if (f < fRelease + 32)
        {
            double openProg = Moves.Prog(f, fRelease - 4, 22, Moves.EaseOut);
            DrawReleaseClamps3D(c, cam, totalDropMeters + blockSize * 0.5, blockSize, openProg);
            double scanY = totalDropMeters + ((t * 2.2) % 1.0) * blockSize;
            DrawTunnelRing3D(c, cam, scanY, radiusMeters: 1.15 + openProg * 0.8,
                color: new SKColor(255, 195, 75, (byte)Math.Round((1.0 - openProg) * 195)), strokeWidth: 3.0f);
        }

        // 5. Bloco 3D de Titânio Sombreado (Lambert + Backface Culling + Trace de Energia)
        var bodyCol = new SKColor(148, 168, 198);
        var topCol = new SKColor(178, 198, 226);
        var (verts, faces) = Camera3D.BuildBox(new V3(0, yLift, 0), blockSize, blockSize, blockSize, bodyCol, topCol);

        double traceProg = Moves.Prog(f, _fImpacto, 36, Moves.EaseInOut);
        double topGlow = Math.Max(impactPulse * 0.45, Moves.Prog(f, _fEnergia - 8, 28, Moves.EaseOut) * 0.65);

        Camera3D.DrawSolidMesh(
            c, cam, verts, faces,
            lightDir: new V3(0.45, 0.82, 0.38),
            accentOverlay: new SKColor(0, 225, 255),
            accentAlpha: topGlow,
            edgeTraceProgress: traceProg,
            traceColor: new SKColor(56, 230, 255),
            traceWidth: 4.4f);

        // 6. Rótulo espacial 3D lateral limpo + HUD sem colisão
        DrawTelemetry3DAndHud(c, cam, verts, f, t, yLift, totalDropMeters);
        DrawWordCueCaption(c, f, t);
    }

    private static readonly V3[] SpatialPoints = InitSpatialPoints();
    private static V3[] InitSpatialPoints()
    {
        var rng = new Random(202611);
        var pts = new V3[150];
        for (int i = 0; i < pts.Length; i++)
        {
            double ang = rng.NextDouble() * Math.PI * 2.0;
            double rad = 2.4 + rng.NextDouble() * 7.5;
            double y = rng.NextDouble() * 26.0;
            pts[i] = new V3(Math.Cos(ang) * rad, y, Math.Sin(ang) * rad);
        }
        return pts;
    }

    private static void DrawSpatialField3D(SKCanvas c, in Cam3D cam, double topMeters)
    {
        using var dotP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        for (int i = 0; i < SpatialPoints.Length; i++)
        {
            var pr = Camera3D.Project(cam, SpatialPoints[i]);
            if (!pr.Visible || pr.X < -10 || pr.X > W + 10 || pr.Y < -10 || pr.Y > H + 10) continue;
            float r = Math.Clamp(pr.S * 0.014f, 1.1f, 3.2f);
            byte a = (byte)Math.Clamp(210.0 - pr.Z * 10.5, 35.0, 155.0);
            dotP.Color = (i % 5 == 0) ? new SKColor(88, 220, 255, a) : new SKColor(165, 198, 245, a);
            c.DrawCircle(pr.X, pr.Y, r, dotP);
        }
    }

    private static void DrawHeightTower3D(SKCanvas c, in Cam3D cam, double topMeters, double alphaMul)
    {
        double towerX = -1.65;
        double towerZ = -1.15;
        using var railPaint = new SKPaint
        {
            Color = new SKColor(120, 175, 255, (byte)Math.Round(95 * alphaMul)),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.2f,
            IsAntialias = true,
        };
        Camera3D.DrawSegment3D(c, cam, new V3(towerX, 0, towerZ), new V3(towerX, topMeters + 1.5, towerZ), railPaint);

        using var tickPaint = new SKPaint
        {
            Color = new SKColor(140, 195, 255, (byte)Math.Round(130 * alphaMul)),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.0f,
            IsAntialias = true,
        };
        using var lblPaint = new SKPaint
        {
            Typeface = _tfMono,
            TextSize = 19f,
            Color = new SKColor(165, 205, 255, (byte)Math.Round(175 * alphaMul)),
            IsAntialias = true,
        };

        int maxTick = (int)Math.Ceiling(topMeters);
        for (int m = 0; m <= maxTick; m += 4)
        {
            Camera3D.DrawSegment3D(c, cam, new V3(towerX - 0.18, m, towerZ), new V3(towerX + 0.18, m, towerZ), tickPaint);
            var pr = Camera3D.Project(cam, new V3(towerX - 0.35, m, towerZ));
            if (pr.Visible && pr.Y > 235 && pr.Y < H - 155)
                c.DrawText($"{m}m", pr.X - 42, pr.Y + 6, lblPaint);
        }
    }

    private static void DrawReleaseClamps3D(SKCanvas c, in Cam3D cam, double centerY, double blockSize, double openProg)
    {
        double gap = blockSize * 0.54 + openProg * 0.95;
        byte alpha = (byte)Math.Round((1.0 - openProg * 0.85) * 220);
        using var p = new SKPaint
        {
            Color = new SKColor(255, 185, 70, alpha),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 4.0f,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true,
        };
        Camera3D.DrawSegment3D(c, cam, new V3(-gap - 0.55, centerY, 0), new V3(-gap, centerY, 0), p);
        Camera3D.DrawSegment3D(c, cam, new V3(gap, centerY, 0), new V3(gap + 0.55, centerY, 0), p);
    }

    private static void DrawGroundRing3D(SKCanvas c, in Cam3D cam, double radiusMeters, SKColor color, float strokeWidth) =>
        DrawTunnelRing3D(c, cam, 0.015, radiusMeters, color, strokeWidth);

    private static void DrawTunnelRing3D(SKCanvas c, in Cam3D cam, double yMeters, double radiusMeters, SKColor color, float strokeWidth)
    {
        if (color.Alpha < 3) return;
        const int segs = 56;
        using var path = new SKPath();
        bool started = false;
        for (int i = 0; i <= segs; i++)
        {
            double ang = (i / (double)segs) * Math.PI * 2.0;
            var pt = new V3(Math.Cos(ang) * radiusMeters, yMeters, Math.Sin(ang) * radiusMeters);
            var pr = Camera3D.Project(cam, pt);
            if (!pr.Visible) { started = false; continue; }
            if (!started) { path.MoveTo(pr.X, pr.Y); started = true; }
            else path.LineTo(pr.X, pr.Y);
        }
        using var paint = new SKPaint
        {
            Color = color,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            IsAntialias = true,
        };
        c.DrawPath(path, paint);
    }

    private static void DrawTelemetry3DAndHud(SKCanvas c, in Cam3D cam, V3[] cubeVerts, double f, double t, double yLift, double totalDrop)
    {
        // Painel superior esquerdo técnico com largura folgada p/ zero truncamento
        double hudIn = Moves.Arrive(f, 4, 22);
        byte aHud = (byte)Math.Round(hudIn * 240);

        using var cardFill = new SKPaint { Color = new SKColor(12, 20, 36, (byte)(aHud * 0.84)), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var cardBorder = new SKPaint { Color = new SKColor(68, 145, 235, (byte)(aHud * 0.55)), Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true };
        var cardRect = new SKRect(64, 52, 795, 212);
        c.DrawRoundRect(cardRect, 14, 14, cardFill);
        c.DrawRoundRect(cardRect, 14, 14, cardBorder);

        using var badgePaint = new SKPaint { Typeface = _tfBold, TextSize = 22f, Color = new SKColor(64, 220, 255, aHud), IsAntialias = true };
        c.DrawText("SHOWHOW ENGINE C# • GPU 4x MSAA + PINHOLE 3D", 88, 92, badgePaint);

        double velMs = f <= _fBloco ? 0.0
                     : f < _fImpacto ? 9.81 * ((f - _fBloco) / FPS)
                     : 0.0;
        double energyKj = f < _fImpacto ? 0.0 : Moves.CountTo(f, _fImpacto, 26, 0.0, 212.4) + Moves.Jitter(f, _fImpacto + 26, 0.4, 4) * 0.1;

        using var metricPaint = new SKPaint { Typeface = _tfMono, TextSize = 25f, Color = new SKColor(230, 240, 255, aHud), IsAntialias = true };
        c.DrawText($"ALTITUDE Y : {yLift,6:F2} m   |   VEL: {velMs,5:F1} m/s", 88, 136, metricPaint);

        SKColor statusCol = f >= _fImpacto ? new SKColor(80, 245, 175, aHud) : new SKColor(255, 205, 95, aHud);
        using var cuePaint = new SKPaint { Typeface = _tfMono, TextSize = 22f, Color = statusCol, IsAntialias = true };
        string fase = f < _fBloco ? "AGUARDANDO CUE('bloco')"
                    : f < _fImpacto ? $"QUEDA REAL 9.81 m/s² -> ALVO CUE('impacto' @ {_fImpacto/FPS:F2}s)"
                    : f < _fOrbita ? $"POUSO CRAVADO EM {_fImpacto/FPS:F2}s | ENERGIA {energyKj:F1} kJ"
                    : $"CÂMERA ORBITAL CATMULL-ROM | ENERGIA {energyKj:F1} kJ";
        c.DrawText(fase, 88, 180, cuePaint);

        // Callout 3D sempre posicionado FORA da silhueta direita dos vértices da base do cubo!
        if (f >= _fToque - 6 && f < _fOnda + 90)
        {
            double pIn = Moves.Arrive(f, _fToque - 6, 18);
            double pOut = f > _fOnda + 50 ? 1.0 - Moves.Prog(f, _fOnda + 50, 30) : 1.0;
            byte aCall = (byte)Math.Round(pIn * pOut * 245);
            if (aCall > 8)
            {
                // Escolhe o vértice inferior (0..3) mais à direita na tela para puxar a seta para fora do cubo!
                Projected rightMost = Camera3D.Project(cam, cubeVerts[0]);
                for (int vi = 1; vi < 4; vi++)
                {
                    var cand = Camera3D.Project(cam, cubeVerts[vi]);
                    if (cand.X > rightMost.X) rightMost = cand;
                }
                float bx = Math.Clamp(rightMost.X + 75f, 1080f, W - 405f);
                float by = Math.Clamp(rightMost.Y - 28f, 260f, H - 220f);

                using var lineP = new SKPaint { Color = new SKColor(64, 225, 255, aCall), StrokeWidth = 2.4f, IsAntialias = true };
                c.DrawLine(rightMost.X, rightMost.Y, bx, by, lineP);
                using var dotP = new SKPaint { Color = new SKColor(64, 225, 255, aCall), Style = SKPaintStyle.Fill, IsAntialias = true };
                c.DrawCircle(rightMost.X, rightMost.Y, 5.5f, dotP);

                using var tagBg = new SKPaint { Color = new SKColor(10, 22, 40, (byte)(aCall * 0.92)), Style = SKPaintStyle.Fill, IsAntialias = true };
                using var tagBorder = new SKPaint { Color = new SKColor(64, 225, 255, (byte)(aCall * 0.55)), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true };
                var tagRect = new SKRect(bx, by - 26, bx + 358, by + 22);
                c.DrawRoundRect(tagRect, 9, 9, tagBg);
                c.DrawRoundRect(tagRect, 9, 9, tagBorder);
                using var tagTxt = new SKPaint { Typeface = _tfMono, TextSize = 21f, Color = new SKColor(115, 245, 200, aCall), IsAntialias = true };
                c.DrawText("Y = 0.00m NO FRAME EXATO", bx + 15, by + 5, tagTxt);
            }
        }
    }

    private static void DrawWordCueCaption(SKCanvas c, double f, double t)
    {
        if (_tl.Words.Count == 0) return;

        // Encontra palavra atual e monta janela curta de legenda estilo showhow (com highlight na palavra-chave!)
        int activeIdx = -1;
        for (int i = 0; i < _tl.Words.Count; i++)
        {
            if (t >= _tl.Words[i].StartSec - 0.04 && t <= _tl.Words[i].EndSec + 0.18)
                activeIdx = i;
        }
        if (activeIdx < 0)
        {
            for (int i = _tl.Words.Count - 1; i >= 0; i--)
            {
                if (t >= _tl.Words[i].StartSec) { activeIdx = i; break; }
            }
        }
        if (activeIdx < 0 || t > 9.35) return;

        const int blockSize = 6;
        int groupStart = (activeIdx / blockSize) * blockSize;
        int groupEnd = Math.Min(_tl.Words.Count, groupStart + blockSize);

        using var txtPaint = new SKPaint { Typeface = _tfBold, TextSize = 36f, IsAntialias = true };
        float spaceW = txtPaint.MeasureText(" ");
        var widths = new float[groupEnd - groupStart];
        float totalW = 0f;
        for (int i = groupStart; i < groupEnd; i++)
        {
            float w = txtPaint.MeasureText(_tl.Words[i].Text);
            widths[i - groupStart] = w;
            totalW += w + (i + 1 < groupEnd ? spaceW : 0f);
        }

        float startX = (W - totalW) * 0.5f;
        float baseY = H - 86f;

        using var pillBg = new SKPaint { Color = new SKColor(8, 14, 26, 208), Style = SKPaintStyle.Fill, IsAntialias = true };
        c.DrawRoundRect(new SKRect(startX - 28f, baseY - 44f, startX + totalW + 28f, baseY + 18f), 14f, 14f, pillBg);

        HashSet<string> keyCues = new(StringComparer.Ordinal) { "solto", "bloco", "gravidade", "impacto", "toque", "orbita", "onda", "energia" };
        float curX = startX;
        for (int i = groupStart; i < groupEnd; i++)
        {
            var wEntry = _tl.Words[i];
            float ww = widths[i - groupStart];
            bool isSpokenNow = i == activeIdx;
            bool isKeyCue = keyCues.Contains(wEntry.Normalized);

            if (isSpokenNow && isKeyCue)
            {
                using var hiBox = new SKPaint { Color = new SKColor(0, 195, 255, 68), Style = SKPaintStyle.Fill, IsAntialias = true };
                using var hiBorder = new SKPaint { Color = new SKColor(56, 225, 255, 220), Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };
                var r = new SKRect(curX - 7f, baseY - 36f, curX + ww + 7f, baseY + 10f);
                c.DrawRoundRect(r, 8f, 8f, hiBox);
                c.DrawRoundRect(r, 8f, 8f, hiBorder);
            }

            txtPaint.Color = isSpokenNow
                ? (isKeyCue ? new SKColor(88, 240, 255) : new SKColor(255, 255, 255))
                : (i < activeIdx ? new SKColor(185, 202, 228) : new SKColor(115, 135, 165));

            c.DrawText(wEntry.Text, curX, baseY, txtPaint);
            curX += ww + spaceW;
        }
    }
}
