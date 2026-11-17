using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace MasterCreateGpuHost;

/// <summary>
/// Enquadramentos cinematográficos intencionais (proibido variar câmera por sorte).
/// </summary>
public enum ShotFraming
{
    WideEstablishing, // Plano aberto: situa espaço + evidencia Parallax em 3 camadas
    MediumAction,     // Plano médio: leitura limpa de ação corporal da cintura p/ cima
    CloseUpGaze,      // Close no olhar: foco fechado nos olhos/expressão (lente 85-105mm)
    DetailInsert,     // Detalhe: mão, pé ou objeto em destaque macro (lente 95-115mm)
    LowAngleHero,     // Contra-plongée: câmera baixa olhando para cima p/ dar peso monumental
}

/// <summary>
/// UM único movimento explícito de câmera por take (sem misturar movimentos aleatórios).
/// </summary>
public enum CameraMoveKind
{
    TravellingLateral, // Deslocamento paralelo ao eixo X (evidencia Parallax rápido vs lento)
    DollyIn,           // Aproximação contínua no eixo óptico (dist diminui)
    DollyOut,          // Afastamento contínuo no eixo óptico (dist aumenta)
    Handheld,          // Câmera na mão orgânica e controlada (micro-respiração cinematográfica)
    Orbit,             // Arco orbital contínuo ao redor do pivô do sujeito
}

/// <summary>
/// Qual pivô anatômico/espacial do mundo contínuo este take acompanha.
/// </summary>
public enum TakeAnchorKind
{
    FullBody,
    UpperBody,
    Eyes,
    Foot,
    HandObject,
    HeroLow,
}

/// <summary>
/// Âncoras instantâneas exportadas pelo mundo único contínuo em cada instante t.
/// Como todos os takes leem o MESMO estado do mundo, cortar entre takes equivale
/// a alternar entre múltiplas câmeras gravando a mesma cena ao vivo (100% continuidade).
/// </summary>
public readonly record struct WorldAnchors(
    V3 FullBody,
    V3 UpperBody,
    V3 Eyes,
    V3 Foot,
    V3 HandObject,
    V3 HeroLow);

/// <summary>
/// Especificação declarativa de um take curto (2.0s a 4.0s) com ação única,
/// enquadramento explícito, UM movimento de câmera e nota de corte na ação.
/// </summary>
public sealed record TakeSpec(
    string Id,
    double StartSec,
    double EndSec,
    ShotFraming Framing,
    CameraMoveKind CameraMove,
    TakeAnchorKind Anchor,
    string ActionSummary,
    string CutOnActionNote,
    double YawRad,
    double PitchRad,
    double DistMeters,
    double FocalMul = 0.74,
    double ScreenCyRatio = 0.54,
    V3 TargetOffset = default,
    double MoveDelta = 0.0,       // Ex: metros no Travelling/Dolly, ou radianos no Orbit
    double SecondaryPitchDelta = 0.0,
    double HandheldAmpMeters = 0.028)
{
    public double DurationSec => EndSec - StartSec;
}

/// <summary>
/// Diretor Multicâmera: valida takes curtos (2–4s), aplica 1 movimento puro por take,
/// exporta cenas.json para auditoria em porta_movimento.py e suporta re-render isolado de um único take.
/// </summary>
public sealed class MultiCamDirector
{
    public const double MinTakeSec = 2.0;
    public const double MaxTakeSec = 4.0;

    public IReadOnlyList<TakeSpec> Takes { get; }
    public double TotalDurationSec { get; }

    public MultiCamDirector(IEnumerable<TakeSpec> takes)
    {
        var list = takes.OrderBy(t => t.StartSec).ToList();
        if (list.Count == 0)
            throw new ArgumentException("MultiCamDirector exige pelo menos 1 take.");

        for (int i = 0; i < list.Count; i++)
        {
            var tk = list[i];
            if (tk.DurationSec < MinTakeSec - 1e-6 || tk.DurationSec > MaxTakeSec + 1e-6)
            {
                throw new InvalidOperationException(
                    $"Take '{tk.Id}' tem {tk.DurationSec:F2}s — fora da janela obrigatória de {MinTakeSec:F1}s a {MaxTakeSec:F1}s.");
            }
            if (string.IsNullOrWhiteSpace(tk.ActionSummary))
                throw new InvalidOperationException($"Take '{tk.Id}' precisa declarar uma única ação clara em ActionSummary.");

            if (i == 0 && Math.Abs(tk.StartSec) > 1e-6)
                throw new InvalidOperationException($"O primeiro take ('{tk.Id}') deve começar em 0.0s.");

            if (i > 0 && Math.Abs(tk.StartSec - list[i - 1].EndSec) > 1e-4)
            {
                throw new InvalidOperationException(
                    $"Buraco ou sobreposição entre '{list[i - 1].Id}' ({list[i - 1].EndSec:F2}s) e '{tk.Id}' ({tk.StartSec:F2}s).");
            }
        }

        Takes = list;
        TotalDurationSec = list[^1].EndSec;
    }

    public TakeSpec GetTakeAt(double t)
    {
        for (int i = 0; i < Takes.Count - 1; i++)
        {
            if (t < Takes[i].EndSec)
                return Takes[i];
        }
        return Takes[^1];
    }

    public TakeSpec? FindTake(string selector)
    {
        if (string.IsNullOrWhiteSpace(selector)) return null;
        if (int.TryParse(selector, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx1Based))
        {
            if (idx1Based >= 1 && idx1Based <= Takes.Count)
                return Takes[idx1Based - 1];
        }
        return Takes.FirstOrDefault(t => string.Equals(t.Id, selector, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Mistura 75% linear + 25% smoothstep: mantém velocidade viva nas bordas do corte
    /// (essencial para Corte na Ação / Match-on-Action sem congelar no primeiro/último frame).
    /// </summary>
    public static double MotionCurve(double u)
    {
        u = Math.Clamp(u, 0.0, 1.0);
        double smooth = u * u * (3.0 - 2.0 * u);
        return 0.75 * u + 0.25 * smooth;
    }

    public Cam3D EvaluateCamera(
        double t,
        int width,
        int height,
        in WorldAnchors anchors,
        out TakeSpec activeTake,
        out double uNorm)
    {
        activeTake = GetTakeAt(t);
        uNorm = Math.Clamp((t - activeTake.StartSec) / Math.Max(1e-6, activeTake.DurationSec), 0.0, 1.0);
        double m = MotionCurve(uNorm);

        V3 basePivot = activeTake.Anchor switch
        {
            TakeAnchorKind.FullBody => anchors.FullBody,
            TakeAnchorKind.UpperBody => anchors.UpperBody,
            TakeAnchorKind.Eyes => anchors.Eyes,
            TakeAnchorKind.Foot => anchors.Foot,
            TakeAnchorKind.HandObject => anchors.HandObject,
            TakeAnchorKind.HeroLow => anchors.HeroLow,
            _ => anchors.FullBody,
        };

        V3 at = basePivot + activeTake.TargetOffset;
        double yaw = activeTake.YawRad;
        double pitch = activeTake.PitchRad;
        double dist = activeTake.DistMeters;
        V3 extraEyeOffset = V3.Zero;
        V3 extraAtOffset = V3.Zero;

        // Aplica ESTRITAMENTE UM único movimento de câmera declarado para o take
        switch (activeTake.CameraMove)
        {
            case CameraMoveKind.TravellingLateral:
            {
                // A câmera desliza lateralmente no eixo X junto/através da ação, mantendo ângulo e distância travados
                double slideX = (m - 0.5) * activeTake.MoveDelta;
                extraEyeOffset = new V3(slideX, 0.0, 0.0);
                extraAtOffset = new V3(slideX * 0.35, 0.0, 0.0);
                break;
            }

            case CameraMoveKind.DollyIn:
            {
                // Aproxima suavemente no eixo óptico sem girar ângulo
                double shrink = Math.Abs(activeTake.MoveDelta);
                dist = Math.Max(0.85, activeTake.DistMeters - shrink * m);
                break;
            }

            case CameraMoveKind.DollyOut:
            {
                // Afasta suavemente revelando contexto espacial
                double grow = Math.Abs(activeTake.MoveDelta);
                dist = activeTake.DistMeters + grow * m;
                break;
            }

            case CameraMoveKind.Orbit:
            {
                // Arco angular puro ao redor do pivô com distância travada
                yaw = activeTake.YawRad + activeTake.MoveDelta * (m - 0.5);
                pitch = activeTake.PitchRad + activeTake.SecondaryPitchDelta * (m - 0.5);
                break;
            }

            case CameraMoveKind.Handheld:
            {
                // Respiração orgânica de operador de câmera de cinema (2 harmônicos irracionais suaves, zero chicote)
                double amp = activeTake.HandheldAmpMeters;
                double hx = amp * (0.65 * Math.Sin(t * 2.7 + 0.4) + 0.35 * Math.Sin(t * 5.9 + 1.7));
                double hy = amp * (0.70 * Math.Cos(t * 2.1 + 1.1) + 0.30 * Math.Sin(t * 4.8 + 0.2));
                extraEyeOffset = new V3(hx, hy, 0.0);
                extraAtOffset = new V3(hx * 0.42, hy * 0.50, 0.0);
                break;
            }
        }

        V3 finalAt = at + extraAtOffset;
        V3 finalEye = Camera3D.Orbit(at, yaw, pitch, dist) + extraEyeOffset;
        return new Cam3D(
            Eye: finalEye,
            At: finalAt,
            Focal: width * activeTake.FocalMul,
            Cx: width * 0.5,
            Cy: height * activeTake.ScreenCyRatio);
    }

    public static string FramingToPtBr(ShotFraming f) => f switch
    {
        ShotFraming.WideEstablishing => "plano_aberto",
        ShotFraming.MediumAction => "plano_medio",
        ShotFraming.CloseUpGaze => "close_no_olhar",
        ShotFraming.DetailInsert => "detalhe",
        ShotFraming.LowAngleHero => "contra_plongee",
        _ => "plano_medio",
    };

    public static string MoveToPtBr(CameraMoveKind m) => m switch
    {
        CameraMoveKind.TravellingLateral => "travelling_lateral",
        CameraMoveKind.DollyIn => "dolly_in",
        CameraMoveKind.DollyOut => "dolly_out",
        CameraMoveKind.Handheld => "camera_na_mao",
        CameraMoveKind.Orbit => "orbit",
        _ => "travelling_lateral",
    };

    /// <summary>
    /// Exporta cenas.json compatível com scripts/porta_movimento.py e scripts/portas.py,
    /// documentando enquadramento, movimento único e corte na ação de cada take.
    /// </summary>
    public void ExportCenasJson(string jsonPath)
    {
        var payload = new
        {
            direcao = "multicam_continuidade_travada_parallax",
            duracao_total_s = Math.Round(TotalDurationSec, 2),
            regra_takes = "2.0s a 4.0s por take, 1 acao clara, 1 movimento explicito de camera, corte na acao",
            cenas = Takes.Select(tk => new
            {
                id = tk.Id,
                ini = Math.Round(tk.StartSec, 3),
                fim = Math.Round(tk.EndSec, 3),
                duracao_s = Math.Round(tk.DurationSec, 3),
                enquadramento = FramingToPtBr(tk.Framing),
                movimento_camera = MoveToPtBr(tk.CameraMove),
                acao_unica = tk.ActionSummary,
                corte_na_acao = tk.CutOnActionNote,
                transicao = "corte",
                continuo = false,
            }).ToArray(),
        };

        var opts = new JsonSerializerOptions { WriteIndented = true };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jsonPath))!);
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(payload, opts));
    }
}

/// <summary>
/// Utilitários visuais para Parallax em 3 camadas (Background quase imóvel, Midground lento com janelas acesas,
/// Foreground rápido com guarda-corpo e fluxo próximo sem obstruir o protagonista).
/// </summary>
public static class ParallaxStageHelper
{
    /// <summary>
    /// Desenha horizonte urbano distante atmosférico ancorado no mundo longínquo (Z = +95m -> quase imóvel / almost still).
    /// </summary>
    public static void DrawDistantSkylineAlmostStill(
        SKCanvas canvas,
        in Cam3D cam,
        int screenW,
        int screenH,
        SKColor silhouetteColor,
        double distantZ = 96.0)
    {
        using var fillP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = silhouetteColor };
        // Blocos largos no horizonte distante: devido ao Z elevado (~96m), movem-se quase nada no Travelling Lateral!
        ReadOnlySpan<(double x, double w, double h)> towers = stackalloc (double, double, double)[]
        {
            (-160, 18, 28), (-136, 14, 38), (-116, 20, 24), (-90, 16, 44), (-68, 22, 31),
            (-42, 15, 48),  (-22, 19, 34),  (2, 16, 52),    (24, 21, 29),  (50, 15, 43),
            (70, 18, 36),   (94, 22, 26),   (122, 16, 41),  (144, 20, 30),
        };

        double snapCenter = Math.Floor(cam.At.X / 220.0) * 220.0;
        for (int rep = -1; rep <= 1; rep++)
        {
            double ox = snapCenter + rep * 220.0;
            for (int i = 0; i < towers.Length; i++)
            {
                var (bx, bw, bh) = towers[i];
                double x0 = ox + bx - bw * 0.5;
                double x1 = ox + bx + bw * 0.5;
                var p0 = Camera3D.Project(cam, new V3(x0, -2.0, distantZ));
                var p1 = Camera3D.Project(cam, new V3(x1, -2.0, distantZ));
                var p2 = Camera3D.Project(cam, new V3(x1, bh, distantZ));
                var p3 = Camera3D.Project(cam, new V3(x0, bh, distantZ));
                if (!p0.Visible || !p1.Visible || !p2.Visible || !p3.Visible) continue;
                if (Math.Max(p0.X, p1.X) < -80 || Math.Min(p0.X, p1.X) > screenW + 80) continue;

                using var path = new SKPath();
                path.MoveTo(p0.X, p0.Y);
                path.LineTo(p1.X, p1.Y);
                path.LineTo(p2.X, p2.Y);
                path.LineTo(p3.X, p3.Y);
                path.Close();
                canvas.DrawPath(path, fillP);
            }
        }
    }

    /// <summary>
    /// Desenha janelas iluminadas douradas nas fachadas dos prédios do Midground (fiel ao diagrama de Parallax urbano).
    /// </summary>
    public static void DrawMidgroundBuildingWindows(
        SKCanvas canvas,
        in Cam3D cam,
        int screenW,
        V3 buildingBase,
        double widthMeters,
        double heightMeters,
        double frontFaceZ,
        int seed)
    {
        var centerCheck = Camera3D.Project(cam, new V3(buildingBase.X, heightMeters * 0.5, frontFaceZ));
        if (!centerCheck.Visible || centerCheck.X < -240 || centerCheck.X > screenW + 240)
            return;

        // Só desenha se a câmera estiver olhando para a face frontal (evita janelas flutuando por trás)
        bool facingCam = frontFaceZ >= 0 ? (cam.Eye.Z < frontFaceZ) : (cam.Eye.Z > frontFaceZ);
        if (!facingCam) return;

        int cols = Math.Clamp((int)(widthMeters / 0.95), 3, 6);
        int rows = Math.Clamp((int)((heightMeters - 1.8) / 1.15), 4, 15);
        double marginX = widthMeters * 0.18;
        double usableW = widthMeters - 2.0 * marginX;
        double stepX = cols > 1 ? usableW / (cols - 1) : 0.0;

        using var warmWin = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(253, 224, 114, 205) };
        using var amberWin = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(251, 146, 60, 175) };

        for (int r = 0; r < rows; r++)
        {
            double wy = 1.65 + r * 1.08;
            if (wy + 0.55 > heightMeters - 0.5) break;
            for (int c = 0; c < cols; c++)
            {
                int hash = (seed * 73856093) ^ (r * 19349663) ^ (c * 83492791);
                if ((hash & 7) < 3) continue; // ~62% acesas com padrão orgânico fixo (continuidade travada!)

                double wx = buildingBase.X - usableW * 0.5 + c * stepX;
                const double hw = 0.19;
                const double hh = 0.26;
                var a = Camera3D.Project(cam, new V3(wx - hw, wy - hh, frontFaceZ));
                var b = Camera3D.Project(cam, new V3(wx + hw, wy - hh, frontFaceZ));
                var d = Camera3D.Project(cam, new V3(wx + hw, wy + hh, frontFaceZ));
                var e = Camera3D.Project(cam, new V3(wx - hw, wy + hh, frontFaceZ));
                if (!a.Visible || !b.Visible || !d.Visible || !e.Visible) continue;

                using var path = new SKPath();
                path.MoveTo(a.X, a.Y);
                path.LineTo(b.X, b.Y);
                path.LineTo(d.X, d.Y);
                path.LineTo(e.X, e.Y);
                path.Close();
                canvas.DrawPath(path, ((hash >> 3) & 3) == 0 ? amberWin : warmWin);
            }
        }
    }
}
