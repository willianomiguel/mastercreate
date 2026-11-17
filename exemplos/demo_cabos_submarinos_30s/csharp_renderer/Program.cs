using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using SkiaSharp.Skottie;

namespace DemoCabosRenderer;

internal static class Program
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Fps = 30;
    private const double TotalDuration = 30.0;
    private const int TotalFrames = (int)(TotalDuration * Fps); // 900 frames

    private static readonly SKColor ColBgInner = SKColor.Parse("#0b2239");
    private static readonly SKColor ColBgMid = SKColor.Parse("#061220");
    private static readonly SKColor ColBgOuter = SKColor.Parse("#040a13");
    private static readonly SKColor ColCyan = SKColor.Parse("#38bdf8");
    private static readonly SKColor ColCyanLight = SKColor.Parse("#7dd3fc");
    private static readonly SKColor ColOceanWipe = SKColor.Parse("#0c4a6e");
    private static readonly SKColor ColOrange = SKColor.Parse("#d9541e");
    private static readonly SKColor ColOrangeBright = SKColor.Parse("#ff7b3a");
    private static readonly SKColor ColOrangeSoft = SKColor.Parse("#ff8c5a");
    private static readonly SKColor ColCopperLight = SKColor.Parse("#fdba74");
    private static readonly SKColor ColGold = SKColor.Parse("#ffd166");
    private static readonly SKColor ColDarkSlate = SKColor.Parse("#0f172a");
    private static readonly SKColor ColWhite = SKColor.Parse("#ffffff");
    private static readonly SKColor ColTextBody = SKColor.Parse("#cbd5e1");
    private static readonly SKColor ColTextMuted = SKColor.Parse("#94a3b8");
    private static readonly SKColor ColCaption = SKColor.Parse("#e2e8f0");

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
        public required Animation Satellite { get; init; }
        public required Animation Globe { get; init; }
        public required Animation CableCutaway { get; init; }
        public required Animation DiverRig { get; init; }
        public required Animation WeldSpark { get; init; }
        public required Animation SonarLoop { get; init; }
        public required Animation OpticalSeal { get; init; }

        public void Dispose()
        {
            Satellite.Dispose();
            Globe.Dispose();
            CableCutaway.Dispose();
            DiverRig.Dispose();
            WeldSpark.Dispose();
            SonarLoop.Dispose();
            OpticalSeal.Dispose();
        }
    }

    public static int Main(string[] args)
    {
        string mode = "multicore-nvenc";
        int workerThreads = 8;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--mode" && i + 1 < args.Length)
                mode = args[++i].ToLowerInvariant();
            else if (args[i] == "--threads" && i + 1 < args.Length && int.TryParse(args[++i], out int wt))
                workerThreads = Math.Clamp(wt, 1, 32);
        }

        string baseDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        if (!Directory.Exists(Path.Combine(baseDir, "assets")))
            baseDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));

        return mode switch
        {
            "single" => RunSingleThread(baseDir),
            "multicore-cpu" => RunMultiCore(baseDir, workerThreads, useNvenc: false),
            "multicore-nvenc" => RunMultiCore(baseDir, workerThreads, useNvenc: true),
            _ => throw new ArgumentException($"Modo inválido: {mode}"),
        };
    }

    private static int RunSingleThread(string baseDir)
    {
        var totalSw = Stopwatch.StartNew();

        string fontsDir = Path.Combine(baseDir, "assets", "fonts");
        string lottieDir = Path.Combine(baseDir, "assets", "lottie");
        string outputMp4 = Path.Combine(baseDir, "cabos_30s_csharp_single.mp4");
        string tempAudioWav = Path.Combine(baseDir, "csharp_renderer", "temp_mix_single.wav");

        Console.WriteLine("[Single-Core CPU (1T Skia + libx264)] Iniciando render do zero...");
        using var fonts = LoadFonts(fontsDir);
        using var lotties = CreateLottiePackFromBytes(LoadLottieBytes(lottieDir));

        var audioSw = Stopwatch.StartNew();
        BuildMasterAudio(baseDir, $"\"{tempAudioWav}\"");
        audioSw.Stop();

        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Falha SKSurface.");
        var canvas = surface.Canvas;

        var ffmpegPsi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-f rawvideo -pix_fmt bgra -s {Width}x{Height} -r {Fps} -i - " +
                $"-i \"{tempAudioWav}\" " +
                $"-c:v libx264 -preset fast -crf 16 -pix_fmt yuv420p " +
                $"-c:a aac -b:a 192k -shortest -movflags +faststart -threads 4 " +
                $"\"{outputMp4}\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        var renderSw = Stopwatch.StartNew();
        using (var ffmpeg = Process.Start(ffmpegPsi)!)
        {
            Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
            Stream stdin = ffmpeg.StandardInput.BaseStream;
            int frameBytes = Width * Height * 4;
            byte[] buf = new byte[frameBytes];

            for (int f = 0; f < TotalFrames; f++)
            {
                RenderFrame(canvas, f / (double)Fps, fonts, lotties);
                canvas.Flush();
                using var pm = surface.PeekPixels();
                Marshal.Copy(pm.GetPixels(), buf, 0, frameBytes);
                stdin.Write(buf, 0, frameBytes);
            }

            stdin.Flush();
            stdin.Close();
            ffmpeg.WaitForExit();
            string err = stderrTask.GetAwaiter().GetResult();
            if (ffmpeg.ExitCode != 0) throw new InvalidOperationException(err);
        }
        renderSw.Stop();
        if (File.Exists(tempAudioWav)) File.Delete(tempAudioWav);

        totalSw.Stop();
        double e2eFps = TotalFrames / totalSw.Elapsed.TotalSeconds;
        Console.WriteLine($"[Single-Core CPU] Áudio: {audioSw.Elapsed.TotalSeconds:F2}s | Vídeo+Encode: {renderSw.Elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"[Single-Core CPU] TEMPO TOTAL: {totalSw.Elapsed.TotalSeconds:F2}s ({e2eFps:F1} fps) -> {outputMp4}");
        return 0;
    }

    private static int RunMultiCore(string baseDir, int workerThreads, bool useNvenc)
    {
        var totalSw = Stopwatch.StartNew();
        string label = useNvenc
            ? $"Multi-Core ({workerThreads}T Skia) + NVENC (GTX 1660)"
            : $"Multi-Core ({workerThreads}T Skia) + libx264 (CPU)";
        string suffix = useNvenc ? "multicore_nvenc" : "multicore_cpu";

        string fontsDir = Path.Combine(baseDir, "assets", "fonts");
        string lottieDir = Path.Combine(baseDir, "assets", "lottie");
        string workDir = Path.Combine(baseDir, "csharp_renderer");
        string outputMp4 = Path.Combine(baseDir, $"cabos_30s_csharp_{suffix}.mp4");
        string tempAudioM4a = Path.Combine(workDir, $"temp_audio_{suffix}.m4a");
        string tempVideoMp4 = Path.Combine(workDir, $"temp_video_{suffix}.mp4");

        Console.WriteLine($"[{label}] Iniciando render 1920x1080 @ 30fps ({TotalFrames} quadros, 7 Lotties + Voz PT-BR)...");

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

        string videoCodecArgs = useNvenc
            ? "-c:v h264_nvenc -preset p4 -rc vbr -cq 19 -b:v 0"
            : "-c:v libx264 -preset fast -crf 16 -pix_fmt yuv420p -threads 8";

        var ffmpegPsi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-f rawvideo -pix_fmt bgra -s {Width}x{Height} -r {Fps} -i - " +
                $"-an {videoCodecArgs} \"{tempVideoMp4}\"",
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
        Console.WriteLine($"[{label}] Desenho Skia: {pureDrawDoneSec:F2}s ({drawFps:F1} fps) | Vídeo+Encode: {renderSw.Elapsed.TotalSeconds:F2}s | Áudio paralelo: {audioSec:F2}s | Mux: {muxSw.Elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"[{label}] TEMPO TOTAL: {totalSw.Elapsed.TotalSeconds:F2}s ({e2eFps:F1} fps efetivos) -> {outputMp4}");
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
        string bgm = Path.Combine(aud, "bgm_abyss_30s.wav");
        string wsh = Path.Combine(aud, "sfx_whoosh.wav");
        string hit = Path.Combine(aud, "sfx_sub_hit.wav");
        string pop = Path.Combine(aud, "sfx_laser_pop.wav");
        string spk = Path.Combine(aud, "sfx_weld_spark.wav");
        string snr = Path.Combine(aud, "sfx_sonar_ping.wav");

        string filter = string.Join(";", new[]
        {
            "[4:a]atrim=0:30,asetpts=PTS-STARTPTS,volume=0.22,afade=t=in:st=0:d=0.5,afade=t=out:st=28.6:d=1.4[bgm]",
            "[0:a]volume=1.05,adelay=280|280[v1]",
            "[1:a]volume=1.05,adelay=8340|8340[v2]",
            "[2:a]volume=1.05,adelay=16340|16340[v3]",
            "[3:a]volume=1.05,adelay=24280|24280[v4]",
            "[5:a]volume=0.38,adelay=7650|7650[s1]",
            "[5:a]volume=0.38,adelay=15650|15650[s2]",
            "[6:a]volume=0.34,adelay=8900|8900[s3]",
            "[6:a]volume=0.36,adelay=24020|24020[s4]",
            "[7:a]volume=0.30,adelay=880|880[s5]",
            "[7:a]volume=0.30,adelay=9150|9150[s6]",
            "[7:a]volume=0.32,adelay=24950|24950[s7]",
            "[8:a]volume=0.36,adelay=18650|18650[s8]",
            "[9:a]volume=0.30,adelay=20480|20480[s9]",
            "[bgm][v1][v2][v3][v4][s1][s2][s3][s4][s5][s6][s7][s8][s9]amix=inputs=14:duration=first:dropout_transition=0:normalize=0,loudnorm=I=-16:TP=-1.8:LRA=8[outa]"
        });

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-i \"{v1}\" -i \"{v2}\" -i \"{v3}\" -i \"{v4}\" " +
                $"-i \"{bgm}\" -i \"{wsh}\" -i \"{hit}\" -i \"{pop}\" -i \"{spk}\" -i \"{snr}\" " +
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
            "satellite_myth_orbit.json",
            "globe_cable_network.json",
            "cable_armor_cutaway.json",
            "deep_diver_rig.json",
            "weld_arc_spark.json",
            "sonar_radar_loop.json",
            "optical_seal_complete.json",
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
            Satellite = FromMem("satellite_myth_orbit.json"),
            Globe = FromMem("globe_cable_network.json"),
            CableCutaway = FromMem("cable_armor_cutaway.json"),
            DiverRig = FromMem("deep_diver_rig.json"),
            WeldSpark = FromMem("weld_arc_spark.json"),
            SonarLoop = FromMem("sonar_radar_loop.json"),
            OpticalSeal = FromMem("optical_seal_complete.json"),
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

    // ATO 01 (0..8s)
    private static void RenderScene01(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 8.0, -110f, 110f, EaseLinear),
            Tween(t, 0, 8.0, 50f, -50f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -192f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -144f, EaseLinear)
        );

        DrawKicker(canvas, "INFRAESTRUTURA INVISÍVEL · ATO 01", ColCyan, t, 0.05, 0.35, EasePower3Out, fonts);
        DrawSceneTitle(canvas, "SATÉLITE NO ESPAÇO × CABOS NO OCEANO", t, 0.12, 0.45, fonts);

        float divSy = Tween(t, 0.18, 0.50, 0f, 1f, EasePower2Out);
        if (divSy > 0.001f)
        {
            float cy = 232f + 320f;
            float hh = 320f * divSy;
            using var p = new SKPaint { Color = new SKColor(255, 255, 255, 36), IsAntialias = true };
            canvas.DrawRect(new SKRect(816f, cy - hh, 818f, cy + hh), p);
        }

        // Esquerda: Satélite (x=192, y=236)
        {
            float op1 = Tween(t, 0.22, 0.40, 0f, 1f, EasePower2Out);
            float dx1 = Tween(t, 0.22, 0.40, -18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "MITO · ESPAÇO (0,4%)", 192f + dx1, 236f, fonts.Mont800, fonts.FallbackSymbol, 28f, WithAlpha(ColTextMuted, op1), -0.01f, 1.2f);

            float op2 = Tween(t, 0.30, 0.40, 0f, 1f, EasePower2Out);
            float dx2 = Tween(t, 0.30, 0.40, -18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "Sinal distante e latência alta.", 192f + dx2, 278f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, op2), 0f, 1.28f);

            RenderLottieFit(canvas, lotties.Satellite, t, loop: false, new SKRect(232f, 332f, 232f + 420f, 332f + 420f));
        }

        // Direita: Rede Submarina (x=868, y=236)
        {
            float op1 = Tween(t, 0.28, 0.40, 0f, 1f, EasePower2Out);
            float dx1 = Tween(t, 0.28, 0.40, 18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "REALIDADE · FUNDO DO MAR (99%)", 868f + dx1, 236f, fonts.Mont800, fonts.FallbackSymbol, 28f, WithAlpha(ColCyan, op1), -0.01f, 1.2f);

            float op2 = Tween(t, 0.36, 0.40, 0f, 1f, EasePower2Out);
            float dx2 = Tween(t, 0.36, 0.40, 18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "Feixes de luz cruzando bacias oceânicas.", 868f + dx2, 278f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, op2), 0f, 1.28f);

            var gRect = new SKRect(868f, 326f, 868f + 740f, 326f + 460f);
            float gSc = Tween(t, 0.20, 7.50, 0.97f, 1.03f, EaseLinear);
            float gDy = Tween(t, 0.20, 7.50, 8f, -6f, EaseLinear);

            canvas.Save();
            canvas.Translate(gRect.MidX, gRect.MidY + gDy);
            canvas.Scale(gSc);
            canvas.Translate(-gRect.MidX, -gRect.MidY);

            RenderLottieFit(canvas, lotties.Globe, t, loop: false, gRect);
            DrawHubLabel(canvas, "NOVA YORK", 868f + 82f, 326f + 92f, ColCaption, t, 0.40, fonts);
            DrawHubLabel(canvas, "FORTALEZA", 868f + 162f, 326f + 332f, ColOrangeSoft, t, 0.70, fonts);
            DrawHubLabel(canvas, "LISBOA", 868f + 382f, 326f + 104f, ColCyanLight, t, 1.00, fonts);
            DrawHubLabel(canvas, "TÓQUIO", 868f + 596f, 326f + 214f, ColGold, t, 1.30, fonts);
            canvas.Restore();
        }

        DrawFooter(canvas, "TELEGEOGRAPHY · 99% DO TRÁFEGO INTERCONTINENTAL VIA FIBRA SUBMARINA", t, 0.60, 0.40, fonts);

        if (t >= 7.66)
            DrawWipeCover(canvas, ColOceanWipe, Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In), 0f);
    }

    private static void DrawHubLabel(SKCanvas canvas, string text, float x, float y, SKColor col, double t, double start, FontPack fonts)
    {
        float op = Tween(t, start, 0.32, 0f, 1f, EasePower2Out);
        float dy = Tween(t, start, 0.32, 8f, 0f, EasePower2Out);
        if (op > 0.001f)
            DrawTextLine(canvas, text, x, y + dy, fonts.Inter700, fonts.FallbackSymbol, 15f, WithAlpha(col, op), 0.10f, 1.15f);
    }

    // ATO 02 (8..16s)
    private static void RenderScene02(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 8.0, 120f, -120f, EaseLinear),
            Tween(t, 0, 8.0, -60f, 60f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -192f, EaseLinear),
            Tween(t, 0, 8.0, 0f, 144f, EaseLinear)
        );

        DrawKicker(canvas, "ENGENHARIA ABISSAL · ATO 02", ColGold, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "BLINDAGEM EM CORTE PARA UM FIO DE VIDRO", t, 0.28, 0.45, fonts);

        var stRect = new SKRect(164f, 224f, 164f + 980f, 224f + 620f);
        float stSc = Tween(t, 0.15, 7.60, 0.96f, 1.03f, EaseLinear);
        float stDx = Tween(t, 0.15, 7.60, -10f, 10f, EaseLinear);

        canvas.Save();
        canvas.Translate(stRect.MidX + stDx, stRect.MidY);
        canvas.Scale(stSc);
        canvas.Translate(-stRect.MidX, -stRect.MidY);

        RenderLottieFit(canvas, lotties.CableCutaway, t, loop: false, stRect);
        DrawHubLabel(canvas, "CAPA E AÇO TRANÇADO", 164f + 62f, 224f + 132f, ColTextBody, t, 0.55, fonts);
        DrawHubLabel(canvas, "TUBO DE COBRE ENERGIZADO", 164f + 372f, 224f + 468f, ColCopperLight, t, 1.00, fonts);
        DrawHubLabel(canvas, "FIBRAS DE SÍLICA PURA", 164f + 668f, 224f + 114f, ColCyan, t, 1.45, fonts);
        canvas.Restore();

        // Métricas Zero-Chrome (x=1204, y=266)
        {
            float mx = 1204f, my = 266f;
            float nOp = Tween(t, 0.85, 0.42, 0f, 1f, EasePower3Out);
            float nDy = Tween(t, 0.85, 0.42, 18f, 0f, EasePower3Out);
            int val = (int)Math.Round(Tween(t, 0.90, 1.55, 0f, 8000f, EasePower2Out));
            string nStr = val >= 1000 ? $"{val / 1000}.{val % 1000:D3}" : val.ToString(CultureInfo.InvariantCulture);

            float nw = DrawTextLine(canvas, nStr, mx, my + nDy, fonts.Mont900, fonts.FallbackSymbol, 98f, WithAlpha(ColWhite, nOp), -0.03f, 1.0f);
            DrawTextLine(canvas, "M", mx + nw + 18f, my + 34f + nDy, fonts.Mont800, fonts.FallbackSymbol, 34f, WithAlpha(ColCyan, nOp), 0.08f, 1.0f);

            float d1Op = Tween(t, 1.01, 0.42, 0f, 1f, EasePower3Out);
            float d1Dy = Tween(t, 1.01, 0.42, 18f, 0f, EasePower3Out);
            DrawWrappedText(canvas, "Profundidade no leito abissal escuro.", mx, my + 114f + d1Dy, 520f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, d1Op), 1.30f);

            float hairY = my + 220f;
            float hs = Tween(t, 2.75, 0.50, 0f, 1f, EasePower3Out);
            if (hs > 0.001f)
            {
                using var hp = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
                canvas.DrawRect(new SKRect(mx, hairY, mx + 520f * hs, hairY + 1.5f), hp);
            }

            float sOp = Tween(t, 2.95, 0.45, 0f, 1f, EasePower3Out);
            float sDy = Tween(t, 2.95, 0.45, 18f, 0f, EasePower3Out);
            DrawTextLine(canvas, "17 MM", mx, hairY + 30f + sDy, fonts.Mont900, fonts.FallbackSymbol, 68f, WithAlpha(ColOrangeBright, sOp), -0.01f, 1.0f);
            DrawWrappedText(canvas, "Fino como mangueira de jardim em alto-mar.", mx, hairY + 110f + sDy, 520f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, sOp), 1.30f);
        }

        DrawFooter(canvas, "CORTE TELESCÓPICO MULTICAMADAS · PULSOS ÓPTICOS CONTÍNUOS A 60 FPS", t, 0.70, 0.40, fonts);

        if (t <= 0.38)
            DrawWipeCover(canvas, ColOceanWipe, Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out), 0f);
        if (t >= 7.66)
            DrawWipeCover(canvas, ColOrange, Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In), 0f);
    }

    // ATO 03 (16..24s)
    private static void RenderScene03(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 8.0, -110f, 110f, EaseLinear),
            Tween(t, 0, 8.0, -60f, 60f, EaseLinear),
            Tween(t, 0, 8.0, -192f, 0f, EaseLinear),
            Tween(t, 0, 8.0, 0f, -144f, EaseLinear)
        );

        DrawKicker(canvas, "REPARO ROBÓTICO · ATO 03", ColCyan, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "CIRURGIA ÓPTICA NO ESCURO DO ABISMO", t, 0.28, 0.45, fonts);

        float flSc = Tween(t, 0.25, 0.50, 0f, 1f, EasePower2Out);
        if (flSc > 0.001f)
        {
            float cx = 192f + 768f, hw = 768f * flSc;
            using var fp = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
            canvas.DrawRect(new SKRect(cx - hw, 842f, cx + hw, 844f), fp);
        }

        RenderLottieFit(canvas, lotties.DiverRig, t, loop: false, new SKRect(154f, 198f, 154f + 660f, 198f + 660f));
        RenderLottieFit(canvas, lotties.WeldSpark, t, loop: false, new SKRect(504f, 404f, 504f + 260f, 404f + 260f));

        if (t >= 4.45)
        {
            float sOp = Tween(t, 4.45, 0.42, 0f, 1f, EaseLinear);
            float sSc = Tween(t, 4.45, 0.42, 0.65f, 1.0f, p => EaseBackOut(p, 1.5));
            float sDy = Tween(t, 4.45, 0.42, 24f, 0f, p => EaseBackOut(p, 1.5));
            var sRect = new SKRect(856f, 492f, 856f + 240f, 492f + 240f);
            canvas.Save();
            canvas.Translate(sRect.MidX, sRect.MidY + sDy);
            canvas.Scale(sSc);
            canvas.Translate(-sRect.MidX, -sRect.MidY);
            RenderLottieFit(canvas, lotties.SonarLoop, t, loop: true, sRect, sOp);
            canvas.Restore();
        }

        if (t >= 2.65)
        {
            float pOp = Tween(t, 2.65, 0.24, 0f, 1f, EasePower2Out);
            float pSc = Tween(t, 2.65, 0.34, 0.78f, 1.0f, p => EaseBackOut(p, 1.6));
            float pDy = Tween(t, 2.65, 0.34, 14f, 0f, p => EaseBackOut(p, 1.6));
            float tw = MeasureTrackedText("FIBRA SOLDADA!", fonts.Mont900, fonts.FallbackSymbol, 27f, -0.01f);
            var pill = new SKRect(424f, 222f, 424f + tw + 52f, 222f + 62f);

            canvas.Save();
            canvas.Translate(pill.MidX, pill.MidY + pDy);
            canvas.Scale(pSc);
            canvas.Translate(-pill.MidX, -pill.MidY);
            using var bp = new SKPaint { Color = WithAlpha(ColWhite, pOp), IsAntialias = true };
            canvas.DrawRoundRect(pill, 20f, 20f, bp);
            DrawTextLine(canvas, "FIBRA SOLDADA!", 424f + 26f, 222f + 15f, fonts.Mont900, fonts.FallbackSymbol, 27f, WithAlpha(ColDarkSlate, pOp), -0.01f, 1.15f);
            canvas.Restore();
        }

        float cDy = Tween(t, 0.30, 7.50, 6f, -8f, EaseLinear);
        DrawStep(canvas, "01 · ROBÔ ROV ARTICULADO", ColCyan, "Chassi → Braço → Garra", "Localiza o rompimento no escuro abissal.", 1152f, 258f + cDy, t, 0.55, fonts);
        DrawStep(canvas, "02 · FUSÃO A ARCO VOLTAICO", ColGold, "Precisão de Mícron", "Reconecta o vidro e restaura o pulso laser.", 1152f, 412f + cDy, t, 2.70, fonts);
        DrawStep(canvas, "03 · VARREDURA SONAR CONTÍNUA", ColOrangeSoft, "Monitoramento 24/7", "Detecta atenuação óptica em milissegundos.", 1152f, 566f + cDy, t, 4.55, fonts);

        DrawFooter(canvas, "RIG HIERÁRQUICO ROV + ARCO PLASMA + SONAR LOOP SEM COSTURA", t, 0.70, 0.40, fonts);

        if (t <= 0.38)
            DrawWipeCover(canvas, ColOrange, Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out), 0f);
        if (t >= 7.66)
            DrawWipeCover(canvas, ColDarkSlate, 0f, Tween(t, 7.66, 0.34, 1160f, 0f, EasePower3In));
    }

    private static void DrawStep(SKCanvas canvas, string badge, SKColor bCol, string head, string copy, float x, float y, double t, double st, FontPack fonts)
    {
        float op = Tween(t, st, 0.45, 0f, 1f, EasePower3Out);
        float dx = Tween(t, st, 0.45, 24f, 0f, EasePower3Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, badge, x + dx, y, fonts.Inter800, fonts.FallbackSymbol, 16f, WithAlpha(bCol, op), 0.14f, 1.15f);
        DrawTextLine(canvas, head, x + dx, y + 26f, fonts.Mont800, fonts.FallbackSymbol, 33f, WithAlpha(ColWhite, op), 0f, 1.12f);
        DrawTextLine(canvas, copy, x + dx, y + 70f, fonts.Inter400, fonts.FallbackSymbol, 27f, WithAlpha(ColTextBody, op), 0f, 1.26f);
    }

    // ATO 04 (24..30s)
    private static void RenderScene04(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        DrawBackground(
            canvas,
            Tween(t, 0, 6.0, 100f, -100f, EaseLinear),
            Tween(t, 0, 6.0, 50f, -50f, EaseLinear),
            Tween(t, 0, 6.0, 0f, -144f, EaseLinear),
            Tween(t, 0, 6.0, 0f, -96f, EaseLinear)
        );

        DrawKicker(canvas, "ESCALA PLANETÁRIA · ATO 04", ColGold, t, 0.20, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "A REDE FÍSICA QUE SUSTENTA A NUVEM", t, 0.26, 0.42, fonts);

        var sealRect = new SKRect(192f, 226f, 192f + 180f, 226f + 180f);
        canvas.Save();
        canvas.Translate(sealRect.MidX, sealRect.MidY);
        canvas.RotateDegrees(Tween(t, 1.50, 4.40, 0f, 6f, EaseSineInOut));
        canvas.Scale(Tween(t, 1.50, 4.40, 1.0f, 1.05f, EaseSineInOut));
        canvas.Translate(-sealRect.MidX, -sealRect.MidY);
        RenderLottieFit(canvas, lotties.OpticalSeal, t, loop: false, sealRect);
        canvas.Restore();

        float opH = Tween(t, 0.38, 0.48, 0f, 1f, EasePower3Out);
        float dxH = Tween(t, 0.38, 0.48, 22f, 0f, EasePower3Out);
        DrawTextLine(canvas, "1,4 MILHÃO DE KM NO LEITO MARINHO", 400f + dxH, 246f, fonts.Mont900, fonts.FallbackSymbol, 50f, WithAlpha(ColWhite, opH), -0.02f, 1.08f);
        DrawTextLine(canvas, "Mais de 550 cabos ativos transmitindo terabits na velocidade da luz.", 400f + dxH, 314f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, opH), 0f, 1.25f);

        var triadRect = new SKRect(192f, 486f, 192f + 1536f, 486f + 300f);
        canvas.Save();
        canvas.Translate(triadRect.MidX, triadRect.MidY + Tween(t, 0.50, 5.50, 4f, -4f, EaseLinear));
        canvas.Scale(Tween(t, 0.50, 5.50, 0.99f, 1.02f, EaseLinear));
        canvas.Translate(-triadRect.MidX, -triadRect.MidY);

        DrawTriadCol(canvas, 192f, 486f, 442f, "99%", ColCyan, "DADOS GLOBAIS", "Vídeos, Pix e nuvem cruzando oceanos.", t, 0.72, fonts);
        DrawTriadSep(canvas, 686f, 486f, 300f, t, 0.86);
        DrawTriadCol(canvas, 739f, 486f, 442f, "380 Tbps", ColOrangeBright, "POR CABO NOVO", "Capacidade óptica em pares de sílica.", t, 0.98, fonts);
        DrawTriadSep(canvas, 1233f, 486f, 300f, t, 1.12);
        DrawTriadCol(canvas, 1286f, 486f, 442f, "35 VOLTAS", ColGold, "NA TERRA", "Extensão somada da malha submarina.", t, 1.24, fonts);
        canvas.Restore();

        DrawFooter(canvas, "MASTER CREATE · EPISÓDIO INÉDITO 30S DO ZERO (VOZ + 7 LOTTIES + SKOTTIE C#)", t, 1.45, 0.45, fonts);

        if (t <= 0.40)
            DrawWipeCover(canvas, ColDarkSlate, 0f, Tween(t, 0.0, 0.40, 0f, -1160f, EasePower3Out));
    }

    private static void DrawTriadCol(SKCanvas canvas, float x, float y, float maxW, string val, SKColor vCol, string title, string desc, double t, double st, FontPack fonts)
    {
        float op = Tween(t, st, 0.48, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, 0.48, 26f, 0f, EasePower3Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, val, x, y + dy, fonts.Mont900, fonts.FallbackSymbol, 70f, WithAlpha(vCol, op), -0.03f, 1.0f);
        DrawTextLine(canvas, title, x, y + 88f + dy, fonts.Mont800, fonts.FallbackSymbol, 28f, WithAlpha(ColWhite, op), 0.02f, 1.15f);
        DrawWrappedText(canvas, desc, x, y + 132f + dy, maxW, fonts.Inter400, fonts.FallbackSymbol, 27f, WithAlpha(ColTextMuted, op), 1.30f);
    }

    private static void DrawTriadSep(SKCanvas canvas, float x, float y, float h, double t, double st)
    {
        float sy = Tween(t, st, 0.42, 0f, 1f, EasePower2Out);
        if (sy <= 0.001f) return;
        using var p = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
        canvas.DrawRect(new SKRect(x, y, x + 1.5f, y + h * sy), p);
    }

    private static void DrawBackground(SKCanvas canvas, float glowDx, float glowDy, float gridDx, float gridDy)
    {
        using (var sh = SKShader.CreateRadialGradient(new SKPoint(Width * 0.50f, Height * 0.36f), 1260f, new[] { ColBgInner, ColBgMid, ColBgOuter }, new[] { 0f, 0.68f, 1f }, SKShaderTileMode.Clamp))
        using (var p = new SKPaint { Shader = sh, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p);

        using (var s1 = SKShader.CreateRadialGradient(new SKPoint(-220f + 2360f * 0.28f + glowDx, -220f + 1520f * 0.38f + glowDy), 640f, new[] { new SKColor(56, 189, 248, 36), new SKColor(56, 189, 248, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
        using (var p1 = new SKPaint { Shader = s1, BlendMode = SKBlendMode.Plus, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p1);

        using (var s2 = SKShader.CreateRadialGradient(new SKPoint(-220f + 2360f * 0.74f + glowDx, -220f + 1520f * 0.64f + glowDy), 640f, new[] { new SKColor(255, 123, 58, 28), new SKColor(255, 123, 58, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp))
        using (var p2 = new SKPaint { Shader = s2, BlendMode = SKBlendMode.Plus, IsAntialias = true })
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p2);

        using var gp = new SKPaint { Color = new SKColor(56, 189, 248, 20), StrokeWidth = 1.6f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        for (float x = -240f + (gridDx % 48f); x <= Width + 48f; x += 48f)
            if (x >= -2f && x <= Width + 2f) canvas.DrawLine(x, 0f, x, Height, gp);
        for (float y = -240f + (gridDy % 48f); y <= Height + 48f; y += 48f)
            if (y >= -2f && y <= Height + 2f) canvas.DrawLine(0f, y, Width, y, gp);
    }

    private static void DrawKicker(SKCanvas canvas, string text, SKColor col, double t, double st, double dur, Func<double, double> ease, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, ease);
        float dy = Tween(t, st, dur, 12f, 0f, ease);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 106f + dy, fonts.Inter700, fonts.FallbackSymbol, 19f, WithAlpha(col, op), 0.16f, 1.15f);
    }

    private static void DrawSceneTitle(SKCanvas canvas, string text, double t, double st, double dur, FontPack fonts)
    {
        float op = Tween(t, st, dur, 0f, 1f, EasePower3Out);
        float dy = Tween(t, st, dur, 18f, 0f, EasePower3Out);
        if (op > 0.001f) DrawTextLine(canvas, text, 192f, 136f + dy, fonts.Mont900, fonts.FallbackSymbol, 45f, WithAlpha(ColWhite, op), -0.02f, 1.08f);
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
    private static double EaseSineInOut(double p) => -(Math.Cos(Math.PI * p) - 1.0) * 0.5;
    private static double EaseBackOut(double p, double o) => 1.0 + (o + 1.0) * Math.Pow(p - 1.0, 3.0) + o * Math.Pow(p - 1.0, 2.0);
}
