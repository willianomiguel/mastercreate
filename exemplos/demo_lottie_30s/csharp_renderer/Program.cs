using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using SkiaSharp.Skottie;

namespace DemoLottieRenderer;

internal static class Program
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Fps = 30;
    private const double TotalDuration = 30.0;
    private const int TotalFrames = (int)(TotalDuration * Fps); // 900 frames

    // Brand palette (MASTER CREATE)
    private static readonly SKColor ColBgInner = SKColor.Parse("#0e1e36");
    private static readonly SKColor ColBgMid = SKColor.Parse("#08111f");
    private static readonly SKColor ColBgOuter = SKColor.Parse("#050b14");
    private static readonly SKColor ColCyan = SKColor.Parse("#38bdf8");
    private static readonly SKColor ColCyanLight = SKColor.Parse("#7dd3fc");
    private static readonly SKColor ColOrange = SKColor.Parse("#d9541e");
    private static readonly SKColor ColOrangeBright = SKColor.Parse("#ff7b3a");
    private static readonly SKColor ColOrangeSoft = SKColor.Parse("#ff8c5a");
    private static readonly SKColor ColGold = SKColor.Parse("#ffd166");
    private static readonly SKColor ColBlueWipe = SKColor.Parse("#1f5d8c");
    private static readonly SKColor ColDarkSlate = SKColor.Parse("#0f172a");
    private static readonly SKColor ColWhite = SKColor.Parse("#ffffff");
    private static readonly SKColor ColTextBody = SKColor.Parse("#cbd5e1");
    private static readonly SKColor ColTextMuted = SKColor.Parse("#94a3b8");
    private static readonly SKColor ColCaption = SKColor.Parse("#e2e8f0");

    private sealed class FontPack : IDisposable
    {
        public required SKTypeface Mont900 { get; init; }
        public required SKTypeface Mont800 { get; init; }
        public required SKTypeface Mont700 { get; init; }
        public required SKTypeface Inter800 { get; init; }
        public required SKTypeface Inter700 { get; init; }
        public required SKTypeface Inter400 { get; init; }
        public required SKTypeface FallbackSymbol { get; init; }

        public void Dispose()
        {
            Mont900.Dispose();
            Mont800.Dispose();
            Mont700.Dispose();
            Inter800.Dispose();
            Inter700.Dispose();
            Inter400.Dispose();
            FallbackSymbol.Dispose();
        }
    }

    private sealed class LottiePack : IDisposable
    {
        public required Animation Flow { get; init; }
        public required Animation Subduction { get; init; }
        public required Animation ScientistRig { get; init; }
        public required Animation IdeaSpark { get; init; }
        public required Animation ChronoPanic { get; init; }
        public required Animation CheckSeal { get; init; }

        public void Dispose()
        {
            Flow.Dispose();
            Subduction.Dispose();
            ScientistRig.Dispose();
            IdeaSpark.Dispose();
            ChronoPanic.Dispose();
            CheckSeal.Dispose();
        }
    }

    public static int Main(string[] args)
    {
        string mode = "single";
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
        {
            baseDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));
        }

        if (mode == "single")
        {
            return RunSingleThread(baseDir);
        }
        else if (mode == "multicore-cpu")
        {
            return RunMultiCore(baseDir, workerThreads, useNvenc: false);
        }
        else if (mode == "multicore-nvenc")
        {
            return RunMultiCore(baseDir, workerThreads, useNvenc: true);
        }
        else
        {
            Console.Error.WriteLine($"Modo desconhecido: {mode}. Use single | multicore-cpu | multicore-nvenc");
            return 1;
        }
    }

    private static int RunSingleThread(string baseDir)
    {
        var totalSw = Stopwatch.StartNew();

        string fontsDir = Path.Combine(baseDir, "assets", "fonts");
        string lottieDir = Path.Combine(baseDir, "assets", "lottie");
        string audioDir = Path.Combine(baseDir, "assets", "audio");
        string outputMp4 = Path.Combine(baseDir, "demo_lottie_30s_csharp.mp4");
        string tempAudioWav = Path.Combine(baseDir, "csharp_renderer", "temp_mix_30s.wav");

        Console.WriteLine($"[Single-Core CPU] Diretório base: {baseDir}");

        using var fonts = LoadFonts(fontsDir);
        using var lotties = LoadLotties(lottieDir);

        var audioSw = Stopwatch.StartNew();
        BuildMasterAudioWav(audioDir, tempAudioWav);
        audioSw.Stop();
        Console.WriteLine($"[Single-Core CPU] Mix de áudio (-16 LUFS) concluído em {audioSw.Elapsed.TotalSeconds:F2}s");

        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException("Falha ao criar SKSurface 1920x1080.");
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
        using (var ffmpeg = Process.Start(ffmpegPsi) ?? throw new InvalidOperationException("Falha ao iniciar ffmpeg."))
        {
            Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
            Stream stdin = ffmpeg.StandardInput.BaseStream;

            int frameByteCount = Width * Height * 4;
            byte[] frameBuffer = new byte[frameByteCount];

            for (int frame = 0; frame < TotalFrames; frame++)
            {
                double globalTime = frame / (double)Fps;
                RenderFrame(canvas, globalTime, fonts, lotties);
                canvas.Flush();

                using var pixmap = surface.PeekPixels();
                Marshal.Copy(pixmap.GetPixels(), frameBuffer, 0, frameByteCount);
                stdin.Write(frameBuffer, 0, frameByteCount);

                if ((frame + 1) % 150 == 0 || frame == TotalFrames - 1)
                {
                    double elapsed = renderSw.Elapsed.TotalSeconds;
                    double curFps = (frame + 1) / Math.Max(0.001, elapsed);
                    Console.WriteLine($"  Quadro {frame + 1}/{TotalFrames} ({globalTime:F1}s) — {curFps:F1} fps");
                }
            }

            stdin.Flush();
            stdin.Close();
            ffmpeg.WaitForExit();
            string err = stderrTask.GetAwaiter().GetResult();
            if (ffmpeg.ExitCode != 0)
            {
                Console.Error.WriteLine(err);
                throw new InvalidOperationException($"FFmpeg falhou com código {ffmpeg.ExitCode}");
            }
        }
        renderSw.Stop();

        if (File.Exists(tempAudioWav))
            File.Delete(tempAudioWav);

        totalSw.Stop();
        double avgFps = TotalFrames / renderSw.Elapsed.TotalSeconds;
        Console.WriteLine($"[Single-Core CPU] Vídeo + encode finalizado em {renderSw.Elapsed.TotalSeconds:F2}s ({avgFps:F1} fps)!");
        Console.WriteLine($"[Single-Core CPU] Tempo total ponta a ponta: {totalSw.Elapsed.TotalSeconds:F2}s -> {outputMp4}");
        return 0;
    }

    private static int RunMultiCore(string baseDir, int workerThreads, bool useNvenc)
    {
        var totalSw = Stopwatch.StartNew();
        string label = useNvenc
            ? $"Multi-Core ({workerThreads}T Skia) + NVENC (GTX 1660)"
            : $"Multi-Core ({workerThreads}T Skia) + libx264 (CPU)";

        string fontsDir = Path.Combine(baseDir, "assets", "fonts");
        string lottieDir = Path.Combine(baseDir, "assets", "lottie");
        string audioDir = Path.Combine(baseDir, "assets", "audio");
        string suffix = useNvenc ? "multicore_nvenc" : "multicore_cpu";
        string outputMp4 = Path.Combine(baseDir, $"demo_lottie_30s_csharp_{suffix}.mp4");
        string workDir = Path.Combine(baseDir, "csharp_renderer");
        string tempAudioM4a = Path.Combine(workDir, $"temp_audio_{suffix}.m4a");
        string tempVideoMp4 = Path.Combine(workDir, $"temp_video_{suffix}.mp4");

        Console.WriteLine($"[{label}] Iniciando render 1920x1080 @ 30fps ({TotalFrames} quadros)...");

        // 1. Dispara mixagem + encode AAC (-16 LUFS) em paralelo enquanto os workers de vídeo rodam!
        var audioSw = Stopwatch.StartNew();
        Task<double> audioTask = Task.Run(() =>
        {
            BuildMasterAudioM4a(audioDir, tempAudioM4a);
            audioSw.Stop();
            return audioSw.Elapsed.TotalSeconds;
        });

        using var fonts = LoadFonts(fontsDir);

        // Pré-carrega os 6 JSONs na RAM uma única vez para instanciar 1 LottiePack isolado por thread
        var lottieBytes = LoadLottieBytes(lottieDir);

        // Ring-buffer zero-copy: cada slot possui byte[] fixado (pinned) e SKSurface apontando direto para ele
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
                ?? throw new InvalidOperationException("Falha ao criar SKSurface pinned.");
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
            using (var ffmpeg = Process.Start(ffmpegPsi) ?? throw new InvalidOperationException("Falha ao iniciar ffmpeg."))
            {
                Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
                Stream stdin = ffmpeg.StandardInput.BaseStream;

                int nextFrame = 0;
                int renderedCount = 0;
                Exception? workerError = null;

                // Lança N threads nativas dedicadas com LottiePack isolado (zero lock durante o desenho Skia/Skottie)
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
                                    if (Volatile.Read(ref workerError) != null)
                                        break;
                                    slotAvailableForFrame[s] = -1;
                                }

                                double globalTime = f / (double)Fps;
                                var canvas = slotSurfaces[s].Canvas;
                                RenderFrame(canvas, globalTime, fonts, localLotties);
                                canvas.Flush();

                                lock (slotLocks[s])
                                {
                                    slotReadyFrame[s] = f;
                                    Monitor.PulseAll(slotLocks[s]);
                                }

                                int done = Interlocked.Increment(ref renderedCount);
                                if (done == TotalFrames)
                                {
                                    pureDrawDoneSec = renderSw.Elapsed.TotalSeconds;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref workerError, ex, null);
                            for (int s = 0; s < ringSize; s++)
                            {
                                lock (slotLocks[s]) Monitor.PulseAll(slotLocks[s]);
                            }
                        }
                    })
                    {
                        IsBackground = true,
                        Name = $"SkiaWorker-{w}"
                    };
                    workers[w].Start();
                }

                // Thread consumidora em ordem estrita (0..899) empurrando cada buffer direto no pipe do FFmpeg
                for (int f = 0; f < TotalFrames; f++)
                {
                    int s = f % ringSize;
                    lock (slotLocks[s])
                    {
                        while (slotReadyFrame[s] != f && Volatile.Read(ref workerError) == null)
                            Monitor.Wait(slotLocks[s]);

                        if (Volatile.Read(ref workerError) is Exception wex)
                            throw new InvalidOperationException("Erro em worker Skia.", wex);

                        slotReadyFrame[s] = -1;
                    }

                    stdin.Write(slotBuffers[s], 0, frameByteCount);

                    lock (slotLocks[s])
                    {
                        slotAvailableForFrame[s] = f + ringSize;
                        Monitor.PulseAll(slotLocks[s]);
                    }

                    if ((f + 1) % 300 == 0 || f == TotalFrames - 1)
                    {
                        double elapsed = renderSw.Elapsed.TotalSeconds;
                        double curFps = (f + 1) / Math.Max(0.001, elapsed);
                        Console.WriteLine($"  Quadro {f + 1}/{TotalFrames} ({(f + 1) / (double)Fps:F1}s) — {curFps:F1} fps no pipe");
                    }
                }

                foreach (var t in workers)
                    t.Join();

                stdin.Flush();
                stdin.Close();
                ffmpeg.WaitForExit();

                string err = stderrTask.GetAwaiter().GetResult();
                if (ffmpeg.ExitCode != 0)
                    throw new InvalidOperationException($"FFmpeg vídeo falhou ({ffmpeg.ExitCode}):\n{err}");
            }
        }
        finally
        {
            for (int s = 0; s < ringSize; s++)
            {
                slotSurfaces[s]?.Dispose();
                if (slotPins[s].IsAllocated)
                    slotPins[s].Free();
            }
        }

        renderSw.Stop();

        double audioSec = audioTask.GetAwaiter().GetResult();
        var muxSw = Stopwatch.StartNew();
        MuxVideoAndAudio(tempVideoMp4, tempAudioM4a, outputMp4);
        muxSw.Stop();

        if (File.Exists(tempVideoMp4)) File.Delete(tempVideoMp4);
        if (File.Exists(tempAudioM4a)) File.Delete(tempAudioM4a);

        totalSw.Stop();
        double drawFps = TotalFrames / Math.Max(0.001, pureDrawDoneSec);
        double videoEncodeFps = TotalFrames / renderSw.Elapsed.TotalSeconds;
        double e2eFps = TotalFrames / totalSw.Elapsed.TotalSeconds;

        Console.WriteLine($"[{label}] Áudio paralelo (-16 LUFS): {audioSec:F2}s (ocultado durante o render) | Mux copy: {muxSw.Elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"[{label}] Último quadro desenhado em: {pureDrawDoneSec:F2}s ({drawFps:F1} fps) | Vídeo+Encode fechado em: {renderSw.Elapsed.TotalSeconds:F2}s ({videoEncodeFps:F1} fps)");
        Console.WriteLine($"[{label}] TEMPO TOTAL PONTA A PONTA: {totalSw.Elapsed.TotalSeconds:F2}s ({e2eFps:F1} fps efetivos) -> {outputMp4}");
        return 0;
    }

    private static Dictionary<string, byte[]> LoadLottieBytes(string lottieDir)
    {
        string[] files =
        {
            "flow_trace_diagram.json",
            "subduction_cross_section.json",
            "cartoon_scientist_rig.json",
            "idea_spark.json",
            "chrono_panic.json",
            "check_seal.json",
        };
        var dict = new Dictionary<string, byte[]>(files.Length);
        foreach (string f in files)
        {
            dict[f] = File.ReadAllBytes(Path.Combine(lottieDir, f));
        }
        return dict;
    }

    private static LottiePack CreateLottiePackFromBytes(Dictionary<string, byte[]> raw)
    {
        Animation FromMem(string key)
        {
            using var ms = new SKMemoryStream(raw[key]);
            if (!Animation.TryCreate(ms, out var anim) || anim == null)
                throw new InvalidOperationException($"Skottie falhou em memória: {key}");
            return anim;
        }

        return new LottiePack
        {
            Flow = FromMem("flow_trace_diagram.json"),
            Subduction = FromMem("subduction_cross_section.json"),
            ScientistRig = FromMem("cartoon_scientist_rig.json"),
            IdeaSpark = FromMem("idea_spark.json"),
            ChronoPanic = FromMem("chrono_panic.json"),
            CheckSeal = FromMem("check_seal.json"),
        };
    }

    private static FontPack LoadFonts(string fontsDir)
    {
        SKTypeface LoadFile(string name)
        {
            string p = Path.Combine(fontsDir, name);
            if (!File.Exists(p))
                throw new FileNotFoundException($"Fonte não encontrada: {p}");
            return SKTypeface.FromFile(p) ?? throw new InvalidOperationException($"Falha ao abrir fonte: {p}");
        }

        var fallback = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                       ?? SKTypeface.Default;

        return new FontPack
        {
            Mont900 = LoadFile("montserrat-v31-latin_latin-ext-900.ttf"),
            Mont800 = LoadFile("montserrat-v31-latin_latin-ext-800.ttf"),
            Mont700 = LoadFile("montserrat-v31-latin_latin-ext-700.ttf"),
            Inter800 = LoadFile("inter-v20-latin_latin-ext-800.ttf"),
            Inter700 = LoadFile("inter-v20-latin_latin-ext-700.ttf"),
            Inter400 = LoadFile("inter-v20-latin_latin-ext-regular.ttf"),
            FallbackSymbol = fallback,
        };
    }

    private static LottiePack LoadLotties(string lottieDir) =>
        CreateLottiePackFromBytes(LoadLottieBytes(lottieDir));

    private static string GetMasterAudioFilter() =>
        string.Join(";", new[]
        {
            "[0:a]atrim=0:30,asetpts=PTS-STARTPTS,volume=0.82,afade=t=in:st=0:d=0.6,afade=t=out:st=28.4:d=1.6[a0]",
            "[3:a]atrim=0:0.7,asetpts=PTS-STARTPTS,volume=0.44,adelay=930|930[a1]",
            "[5:a]atrim=0:0.4,asetpts=PTS-STARTPTS,volume=0.45,adelay=1930|1930[a2]",
            "[3:a]atrim=0:0.7,asetpts=PTS-STARTPTS,volume=0.42,adelay=11020|11020[a3]",
            "[3:a]atrim=0:0.7,asetpts=PTS-STARTPTS,volume=0.48,adelay=18600|18600[a4]",
            "[5:a]atrim=0:0.4,asetpts=PTS-STARTPTS,volume=0.46,adelay=20530|20530[a5]",
            "[3:a]atrim=0:0.7,asetpts=PTS-STARTPTS,volume=0.46,adelay=25020|25020[a6]",
            "[1:a]atrim=0:1.6,asetpts=PTS-STARTPTS,volume=0.50,adelay=7650|7650[a7]",
            "[2:a]atrim=0:1.5,asetpts=PTS-STARTPTS,volume=0.42,adelay=9400|9400[a8]",
            "[1:a]atrim=0:1.8,asetpts=PTS-STARTPTS,volume=0.48,adelay=15650|15650[a9]",
            "[2:a]atrim=0:2.1,asetpts=PTS-STARTPTS,volume=0.44,adelay=24030|24030[a10]",
            "[4:a]atrim=0:10.0,asetpts=PTS-STARTPTS,volume=0.22,afade=t=in:st=0:d=2.5,adelay=14050|14050[a11]",
            "[a0][a1][a2][a3][a4][a5][a6][a7][a8][a9][a10][a11]amix=inputs=12:duration=first:dropout_transition=0:normalize=0,loudnorm=I=-16:TP=-1.8:LRA=8[outa]"
        });

    private static void BuildMasterAudioWav(string audioDir, string outWav)
    {
        RunAudioFfmpeg(audioDir, $"\"{outWav}\"");
    }

    private static void BuildMasterAudioM4a(string audioDir, string outM4a)
    {
        RunAudioFfmpeg(audioDir, $"-c:a aac -b:a 192k \"{outM4a}\"");
    }

    private static void RunAudioFfmpeg(string audioDir, string outputTail)
    {
        string bgm = Path.Combine(audioDir, "bgm_30s.mp3");
        string sfx1 = Path.Combine(audioDir, "sfx_001.mp3");
        string sfx2 = Path.Combine(audioDir, "sfx_002.mp3");
        string sfx3 = Path.Combine(audioDir, "sfx_003.mp3");
        string sfx4 = Path.Combine(audioDir, "sfx_004.mp3");
        string sfx5 = Path.Combine(audioDir, "sfx_005.mp3");

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-i \"{bgm}\" -i \"{sfx1}\" -i \"{sfx2}\" -i \"{sfx3}\" -i \"{sfx4}\" -i \"{sfx5}\" " +
                $"-filter_complex \"{GetMasterAudioFilter()}\" -map \"[outa]\" -ar 48000 -ac 2 -t 30.0 {outputTail}",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Falha ao iniciar ffmpeg de áudio.");
        string err = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Falha na mixagem de áudio FFmpeg:\n{err}");
    }

    private static void MuxVideoAndAudio(string videoMp4, string audioM4a, string outMp4)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-i \"{videoMp4}\" -i \"{audioM4a}\" " +
                $"-c:v copy -c:a copy -shortest -movflags +faststart \"{outMp4}\"",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Falha ao iniciar ffmpeg de mux.");
        string err = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Falha no mux final FFmpeg:\n{err}");
    }

    private static void RenderFrame(SKCanvas canvas, double globalTime, FontPack fonts, LottiePack lotties)
    {
        canvas.Clear(ColBgMid);

        if (globalTime < 8.0)
        {
            RenderScene01(canvas, globalTime, fonts, lotties);
        }
        else if (globalTime < 16.0)
        {
            RenderScene02(canvas, globalTime - 8.0, fonts, lotties);
        }
        else if (globalTime < 24.0)
        {
            RenderScene03(canvas, globalTime - 16.0, fonts, lotties);
        }
        else
        {
            RenderScene04(canvas, globalTime - 24.0, fonts, lotties);
        }
    }

    // =========================================================================
    // CENA 1 (0.0s - 8.0s): ANTES (SVG Parado c/ Zoom Lento) vs. COM LOTTIE
    // =========================================================================
    private static void RenderScene01(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        float gridX = Tween(t, 0, 8.0, 0f, -192f, EaseLinear);
        float gridY = Tween(t, 0, 8.0, 0f, -144f, EaseLinear);
        float glowX = Tween(t, 0, 8.0, -120f, 120f, EaseLinear);
        float glowY = Tween(t, 0, 8.0, 60f, -60f, EaseLinear);
        DrawBackground(canvas, glowX, glowY, gridX, gridY);

        // Kicker & Title
        DrawKicker(canvas, "COMPARATIVO DIRETO · ATO 01", ColCyan, t, 0.05, 0.35, EasePower3Out, fonts);
        DrawSceneTitle(canvas, "ZOOM PARADO × FLOW-TRACE LOTTIE", t, 0.12, 0.45, fonts);

        // Divider central (#s01-divider: left 959, top 232, 2x640, scaleY from center)
        float divScaleY = Tween(t, 0.18, 0.50, 0f, 1f, EasePower2Out);
        if (divScaleY > 0.001f)
        {
            float cy = 232f + 320f;
            float halfH = 320f * divScaleY;
            using var p = new SKPaint { Color = new SKColor(255, 255, 255, 36), IsAntialias = true };
            canvas.DrawRect(new SKRect(959f, cy - halfH, 961f, cy + halfH), p);
        }

        // Coluna Esquerda (x=192, y=236)
        {
            float tagOp = Tween(t, 0.22, 0.40, 0f, 1f, EasePower2Out);
            float tagDx = Tween(t, 0.22, 0.40, -18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "ANTES · SVG PARADO", 192f + tagDx, 236f, fonts.Mont800, fonts.FallbackSymbol, 28f, WithAlpha(ColTextMuted, tagOp), -0.01f, 1.2f);

            float subOp = Tween(t, 0.30, 0.40, 0f, 1f, EasePower2Out);
            float subDx = Tween(t, 0.30, 0.40, -18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "Caixas vazias só com zoom lento.", 192f + subDx, 280f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, subOp), 0f, 1.3f);

            // Static SVG Stage (x=192, y=330, w=700, h=450)
            float svgScale = Tween(t, 0.20, 7.40, 1.0f, 1.035f, EaseLinear);
            DrawStaticDiagramS01(canvas, new SKRect(192f, 330f, 192f + 700f, 330f + 450f), svgScale, 0.90f, fonts);
        }

        // Coluna Direita (x=1008, y=236)
        {
            float tagOp = Tween(t, 0.28, 0.40, 0f, 1f, EasePower2Out);
            float tagDx = Tween(t, 0.28, 0.40, 18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "COM TEXT-TO-LOTTIE", 1008f + tagDx, 236f, fonts.Mont800, fonts.FallbackSymbol, 28f, WithAlpha(ColOrangeSoft, tagOp), -0.01f, 1.2f);

            float subOp = Tween(t, 0.36, 0.40, 0f, 1f, EasePower2Out);
            float subDx = Tween(t, 0.36, 0.40, 18f, 0f, EasePower2Out);
            DrawTextLine(canvas, "Rota causal viva, pulsos e órbita a 60 fps.", 1008f + subDx, 280f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, subOp), 0f, 1.3f);

            // Lottie Stage (x=1008, y=330, w=700, h=450) com scale 0.97->1.03, y 8->-6
            float stScale = Tween(t, 0.20, 7.50, 0.97f, 1.03f, EaseLinear);
            float stDy = Tween(t, 0.20, 7.50, 8f, -6f, EaseLinear);
            var stageRect = new SKRect(1008f, 330f, 1008f + 700f, 330f + 450f);

            canvas.Save();
            canvas.Translate(stageRect.MidX, stageRect.MidY + stDy);
            canvas.Scale(stScale);
            canvas.Translate(-stageRect.MidX, -stageRect.MidY);

            RenderLottieFit(canvas, lotties.Flow, t, loop: true, stageRect);

            DrawNodeCaption(canvas, "FONTE", 1008f + 72f, 330f + 298f, ColCaption, t, 0.20, fonts);
            DrawNodeCaption(canvas, "NÚCLEO", 1008f + 312f, 330f + 306f, ColCyanLight, t, 0.92, fonts);
            DrawNodeCaption(canvas, "IMPACTO", 1008f + 556f, 330f + 192f, ColOrangeSoft, t, 1.90, fonts);
            DrawNodeCaption(canvas, "RESERVA", 1008f + 552f, 330f + 404f, ColGold, t, 2.12, fonts);

            canvas.Restore();
        }

        DrawFooter(canvas, "RECIPE-DIAGRAM-TECHNICAL.MD · TRIM-PATHS + PHASE OFFSET NO SKOTTIE C#", t, 0.60, 0.40, fonts);

        // Outgoing Wipe (#d9541e: x 2020 -> 0 over 7.66..8.00)
        if (t >= 7.66)
        {
            float wx = Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In);
            DrawWipeCover(canvas, ColOrange, wx, 0f);
        }
    }

    private static void DrawNodeCaption(SKCanvas canvas, string text, float x, float y, SKColor color, double t, double start, FontPack fonts)
    {
        float op = Tween(t, start, 0.30, 0f, 1f, EasePower2Out);
        float dy = Tween(t, start, 0.30, 8f, 0f, EasePower2Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, text, x, y + dy, fonts.Inter700, fonts.FallbackSymbol, 16f, WithAlpha(color, op), 0.10f, 1.15f);
    }

    private static void DrawStaticDiagramS01(SKCanvas canvas, SKRect stageRect, float scale, float opacity, FontPack fonts)
    {
        // viewBox="0 0 820 560" fitted into 700x450 with xMidYMid meet
        float fitScale = Math.Min(stageRect.Width / 820f, stageRect.Height / 560f);
        float drawW = 820f * fitScale;
        float drawH = 560f * fitScale;
        float ox = stageRect.Left + (stageRect.Width - drawW) * 0.5f;
        float oy = stageRect.Top + (stageRect.Height - drawH) * 0.5f;

        canvas.Save();
        canvas.Translate(stageRect.MidX, stageRect.MidY);
        canvas.Scale(scale);
        canvas.Translate(-stageRect.MidX, -stageRect.MidY);
        canvas.Translate(ox, oy);
        canvas.Scale(fitScale);

        byte a = (byte)Math.Clamp((int)(opacity * 255f), 0, 255);
        using var linePaint = new SKPaint
        {
            Color = SKColor.Parse("#475569").WithAlpha(a),
            StrokeWidth = 5f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
        };
        canvas.DrawLine(198f, 280f, 336f, 280f, linePaint);
        canvas.DrawLine(484f, 260f, 622f, 165f, linePaint);
        canvas.DrawLine(484f, 300f, 622f, 395f, linePaint);

        using var boxFill = new SKPaint
        {
            Color = ColDarkSlate.WithAlpha(a),
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
        };
        using var boxStroke = new SKPaint
        {
            Color = SKColor.Parse("#64748b").WithAlpha(a),
            StrokeWidth = 3f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
        };

        SKRect[] rects =
        {
            new(62f, 234f, 62f + 136f, 234f + 92f),
            new(336f, 226f, 336f + 148f, 226f + 108f),
            new(622f, 111f, 622f + 136f, 111f + 88f),
            new(622f, 361f, 622f + 136f, 361f + 88f),
        };
        foreach (var r in rects)
        {
            canvas.DrawRoundRect(r, 16f, 16f, boxFill);
            canvas.DrawRoundRect(r, 16f, 16f, boxStroke);
        }

        using var txtPaint = new SKPaint
        {
            Typeface = fonts.Inter700,
            TextSize = 19f,
            Color = ColTextMuted.WithAlpha(a),
            IsAntialias = true,
            SubpixelText = true,
            TextAlign = SKTextAlign.Center,
        };
        canvas.DrawText("ENTRADA", 130f, 286f, txtPaint);
        canvas.DrawText("PROCESSO", 410f, 286f, txtPaint);
        canvas.DrawText("SAÍDA A", 690f, 161f, txtPaint);
        canvas.DrawText("SAÍDA B", 690f, 411f, txtPaint);

        canvas.Restore();
    }

    // =========================================================================
    // CENA 2 (8.0s - 16.0s): EXPLICATIVO CIENTÍFICO EM CORTE + ZERO CHROME
    // =========================================================================
    private static void RenderScene02(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        float gridX = Tween(t, 0, 8.0, 0f, -192f, EaseLinear);
        float gridY = Tween(t, 0, 8.0, 0f, 144f, EaseLinear);
        float glowX = Tween(t, 0, 8.0, 120f, -120f, EaseLinear);
        float glowY = Tween(t, 0, 8.0, -60f, 60f, EaseLinear);
        DrawBackground(canvas, glowX, glowY, gridX, gridY);

        DrawKicker(canvas, "EXPLICATIVO CIENTÍFICO · ATO 02", ColGold, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "A ÁGUA DESCE ATÉ O MANTO", t, 0.28, 0.45, fonts);

        // Stage da Subducção (#s02-stage: left 160, top 214, 1000x650)
        var stageRect = new SKRect(160f, 214f, 160f + 1000f, 214f + 650f);
        float stScale = Tween(t, 0.15, 7.60, 0.96f, 1.03f, EaseLinear);
        float stDx = Tween(t, 0.15, 7.60, -12f, 10f, EaseLinear);

        canvas.Save();
        canvas.Translate(stageRect.MidX + stDx, stageRect.MidY);
        canvas.Scale(stScale);
        canvas.Translate(-stageRect.MidX, -stageRect.MidY);

        RenderLottieFit(canvas, lotties.Subduction, t, loop: true, stageRect);

        // Geo labels
        {
            float op1 = Tween(t, 0.55, 0.35, 0f, 1f, EasePower2Out);
            float dy1 = Tween(t, 0.55, 0.35, 8f, 0f, EasePower2Out);
            DrawTextLine(canvas, "OCEANO FRIO · 11 KM", 160f + 70f, 214f + 86f + dy1, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(ColCyanLight, op1), 0.08f, 1.15f);

            float op2 = Tween(t, 1.45, 0.35, 0f, 1f, EasePower2Out);
            float dy2 = Tween(t, 1.45, 0.35, 8f, 0f, EasePower2Out);
            DrawTextLine(canvas, "ZONA SÍSMICA · 180 KM", 160f + 228f, 214f + 482f + dy2, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(ColGold, op2), 0.08f, 1.15f);

            float op3 = Tween(t, 3.05, 0.35, 0f, 1f, EasePower2Out);
            float dy3 = Tween(t, 3.05, 0.35, -8f, 0f, EasePower2Out);
            DrawTextLine(canvas, "ARCO VULCÂNICO", 160f + 626f, 214f + 42f + dy3, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(ColOrangeSoft, op3), 0.08f, 1.15f);
        }

        canvas.Restore();

        // Coluna Direita Zero-Chrome (#s02-metrics: left 1210, top 266, width 518)
        {
            float mx = 1210f;
            float my = 266f;

            float numOp = Tween(t, 0.85, 0.42, 0f, 1f, EasePower3Out);
            float numDy = Tween(t, 0.85, 0.42, 18f, 0f, EasePower3Out);
            int counterVal = (int)Math.Round(Tween(t, 0.90, 1.55, 0f, 1086f, EasePower2Out));
            string numStr = counterVal >= 1000
                ? $"{counterVal / 1000}.{counterVal % 1000:D3}"
                : counterVal.ToString(CultureInfo.InvariantCulture);

            float numWidth = DrawTextLine(canvas, numStr, mx, my + numDy, fonts.Mont900, fonts.FallbackSymbol, 102f, WithAlpha(ColWhite, numOp), -0.03f, 1.0f);

            // BAR alinhado pelo centro óptico (cap-height) do número de 102px
            float unitOp = Tween(t, 0.93, 0.42, 0f, 1f, EasePower3Out);
            float unitDy = Tween(t, 0.93, 0.42, 18f, 0f, EasePower3Out);
            DrawTextLine(canvas, "BAR", mx + numWidth + 18f, my + 34f + unitDy, fonts.Mont800, fonts.FallbackSymbol, 34f, WithAlpha(ColCyan, unitOp), 0.08f, 1.0f);

            float desc1Op = Tween(t, 1.01, 0.42, 0f, 1f, EasePower3Out);
            float desc1Dy = Tween(t, 1.01, 0.42, 18f, 0f, EasePower3Out);
            float afterDesc1 = DrawWrappedText(
                canvas,
                "Pressão empurrando água pela falha.",
                mx,
                my + 116f + desc1Dy,
                518f,
                fonts.Inter400,
                fonts.FallbackSymbol,
                28f,
                WithAlpha(ColTextBody, desc1Op),
                1.30f
            );

            // Hairline 1px (scaleX 0 -> 1 from left)
            float hairY = my + 116f + (28f * 1.30f * 2f) + 34f;
            float hairScale = Tween(t, 2.75, 0.50, 0f, 1f, EasePower3Out);
            if (hairScale > 0.001f)
            {
                using var hp = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
                canvas.DrawRect(new SKRect(mx, hairY, mx + 518f * hairScale, hairY + 1.5f), hp);
            }

            float secNumY = hairY + 31f;
            float secOp = Tween(t, 2.95, 0.45, 0f, 1f, EasePower3Out);
            float secDy = Tween(t, 2.95, 0.45, 18f, 0f, EasePower3Out);
            DrawTextLine(canvas, "4× MAIS", mx, secNumY + secDy, fonts.Mont900, fonts.FallbackSymbol, 68f, WithAlpha(ColOrangeBright, secOp), -0.01f, 1.0f);

            float secDescOp = Tween(t, 3.05, 0.45, 0f, 1f, EasePower3Out);
            float secDescDy = Tween(t, 3.05, 0.45, 18f, 0f, EasePower3Out);
            DrawWrappedText(
                canvas,
                "Água presa nas rochas do manto.",
                mx,
                secNumY + 80f + secDescDy,
                518f,
                fonts.Inter400,
                fonts.FallbackSymbol,
                28f,
                WithAlpha(ColTextBody, secDescOp),
                1.30f
            );
        }

        DrawFooter(canvas, "FOSSA DAS MARIANAS · ZERO MOLDURA (DESIGN-TASTE.MD) + LOTTIE MULTICAMADAS", t, 0.70, 0.40, fonts);

        // Incoming Wipe (#d9541e: x 0 -> -2020 over 0.0..0.38)
        if (t <= 0.38)
        {
            float wx = Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out);
            DrawWipeCover(canvas, ColOrange, wx, 0f);
        }

        // Outgoing Wipe (#1f5d8c: x 2020 -> 0 over 7.66..8.00)
        if (t >= 7.66)
        {
            float wx = Tween(t, 7.66, 0.34, 2020f, 0f, EasePower3In);
            DrawWipeCover(canvas, ColBlueWipe, wx, 0f);
        }
    }

    // =========================================================================
    // CENA 3 (16.0s - 24.0s): CARTOON & MICRO-ATIVOS VETORIAIS ARTICULADOS
    // =========================================================================
    private static void RenderScene03(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        float gridX = Tween(t, 0, 8.0, -192f, 0f, EaseLinear);
        float gridY = Tween(t, 0, 8.0, 0f, -144f, EaseLinear);
        float glowX = Tween(t, 0, 8.0, -110f, 110f, EaseLinear);
        float glowY = Tween(t, 0, 8.0, -60f, 60f, EaseLinear);
        DrawBackground(canvas, glowX, glowY, gridX, gridY);

        DrawKicker(canvas, "ESTILO CARTOON · ATO 03", ColCyan, t, 0.22, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "ATUAÇÃO E EFEITOS SEM PNG PARADO", t, 0.28, 0.45, fonts);

        // Floor (#s03-floor: left 192, top 842, 1536x2, scaleX from center)
        float floorScale = Tween(t, 0.25, 0.50, 0f, 1f, EasePower2Out);
        if (floorScale > 0.001f)
        {
            float cx = 192f + 768f;
            float halfW = 768f * floorScale;
            using var fp = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
            canvas.DrawRect(new SKRect(cx - halfW, 842f, cx + halfW, 844f), fp);
        }

        // 1. Cartoon Scientist Rig (150, 196, 680x680)
        RenderLottieFit(canvas, lotties.ScientistRig, t, loop: false, new SKRect(150f, 196f, 150f + 680f, 196f + 680f));

        // 2. Idea Spark (618, 304, 240x240)
        RenderLottieFit(canvas, lotties.IdeaSpark, t, loop: false, new SKRect(618f, 304f, 618f + 240f, 304f + 240f));

        // 3. Chrono Panic Loop (855, 492, 250x250, pop-in em t=4.50s)
        if (t >= 4.50)
        {
            float chOp = Tween(t, 4.50, 0.42, 0f, 1f, EaseLinear);
            float chSc = Tween(t, 4.50, 0.42, 0.65f, 1.0f, p => EaseBackOut(p, 1.5));
            float chDy = Tween(t, 4.50, 0.42, 24f, 0f, p => EaseBackOut(p, 1.5));
            var chRect = new SKRect(855f, 492f, 855f + 250f, 492f + 250f);

            canvas.Save();
            canvas.Translate(chRect.MidX, chRect.MidY + chDy);
            canvas.Scale(chSc);
            canvas.Translate(-chRect.MidX, -chRect.MidY);
            RenderLottieFit(canvas, lotties.ChronoPanic, t, loop: true, chRect, chOp);
            canvas.Restore();
        }

        // Speech Bubble "ZERO PNG!" (#s03-speech: left 440, top 218, pop-in em t=2.58s)
        if (t >= 2.58)
        {
            float spOp = Tween(t, 2.58, 0.24, 0f, 1f, EasePower2Out);
            float spSc = Tween(t, 2.58, 0.34, 0.78f, 1.0f, p => EaseBackOut(p, 1.6));
            float spDy = Tween(t, 2.58, 0.34, 14f, 0f, p => EaseBackOut(p, 1.6));

            float txtW = MeasureTrackedText("ZERO PNG!", fonts.Mont900, fonts.FallbackSymbol, 28f, -0.01f);
            float pillW = txtW + 52f;
            float pillH = 64f;
            var pillRect = new SKRect(440f, 218f, 440f + pillW, 218f + pillH);

            canvas.Save();
            canvas.Translate(pillRect.MidX, pillRect.MidY + spDy);
            canvas.Scale(spSc);
            canvas.Translate(-pillRect.MidX, -pillRect.MidY);

            using var bgP = new SKPaint { Color = WithAlpha(ColWhite, spOp), IsAntialias = true };
            canvas.DrawRoundRect(pillRect, 20f, 20f, bgP);
            DrawTextLine(canvas, "ZERO PNG!", 440f + 26f, 218f + 16f, fonts.Mont900, fonts.FallbackSymbol, 28f, WithAlpha(ColDarkSlate, spOp), -0.01f, 1.15f);

            canvas.Restore();
        }

        // Callouts na Coluna Direita (#s03-callouts: left 1155, top 258, drift y 6 -> -8)
        float callDy = Tween(t, 0.30, 7.50, 6f, -8f, EaseLinear);
        DrawCartoonStep(
            canvas,
            "01 · HIERARQUIA DE JUNTA", ColCyan,
            "Quadril → Tronco → Braço",
            "Pés firmes, piscada e antecipação.",
            1155f, 258f + callDy,
            t, 0.55, fonts
        );
        DrawCartoonStep(
            canvas,
            "02 · EXPRESSIVE-POP", ColGold,
            "Explosão no Beat",
            "Faíscas vetoriais transparentes.",
            1155f, 412f + callDy,
            t, 2.62, fonts
        );
        DrawCartoonStep(
            canvas,
            "03 · LOOP NATIVO", ColOrangeSoft,
            "Objetos Vivos",
            "Ciclo contínuo a custo zero.",
            1155f, 566f + callDy,
            t, 4.58, fonts
        );

        DrawFooter(canvas, "3 LOTTIES SIMULTÂNEOS NO SKOTTIE C# · RIG + FX + LOOP INFINITO", t, 0.70, 0.40, fonts);

        // Incoming Wipe (#1f5d8c: x 0 -> -2020 over 0.0..0.38)
        if (t <= 0.38)
        {
            float wx = Tween(t, 0.0, 0.38, 0f, -2020f, EasePower3Out);
            DrawWipeCover(canvas, ColBlueWipe, wx, 0f);
        }

        // Outgoing Vertical Wipe (#0f172a: y 1160 -> 0 over 7.66..8.00)
        if (t >= 7.66)
        {
            float wy = Tween(t, 7.66, 0.34, 1160f, 0f, EasePower3In);
            DrawWipeCover(canvas, ColDarkSlate, 0f, wy);
        }
    }

    private static void DrawCartoonStep(
        SKCanvas canvas,
        string badge, SKColor badgeCol,
        string head,
        string copy,
        float x, float y,
        double t, double start,
        FontPack fonts)
    {
        float op = Tween(t, start, 0.45, 0f, 1f, EasePower3Out);
        float dx = Tween(t, start, 0.45, 24f, 0f, EasePower3Out);
        if (op <= 0.001f) return;

        DrawTextLine(canvas, badge, x + dx, y, fonts.Inter800, fonts.FallbackSymbol, 16f, WithAlpha(badgeCol, op), 0.14f, 1.15f);
        DrawTextLine(canvas, head, x + dx, y + 26f, fonts.Mont800, fonts.FallbackSymbol, 34f, WithAlpha(ColWhite, op), 0f, 1.12f);
        DrawTextLine(canvas, copy, x + dx, y + 72f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, op), 0f, 1.26f);
    }

    // =========================================================================
    // CENA 4 (24.0s - 30.0s): FECHO DATA-CONFIRM + SELO CHECK LOTTIE
    // =========================================================================
    private static void RenderScene04(SKCanvas canvas, double t, FontPack fonts, LottiePack lotties)
    {
        float gridX = Tween(t, 0, 6.0, 0f, -144f, EaseLinear);
        float gridY = Tween(t, 0, 6.0, 0f, -96f, EaseLinear);
        float glowX = Tween(t, 0, 6.0, 100f, -100f, EaseLinear);
        float glowY = Tween(t, 0, 6.0, 50f, -50f, EaseLinear);
        DrawBackground(canvas, glowX, glowY, gridX, gridY);

        DrawKicker(canvas, "VEREDITO TÉCNICO · ATO 04", ColGold, t, 0.20, 0.35, EasePower2Out, fonts);
        DrawSceneTitle(canvas, "O QUE ENTRA NA NOSSA SKILL", t, 0.26, 0.42, fonts);

        // Check Seal (#s04-seal-wrap: left 192, top 228, 176x176, scale 1->1.05, rot 0->6deg em 1.5..5.9)
        {
            var sealRect = new SKRect(192f, 228f, 192f + 176f, 228f + 176f);
            float sc = Tween(t, 1.50, 4.40, 1.0f, 1.05f, EaseSineInOut);
            float rot = Tween(t, 1.50, 4.40, 0f, 6f, EaseSineInOut);

            canvas.Save();
            canvas.Translate(sealRect.MidX, sealRect.MidY);
            canvas.RotateDegrees(rot);
            canvas.Scale(sc);
            canvas.Translate(-sealRect.MidX, -sealRect.MidY);
            RenderLottieFit(canvas, lotties.CheckSeal, t, loop: false, sealRect);
            canvas.Restore();
        }

        // Headline (#s04-headline-wrap: left 396, top 246)
        {
            float op1 = Tween(t, 0.38, 0.48, 0f, 1f, EasePower3Out);
            float dx1 = Tween(t, 0.38, 0.48, 22f, 0f, EasePower3Out);
            DrawTextLine(canvas, "LOTTIE NOS ATIVOS · SKOTTIE C# NO PALCO", 396f + dx1, 246f, fonts.Mont900, fonts.FallbackSymbol, 50f, WithAlpha(ColWhite, op1), -0.02f, 1.08f);

            float op2 = Tween(t, 0.46, 0.48, 0f, 1f, EasePower3Out);
            float dx2 = Tween(t, 0.46, 0.48, 22f, 0f, EasePower3Out);
            DrawTextLine(canvas, "Renderizado nativamente em .NET 8 + SkiaSharp.Skottie e auditado pelas Portas.", 396f + dx2, 314f, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextBody, op2), 0f, 1.25f);
        }

        // Triad (#s04-triad: left 192, top 486, width 1536, scale 0.99->1.02, y 4->-4)
        {
            var triadRect = new SKRect(192f, 486f, 192f + 1536f, 486f + 300f);
            float trSc = Tween(t, 0.50, 5.50, 0.99f, 1.02f, EaseLinear);
            float trDy = Tween(t, 0.50, 5.50, 4f, -4f, EaseLinear);

            canvas.Save();
            canvas.Translate(triadRect.MidX, triadRect.MidY + trDy);
            canvas.Scale(trSc);
            canvas.Translate(-triadRect.MidX, -triadRect.MidY);

            DrawTriadColumn(canvas, 192f, 486f, 442f, "0 R$", ColCyan, "ATIVOS EM CÓDIGO", "Rigs, ícones e efeitos gerados localmente.", t, 0.72, fonts);
            DrawTriadSep(canvas, 686f, 486f, 300f, t, 0.86);
            DrawTriadColumn(canvas, 739f, 486f, 442f, "60 FPS", ColOrangeBright, "FLOW-TRACE VIVO", "Trim-paths causais sem diagrama parado.", t, 0.98, fonts);
            DrawTriadSep(canvas, 1233f, 486f, 300f, t, 1.12);
            DrawTriadColumn(canvas, 1286f, 486f, 442f, "4 PORTAS", ColGold, "100% AUDITÁVEL", "Render nativo Skia + áudio -16 LUFS validado.", t, 1.24, fonts);

            canvas.Restore();
        }

        DrawFooter(canvas, "MASTER CREATE · DEMO INTEGRADA TEXT-TO-LOTTIE + C# SKIASHARP.SKOTTIE (30S)", t, 1.45, 0.45, fonts);

        // Incoming Vertical Wipe (#0f172a: y 0 -> -1160 over 0.0..0.40)
        if (t <= 0.40)
        {
            float wy = Tween(t, 0.0, 0.40, 0f, -1160f, EasePower3Out);
            DrawWipeCover(canvas, ColDarkSlate, 0f, wy);
        }
    }

    private static void DrawTriadColumn(
        SKCanvas canvas,
        float x, float y, float maxWidth,
        string val, SKColor valCol,
        string title, string desc,
        double t, double start,
        FontPack fonts)
    {
        float op = Tween(t, start, 0.48, 0f, 1f, EasePower3Out);
        float dy = Tween(t, start, 0.48, 26f, 0f, EasePower3Out);
        if (op <= 0.001f) return;

        DrawTextLine(canvas, val, x, y + dy, fonts.Mont900, fonts.FallbackSymbol, 72f, WithAlpha(valCol, op), -0.03f, 1.0f);
        DrawTextLine(canvas, title, x, y + 90f + dy, fonts.Mont800, fonts.FallbackSymbol, 29f, WithAlpha(ColWhite, op), 0.02f, 1.15f);
        DrawWrappedText(canvas, desc, x, y + 134f + dy, maxWidth, fonts.Inter400, fonts.FallbackSymbol, 28f, WithAlpha(ColTextMuted, op), 1.30f);
    }

    private static void DrawTriadSep(SKCanvas canvas, float x, float y, float height, double t, double start)
    {
        float sy = Tween(t, start, 0.42, 0f, 1f, EasePower2Out);
        if (sy <= 0.001f) return;
        using var p = new SKPaint { Color = new SKColor(255, 255, 255, 41), IsAntialias = true };
        canvas.DrawRect(new SKRect(x, y, x + 1.5f, y + height * sy), p);
    }

    // =========================================================================
    // PRIMITIVAS VISUAIS COMPARTILHADAS
    // =========================================================================
    private static void DrawBackground(SKCanvas canvas, float glowDx, float glowDy, float gridDx, float gridDy)
    {
        // 1. Radial base (#0e1e36 -> #08111f -> #050b14)
        using (var shader = SKShader.CreateRadialGradient(
                   new SKPoint(Width * 0.50f, Height * 0.38f),
                   1260f,
                   new[] { ColBgInner, ColBgMid, ColBgOuter },
                   new[] { 0.0f, 0.68f, 1.0f },
                   SKShaderTileMode.Clamp))
        using (var p = new SKPaint { Shader = shader, IsAntialias = true })
        {
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p);
        }

        // 2. Dual ambient glow (inset -220px -> 2360x1520)
        float gx1 = -220f + 2360f * 0.30f + glowDx;
        float gy1 = -220f + 1520f * 0.36f + glowDy;
        using (var s1 = SKShader.CreateRadialGradient(
                   new SKPoint(gx1, gy1),
                   640f,
                   new[] { new SKColor(56, 189, 248, 33), new SKColor(56, 189, 248, 0) },
                   new[] { 0f, 1f },
                   SKShaderTileMode.Clamp))
        using (var p1 = new SKPaint { Shader = s1, BlendMode = SKBlendMode.Plus, IsAntialias = true })
        {
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p1);
        }

        float gx2 = -220f + 2360f * 0.72f + glowDx;
        float gy2 = -220f + 1520f * 0.64f + glowDy;
        using (var s2 = SKShader.CreateRadialGradient(
                   new SKPoint(gx2, gy2),
                   640f,
                   new[] { new SKColor(217, 84, 30, 28), new SKColor(217, 84, 30, 0) },
                   new[] { 0f, 1f },
                   SKShaderTileMode.Clamp))
        using (var p2 = new SKPaint { Shader = s2, BlendMode = SKBlendMode.Plus, IsAntialias = true })
        {
            canvas.DrawRect(new SKRect(0, 0, Width, Height), p2);
        }

        // 3. Blueprint grid 48x48px com drift subpixel contínuo
        using (var gp = new SKPaint
        {
            Color = new SKColor(56, 189, 248, 22),
            StrokeWidth = 1.6f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
        })
        {
            float startX = -240f + (gridDx % 48f);
            for (float x = startX; x <= Width + 48f; x += 48f)
            {
                if (x >= -2f && x <= Width + 2f)
                    canvas.DrawLine(x, 0f, x, Height, gp);
            }

            float startY = -240f + (gridDy % 48f);
            for (float y = startY; y <= Height + 48f; y += 48f)
            {
                if (y >= -2f && y <= Height + 2f)
                    canvas.DrawLine(0f, y, Width, y, gp);
            }
        }
    }

    private static void DrawKicker(
        SKCanvas canvas,
        string text,
        SKColor color,
        double t,
        double start,
        double dur,
        Func<double, double> ease,
        FontPack fonts)
    {
        float op = Tween(t, start, dur, 0f, 1f, ease);
        float dy = Tween(t, start, dur, 12f, 0f, ease);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, text, 192f, 108f + dy, fonts.Inter700, fonts.FallbackSymbol, 19f, WithAlpha(color, op), 0.16f, 1.15f);
    }

    private static void DrawSceneTitle(
        SKCanvas canvas,
        string text,
        double t,
        double start,
        double dur,
        FontPack fonts)
    {
        float op = Tween(t, start, dur, 0f, 1f, EasePower3Out);
        float dy = Tween(t, start, dur, 18f, 0f, EasePower3Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, text, 192f, 138f + dy, fonts.Mont900, fonts.FallbackSymbol, 46f, WithAlpha(ColWhite, op), -0.02f, 1.08f);
    }

    private static void DrawFooter(
        SKCanvas canvas,
        string text,
        double t,
        double start,
        double dur,
        FontPack fonts)
    {
        float op = Tween(t, start, dur, 0f, 1f, EasePower2Out);
        if (op <= 0.001f) return;
        DrawTextLine(canvas, text, 192f, 924f, fonts.Inter700, fonts.FallbackSymbol, 18f, WithAlpha(ColTextMuted, op), 0.14f, 1.15f);
    }

    private static void DrawWipeCover(SKCanvas canvas, SKColor color, float dx, float dy)
    {
        using var p = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = false };
        canvas.DrawRect(new SKRect(-40f + dx, -40f + dy, Width + 40f + dx, Height + 40f + dy), p);
    }

    private static void RenderLottieFit(
        SKCanvas canvas,
        Animation anim,
        double timeSec,
        bool loop,
        SKRect box,
        float opacity = 1.0f)
    {
        if (opacity <= 0.001f) return;

        double dur = Math.Max(0.01, anim.Duration.TotalSeconds);
        double tSeek = loop
            ? (timeSec % dur)
            : Math.Clamp(timeSec, 0.0, Math.Max(0.0, dur - 0.001));

        anim.SeekFrameTime(tSeek);

        float aw = Math.Max(1f, anim.Size.Width);
        float ah = Math.Max(1f, anim.Size.Height);
        float scale = Math.Min(box.Width / aw, box.Height / ah);
        float dw = aw * scale;
        float dh = ah * scale;
        var dst = new SKRect(
            box.Left + (box.Width - dw) * 0.5f,
            box.Top + (box.Height - dh) * 0.5f,
            box.Left + (box.Width + dw) * 0.5f,
            box.Top + (box.Height + dh) * 0.5f
        );

        if (opacity < 0.999f)
        {
            using var layerPaint = new SKPaint
            {
                Color = new SKColor(255, 255, 255, (byte)Math.Clamp((int)(opacity * 255f), 0, 255))
            };
            int save = canvas.SaveLayer(dst, layerPaint);
            anim.Render(canvas, dst);
            canvas.RestoreToCount(save);
        }
        else
        {
            anim.Render(canvas, dst);
        }
    }

    // =========================================================================
    // MOTOR TIPOGRÁFICO COM TRACKING + FALLBACK DE GLIFOS (→, ×, ·)
    // =========================================================================
    private static float DrawTextLine(
        SKCanvas canvas,
        string text,
        float x,
        float topY,
        SKTypeface primaryTf,
        SKTypeface fallbackTf,
        float fontSize,
        SKColor color,
        float letterSpacingEm,
        float lineHeightMult)
    {
        if (string.IsNullOrEmpty(text) || color.Alpha == 0)
            return 0f;

        using var primaryPaint = new SKPaint
        {
            Typeface = primaryTf,
            TextSize = fontSize,
            Color = color,
            IsAntialias = true,
            SubpixelText = true,
            LcdRenderText = false,
        };
        using var fallbackPaint = new SKPaint
        {
            Typeface = fallbackTf,
            TextSize = fontSize,
            Color = color,
            IsAntialias = true,
            SubpixelText = true,
            LcdRenderText = false,
        };

        var metrics = primaryPaint.FontMetrics;
        float glyphH = -metrics.Ascent + metrics.Descent;
        float halfLeading = (fontSize * lineHeightMult - glyphH) * 0.5f;
        float baselineY = topY + halfLeading - metrics.Ascent;
        float trackingPx = letterSpacingEm * fontSize;

        float cursorX = x;
        for (int i = 0; i < text.Length; i++)
        {
            string s = text[i].ToString();
            ushort glyph = primaryTf.GetGlyph(text[i]);
            SKPaint activePaint = glyph != 0 ? primaryPaint : fallbackPaint;

            canvas.DrawText(s, cursorX, baselineY, activePaint);
            float adv = activePaint.MeasureText(s);
            cursorX += adv + (i < text.Length - 1 ? trackingPx : 0f);
        }

        return cursorX - x;
    }

    private static float MeasureTrackedText(
        string text,
        SKTypeface primaryTf,
        SKTypeface fallbackTf,
        float fontSize,
        float letterSpacingEm)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        using var primaryPaint = new SKPaint { Typeface = primaryTf, TextSize = fontSize, SubpixelText = true };
        using var fallbackPaint = new SKPaint { Typeface = fallbackTf, TextSize = fontSize, SubpixelText = true };
        float trackingPx = letterSpacingEm * fontSize;

        float total = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            string s = text[i].ToString();
            SKPaint p = primaryTf.GetGlyph(text[i]) != 0 ? primaryPaint : fallbackPaint;
            total += p.MeasureText(s) + (i < text.Length - 1 ? trackingPx : 0f);
        }
        return total;
    }

    private static float DrawWrappedText(
        SKCanvas canvas,
        string text,
        float x,
        float topY,
        float maxWidth,
        SKTypeface primaryTf,
        SKTypeface fallbackTf,
        float fontSize,
        SKColor color,
        float lineHeightMult)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float lineH = fontSize * lineHeightMult;
        float curY = topY;
        string currentLine = "";

        foreach (string w in words)
        {
            string candidate = string.IsNullOrEmpty(currentLine) ? w : $"{currentLine} {w}";
            float cw = MeasureTrackedText(candidate, primaryTf, fallbackTf, fontSize, 0f);
            if (cw > maxWidth && !string.IsNullOrEmpty(currentLine))
            {
                DrawTextLine(canvas, currentLine, x, curY, primaryTf, fallbackTf, fontSize, color, 0f, lineHeightMult);
                curY += lineH;
                currentLine = w;
            }
            else
            {
                currentLine = candidate;
            }
        }

        if (!string.IsNullOrEmpty(currentLine))
        {
            DrawTextLine(canvas, currentLine, x, curY, primaryTf, fallbackTf, fontSize, color, 0f, lineHeightMult);
            curY += lineH;
        }

        return curY;
    }

    // =========================================================================
    // CURVAS DE EASING EQUIVALENTES AO GSAP
    // =========================================================================
    private static SKColor WithAlpha(SKColor c, float opacity)
    {
        byte a = (byte)Math.Clamp((int)Math.Round(c.Alpha * Math.Clamp(opacity, 0f, 1f)), 0, 255);
        return c.WithAlpha(a);
    }

    private static float Tween(double t, double start, double dur, float from, float to, Func<double, double> ease)
    {
        if (t <= start) return from;
        if (t >= start + dur || dur <= 0.0) return to;
        double p = (t - start) / dur;
        double ep = ease(Math.Clamp(p, 0.0, 1.0));
        return (float)(from + (to - from) * ep);
    }

    private static double EaseLinear(double p) => p;
    private static double EasePower2Out(double p) => 1.0 - Math.Pow(1.0 - p, 3.0);
    private static double EasePower3Out(double p) => 1.0 - Math.Pow(1.0 - p, 4.0);
    private static double EasePower3In(double p) => Math.Pow(p, 4.0);
    private static double EaseSineInOut(double p) => -(Math.Cos(Math.PI * p) - 1.0) * 0.5;
    private static double EaseBackOut(double p, double overshoot)
    {
        double c3 = overshoot + 1.0;
        return 1.0 + c3 * Math.Pow(p - 1.0, 3.0) + overshoot * Math.Pow(p - 1.0, 2.0);
    }
}
