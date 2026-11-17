using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;
using SkiaSharp.Skottie;

namespace DemoMortalRenderer;

internal sealed class TelemetryRoot
{
    [JsonPropertyName("fps")] public int Fps { get; set; }
    [JsonPropertyName("y_floor")] public float YFloor { get; set; }
    [JsonPropertyName("act1_frames")] public List<FramePose> Act1Frames { get; set; } = new();
    [JsonPropertyName("milestones")] public List<FramePose> Milestones { get; set; } = new();
    [JsonPropertyName("act2_loop")] public List<LoopPose> Act2Loop { get; set; } = new();
}

internal sealed class FramePose
{
    [JsonPropertyName("f")] public int F { get; set; }
    [JsonPropertyName("t")] public double T { get; set; }
    [JsonPropertyName("phase")] public int Phase { get; set; }
    [JsonPropertyName("giro_deg")] public float GiroDeg { get; set; }
    [JsonPropertyName("quadril_deg")] public float QuadrilDeg { get; set; }
    [JsonPropertyName("joelho_deg")] public float JoelhoDeg { get; set; }
    [JsonPropertyName("pelvis")] public float[] Pelvis { get; set; } = Array.Empty<float>();
    [JsonPropertyName("shoulder")] public float[] Shoulder { get; set; } = Array.Empty<float>();
    [JsonPropertyName("head")] public float[] Head { get; set; } = Array.Empty<float>();
    [JsonPropertyName("knee")] public float[] Knee { get; set; } = Array.Empty<float>();
    [JsonPropertyName("ankle")] public float[] Ankle { get; set; } = Array.Empty<float>();
    [JsonPropertyName("hip_a0")] public float HipA0 { get; set; }
    [JsonPropertyName("hip_a1")] public float HipA1 { get; set; }
    [JsonPropertyName("knee_a0")] public float KneeA0 { get; set; }
    [JsonPropertyName("knee_a1")] public float KneeA1 { get; set; }
}

internal sealed class LoopPose
{
    [JsonPropertyName("f")] public int F { get; set; }
    [JsonPropertyName("giro_deg")] public float GiroDeg { get; set; }
    [JsonPropertyName("quadril_deg")] public float QuadrilDeg { get; set; }
    [JsonPropertyName("joelho_deg")] public float JoelhoDeg { get; set; }
    [JsonPropertyName("pelvis")] public float[] Pelvis { get; set; } = Array.Empty<float>();
    [JsonPropertyName("knee")] public float[] Knee { get; set; } = Array.Empty<float>();
    [JsonPropertyName("hip_a0")] public float HipA0 { get; set; }
    [JsonPropertyName("hip_a1")] public float HipA1 { get; set; }
    [JsonPropertyName("knee_a0")] public float KneeA0 { get; set; }
    [JsonPropertyName("knee_a1")] public float KneeA1 { get; set; }
}

internal static class Program
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Fps = 60; // 60 FPS para movimento ultra-fluido do mortal!
    private const double TotalDuration = 15.0;
    private const int TotalFrames = (int)(TotalDuration * Fps); // 900 quadros

    // Retângulo do palco do Ato 1 (escala 1.25x do canvas Lottie 1280x660 -> 1600x825)
    private static readonly SKRect StageRect = new(160f, 155f, 160f + 1600f, 155f + 825f);
    private const float StageScale = 1600f / 1280f; // 1.25f

    // Retângulo do Transferidor Gigante no Ato 2 (canvas Lottie 560x560 -> 600x600)
    private static readonly SKRect ProtractorRect = new(156f, 248f, 156f + 600f, 248f + 600f);
    private const float ProtractorScale = 600f / 560f;

    private static readonly SKColor ColBgInner = SKColor.Parse("#0d2138");
    private static readonly SKColor ColBgMid = SKColor.Parse("#06101e");
    private static readonly SKColor ColBgOuter = SKColor.Parse("#030811");
    private static readonly SKColor ColCyan = SKColor.Parse("#38bdf8");
    private static readonly SKColor ColCyanLight = SKColor.Parse("#7dd3fc");
    private static readonly SKColor ColOrange = SKColor.Parse("#ff6b2c");
    private static readonly SKColor ColGold = SKColor.Parse("#ffd166");
    private static readonly SKColor ColGreen = SKColor.Parse("#22c55e");
    private static readonly SKColor ColPurple = SKColor.Parse("#c084fc");
    private static readonly SKColor ColDarkSlate = SKColor.Parse("#0f172a");
    private static readonly SKColor ColWipe = SKColor.Parse("#0b192c");
    private static readonly SKColor ColWhite = SKColor.Parse("#ffffff");
    private static readonly SKColor ColTextBody = SKColor.Parse("#cbd5e1");
    private static readonly SKColor ColTextMuted = SKColor.Parse("#94a3b8");

    private sealed class FontPack : IDisposable
    {
        public required SKTypeface Mont900 { get; init; }
        public required SKTypeface Mont800 { get; init; }
        public required SKTypeface Inter800 { get; init; }
        public required SKTypeface Inter700 { get; init; }
        public required SKTypeface Inter400 { get; init; }
        public required SKTypeface FallbackSymbol { get; init; }

        public void Dispose()
        {
            Mont900.Dispose();
            Mont800.Dispose();
            Inter800.Dispose();
            Inter700.Dispose();
            Inter400.Dispose();
            FallbackSymbol.Dispose();
        }
    }

    private sealed class LottiePack : IDisposable
    {
        public required Animation StageRig { get; init; }
        public required Animation ProtractorRig { get; init; }
        public required Animation LandingBurst { get; init; }

        public void Dispose()
        {
            StageRig.Dispose();
            ProtractorRig.Dispose();
            LandingBurst.Dispose();
        }
    }

    public static int Main(string[] args)
    {
        int workerThreads = 8;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--threads" && i + 1 < args.Length && int.TryParse(args[++i], out int wt))
                workerThreads = Math.Clamp(wt, 1, 32);
        }

        string baseDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        if (!Directory.Exists(Path.Combine(baseDir, "assets")))
            baseDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));

        return RunMultiCoreNvenc(baseDir, workerThreads);
    }

    private static int RunMultiCoreNvenc(string baseDir, int workerThreads)
    {
        var totalSw = Stopwatch.StartNew();
        string label = $"Multi-Core ({workerThreads}T Skia) + NVENC (GTX 1660)";

        string fontsDir = Path.Combine(baseDir, "assets", "fonts");
        string lottieDir = Path.Combine(baseDir, "assets", "lottie");
        string workDir = Path.Combine(baseDir, "csharp_renderer");
        string outputMp4 = Path.Combine(baseDir, "boneco_mortal_angulos_15s.mp4");
        string tempAudioM4a = Path.Combine(workDir, "temp_audio_15s.m4a");
        string tempVideoMp4 = Path.Combine(workDir, "temp_video_15s.mp4");

        Console.WriteLine($"[{label}] Renderizando 15,0s em 1920x1080 @ 60fps ({TotalFrames} quadros)...");

        var audioSw = Stopwatch.StartNew();
        Task<double> audioTask = Task.Run(() =>
        {
            BuildMasterAudio(baseDir, $"-c:a aac -b:a 192k \"{tempAudioM4a}\"");
            audioSw.Stop();
            return audioSw.Elapsed.TotalSeconds;
        });

        using var fonts = LoadFonts(fontsDir);
        var lottieBytes = LoadLottieBytes(lottieDir);
        var telemetry = JsonSerializer.Deserialize<TelemetryRoot>(
            File.ReadAllText(Path.Combine(lottieDir, "telemetria_mortal.json"))
        ) ?? throw new InvalidOperationException("Falha ao ler telemetria_mortal.json");

        int ringSize = Math.Max(workerThreads * 3, 24);
        int frameByteCount = Width * Height * 4;
        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);

        byte[][] slotBuffers = new byte[ringSize][];
        GCHandle[] slotPins = new GCHandle[ringSize];
        SKSurface[] slotSurfaces = new SKSurface[ringSize];
        object[] slotLocks = new object[ringSize];
        int[] slotAvailableForFrame = new int[ringSize];
        int[] slotReadyFrame = new int[ringSize];

        for (int s = 0; s < ringSize; s++)
        {
            slotBuffers[s] = GC.AllocateUninitializedArray<byte>(frameByteCount, pinned: true);
            slotPins[s] = GCHandle.Alloc(slotBuffers[s], GCHandleType.Pinned);
            slotSurfaces[s] = SKSurface.Create(info, slotPins[s].AddrOfPinnedObject(), Width * 4)
                ?? throw new InvalidOperationException("Falha SKSurface pinned.");
            slotLocks[s] = new object();
            slotAvailableForFrame[s] = s;
            slotReadyFrame[s] = -1;
        }

        var ffmpegPsi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-f rawvideo -pix_fmt bgra -s {Width}x{Height} -r {Fps} -i - " +
                $"-an -c:v h264_nvenc -preset p4 -rc vbr -cq 19 -b:v 0 \"{tempVideoMp4}\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        var renderSw = Stopwatch.StartNew();
        double pureDrawDoneSec = 0;

        try
        {
            using (var ffmpeg = Process.Start(ffmpegPsi)!)
            {
                Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
                Stream stdin = ffmpeg.StandardInput.BaseStream;

                int nextFrame = 0;
                int renderedCount = 0;
                Exception? workerError = null;

                Thread[] workers = new Thread[workerThreads];
                for (int w = 0; w < workerThreads; w++)
                {
                    workers[w] = new Thread(() =>
                    {
                        try
                        {
                            using var localLotties = CreateLottiePackFromBytes(lottieBytes);
                            while (true)
                            {
                                int f = Interlocked.Increment(ref nextFrame) - 1;
                                if (f >= TotalFrames || Volatile.Read(ref workerError) != null)
                                    break;

                                int s = f % ringSize;
                                lock (slotLocks[s])
                                {
                                    while (slotAvailableForFrame[s] != f && Volatile.Read(ref workerError) == null)
                                        Monitor.Wait(slotLocks[s]);
                                    if (Volatile.Read(ref workerError) != null) break;
                                    slotAvailableForFrame[s] = -1;
                                }

                                var canvas = slotSurfaces[s].Canvas;
                                RenderFrame(canvas, f, f / (double)Fps, fonts, localLotties, telemetry);
                                canvas.Flush();

                                lock (slotLocks[s])
                                {
                                    slotReadyFrame[s] = f;
                                    Monitor.PulseAll(slotLocks[s]);
                                }

                                if (Interlocked.Increment(ref renderedCount) == TotalFrames)
                                    pureDrawDoneSec = renderSw.Elapsed.TotalSeconds;
                            }
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref workerError, ex, null);
                            for (int s = 0; s < ringSize; s++)
                                lock (slotLocks[s]) Monitor.PulseAll(slotLocks[s]);
                        }
                    })
                    { IsBackground = true };
                    workers[w].Start();
                }

                for (int f = 0; f < TotalFrames; f++)
                {
                    int s = f % ringSize;
                    lock (slotLocks[s])
                    {
                        while (slotReadyFrame[s] != f && Volatile.Read(ref workerError) == null)
                            Monitor.Wait(slotLocks[s]);
                        if (Volatile.Read(ref workerError) is Exception wex)
                            throw new InvalidOperationException("Erro worker Skia", wex);
                        slotReadyFrame[s] = -1;
                    }

                    stdin.Write(slotBuffers[s], 0, frameByteCount);

                    lock (slotLocks[s])
                    {
                        slotAvailableForFrame[s] = f + ringSize;
                        Monitor.PulseAll(slotLocks[s]);
                    }
                }

                foreach (var t in workers) t.Join();
                stdin.Flush();
                stdin.Close();
                ffmpeg.WaitForExit();
                string err = stderrTask.GetAwaiter().GetResult();
                if (ffmpeg.ExitCode != 0) throw new InvalidOperationException(err);
            }
        }
        finally
        {
            for (int s = 0; s < ringSize; s++)
            {
                slotSurfaces[s]?.Dispose();
                if (slotPins[s].IsAllocated) slotPins[s].Free();
            }
        }

        renderSw.Stop();
        double audioSec = audioTask.GetAwaiter().GetResult();

        var muxSw = Stopwatch.StartNew();
        var muxPsi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = $"-y -hide_banner -loglevel warning -i \"{tempVideoMp4}\" -i \"{tempAudioM4a}\" -c:v copy -c:a copy -shortest -movflags +faststart \"{outputMp4}\"",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using (var mp = Process.Start(muxPsi)!)
        {
            string merr = mp.StandardError.ReadToEnd();
            mp.WaitForExit();
            if (mp.ExitCode != 0) throw new InvalidOperationException(merr);
        }
        muxSw.Stop();

        if (File.Exists(tempVideoMp4)) File.Delete(tempVideoMp4);
        if (File.Exists(tempAudioM4a)) File.Delete(tempAudioM4a);

        totalSw.Stop();
        double drawFps = TotalFrames / Math.Max(0.001, pureDrawDoneSec);
        double e2eFps = TotalFrames / totalSw.Elapsed.TotalSeconds;
        Console.WriteLine($"[{label}] Desenho Skia: {pureDrawDoneSec:F2}s ({drawFps:F1} fps) | Vídeo+NVENC: {renderSw.Elapsed.TotalSeconds:F2}s | Áudio paralelo: {audioSec:F2}s | Mux: {muxSw.Elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"[{label}] TEMPO RENDER 15S (60 FPS): {totalSw.Elapsed.TotalSeconds:F2}s ({e2eFps:F1} fps efetivos) -> {outputMp4}");
        return 0;
    }

    private static void BuildMasterAudio(string baseDir, string outputTail)
    {
        string voz = Path.Combine(baseDir, "assets", "voz");
        string aud = Path.Combine(baseDir, "assets", "audio");

        string v1 = Path.Combine(voz, "ato01.wav");
        string v2 = Path.Combine(voz, "ato02.wav");
        string bgm = Path.Combine(aud, "bgm_mortal_15s.wav");
        string stp = Path.Combine(aud, "sfx_step.wav");
        string jmp = Path.Combine(aud, "sfx_jump_launch.wav");
        string tck = Path.Combine(aud, "sfx_angle_tick.wav");
        string lnd = Path.Combine(aud, "sfx_land_thud.wav");
        string wpe = Path.Combine(aud, "sfx_whoosh_wipe.wav");

        string filter = string.Join(";", new[]
        {
            "[2:a]atrim=0:15,asetpts=PTS-STARTPTS,volume=0.22,afade=t=in:st=0:d=0.35,afade=t=out:st=14.0:d=1.0[bgm]",
            "[0:a]volume=1.06,adelay=180|180[v1]",
            "[1:a]volume=1.06,adelay=8420|8420[v2]",
            // Passos sincronizados da caminhada (0.35s, 0.98s, 1.62s, 2.25s, 2.85s, e saída 7.20s, 7.80s)
            "[3:a]volume=0.30,adelay=350|350[p1]",
            "[3:a]volume=0.30,adelay=980|980[p2]",
            "[3:a]volume=0.30,adelay=1620|1620[p3]",
            "[3:a]volume=0.30,adelay=2250|2250[p4]",
            "[3:a]volume=0.32,adelay=2850|2850[p5]",
            "[3:a]volume=0.28,adelay=7200|7200[p6]",
            "[3:a]volume=0.28,adelay=7800|7800[p7]",
            // Impulsão explosiva em t=3.85s
            "[4:a]volume=0.40,adelay=3800|3800[j1]",
            // Ticks de marcos angulares (90° em 4.42s, 180° em 5.05s, 270° em 5.68s)
            "[5:a]volume=0.34,adelay=4420|4420[k1]",
            "[5:a]volume=0.36,adelay=5050|5050[k2]",
            "[5:a]volume=0.34,adelay=5680|5680[k3]",
            // Pouso cravado 360° em t=6.25s
            "[6:a]volume=0.44,adelay=6250|6250[l1]",
            // Wipe para o Raio-X dos Ângulos em t=8.05s
            "[7:a]volume=0.38,adelay=8040|8040[w1]",
            "[bgm][v1][v2][p1][p2][p3][p4][p5][p6][p7][j1][k1][k2][k3][l1][w1]amix=inputs=16:duration=first:dropout_transition=0:normalize=0,loudnorm=I=-16:TP=-1.8:LRA=8[outa]"
        });

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-i \"{v1}\" -i \"{v2}\" -i \"{bgm}\" " +
                $"-i \"{stp}\" -i \"{jmp}\" -i \"{tck}\" -i \"{lnd}\" -i \"{wpe}\" " +
                $"-filter_complex \"{filter}\" -map \"[outa]\" -ar 48000 -ac 2 -t 15.0 {outputTail}",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var p = Process.Start(psi)!;
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"Erro áudio:\n{err}");
    }

    private static Dictionary<string, byte[]> LoadLottieBytes(string lottieDir)
    {
        string[] files =
        {
            "boneco_mortal_rig.json",
            "boneco_loop_transferidor.json",
            "impacto_pouso_burst.json",
        };
        var d = new Dictionary<string, byte[]>(files.Length);
        foreach (string f in files) d[f] = File.ReadAllBytes(Path.Combine(lottieDir, f));
        return d;
    }

    private static LottiePack CreateLottiePackFromBytes(Dictionary<string, byte[]> raw)
    {
        Animation FromMem(string k)
        {
            using var ms = new SKMemoryStream(raw[k]);
            if (!Animation.TryCreate(ms, out var a) || a == null)
                throw new InvalidOperationException($"Skottie falhou: {k}");
            return a;
        }
        return new LottiePack
        {
            StageRig = FromMem("boneco_mortal_rig.json"),
            ProtractorRig = FromMem("boneco_loop_transferidor.json"),
            LandingBurst = FromMem("impacto_pouso_burst.json"),
        };
    }

    private static FontPack LoadFonts(string fontsDir)
    {
        SKTypeface LoadFile(string n) => SKTypeface.FromFile(Path.Combine(fontsDir, n))!;
        var fallback = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
        return new FontPack
        {
            Mont900 = LoadFile("montserrat-v31-latin_latin-ext-900.ttf"),
            Mont800 = LoadFile("montserrat-v31-latin_latin-ext-800.ttf"),
            Inter800 = LoadFile("inter-v20-latin_latin-ext-800.ttf"),
            Inter700 = LoadFile("inter-v20-latin_latin-ext-700.ttf"),
            Inter400 = LoadFile("inter-v20-latin_latin-ext-regular.ttf"),
            FallbackSymbol = fallback,
        };
    }

    private static SKPoint ToScreenStage(float lx, float ly) =>
        new(StageRect.Left + lx * StageScale, StageRect.Top + ly * StageScale);

    private static SKPoint ToScreenProtractor(float lx, float ly) =>
        new(ProtractorRect.Left + lx * ProtractorScale, ProtractorRect.Top + ly * ProtractorScale);

    private static void RenderFrame(SKCanvas canvas, int frameIdx, double globalTime, FontPack fonts, LottiePack lotties, TelemetryRoot tel)
    {
        canvas.Clear(ColBgMid);
        if (globalTime < 8.20)
            RenderScene01(canvas, Math.Clamp(frameIdx, 0, tel.Act1Frames.Count - 1), globalTime, fonts, lotties, tel);
        else
            RenderScene02(canvas, globalTime - 8.20, fonts, lotties, tel);
    }

    // ATO 01 (0.00s .. 8.20s): CAMINHADA + MORTAL 360° + ARCOS DE ÂNGULOS AO VIVO
    private static void RenderScene01(SKCanvas canvas, int fIdx, double t, FontPack fonts, LottiePack lotties, TelemetryRoot tel)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 8.2, -90f, 90f, EaseLinear),
            Tween(t, 0, 8.2, 40f, -40f, EaseLinear),
            Tween(t, 0, 8.2, 0f, -144f, EaseLinear),
            Tween(t, 0, 8.2, 0f, -96f, EaseLinear)
        );

        var cur = tel.Act1Frames[fIdx];

        // Cabeçalho Esquerdo
        DrawKicker(canvas, "BIOMECÂNICA EM TEMPO REAL · 60 FPS", ColCyan, t, 0.04, 0.32, EasePower3Out, fonts);
        DrawSceneTitle(canvas, "CAMINHADA, IMPULSÃO E ÂNGULOS DO MORTAL", t, 0.10, 0.42, fonts);

        // HUD Superior Direito: Leitura em Tempo Real dos 3 Ângulos
        DrawTopHud(canvas, cur, t, fonts);

        // Piso Métrico Graduado (0,0 m .. 5,0 m)
        float floorScreenY = StageRect.Top + tel.YFloor * StageScale;
        DrawMetricFloor(canvas, floorScreenY, t, fonts);

        // Curva Parabólica do Centro de Massa + Silhuetas Fantasmas nos Marcos Angulares (78°, 90°, 180°, 270°)
        if (t >= 3.85)
            DrawTrajectoryAndMilestones(canvas, fIdx, t, fonts, tel);

        // Transferidor Orbital 360° acompanhando o Centro de Massa durante o Voo (3.85s .. 6.45s)
        if (t >= 3.85 && t <= 6.65)
        {
            float ringAlpha = t <= 6.28 ? Tween(t, 3.85, 0.18, 0f, 1f, EasePower2Out) : Tween(t, 6.28, 0.37, 1f, 0f, EasePower2Out);
            var pelvisPt = ToScreenStage(cur.Pelvis[0], cur.Pelvis[1]);
            var shPt = ToScreenStage(cur.Shoulder[0], cur.Shoulder[1]);
            var comPt = new SKPoint((pelvisPt.X + shPt.X) * 0.5f, (pelvisPt.Y + shPt.Y) * 0.5f);
            DrawSpinProtractorRing(canvas, comPt, 128f, cur.GiroDeg, ringAlpha, fonts);
        }

        // Onda de absorção de impacto no pouso (t = 6.25s)
        if (t >= 6.25 && t <= 7.75)
        {
            var ank = ToScreenStage(cur.Ankle[0], tel.YFloor);
            var burstRect = new SKRect(ank.X - 180f, floorScreenY - 112f, ank.X + 180f, floorScreenY + 56f);
            RenderLottieFit(canvas, lotties.LandingBurst, t - 6.25, loop: false, burstRect);
        }

        // Renderiza o Boneco Articulado (Lottie 60 fps via Skottie!)
        RenderLottieFit(canvas, lotties.StageRig, t, loop: false, StageRect);

        // Arcos de Transferidor ao Vivo colados nas Articulações (Quadril α e Joelho β)
        {
            var pelvisScreen = ToScreenStage(cur.Pelvis[0], cur.Pelvis[1]);
            var kneeScreen = ToScreenStage(cur.Knee[0], cur.Knee[1]);

            DrawJointAngleArc(canvas, pelvisScreen, 36f, cur.HipA0, cur.HipA1, ColCyan, $"α {Math.Round(cur.QuadrilDeg)}°", fonts, labelOffset: 22f);
            DrawJointAngleArc(canvas, kneeScreen, 32f, cur.KneeA0, cur.KneeA1, ColGold, $"β {Math.Round(cur.JoelhoDeg)}°", fonts, labelOffset: 20f);

            // Na decolagem (3.45s .. 4.15s), mostra também o Ângulo de Decolagem c/ o Solo (78°)!
            if (t >= 3.45 && t <= 4.20)
            {
                float tkOp = t < 3.95 ? Tween(t, 3.45, 0.20, 0f, 1f, EasePower2Out) : Tween(t, 3.95, 0.25, 1f, 0f, EasePower2Out);
                var ankScreen = ToScreenStage(cur.Ankle[0], cur.Ankle[1]);
                DrawTakeoffGroundAngle(canvas, ankScreen, ToScreenStage(cur.Shoulder[0], cur.Shoulder[1]), tkOp, fonts);
            }
        }

        // Badge "CÂMERA LENTA TÉCNICA · 0,35×" durante o voo + "360° CRAVADO!" no pouso
        if (t >= 3.88 && t < 6.24)
        {
            float bOp = Tween(t, 3.88, 0.20, 0f, 1f, EasePower2Out);
            DrawPillBadge(canvas, 192f, 214f, "CÂMERA LENTA TÉCNICA · VOO 360°", ColOrange, ColWhite, bOp, fonts);
        }
        else if (t >= 6.25)
        {
            float bOp = Tween(t, 6.25, 0.22, 0f, 1f, EasePower2Out);
            float bSc = Tween(t, 6.25, 0.32, 0.80f, 1.0f, p => EaseBackOut(p, 1.6));
            canvas.Save();
            canvas.Translate(350f, 240f);
            canvas.Scale(bSc);
            canvas.Translate(-350f, -240f);
            DrawPillBadge(canvas, 192f, 214f, "POUSO 360° CRAVADO!", ColGreen, ColDarkSlate, bOp, fonts);
            canvas.Restore();
        }

        DrawFooter(canvas, "ARCO CIANO (α): ÂNGULO DO QUADRIL  ·  ARCO DOURADO (β): ÂNGULO DO JOELHO  ·  ANEL: ROTAÇÃO 0°→360°", t, 0.40, 0.35, fonts);

        if (t >= 7.92)
            DrawWipeCover(canvas, ColWipe, Tween(t, 7.92, 0.28, 2020f, 0f, EasePower3In), 0f);
    }

    // ATO 02 (8.20s .. 15.00s): RAIO-X DOS 4 ÂNGULOS DO MORTAL + TRANSFERIDOR 360° GIGANTE
    private static void RenderScene02(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties, TelemetryRoot tel)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 6.8, 90f, -90f, EaseLinear),
            Tween(t, 0, 6.8, -40f, 40f, EaseLinear),
            Tween(t, 0, 6.8, 0f, -144f, EaseLinear),
            Tween(t, 0, 6.8, 0f, 96f, EaseLinear)
        );

        DrawKicker(canvas, "RAIO-X BIOMECÂNICO · ATO 02", ColGold, t, 0.18, 0.32, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "OS 4 ÂNGULOS QUE FAZEM O MORTAL FUNCIONAR", t, 0.24, 0.40, fonts);

        // Esquerda: Roda Transferidora 360° Gigante + Boneco Girando em Loop c/ Arcos nas Juntas
        var wheelCenter = new SKPoint(ProtractorRect.MidX, ProtractorRect.MidY);
        int loopCount = tel.Act2Loop.Count;
        double loopDur = loopCount / (double)Fps;
        double tLoop = t % loopDur;
        int lIdx = Math.Clamp((int)Math.Floor(tLoop * Fps), 0, loopCount - 1);
        var lp = tel.Act2Loop[lIdx];

        DrawGiantProtractorWheel(canvas, wheelCenter, 266f, lp.GiroDeg, t, fonts);
        RenderLottieFit(canvas, lotties.ProtractorRig, tLoop, loop: true, ProtractorRect);

        // Arcos ao vivo no boneco dentro do transferidor gigante
        {
            var pPt = ToScreenProtractor(lp.Pelvis[0], lp.Pelvis[1]);
            var kPt = ToScreenProtractor(lp.Knee[0], lp.Knee[1]);
            DrawJointAngleArc(canvas, pPt, 32f, lp.HipA0, lp.HipA1, ColCyan, $"α {Math.Round(lp.QuadrilDeg)}°", fonts, labelOffset: 18f);
            DrawJointAngleArc(canvas, kPt, 28f, lp.KneeA0, lp.KneeA1, ColGold, $"β {Math.Round(lp.JoelhoDeg)}°", fonts, labelOffset: 16f);
        }

        // Legenda viva sob a roda
        DrawTextLine(
            canvas,
            $"GIRO ATUAL: {Math.Round(lp.GiroDeg):000}°   ·   QUADRIL α: {Math.Round(lp.QuadrilDeg)}°   ·   JOELHO β: {Math.Round(lp.JoelhoDeg)}°",
            174f,
            862f,
            fonts.Inter700,
            fonts.FallbackSymbol,
            18f,
            ColCyanLight,
            0.06f,
            1.15f
        );

        // Direita: Os 4 Ângulos-Chave do Mortal (2x2 Grid limpo, Zero-Chrome c/ barras de acento)
        DrawAngleCard(
            canvas, 846f, 252f, 424f,
            "01 · ÂNGULO DE SAÍDA", "78°", ColOrange,
            "Tronco vs. Solo",
            "Sair quase na vertical garante altura máxima antes de puxar o giro.",
            t, 0.36, fonts
        );
        DrawAngleCard(
            canvas, 1308f, 252f, 430f,
            "02 · MOLA DO JOELHO", "86°→174°", ColGold,
            "Carga e Extensão",
            "Agachar a 86° armazena energia elástica para disparar o salto.",
            t, 0.62, fonts
        );
        DrawAngleCard(
            canvas, 846f, 558f, 424f,
            "03 · GRUPAMENTO AÉREO", "46°", ColCyan,
            "Quadril no Ápice (180°)",
            "Puxar os joelhos no peito reduz a inércia pela metade e dobra o giro.",
            t, 0.88, fonts
        );
        DrawAngleCard(
            canvas, 1308f, 558f, 430f,
            "04 · ABERTURA E POUSO", "144°→104°", ColGreen,
            "Freio (270°) e Impacto",
            "Abrir aos 270° trava a rotação; flexionar a 104° absorve o solo.",
            t, 1.14, fonts
        );

        DrawFooter(canvas, "CINEMÁTICA 60 FPS · RIG HIERÁRQUICO BODYMOVIN + TELEMETRIA SKIA + H264_NVENC", t, 0.80, 0.40, fonts);

        if (t <= 0.30)
            DrawWipeCover(canvas, ColWipe, Tween(t, 0.0, 0.30, 0f, -2020f, EasePower3Out), 0f);
    }

    private static void DrawTopHud(SKCanvas canvas, FramePose cur, double t, FontPack fonts)
    {
        float op = Tween(t, 0.15, 0.35, 0f, 1f, EasePower2Out);
        if (op <= 0.001f) return;

        using var bg = new SKPaint { Color = new SKColor(15, 23, 42, (byte)(205 * op)), IsAntialias = true };
        using var brd = new SKPaint { Color = new SKColor(56, 189, 248, (byte)(75 * op)), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        var box = new SKRect(1224f, 88f, 1748f, 198f);
        canvas.DrawRoundRect(box, 14f, 14f, bg);
        canvas.DrawRoundRect(box, 14f, 14f, brd);

        SKColor rotCol = cur.GiroDeg >= 355f ? ColGreen : (cur.GiroDeg > 5f ? ColOrange : ColWhite);
        DrawTextLine(canvas, "ROTAÇÃO", 1250f, 104f, fonts.Inter700, fonts.FallbackSymbol, 14f, WithAlpha(ColTextMuted, op), 0.12f, 1.1f);
        DrawTextLine(canvas, $"{Math.Round(cur.GiroDeg):0}°", 1250f, 126f, fonts.Mont900, fonts.FallbackSymbol, 44f, WithAlpha(rotCol, op), -0.02f, 1.0f);

        DrawTextLine(canvas, "QUADRIL (α)", 1424f, 104f, fonts.Inter700, fonts.FallbackSymbol, 14f, WithAlpha(ColCyan, op), 0.10f, 1.1f);
        DrawTextLine(canvas, $"{Math.Round(cur.QuadrilDeg):0}°", 1424f, 126f, fonts.Mont900, fonts.FallbackSymbol, 44f, WithAlpha(ColCyanLight, op), -0.02f, 1.0f);

        DrawTextLine(canvas, "JOELHO (β)", 1596f, 104f, fonts.Inter700, fonts.FallbackSymbol, 14f, WithAlpha(ColGold, op), 0.10f, 1.1f);
        DrawTextLine(canvas, $"{Math.Round(cur.JoelhoDeg):0}°", 1596f, 126f, fonts.Mont900, fonts.FallbackSymbol, 44f, WithAlpha(ColGold, op), -0.02f, 1.0f);
    }

    private static void DrawMetricFloor(SKCanvas canvas, float floorY, double t, FontPack fonts)
    {
        using var glowP = new SKPaint { Color = new SKColor(56, 189, 248, 36), StrokeWidth = 8f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        using var lineP = new SKPaint { Color = ColCyan, StrokeWidth = 3f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        canvas.DrawLine(140f, floorY, 1780f, floorY, glowP);
        canvas.DrawLine(140f, floorY, 1780f, floorY, lineP);

        using var tickP = new SKPaint { Color = new SKColor(148, 163, 184, 140), StrokeWidth = 2f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        for (int m = 0; m <= 5; m++)
        {
            float x = 260f + m * 280f;
            canvas.DrawLine(x, floorY, x, floorY + 14f, tickP);
            DrawTextLine(canvas, $"{m},0 m", x - 20f, floorY + 20f, fonts.Inter700, fonts.FallbackSymbol, 15f, ColTextMuted, 0.04f, 1.1f);
        }
    }

    private static void DrawTrajectoryAndMilestones(SKCanvas canvas, int currentFIdx, double t, FontPack fonts, TelemetryRoot tel)
    {
        int startAirF = (int)(3.85 * Fps);
        int endAirF = Math.Min(currentFIdx, (int)(6.25 * Fps));
        if (endAirF > startAirF)
        {
            using var path = new SKPath();
            for (int f = startAirF; f <= endAirF; f++)
            {
                var p = ToScreenStage(tel.Act1Frames[f].Pelvis[0], tel.Act1Frames[f].Pelvis[1]);
                if (f == startAirF) path.MoveTo(p);
                else path.LineTo(p);
            }
            using var trGlow = new SKPaint { Color = new SKColor(255, 107, 44, 55), Style = SKPaintStyle.Stroke, StrokeWidth = 9f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
            using var trLine = new SKPaint
            {
                Color = ColOrange,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3.5f,
                PathEffect = SKPathEffect.CreateDash(new[] { 10f, 8f }, 0f),
                StrokeCap = SKStrokeCap.Round,
                IsAntialias = true,
            };
            canvas.DrawPath(path, trGlow);
            canvas.DrawPath(path, trLine);
        }

        // Marcos com cápsulas de ângulo na parábola conforme o boneco passa por eles!
        (int idx, string txt, SKColor col, float dx, float dy)[] tags =
        {
            (0, "SAÍDA 78°", ColOrange, -118f, -12f),
            (1, "90°", ColGold, -76f, -34f),
            (2, "180° · TUCK 46°", ColCyan, -76f, -58f),
            (3, "270° · ABRE 144°", ColPurple, 22f, -34f),
        };

        foreach (var (idx, txt, col, dx, dy) in tags)
        {
            if (idx >= tel.Milestones.Count) continue;
            var ms = tel.Milestones[idx];
            if (currentFIdx < ms.F) continue;

            float age = (currentFIdx - ms.F) / (float)Fps;
            float op = Math.Clamp(age / 0.16f, 0f, 1f);
            var pt = ToScreenStage(ms.Pelvis[0], ms.Pelvis[1]);

            // Silhueta fantasma sutil (tronco + coxa + canela) no marco!
            var sh = ToScreenStage(ms.Shoulder[0], ms.Shoulder[1]);
            var kn = ToScreenStage(ms.Knee[0], ms.Knee[1]);
            var an = ToScreenStage(ms.Ankle[0], ms.Ankle[1]);
            var hd = ToScreenStage(ms.Head[0], ms.Head[1]);
            using (var ghP = new SKPaint { Color = WithAlpha(col, 0.28f * op), StrokeWidth = 6f, StrokeCap = SKStrokeCap.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
            {
                canvas.DrawLine(pt, sh, ghP);
                canvas.DrawLine(pt, kn, ghP);
                canvas.DrawLine(kn, an, ghP);
                canvas.DrawCircle(hd, 11f, ghP);
            }

            using var dotP = new SKPaint { Color = WithAlpha(col, op), IsAntialias = true };
            using var dotRing = new SKPaint { Color = WithAlpha(ColWhite, op), Style = SKPaintStyle.Stroke, StrokeWidth = 2.5f, IsAntialias = true };
            canvas.DrawCircle(pt, 7f, dotP);
            canvas.DrawCircle(pt, 7f, dotRing);

            DrawMiniTag(canvas, pt.X + dx, pt.Y + dy, txt, col, op, fonts);
        }
    }

    private static void DrawSpinProtractorRing(SKCanvas canvas, SKPoint center, float radius, float giroDeg, float alpha, FontPack fonts)
    {
        if (alpha <= 0.001f) return;

        using var ringBg = new SKPaint { Color = new SKColor(148, 163, 184, (byte)(55 * alpha)), Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };
        canvas.DrawCircle(center, radius, ringBg);

        // Ticks a cada 45°
        using var tickP = new SKPaint { Color = new SKColor(226, 232, 240, (byte)(110 * alpha)), StrokeWidth = 2f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        for (int a = 0; a < 360; a += 45)
        {
            double rad = a * Math.PI / 180.0;
            float r0 = (a % 90 == 0) ? radius - 10f : radius - 5f;
            canvas.DrawLine(
                center.X + (float)Math.Cos(rad) * r0,
                center.Y + (float)Math.Sin(rad) * r0,
                center.X + (float)Math.Cos(rad) * (radius + 4f),
                center.Y + (float)Math.Sin(rad) * (radius + 4f),
                tickP
            );
        }

        // Arco varrido do mortal (começa no topo -90° e gira anti-horário -giroDeg!)
        float sweep = -Math.Clamp(giroDeg, 0f, 360f);
        if (Math.Abs(sweep) > 0.5f)
        {
            SKColor arcCol = giroDeg >= 345f ? ColGreen : ColOrange;
            var oval = new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
            using var arcP = new SKPaint { Color = WithAlpha(arcCol, alpha), Style = SKPaintStyle.Stroke, StrokeWidth = 6f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
            using var path = new SKPath();
            if (Math.Abs(sweep) >= 359.5f)
                path.AddOval(oval);
            else
                path.AddArc(oval, -90f, sweep);
            canvas.DrawPath(path, arcP);

            DrawMiniTag(canvas, center.X - 48f, center.Y - radius - 34f, $"GIRO {Math.Round(giroDeg):0}°", arcCol, alpha, fonts);
        }
    }

    private static void DrawGiantProtractorWheel(SKCanvas canvas, SKPoint center, float radius, float giroDeg, double t, FontPack fonts)
    {
        float op = Tween(t, 0.15, 0.40, 0f, 1f, EasePower2Out);
        using var bgFill = new SKPaint { Color = new SKColor(11, 25, 44, (byte)(180 * op)), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var outerP = new SKPaint { Color = new SKColor(56, 189, 248, (byte)(120 * op)), Style = SKPaintStyle.Stroke, StrokeWidth = 3f, IsAntialias = true };
        using var axisP = new SKPaint { Color = new SKColor(148, 163, 184, (byte)(45 * op)), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };

        canvas.DrawCircle(center, radius, bgFill);
        canvas.DrawCircle(center, radius, outerP);
        canvas.DrawCircle(center, radius * 0.62f, axisP);
        canvas.DrawLine(center.X - radius, center.Y, center.X + radius, center.Y, axisP);
        canvas.DrawLine(center.X, center.Y - radius, center.X, center.Y + radius, axisP);

        // Graus cardeais no transferidor (0° topo, 90° esq, 180° baixo, 270° dir — sentido anti-horário do mortal!)
        (int deg, float angScreen)[] cardinals = { (0, -90f), (90, -180f), (180, 90f), (270, 0f) };
        foreach (var (deg, angScreen) in cardinals)
        {
            double rad = angScreen * Math.PI / 180.0;
            float lx = center.X + (float)Math.Cos(rad) * (radius + 26f) - 18f;
            float ly = center.Y + (float)Math.Sin(rad) * (radius + 26f) - 10f;
            DrawTextLine(canvas, $"{deg}°", lx, ly, fonts.Mont800, fonts.FallbackSymbol, 17f, WithAlpha(ColTextBody, op), 0.02f, 1.1f);
        }

        using var tickP = new SKPaint { Color = new SKColor(226, 232, 240, (byte)(120 * op)), StrokeWidth = 2f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        for (int a = 0; a < 360; a += 15)
        {
            double rad = a * Math.PI / 180.0;
            float rIn = (a % 45 == 0) ? radius - 14f : radius - 7f;
            canvas.DrawLine(
                center.X + (float)Math.Cos(rad) * rIn,
                center.Y + (float)Math.Sin(rad) * rIn,
                center.X + (float)Math.Cos(rad) * radius,
                center.Y + (float)Math.Sin(rad) * radius,
                tickP
            );
        }

        // Arco varrido da rotação atual
        float sweep = -Math.Clamp(giroDeg, 0f, 360f);
        if (Math.Abs(sweep) > 1f)
        {
            SKColor col = giroDeg >= 350f ? ColGreen : ColOrange;
            var oval = new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
            using var sectorP = new SKPaint { Color = WithAlpha(col, 0.14f * op), Style = SKPaintStyle.Fill, IsAntialias = true };
            using var arcP = new SKPaint { Color = WithAlpha(col, op), Style = SKPaintStyle.Stroke, StrokeWidth = 7f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };

            using (var sp = new SKPath())
            {
                sp.MoveTo(center);
                sp.ArcTo(oval, -90f, sweep, false);
                sp.Close();
                canvas.DrawPath(sp, sectorP);
            }
            using (var ap = new SKPath())
            {
                if (Math.Abs(sweep) >= 359.5f) ap.AddOval(oval);
                else ap.AddArc(oval, -90f, sweep);
                canvas.DrawPath(ap, arcP);
            }
        }
    }

    private static void DrawJointAngleArc(SKCanvas canvas, SKPoint vertex, float radius, float a0Deg, float a1Deg, SKColor col, string label, FontPack fonts, float labelOffset)
    {
        // Menor arco entre a0Deg e a1Deg em [-180, 180]
        float diff = (a1Deg - a0Deg) % 360f;
        if (diff > 180f) diff -= 360f;
        if (diff < -180f) diff += 360f;

        var oval = new SKRect(vertex.X - radius, vertex.Y - radius, vertex.X + radius, vertex.Y + radius);

        using var fillP = new SKPaint { Color = col.WithAlpha(58), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var strokeP = new SKPaint { Color = col, Style = SKPaintStyle.Stroke, StrokeWidth = 3f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };

        using (var wedge = new SKPath())
        {
            wedge.MoveTo(vertex);
            wedge.ArcTo(oval, a0Deg, diff, false);
            wedge.Close();
            canvas.DrawPath(wedge, fillP);
        }
        using (var arc = new SKPath())
        {
            arc.AddArc(oval, a0Deg, diff);
            canvas.DrawPath(arc, strokeP);
        }

        double midRad = (a0Deg + diff * 0.5f) * Math.PI / 180.0;
        float lx = vertex.X + (float)Math.Cos(midRad) * (radius + labelOffset) - 22f;
        float ly = vertex.Y + (float)Math.Sin(midRad) * (radius + labelOffset) - 10f;

        using var tagBg = new SKPaint { Color = new SKColor(6, 16, 30, 215), IsAntialias = true };
        float tw = MeasureTrackedText(label, fonts.Inter800, fonts.FallbackSymbol, 14.5f, 0.02f);
        canvas.DrawRoundRect(new SKRect(lx - 5f, ly - 2f, lx + tw + 7f, ly + 20f), 6f, 6f, tagBg);
        DrawTextLine(canvas, label, lx + 1f, ly, fonts.Inter800, fonts.FallbackSymbol, 14.5f, col, 0.02f, 1.15f);
    }

    private static void DrawTakeoffGroundAngle(SKCanvas canvas, SKPoint ankle, SKPoint shoulder, float op, FontPack fonts)
    {
        if (op <= 0.001f) return;
        float bodyAng = (float)(Math.Atan2(shoulder.Y - ankle.Y, shoulder.X - ankle.X) * 180.0 / Math.PI);
        // Linha pontilhada do eixo corporal na decolagem
        using var axisP = new SKPaint
        {
            Color = WithAlpha(ColGreen, 0.85f * op),
            StrokeWidth = 2.5f,
            Style = SKPaintStyle.Stroke,
            PathEffect = SKPathEffect.CreateDash(new[] { 7f, 5f }, 0f),
            IsAntialias = true,
        };
        canvas.DrawLine(ankle, shoulder, axisP);

        float r = 52f;
        var oval = new SKRect(ankle.X - r, ankle.Y - r, ankle.X + r, ankle.Y + r);
        float sweep = bodyAng - 0f; // a partir da horizontal +X (0°) até o eixo do corpo (~-78°)
        using var arcP = new SKPaint { Color = WithAlpha(ColGreen, op), Style = SKPaintStyle.Stroke, StrokeWidth = 4f, IsAntialias = true };
        using var p = new SKPath();
        p.AddArc(oval, 0f, sweep);
        canvas.DrawPath(p, arcP);

        DrawMiniTag(canvas, ankle.X + 48f, ankle.Y - 46f, "IMPULSÃO 78°", ColGreen, op, fonts);
    }

    private static void DrawAngleCard(SKCanvas canvas, float x, float y, float w, string badge, string bigAngle, SKColor accent, string subtitle, string desc, double t, double st, FontPack fonts)
    {
        float op = Tween(t, st, 0.42, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, 0.42, 22f, 0f, EasePower3Out);
        if (op <= 0.001f) return;

        float cy = y + dy;
        using var cardBg = new SKPaint { Color = new SKColor(15, 23, 42, (byte)(185 * op)), IsAntialias = true };
        using var cardBrd = new SKPaint { Color = WithAlpha(accent, 0.35f * op), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        using var barP = new SKPaint { Color = WithAlpha(accent, op), IsAntialias = true };

        var rect = new SKRect(x, cy, x + w, cy + 272f);
        canvas.DrawRoundRect(rect, 16f, 16f, cardBg);
        canvas.DrawRoundRect(rect, 16f, 16f, cardBrd);
        canvas.DrawRoundRect(new SKRect(x, cy + 18f, x + 5f, cy + 254f), 3f, 3f, barP);

        DrawTextLine(canvas, badge, x + 24f, cy + 22f, fonts.Inter800, fonts.FallbackSymbol, 15f, WithAlpha(accent, op), 0.12f, 1.15f);
        DrawTextLine(canvas, bigAngle, x + 24f, cy + 50f, fonts.Mont900, fonts.FallbackSymbol, 56f, WithAlpha(ColWhite, op), -0.03f, 1.0f);
        DrawTextLine(canvas, subtitle, x + 24f, cy + 120f, fonts.Mont800, fonts.FallbackSymbol, 23f, WithAlpha(accent, op), 0f, 1.15f);
        DrawWrappedText(canvas, desc, x + 24f, cy + 158f, w - 48f, fonts.Inter400, fonts.FallbackSymbol, 22f, WithAlpha(ColTextBody, op), 1.32f);
    }

    private static void DrawMiniTag(SKCanvas canvas, float x, float y, string text, SKColor col, float op, FontPack fonts)
    {
        float tw = MeasureTrackedText(text, fonts.Inter800, fonts.FallbackSymbol, 14f, 0.06f);
        var r = new SKRect(x, y, x + tw + 20f, y + 26f);
        using var bg = new SKPaint { Color = new SKColor(15, 23, 42, (byte)(225 * op)), IsAntialias = true };
        using var br = new SKPaint { Color = WithAlpha(col, 0.8f * op), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        canvas.DrawRoundRect(r, 8f, 8f, bg);
        canvas.DrawRoundRect(r, 8f, 8f, br);
        DrawTextLine(canvas, text, x + 10f, y + 5f, fonts.Inter800, fonts.FallbackSymbol, 14f, WithAlpha(col, op), 0.06f, 1.1f);
    }

    private static void DrawPillBadge(SKCanvas canvas, float x, float y, string text, SKColor bgCol, SKColor txtCol, float op, FontPack fonts)
    {
        float tw = MeasureTrackedText(text, fonts.Mont800, fonts.FallbackSymbol, 20f, 0.02f);
        var pill = new SKRect(x, y, x + tw + 36f, y + 44f);
        using var bp = new SKPaint { Color = WithAlpha(bgCol, op), IsAntialias = true };
        canvas.DrawRoundRect(pill, 12f, 12f, bp);
        DrawTextLine(canvas, text, x + 18f, y + 10f, fonts.Mont800, fonts.FallbackSymbol, 20f, WithAlpha(txtCol, op), 0.02f, 1.15f);
    }

    private static void DrawBackground(SKCanvas canvas, float glowDx, float glowDy, float gridDx, float gridDy)
    {
        using (var sh = SKShader.CreateRadialGradient(new SKPoint(Width * 0.50f, Height * 0.38f), 1260f, new[] { ColBgInner, ColBgMid, ColBgOuter }, new[] { 0f, 0.68f, 1f }, SKShaderTileMode.Clamp))
        using (var p = new SKPaint { Shader = sh, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p);

        using (var s1 = SKShader.CreateRadialGradient(new SKPoint(520f + glowDx, 420f + glowDy), 620f, new[] { new SKColor(56, 189, 248, 34), new SKColor(56, 189, 248, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
        using (var p1 = new SKPaint { Shader = s1, BlendMode = SKBlendMode.Plus, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p1);

        using (var s2 = SKShader.CreateRadialGradient(new SKPoint(1420f + glowDx, 680f + glowDy), 620f, new[] { new SKColor(255, 107, 44, 28), new SKColor(255, 107, 44, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
        using (var p2 = new SKPaint { Shader = s2, BlendMode = SKBlendMode.Plus, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p2);

        using var gp = new SKPaint { Color = new SKColor(56, 189, 248, 18), StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        for (float x = -240f + (gridDx % 48f); x <= Width + 48f; x += 48f)
            if (x >= -2f && x <= Width + 2f) canvas.DrawLine(x, 0f, x, Height, gp);
        for (float y = -240f + (gridDy % 48f); y <= Height + 48f; y += 48f)
            if (y >= -2f && y <= Height + 2f) canvas.DrawLine(0f, y, Width, y, gp);
    }

    private static void DrawKicker(SKCanvas canvas, string text, SKColor col, double t, double st, double dur, Func<double, double> ease, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, ease);
        float dy = Tween(t, st, dur, 12f, 0f, ease);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 94f + dy, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(col, op), 0.16f, 1.15f);
    }

    private static void DrawSceneTitle(SKCanvas canvas, string text, double t, double st, double dur, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, dur, 16f, 0f, EasePower3Out);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 122f + dy, fonts.Mont900, fonts.FallbackSymbol, 38f, WithAlpha(ColWhite, op), -0.02f, 1.08f);
    }

    private static void DrawFooter(SKCanvas canvas, string text, double t, double st, double dur, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, EasePower2Out);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 948f, fonts.Inter700, fonts.FallbackSymbol, 16.5f, WithAlpha(ColTextMuted, op), 0.11f, 1.15f);
    }

    private static void DrawWipeCover(SKCanvas canvas, SKColor col, float dx, float dy)
    {
        using var p = new SKPaint { Color = col, Style = SKPaintStyle.Fill };
        canvas.DrawRect(new SKRect(-40f + dx, -40f + dy, Width + 40f + dx, Height + 40f + dy), p);
    }

    private static void RenderLottieFit(SKCanvas canvas, Animation anim, double timeSec, bool loop, SKRect box)
    {
        double dur = Math.Max(0.01, anim.Duration.TotalSeconds);
        double tSeek = loop ? (timeSec % dur) : Math.Clamp(timeSec, 0.0, Math.Max(0.0, dur - 0.001));
        anim.SeekFrameTime(tSeek);

        float aw = Math.Max(1f, anim.Size.Width), ah = Math.Max(1f, anim.Size.Height);
        float sc = Math.Min(box.Width / aw, box.Height / ah);
        float dw = aw * sc, dh = ah * sc;
        var dst = new SKRect(box.Left + (box.Width - dw) * 0.5f, box.Top + (box.Height - dh) * 0.5f, box.Left + (box.Width + dw) * 0.5f, box.Top + (box.Height + dh) * 0.5f);
        anim.Render(canvas, dst);
    }

    private static float DrawTextLine(SKCanvas canvas, string text, float x, float topY, SKTypeface primaryTf, SKTypeface fallbackTf, float fontSize, SKColor color, float letterSpacingEm, float lineHeightMult)
    {
        if (string.IsNullOrEmpty(text) || color.Alpha == 0) return 0f;
        using var pPaint = new SKPaint { Typeface = primaryTf, TextSize = fontSize, Color = color, IsAntialias = true, SubpixelText = true };
        using var fPaint = new SKPaint { Typeface = fallbackTf, TextSize = fontSize, Color = color, IsAntialias = true, SubpixelText = true };

        var m = pPaint.FontMetrics;
        float baselineY = topY + (fontSize * lineHeightMult - (-m.Ascent + m.Descent)) * 0.5f - m.Ascent;
        float track = letterSpacingEm * fontSize;
        float cx = x;

        for (int i = 0; i < text.Length; i++)
        {
            string s = text[i].ToString();
            SKPaint act = primaryTf.GetGlyph(text[i]) != 0 ? pPaint : fPaint;
            canvas.DrawText(s, cx, baselineY, act);
            cx += act.MeasureText(s) + (i < text.Length - 1 ? track : 0f);
        }
        return cx - x;
    }

    private static float MeasureTrackedText(string text, SKTypeface primaryTf, SKTypeface fallbackTf, float fontSize, float letterSpacingEm)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        using var pPaint = new SKPaint { Typeface = primaryTf, TextSize = fontSize, SubpixelText = true };
        using var fPaint = new SKPaint { Typeface = fallbackTf, TextSize = fontSize, SubpixelText = true };
        float track = letterSpacingEm * fontSize, total = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            string s = text[i].ToString();
            SKPaint act = primaryTf.GetGlyph(text[i]) != 0 ? pPaint : fPaint;
            total += act.MeasureText(s) + (i < text.Length - 1 ? track : 0f);
        }
        return total;
    }

    private static float DrawWrappedText(SKCanvas canvas, string text, float x, float topY, float maxW, SKTypeface primaryTf, SKTypeface fallbackTf, float fontSize, SKColor color, float lineHMult)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float lh = fontSize * lineHMult, cy = topY;
        string cur = "";
        foreach (string w in words)
        {
            string cand = string.IsNullOrEmpty(cur) ? w : $"{cur} {w}";
            if (MeasureTrackedText(cand, primaryTf, fallbackTf, fontSize, 0f) > maxW && !string.IsNullOrEmpty(cur))
            {
                DrawTextLine(canvas, cur, x, cy, primaryTf, fallbackTf, fontSize, color, 0f, lineHMult);
                cy += lh;
                cur = w;
            }
            else cur = cand;
        }
        if (!string.IsNullOrEmpty(cur))
        {
            DrawTextLine(canvas, cur, x, cy, primaryTf, fallbackTf, fontSize, color, 0f, lineHMult);
            cy += lh;
        }
        return cy;
    }

    private static SKColor WithAlpha(SKColor c, float op) =>
        c.WithAlpha((byte)Math.Clamp((int)Math.Round(c.Alpha * Math.Clamp(op, 0f, 1f)), 0, 255));

    private static float Tween(double t, double st, double dur, float from, float to, Func<double, double> ease)
    {
        if (t <= st) return from;
        if (t >= st + dur || dur <= 0) return to;
        return (float)(from + (to - from) * ease(Math.Clamp((t - st) / dur, 0, 1)));
    }

    private static double EaseLinear(double p) => p;
    private static double EasePower2Out(double p) => 1.0 - Math.Pow(1.0 - p, 3.0);
    private static double EasePower3Out(double p) => 1.0 - Math.Pow(1.0 - p, 4.0);
    private static double EasePower3In(double p) => Math.Pow(p, 4.0);
    private static double EaseBackOut(double p, double o) => 1.0 + (o + 1.0) * Math.Pow(p - 1.0, 3.0) + o * Math.Pow(p - 1.0, 2.0);
}
