using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using SkiaSharp.Skottie;

namespace DemoFalconRenderer;

internal static class Program
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Fps = 30;
    private const double TotalDuration = 30.0;
    private const int TotalFrames = (int)(TotalDuration * Fps); // 900 quadros

    private static readonly SKColor ColBgInner = SKColor.Parse("#0d1e36");
    private static readonly SKColor ColBgMid = SKColor.Parse("#060e1c");
    private static readonly SKColor ColBgOuter = SKColor.Parse("#030710");
    private static readonly SKColor ColCyan = SKColor.Parse("#38bdf8");
    private static readonly SKColor ColCyanLight = SKColor.Parse("#7dd3fc");
    private static readonly SKColor ColFlame = SKColor.Parse("#ff6b2c");
    private static readonly SKColor ColFlameDeep = SKColor.Parse("#c2410c");
    private static readonly SKColor ColGold = SKColor.Parse("#ffd166");
    private static readonly SKColor ColGreen = SKColor.Parse("#22c55e");
    private static readonly SKColor ColRed = SKColor.Parse("#ef4444");
    private static readonly SKColor ColDarkWipe = SKColor.Parse("#0b192c");
    private static readonly SKColor ColDarkSlate = SKColor.Parse("#0f172a");
    private static readonly SKColor ColWhite = SKColor.Parse("#ffffff");
    private static readonly SKColor ColTextBody = SKColor.Parse("#cbd5e1");
    private static readonly SKColor ColTextMuted = SKColor.Parse("#94a3b8");

    private static readonly (float X, float Y, float R, byte A)[] Stars = BuildStarfield();

    private static (float X, float Y, float R, byte A)[] BuildStarfield()
    {
        var rng = new Random(1409);
        var arr = new (float, float, float, byte)[56];
        for (int i = 0; i < arr.Length; i++)
        {
            arr[i] = (
                (float)(rng.NextDouble() * Width),
                (float)(rng.NextDouble() * (Height * 0.78)),
                (float)(1.0 + rng.NextDouble() * 1.8),
                (byte)rng.Next(45, 155)
            );
        }
        return arr;
    }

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
        public required Animation ReentryBooster { get; init; }
        public required Animation GridFin { get; init; }
        public required Animation SuicideBurn { get; init; }
        public required Animation MerlinGimbal { get; init; }
        public required Animation DroneshipRig { get; init; }
        public required Animation RadarLoop { get; init; }
        public required Animation ReuseSeal { get; init; }

        public void Dispose()
        {
            ReentryBooster.Dispose();
            GridFin.Dispose();
            SuicideBurn.Dispose();
            MerlinGimbal.Dispose();
            DroneshipRig.Dispose();
            RadarLoop.Dispose();
            ReuseSeal.Dispose();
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
        string outputMp4 = Path.Combine(baseDir, "falcon9_pouso_30s_nvenc.mp4");
        string tempAudioM4a = Path.Combine(workDir, "temp_audio_nvenc.m4a");
        string tempVideoMp4 = Path.Combine(workDir, "temp_video_nvenc.mp4");

        Console.WriteLine($"[{label}] Renderizando 1920x1080 @ 30fps ({TotalFrames} quadros, 7 Lotties 60fps + Voz PT-BR)...");

        var audioSw = Stopwatch.StartNew();
        Task<double> audioTask = Task.Run(() =>
        {
            BuildMasterAudio(baseDir, $"-c:a aac -b:a 192k \"{tempAudioM4a}\"");
            audioSw.Stop();
            return audioSw.Elapsed.TotalSeconds;
        });

        using var fonts = LoadFonts(fontsDir);
        var lottieBytes = LoadLottieBytes(lottieDir);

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
                                RenderFrame(canvas, f / (double)Fps, fonts, localLotties);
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
        Console.WriteLine($"[{label}] TEMPO RENDER C# + NVENC: {totalSw.Elapsed.TotalSeconds:F2}s ({e2eFps:F1} fps efetivos) -> {outputMp4}");
        return 0;
    }

    private static void BuildMasterAudio(string baseDir, string outputTail)
    {
        string voz = Path.Combine(baseDir, "assets", "voz");
        string aud = Path.Combine(baseDir, "assets", "audio");

        string v1 = Path.Combine(voz, "ato01.wav");
        string v2 = Path.Combine(voz, "ato02.wav");
        string v3 = Path.Combine(voz, "ato03.wav");
        string v4 = Path.Combine(voz, "ato04.wav");
        string bgm = Path.Combine(aud, "bgm_orbital_30s.wav");
        string wsh = Path.Combine(aud, "sfx_whoosh.wav");
        string boom = Path.Combine(aud, "sfx_sonic_boom.wav");
        string roar = Path.Combine(aud, "sfx_thruster_roar.wav");
        string srv = Path.Combine(aud, "sfx_servo_lock.wav");
        string rdr = Path.Combine(aud, "sfx_radar_ping.wav");

        string filter = string.Join(";", new[]
        {
            "[4:a]atrim=0:30,asetpts=PTS-STARTPTS,volume=0.22,afade=t=in:st=0:d=0.45,afade=t=out:st=28.6:d=1.4[bgm]",
            "[0:a]volume=1.06,adelay=260|260[v1]",
            "[1:a]volume=1.06,adelay=8320|8320[v2]",
            "[2:a]volume=1.06,adelay=16320|16320[v3]",
            "[3:a]volume=1.06,adelay=24260|24260[v4]",
            "[5:a]volume=0.38,adelay=7660|7660[s1]",
            "[5:a]volume=0.38,adelay=15660|15660[s2]",
            "[5:a]volume=0.36,adelay=23660|23660[s3]",
            "[6:a]volume=0.34,adelay=900|900[s4]",
            "[7:a]volume=0.34,adelay=9600|9600[s5]",
            "[8:a]volume=0.38,adelay=18400|18400[s6]",
            "[8:a]volume=0.40,adelay=20200|20200[s7]",
            "[9:a]volume=0.30,adelay=16900|16900[s8]",
            "[9:a]volume=0.30,adelay=24850|24850[s9]",
            "[bgm][v1][v2][v3][v4][s1][s2][s3][s4][s5][s6][s7][s8][s9]amix=inputs=14:duration=first:dropout_transition=0:normalize=0,loudnorm=I=-16:TP=-1.8:LRA=8[outa]"
        });

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-i \"{v1}\" -i \"{v2}\" -i \"{v3}\" -i \"{v4}\" " +
                $"-i \"{bgm}\" -i \"{wsh}\" -i \"{boom}\" -i \"{roar}\" -i \"{srv}\" -i \"{rdr}\" " +
                $"-filter_complex \"{filter}\" -map \"[outa]\" -ar 48000 -ac 2 -t 30.0 {outputTail}",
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
            "booster_reentry_plume.json",
            "grid_fin_actuator.json",
            "suicide_burn_curve.json",
            "merlin_gimbal_plume.json",
            "droneship_landing_rig.json",
            "radar_altimeter_loop.json",
            "reuse_orbit_seal.json",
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
            ReentryBooster = FromMem("booster_reentry_plume.json"),
            GridFin = FromMem("grid_fin_actuator.json"),
            SuicideBurn = FromMem("suicide_burn_curve.json"),
            MerlinGimbal = FromMem("merlin_gimbal_plume.json"),
            DroneshipRig = FromMem("droneship_landing_rig.json"),
            RadarLoop = FromMem("radar_altimeter_loop.json"),
            ReuseSeal = FromMem("reuse_orbit_seal.json"),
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

    private static void RenderFrame(SKCanvas canvas, double globalTime, FontPack fonts, LottiePack lotties)
    {
        canvas.Clear(ColBgMid);
        if (globalTime < 8.0) RenderScene01(canvas, globalTime, fonts, lotties);
        else if (globalTime < 16.0) RenderScene02(canvas, globalTime - 8.0, fonts, lotties);
        else if (globalTime < 24.0) RenderScene03(canvas, globalTime - 16.0, fonts, lotties);
        else RenderScene04(canvas, globalTime - 24.0, fonts, lotties);
    }

    // ATO 01 (0..8s): REENTRADA HIPERSÔNICA & ALETAS DE TITÂNIO
    private static void RenderScene01(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            t,
            Tween(t, 0, 8.0, -100f, 100f, EaseLinear),
            Tween(t, 0, 8.0, 50f, -50f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -192f, EaseLinear),
            Tween(t, 0, 8.0, 0f, 160f, EaseLinear)
        );

        DrawKicker(canvas, "ENGENHARIA AEROESPACIAL · ATO 01", ColCyan, t, 0.05, 0.35, EasePower3Out, fonts);
        DrawSceneTitle(canvas, "QUEDA DE 14 ANDARES A 5.000 KM/H", t, 0.12, 0.45, fonts);

        // Divisor central vertical
        float divSy = Tween(t, 0.20, 0.50, 0f, 1f, EasePower2Out);
        if (divSy > 0.001f)
        {
            float cy = 552f, hh = 310f * divSy;
            using var p = new SKPaint { Color = new SKColor(255, 255, 255, 38), IsAntialias = true };
            canvas.DrawRect(new SKRect(864f, cy - hh, 866f, cy + hh), p);
        }

        // Esquerda: Booster caindo em plasma + RCS
        {
            float op1 = Tween(t, 0.22, 0.40, 0f, 1f, EasePower2Out);
            float dx1 = Tween(t, 0.22, 0.40, -18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "REENTRADA · ESCUDO DE PLASMA", 192f + dx1, 232f, fonts.Mont800, fonts.FallbackSymbol, 27f, WithAlpha(ColFlame, op1), -0.01f, 1.2f);
            DrawTextLine(canvas, "Jatos de nitrogênio alinham o estágio.", 192f + dx1, 272f, fonts.Inter400, fonts.FallbackSymbol, 26f, WithAlpha(ColTextBody, op1), 0f, 1.26f);

            RenderLottieFit(canvas, lotties.ReentryBooster, t, loop: false, new SKRect(246f, 308f, 246f + 440f, 308f + 560f));
            DrawHubLabel(canvas, "GÁS FRIO RCS", 220f, 368f, ColCyanLight, t, 0.65, fonts);
            DrawHubLabel(canvas, "CHOQUE MACH 4,5", 522f, 756f, ColGold, t, 0.95, fonts);
        }

        // Direita: Aleta de Titânio (Grid Fin) + Telemetria
        {
            float op1 = Tween(t, 0.30, 0.42, 0f, 1f, EasePower2Out);
            float dx1 = Tween(t, 0.30, 0.42, 18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "CONTROLE · ALETAS DE TITÂNIO", 928f + dx1, 232f, fonts.Mont800, fonts.FallbackSymbol, 27f, WithAlpha(ColCyan, op1), -0.01f, 1.2f);
            DrawTextLine(canvas, "Grades esculpidas guiam a queda sem asas.", 928f + dx1, 272f, fonts.Inter400, fonts.FallbackSymbol, 26f, WithAlpha(ColTextBody, op1), 0f, 1.26f);

            RenderLottieFit(canvas, lotties.GridFin, t, loop: false, new SKRect(960f, 326f, 960f + 480f, 326f + 380f));

            float mOp = Tween(t, 1.15, 0.45, 0f, 1f, EasePower3Out);
            DrawTextLine(canvas, "70 METROS", 928f, 736f, fonts.Mont900, fonts.FallbackSymbol, 52f, WithAlpha(ColWhite, mOp), -0.02f, 1.0f);
            DrawTextLine(canvas, "Altura equivalente a um edifício de 14 andares voando de ré.", 928f, 800f, fonts.Inter400, fonts.FallbackSymbol, 25f, WithAlpha(ColTextMuted, mOp), 0f, 1.25f);
        }

        DrawFooter(canvas, "TELEMETRIA DE REENTRADA · JATOS RCS + GRID FINS DE TITÂNIO FORJADO", t, 0.60, 0.40, fonts);

        if (t >= 7.66)
            DrawWipeCover(canvas, ColDarkWipe, Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In), 0f);
    }

    // ATO 02 (8..16s): FÍSICA DO SUICIDE BURN (HOVERSLAM)
    private static void RenderScene02(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            t + 8.0,
            Tween(t, 0, 8.0, 110f, -110f, EaseLinear),
            Tween(t, 0, 8.0, -50f, 50f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -192f, EaseLinear),
            Tween(t, 0, 8.0, 0f, 144f, EaseLinear)
        );

        DrawKicker(canvas, "MANOBRA HOVERSLAM · ATO 02", ColGold, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "POR QUE O FOGUETE NÃO CONSEGUE PAIRAR", t, 0.28, 0.45, fonts);

        // Gráfico físico Altitude x Velocidade à esquerda
        var curveRect = new SKRect(156f, 226f, 156f + 940f, 226f + 560f);
        RenderLottieFit(canvas, lotties.SuicideBurn, t, loop: false, curveRect);

        DrawHubLabel(canvas, "ALTITUDE (KM)", 268f, 286f, ColTextMuted, t, 0.45, fonts);
        DrawHubLabel(canvas, "QUEDA SEM IGNIÇÃO", 408f, 594f, ColRed, t, 1.15, fonts);
        DrawHubLabel(canvas, "IGNIÇÃO NO LIMITE (T-4,2S)", 492f, 396f, ColGold, t, 1.45, fonts);
        DrawHubLabel(canvas, "TOQUE V = 0 KM/H", 834f, 706f, ColGreen, t, 3.60, fonts);

        // Direita: Métricas Empuxo > Peso + Bocal Merlin em Gimbal
        {
            float mx = 1156f, my = 248f;
            float nOp = Tween(t, 0.65, 0.42, 0f, 1f, EasePower3Out);
            float nDy = Tween(t, 0.65, 0.42, 18f, 0f, EasePower3Out);

            DrawTextLine(canvas, "EMPUXO > PESO", mx, my + nDy, fonts.Inter800, fonts.FallbackSymbol, 18f, WithAlpha(ColFlame, nOp), 0.14f, 1.15f);
            DrawTextLine(canvas, "1,7×", mx, my + 30f + nDy, fonts.Mont900, fonts.FallbackSymbol, 86f, WithAlpha(ColWhite, nOp), -0.03f, 1.0f);
            DrawWrappedText(canvas, "Mesmo no mínimo, 1 motor Merlin empurra mais que o peso do tanque vazio.", mx, my + 128f + nDy, 560f, fonts.Inter400, fonts.FallbackSymbol, 26f, WithAlpha(ColTextBody, nOp), 1.30f);

            // Merlin Gimbal Lottie ao lado de Zero Margem
            RenderLottieFit(canvas, lotties.MerlinGimbal, t, loop: false, new SKRect(1140f, 488f, 1140f + 240f, 488f + 312f));

            float gOp = Tween(t, 2.20, 0.45, 0f, 1f, EasePower3Out);
            DrawTextLine(canvas, "VETOR ±8°", 1400f, 540f, fonts.Mont900, fonts.FallbackSymbol, 46f, WithAlpha(ColGold, gOp), -0.02f, 1.0f);
            DrawWrappedText(canvas, "Cedo demais: ele sobe de novo. Tarde demais: explode no convés.", 1400f, 602f, 340f, fonts.Inter400, fonts.FallbackSymbol, 25f, WithAlpha(ColTextBody, gOp), 1.30f);
        }

        DrawFooter(canvas, "SUICIDE BURN · ZERAR A VELOCIDADE EXATAMENTE EM ALTITUDE ZERO", t, 0.70, 0.40, fonts);

        if (t <= 0.38)
            DrawWipeCover(canvas, ColDarkWipe, Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out), 0f);
        if (t >= 7.66)
            DrawWipeCover(canvas, ColFlameDeep, Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In), 0f);
    }

    // ATO 03 (16..24s): POUSO NO BARCO-DRONE AUTÔNOMO
    private static void RenderScene03(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            t + 16.0,
            Tween(t, 0, 8.0, -100f, 100f, EaseLinear),
            Tween(t, 0, 8.0, -50f, 50f, EaseLinear),
            Tween(t, 0, 8.0, -192f, 0f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -144f, EaseLinear)
        );

        DrawKicker(canvas, "POUSO OCEÂNICO · ATO 03", ColCyan, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "ALVO MÓVEL EM ALTO-MAR E PERNAS DE CARBONO", t, 0.28, 0.45, fonts);

        // Rig Hierárquico do Pouso no Barco-Drone
        RenderLottieFit(canvas, lotties.DroneshipRig, t, loop: false, new SKRect(148f, 212f, 148f + 720f, 212f + 640f));

        // Radar Altímetro 360° em loop
        {
            float rOp = Tween(t, 0.60, 0.42, 0f, 1f, EasePower2Out);
            var rRect = new SKRect(884f, 560f, 884f + 210f, 560f + 210f);
            RenderLottieFit(canvas, lotties.RadarLoop, t, loop: true, rRect, rOp);
            DrawHubLabel(canvas, "RADAR MILIMÉTRICO", 894f, 784f, ColCyanLight, t, 0.85, fonts);
        }

        // Pill de Confirmação "POUSO CONFIRMADO!" no Touchdown (t >= 4.20s)
        if (t >= 4.20)
        {
            float pOp = Tween(t, 4.20, 0.24, 0f, 1f, EasePower2Out);
            float pSc = Tween(t, 4.20, 0.34, 0.78f, 1.0f, p => EaseBackOut(p, 1.6));
            float pDy = Tween(t, 4.20, 0.34, 14f, 0f, p => EaseBackOut(p, 1.6));
            const string badgeTxt = "POUSO CONFIRMADO!";
            float tw = MeasureTrackedText(badgeTxt, fonts.Mont900, fonts.FallbackSymbol, 26f, -0.01f);
            var pill = new SKRect(560f, 242f, 560f + tw + 52f, 242f + 60f);

            canvas.Save();
            canvas.Translate(pill.MidX, pill.MidY + pDy);
            canvas.Scale(pSc);
            canvas.Translate(-pill.MidX, -pill.MidY);
            using var bp = new SKPaint { Color = WithAlpha(ColGreen, pOp), IsAntialias = true };
            canvas.DrawRoundRect(pill, 18f, 18f, bp);
            DrawTextLine(canvas, badgeTxt, 560f + 26f, 242f + 15f, fonts.Mont900, fonts.FallbackSymbol, 26f, WithAlpha(ColDarkSlate, pOp), -0.01f, 1.15f);
            canvas.Restore();
        }

        // 3 Etapas Técnicas à direita
        float cDy = Tween(t, 0.30, 7.50, 6f, -8f, EaseLinear);
        DrawStep(canvas, "01 · BARCO AUTÔNOMO ASDS", ColCyan, "4 Propulsores Azimutais", "Mantém posição por GPS diferencial nas ondas.", 1144f, 256f + cDy, t, 0.55, fonts);
        DrawStep(canvas, "02 · ABERTURA PNEUMÁTICA", ColGold, "4 Pernas de Carbono (T-3s)", "Hélio de alta pressão trava a envergadura de 18 m.", 1144f, 412f + cDy, t, 2.20, fonts);
        DrawStep(canvas, "03 · AMORTECIMENTO CRÍTICO", ColGreen, "Precisão de 2 Metros", "Colmeias de alumínio absorvem o impacto final.", 1144f, 568f + cDy, t, 4.25, fonts);

        DrawFooter(canvas, "RIG HIERÁRQUICO PARENT/IND · ABERTURA DE PERNAS + LOOP RADAR 360°", t, 0.70, 0.40, fonts);

        if (t <= 0.38)
            DrawWipeCover(canvas, ColFlameDeep, Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out), 0f);
        if (t >= 7.66)
            DrawWipeCover(canvas, ColDarkSlate, 0f, Tween(t, 7.66, 0.34, 1160f, 0f, EasePower3In));
    }

    // ATO 04 (24..30s): REVOLUÇÃO DA REUTILIZAÇÃO ORBITAL
    private static void RenderScene04(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            t + 24.0,
            Tween(t, 0, 6.0, 100f, -100f, EaseLinear),
            Tween(t, 0, 6.0, 50f, -50f, EaseLinear),
            Tween(t, 0, 6.0, 0f, -144f, EaseLinear),
            Tween(t, 0, 6.0, 0f, -96f, EaseLinear)
        );

        DrawKicker(canvas, "ERA DA REUTILIZAÇÃO · ATO 04", ColGold, t, 0.20, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "DE DESCARTÁVEL PARA LINHA AÉREA ORBITAL", t, 0.26, 0.42, fonts);

        var sealRect = new SKRect(192f, 224f, 192f + 190f, 224f + 190f);
        RenderLottieFit(canvas, lotties.ReuseSeal, t, loop: false, sealRect);

        float opH = Tween(t, 0.38, 0.48, 0f, 1f, EasePower3Out);
        float dxH = Tween(t, 0.38, 0.48, 22f, 0f, EasePower3Out);
        DrawTextLine(canvas, "10× MENOS CUSTO PARA IR À ÓRBITA", 412f + dxH, 248f, fonts.Mont900, fonts.FallbackSymbol, 50f, WithAlpha(ColWhite, opH), -0.02f, 1.08f);
        DrawTextLine(canvas, "Recuperar o primeiro estágio preserva 70% do valor total do foguete.", 412f + dxH, 316f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, opH), 0f, 1.25f);

        DrawTriadCol(canvas, 192f, 486f, 442f, "20+ VOOS", ColCyan, "MESMO BOOSTER", "Inspeção rápida e reabastecimento entre missões.", t, 0.70, fonts);
        DrawTriadSep(canvas, 686f, 486f, 290f, t, 0.84);
        DrawTriadCol(canvas, 739f, 486f, 442f, "400+", ColGreen, "POUSOS COM SUCESSO", "Rotina semanal em terra firme e alto-mar.", t, 0.96, fonts);
        DrawTriadSep(canvas, 1233f, 486f, 290f, t, 1.10);
        DrawTriadCol(canvas, 1286f, 486f, 442f, "70%", ColGold, "DO CUSTO SALVO", "Motores Merlin e aviônica voltam intactos.", t, 1.22, fonts);

        DrawFooter(canvas, "RENDERIZADO 100% EM C# SKOTTIE (8 THREADS SKIA) + GTX 1660 H264_NVENC", t, 1.40, 0.45, fonts);

        if (t <= 0.40)
            DrawWipeCover(canvas, ColDarkSlate, 0f, Tween(t, 0.0, 0.40, 0f, -1160f, EasePower3Out));
    }

    private static void DrawHubLabel(SKCanvas canvas, string text, float x, float y, SKColor col, double t, double start, FontPack fonts)
    {
        float op = Tween(t, start, 0.32, 0f, 1f, EasePower2Out);
        float dy = Tween(t, start, 0.32, 8f, 0f, EasePower2Out);
        if (op > 0.001f)
            DrawTextLine(canvas, text, x, y + dy, fonts.Inter700, fonts.FallbackSymbol, 15f, WithAlpha(col, op), 0.10f, 1.15f);
    }

    private static void DrawStep(SKCanvas canvas, string badge, SKColor bCol, string head, string copy, float x, float y, double t, double st, FontPack fonts)
    {
        float op = Tween(t, st, 0.45, 0f, 1f, EasePower3Out);
        float dx = Tween(t, st, 0.45, 24f, 0f, EasePower3Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, badge, x + dx, y, fonts.Inter800, fonts.FallbackSymbol, 16f, WithAlpha(bCol, op), 0.14f, 1.15f);
        DrawTextLine(canvas, head, x + dx, y + 26f, fonts.Mont800, fonts.FallbackSymbol, 32f, WithAlpha(ColWhite, op), 0f, 1.12f);
        DrawWrappedText(canvas, copy, x + dx, y + 68f, 640f, fonts.Inter400, fonts.FallbackSymbol, 25f, WithAlpha(ColTextBody, op), 1.26f);
    }

    private static void DrawTriadCol(SKCanvas canvas, float x, float y, float maxW, string val, SKColor vCol, string title, string desc, double t, double st, FontPack fonts)
    {
        float op = Tween(t, st, 0.48, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, 0.48, 26f, 0f, EasePower3Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, val, x, y + dy, fonts.Mont900, fonts.FallbackSymbol, 68f, WithAlpha(vCol, op), -0.03f, 1.0f);
        DrawTextLine(canvas, title, x, y + 86f + dy, fonts.Mont800, fonts.FallbackSymbol, 27f, WithAlpha(ColWhite, op), 0.02f, 1.15f);
        DrawWrappedText(canvas, desc, x, y + 130f + dy, maxW, fonts.Inter400, fonts.FallbackSymbol, 26f, WithAlpha(ColTextMuted, op), 1.30f);
    }

    private static void DrawTriadSep(SKCanvas canvas, float x, float y, float h, double t, double st)
    {
        float sy = Tween(t, st, 0.42, 0f, 1f, EasePower2Out);
        if (sy <= 0.001f) return;
        using var p = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
        canvas.DrawRect(new SKRect(x, y, x + 1.5f, y + h * sy), p);
    }

    private static void DrawBackground(SKCanvas canvas, double globalT, float glowDx, float glowDy, float gridDx, float gridDy)
    {
        using (var sh = SKShader.CreateRadialGradient(new SKPoint(Width * 0.50f, Height * 0.34f), 1280f, new[] { ColBgInner, ColBgMid, ColBgOuter }, new[] { 0f, 0.68f, 1f }, SKShaderTileMode.Clamp))
        using (var p = new SKPaint { Shader = sh, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p);

        using (var starPaint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true })
        {
            for (int i = 0; i < Stars.Length; i++)
            {
                var st = Stars[i];
                float twinkle = 0.65f + 0.35f * (float)Math.Sin(globalT * 2.4 + i * 0.9);
                starPaint.Color = new SKColor(226, 232, 240, (byte)(st.A * twinkle));
                canvas.DrawCircle(st.X, st.Y, st.R, starPaint);
            }
        }

        using (var s1 = SKShader.CreateRadialGradient(new SKPoint(460f + glowDx, 380f + glowDy), 640f, new[] { new SKColor(56, 189, 248, 34), new SKColor(56, 189, 248, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
        using (var p1 = new SKPaint { Shader = s1, BlendMode = SKBlendMode.Plus, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p1);

        using (var s2 = SKShader.CreateRadialGradient(new SKPoint(1480f + glowDx, 720f + glowDy), 640f, new[] { new SKColor(255, 107, 44, 30), new SKColor(255, 107, 44, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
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
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 104f + dy, fonts.Inter700, fonts.FallbackSymbol, 19f, WithAlpha(col, op), 0.16f, 1.15f);
    }

    private static void DrawSceneTitle(SKCanvas canvas, string text, double t, double st, double dur, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, dur, 18f, 0f, EasePower3Out);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 134f + dy, fonts.Mont900, fonts.FallbackSymbol, 44f, WithAlpha(ColWhite, op), -0.02f, 1.08f);
    }

    private static void DrawFooter(SKCanvas canvas, string text, double t, double st, double dur, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, EasePower2Out);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 924f, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(ColTextMuted, op), 0.14f, 1.15f);
    }

    private static void DrawWipeCover(SKCanvas canvas, SKColor col, float dx, float dy)
    {
        using var p = new SKPaint { Color = col, Style = SKPaintStyle.Fill };
        canvas.DrawRect(new SKRect(-40f + dx, -40f + dy, Width + 40f + dx, Height + 40f + dy), p);
    }

    private static void RenderLottieFit(SKCanvas canvas, Animation anim, double timeSec, bool loop, SKRect box, float opacity = 1.0f)
    {
        if (opacity <= 0.001f) return;
        double dur = Math.Max(0.01, anim.Duration.TotalSeconds);
        double tSeek = loop ? (timeSec % dur) : Math.Clamp(timeSec, 0.0, Math.Max(0.0, dur - 0.001));
        anim.SeekFrameTime(tSeek);

        float aw = Math.Max(1f, anim.Size.Width), ah = Math.Max(1f, anim.Size.Height);
        float sc = Math.Min(box.Width / aw, box.Height / ah);
        float dw = aw * sc, dh = ah * sc;
        var dst = new SKRect(box.Left + (box.Width - dw) * 0.5f, box.Top + (box.Height - dh) * 0.5f, box.Left + (box.Width + dw) * 0.5f, box.Top + (box.Height + dh) * 0.5f);

        if (opacity < 0.999f)
        {
            using var lp = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Clamp((int)(opacity * 255f), 0, 255)) };
            int sv = canvas.SaveLayer(dst, lp);
            anim.Render(canvas, dst);
            canvas.RestoreToCount(sv);
        }
        else anim.Render(canvas, dst);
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
