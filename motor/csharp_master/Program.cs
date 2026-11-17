using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;
using SkiaSharp.Skottie;
using MasterCreateGpuHost;

namespace MasterCreateEngine;

// ==================== MODELO JSON ENXUTO (GERADO PELA IA EM SEGUNDOS) ====================
public sealed class EpisodeSpec
{
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("largura")] public int Largura { get; set; } = 1920;
    [JsonPropertyName("altura")] public int Altura { get; set; } = 1080;
    [JsonPropertyName("fps")] public int Fps { get; set; } = 60;
    [JsonPropertyName("duracao_total")] public double DuracaoTotal { get; set; } = 15.0;
    [JsonPropertyName("audio_wav")] public string AudioWav { get; set; } = "";
    [JsonPropertyName("palavras_json")] public string PalavrasJson { get; set; } = "";
    [JsonPropertyName("saida_mp4")] public string SaidaMp4 { get; set; } = "video_final.mp4";
    [JsonPropertyName("rodape_padrao")] public string RodapePadrao { get; set; } = "MASTER CREATE · GPU SKIA 4× MSAA + H264_NVENC";
    [JsonPropertyName("cenas")] public List<SceneSpec> Cenas { get; set; } = new();
}

public sealed class SceneSpec
{
    [JsonPropertyName("id")] public string Id { get; set; } = "s01";
    [JsonPropertyName("ini")] public double Ini { get; set; }
    [JsonPropertyName("fim")] public double Fim { get; set; }
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "comparacao_3d";
    [JsonPropertyName("cue")] public string Cue { get; set; } = "";
    [JsonPropertyName("kicker")] public string Kicker { get; set; } = "";
    [JsonPropertyName("cor_acento")] public string CorAcento { get; set; } = "#38bdf8";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("subtitulo")] public string Subtitulo { get; set; } = "";
    [JsonPropertyName("rodape")] public string Rodape { get; set; } = "";
    [JsonPropertyName("transicao")] public string Transicao { get; set; } = "wipe_h"; // wipe_h, wipe_v, corte, continua

    // Medidor / Número principal
    [JsonPropertyName("valor_de")] public double ValorDe { get; set; } = 0;
    [JsonPropertyName("valor_para")] public double ValorPara { get; set; } = 100;
    [JsonPropertyName("casas")] public int Casas { get; set; } = 0;
    [JsonPropertyName("sufixo")] public string Sufixo { get; set; } = "";
    [JsonPropertyName("unidade")] public string Unidade { get; set; } = "";
    [JsonPropertyName("rotulo_medidor")] public string RotuloMedidor { get; set; } = "";
    [JsonPropertyName("destaque_dir")] public string DestaqueDir { get; set; } = "";
    [JsonPropertyName("texto_dir")] public string TextoDir { get; set; } = "";
    [JsonPropertyName("badge")] public string Badge { get; set; } = "";

    // Arquivos opcionais (Janela deslizante)
    [JsonPropertyName("imagem")] public string Imagem { get; set; } = "";
    [JsonPropertyName("lottie")] public string Lottie { get; set; } = "";

    // Listas parametrizadas (Curva, Barras, Passos, Colunas)
    [JsonPropertyName("pontos")] public List<float[]> Pontos { get; set; } = new(); // [[x0..1, y0..1], ...]
    [JsonPropertyName("pinos")] public List<PinSpec> Pinos { get; set; } = new();
    [JsonPropertyName("itens")] public List<ItemSpec> Itens { get; set; } = new();
}

public sealed class PinSpec
{
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("y")] public float Y { get; set; }
    [JsonPropertyName("texto")] public string Texto { get; set; } = "";
    [JsonPropertyName("cor")] public string Cor { get; set; } = "#ffd166";
    [JsonPropertyName("em")] public double Em { get; set; } = -1;
    [JsonPropertyName("cue")] public string Cue { get; set; } = "";
}

public sealed class ItemSpec
{
    [JsonPropertyName("rotulo")] public string Rotulo { get; set; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("texto")] public string Texto { get; set; } = "";
    [JsonPropertyName("valor")] public double Valor { get; set; }
    [JsonPropertyName("casas")] public int Casas { get; set; } = 0;
    [JsonPropertyName("sufixo")] public string Sufixo { get; set; } = "";
    [JsonPropertyName("cor")] public string Cor { get; set; } = "#38bdf8";
    [JsonPropertyName("em")] public double Em { get; set; } = -1;
    [JsonPropertyName("cue")] public string Cue { get; set; } = "";
}

internal static class Program
{
    // Win32 OpenGL WGL P/Invoke para usar os 1.408 núcleos da GTX 1660 com 4x MSAA em hardware
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(int exStyle, string className, string windowName, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);
    [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR ppfd);
    [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr hdc);
    [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
    [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr hglrc);

    [StructLayout(LayoutKind.Sequential)]
    private struct PIXELFORMATDESCRIPTOR
    {
        public ushort nSize, nVersion;
        public uint dwFlags;
        public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
        public uint dwLayerMask, dwVisibleMask, dwDamageMask;
    }

    private static readonly SKColor ColBgInner = SKColor.Parse("#0d1e36");
    private static readonly SKColor ColBgMid = SKColor.Parse("#060e1c");
    private static readonly SKColor ColBgOuter = SKColor.Parse("#030710");
    private static readonly SKColor ColWhite = SKColor.Parse("#ffffff");
    private static readonly SKColor ColTextBody = SKColor.Parse("#cbd5e1");
    private static readonly SKColor ColTextMuted = SKColor.Parse("#94a3b8");
    private static readonly SKColor ColDarkWipe = SKColor.Parse("#0b192c");
    private static readonly SKColor ColCardBg = new(11, 23, 42, 196);
    private static readonly SKColor ColCardBorder = new(148, 163, 184, 48);

    private sealed class FontPack : IDisposable
    {
        public required SKTypeface Mont900 { get; init; }
        public required SKTypeface Mont800 { get; init; }
        public required SKTypeface Inter800 { get; init; }
        public required SKTypeface Inter700 { get; init; }
        public required SKTypeface Inter400 { get; init; }
        public required SKTypeface Fallback { get; init; }
        public void Dispose()
        {
            Mont900.Dispose(); Mont800.Dispose();
            Inter800.Dispose(); Inter700.Dispose(); Inter400.Dispose();
            Fallback.Dispose();
        }
    }

    // Janela deslizante de ativos (carrega só cena atual + próxima; descarta cenas antigas em vídeos longos!)
    private sealed class SlidingAssetCache : IDisposable
    {
        private readonly string _epDir;
        private readonly Dictionary<string, (SKImage Img, int LastSceneIdx)> _images = new();
        private readonly Dictionary<string, (Animation Anim, int LastSceneIdx)> _lotties = new();

        public SlidingAssetCache(string epDir) => _epDir = epDir;

        public void UpdateWindow(int currentSceneIdx, List<SceneSpec> scenes)
        {
            // Descarta ativos de cenas que ficaram mais de 1 cena para trás
            foreach (var k in _images.Where(kv => kv.Value.LastSceneIdx < currentSceneIdx - 1).Select(kv => kv.Key).ToList())
            {
                _images[k].Img.Dispose();
                _images.Remove(k);
            }
            foreach (var k in _lotties.Where(kv => kv.Value.LastSceneIdx < currentSceneIdx - 1).Select(kv => kv.Key).ToList())
            {
                _lotties[k].Anim.Dispose();
                _lotties.Remove(k);
            }

            // Pré-aquece cena atual e próxima
            for (int i = currentSceneIdx; i <= Math.Min(scenes.Count - 1, currentSceneIdx + 1); i++)
            {
                var sc = scenes[i];
                if (!string.IsNullOrWhiteSpace(sc.Imagem))
                {
                    string p = ResolvePath(sc.Imagem);
                    if (File.Exists(p))
                    {
                        if (!_images.ContainsKey(p))
                        {
                            using var data = SKData.Create(p);
                            var img = SKImage.FromEncodedData(data);
                            if (img != null) _images[p] = (img, i);
                        }
                        else _images[p] = (_images[p].Img, i);
                    }
                }
                if (!string.IsNullOrWhiteSpace(sc.Lottie))
                {
                    string p = ResolvePath(sc.Lottie);
                    if (File.Exists(p))
                    {
                        if (!_lotties.ContainsKey(p))
                        {
                            if (Animation.TryCreate(p, out var anim) && anim != null)
                                _lotties[p] = (anim, i);
                        }
                        else _lotties[p] = (_lotties[p].Anim, i);
                    }
                }
            }
        }

        public SKImage? GetImage(string rel) => string.IsNullOrWhiteSpace(rel) ? null : (_images.TryGetValue(ResolvePath(rel), out var v) ? v.Img : null);
        public Animation? GetLottie(string rel) => string.IsNullOrWhiteSpace(rel) ? null : (_lotties.TryGetValue(ResolvePath(rel), out var v) ? v.Anim : null);

        private string ResolvePath(string p) => Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(_epDir, p));

        public void Dispose()
        {
            foreach (var v in _images.Values) v.Img.Dispose();
            foreach (var v in _lotties.Values) v.Anim.Dispose();
        }
    }

    private static (float X, float Y, float R, byte A)[] _stars = Array.Empty<(float, float, float, byte)>();
    private static SKImage? _cachedBaseBg, _cachedGlowCyan, _cachedGlowWarm, _cachedGridTile;
    private static WordTimeline _words = WordTimeline.Load("", 60.0);

    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("pt-BR");
        if (args.Length < 1)
        {
            Console.Error.WriteLine("Uso: MasterRenderer.exe <episodio_resolvido.json> [--preset p2] [--cpu-fallback]");
            return 1;
        }

        string jsonPath = Path.GetFullPath(args[0]);
        string epDir = Path.GetDirectoryName(jsonPath)!;
        string preset = "p2";
        bool forceCpu = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--preset" && i + 1 < args.Length) preset = args[++i];
            else if (args[i] == "--cpu-fallback") forceCpu = true;
        }

        var spec = JsonSerializer.Deserialize<EpisodeSpec>(File.ReadAllText(jsonPath))
            ?? throw new InvalidOperationException("JSON inválido.");

        int w = spec.Largura, h = spec.Altura, fps = spec.Fps;
        int totalFrames = Math.Max(1, (int)Math.Round(spec.DuracaoTotal * fps));
        string outMp4 = Path.IsPathRooted(spec.SaidaMp4) ? spec.SaidaMp4 : Path.GetFullPath(Path.Combine(epDir, spec.SaidaMp4));
        string audioWav = string.IsNullOrWhiteSpace(spec.AudioWav) ? "" : (Path.IsPathRooted(spec.AudioWav) ? spec.AudioWav : Path.GetFullPath(Path.Combine(epDir, spec.AudioWav)));
        string palPath = !string.IsNullOrWhiteSpace(spec.PalavrasJson)
            ? (Path.IsPathRooted(spec.PalavrasJson) ? spec.PalavrasJson : Path.GetFullPath(Path.Combine(epDir, spec.PalavrasJson)))
            : Path.Combine(epDir, "palavras.json");
        _words = WordTimeline.Load(palPath, fps);

        InitStarfieldAndBg(w, h);
        string exeDir = AppContext.BaseDirectory;
        string fontsDir = FindFontsDir(exeDir, epDir);
        using var fonts = LoadFonts(fontsDir);

        if (!forceCpu)
        {
            try
            {
                return RenderGpuOpenGlNvenc(spec, epDir, outMp4, audioWav, w, h, fps, totalFrames, preset, fonts);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Aviso] OpenGL GPU indisponível ({ex.Message}); caindo para Multi-Core CPU Turbo...");
            }
        }

        return RenderCpuMultiCoreNvenc(spec, epDir, outMp4, audioWav, w, h, fps, totalFrames, preset, fonts);
    }

    private static unsafe int RenderGpuOpenGlNvenc(EpisodeSpec spec, string epDir, string outMp4, string audioWav, int w, int h, int fps, int totalFrames, string preset, FontPack fonts)
    {
        var totalSw = Stopwatch.StartNew();
        IntPtr hwnd = CreateWindowExW(0, "STATIC", "MasterGpuCtx", 0x80000000u, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        IntPtr hdc = GetDC(hwnd);
        var pfd = new PIXELFORMATDESCRIPTOR
        {
            nSize = (ushort)Marshal.SizeOf<PIXELFORMATDESCRIPTOR>(),
            nVersion = 1,
            dwFlags = 0x00000004 | 0x00000020,
            cColorBits = 32, cAlphaBits = 8, cDepthBits = 24, cStencilBits = 8,
        };
        int pf = ChoosePixelFormat(hdc, ref pfd);
        SetPixelFormat(hdc, pf, ref pfd);
        IntPtr hglrc = wglCreateContext(hdc);
        if (hglrc == IntPtr.Zero || !wglMakeCurrent(hdc, hglrc))
            throw new InvalidOperationException("Falha wglCreateContext");

        try
        {
            using var glIf = GRGlInterface.Create();
            using var grCtx = GRContext.CreateGl(glIf) ?? throw new InvalidOperationException("Falha GRContext.CreateGl");
            var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            // 4x MSAA em hardware na GTX 1660 (evita path mask em software e atinge >210 fps!)
            using var gpuSurface = SKSurface.Create(grCtx, true, info, 4, GRSurfaceOrigin.TopLeft)
                ?? SKSurface.Create(grCtx, true, info)!;
            using var assets = new SlidingAssetCache(epDir);

            int bgraBytes = w * h * 4;
            int nv12Bytes = w * h * 3 / 2;
            const int ringSize = 24;
            byte[][] bgraRing = new byte[ringSize][];
            GCHandle[] bgraPins = new GCHandle[ringSize];
            byte[][] nv12Ring = new byte[ringSize][];
            int[] bgraReady = new int[ringSize];
            int[] nv12Ready = new int[ringSize];
            int[] slotAvail = new int[ringSize];
            object[] locks = new object[ringSize];

            for (int i = 0; i < ringSize; i++)
            {
                bgraRing[i] = GC.AllocateUninitializedArray<byte>(bgraBytes, pinned: true);
                bgraPins[i] = GCHandle.Alloc(bgraRing[i], GCHandleType.Pinned);
                nv12Ring[i] = GC.AllocateUninitializedArray<byte>(nv12Bytes, pinned: true);
                bgraReady[i] = -1; nv12Ready[i] = -1; slotAvail[i] = i; locks[i] = new object();
            }

            string audioArgs = (!string.IsNullOrEmpty(audioWav) && File.Exists(audioWav))
                ? $"-i \"{audioWav}\" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest "
                : "-an ";

            var ffmpegPsi = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments =
                    $"-y -hide_banner -loglevel warning " +
                    $"-f rawvideo -pix_fmt nv12 -colorspace bt709 -s {w}x{h} -r {fps} -i - " +
                    audioArgs +
                    $"-c:v h264_nvenc -preset {preset} -tune hq -rc vbr -cq 19 -b:v 0 " +
                    $"-movflags +faststart \"{outMp4}\"",
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true,
            };

            var renderSw = Stopwatch.StartNew();
            double gpuDoneSec;

            try
            {
                using var ffmpeg = Process.Start(ffmpegPsi)!;
                Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
                Stream stdin = ffmpeg.StandardInput.BaseStream;

                int nextConv = 0;
                Thread[] convWorkers = new Thread[6];
                for (int cw = 0; cw < convWorkers.Length; cw++)
                {
                    convWorkers[cw] = new Thread(() =>
                    {
                        while (true)
                        {
                            int f = Interlocked.Increment(ref nextConv) - 1;
                            if (f >= totalFrames) break;
                            int s = f % ringSize;
                            lock (locks[s])
                            {
                                while (bgraReady[s] != f) Monitor.Wait(locks[s]);
                                bgraReady[s] = -1;
                            }
                            byte* bPtr = (byte*)bgraPins[s].AddrOfPinnedObject();
                            fixed (byte* nPtr = nv12Ring[s]) ConvertBgraToNv12Bt709(bPtr, nPtr, w, h);
                            lock (locks[s]) { nv12Ready[s] = f; Monitor.PulseAll(locks[s]); }
                        }
                    }) { IsBackground = true };
                    convWorkers[cw].Start();
                }

                Exception? writeErr = null;
                Thread writerThread = new Thread(() =>
                {
                    try
                    {
                        for (int f = 0; f < totalFrames; f++)
                        {
                            int s = f % ringSize;
                            lock (locks[s])
                            {
                                while (nv12Ready[s] != f) Monitor.Wait(locks[s]);
                                nv12Ready[s] = -1;
                            }
                            stdin.Write(nv12Ring[s], 0, nv12Bytes);
                            lock (locks[s]) { slotAvail[s] = f + ringSize; Monitor.PulseAll(locks[s]); }
                        }
                    }
                    catch (Exception ex) { writeErr = ex; }
                }) { IsBackground = true };
                writerThread.Start();

                int lastSceneIdx = -1;
                for (int f = 0; f < totalFrames; f++)
                {
                    double t = f / (double)fps;
                    int scIdx = FindSceneIndex(spec.Cenas, t);
                    if (scIdx != lastSceneIdx)
                    {
                        assets.UpdateWindow(scIdx, spec.Cenas);
                        lastSceneIdx = scIdx;
                    }

                    int s = f % ringSize;
                    lock (locks[s])
                    {
                        while (slotAvail[s] != f) Monitor.Wait(locks[s]);
                        slotAvail[s] = -1;
                    }

                    RenderEpisodeFrame(gpuSurface.Canvas, spec, scIdx, t, w, h, fonts, assets);
                    gpuSurface.Flush();
                    gpuSurface.ReadPixels(info, bgraPins[s].AddrOfPinnedObject(), w * 4, 0, 0);

                    lock (locks[s]) { bgraReady[s] = f; Monitor.PulseAll(locks[s]); }
                }
                gpuDoneSec = renderSw.Elapsed.TotalSeconds;

                foreach (var cw in convWorkers) cw.Join();
                writerThread.Join();
                if (writeErr != null) throw writeErr;
                stdin.Flush();
                stdin.Close();
                ffmpeg.WaitForExit();
                string err = stderrTask.GetAwaiter().GetResult();
                if (ffmpeg.ExitCode != 0) throw new InvalidOperationException(err);
            }
            finally
            {
                for (int i = 0; i < ringSize; i++) if (bgraPins[i].IsAllocated) bgraPins[i].Free();
            }

            totalSw.Stop();
            Console.WriteLine($"[MasterRenderer GPU 4xMSAA + NVENC {preset}] Raster GPU: {gpuDoneSec:F2}s ({totalFrames / gpuDoneSec:F1} fps) | Total MP4: {totalSw.Elapsed.TotalSeconds:F2}s ({totalFrames / totalSw.Elapsed.TotalSeconds:F1} fps) -> {outMp4}");
            return 0;
        }
        finally
        {
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            if (hglrc != IntPtr.Zero) wglDeleteContext(hglrc);
            if (hdc != IntPtr.Zero) ReleaseDC(hwnd, hdc);
            if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
        }
    }

    private static unsafe int RenderCpuMultiCoreNvenc(EpisodeSpec spec, string epDir, string outMp4, string audioWav, int w, int h, int fps, int totalFrames, string preset, FontPack fonts)
    {
        var totalSw = Stopwatch.StartNew();
        int workersCount = Math.Clamp(Environment.ProcessorCount - 2, 4, 16);
        int bgraBytes = w * h * 4;
        int nv12Bytes = w * h * 3 / 2;
        int ringSize = Math.Max(workersCount * 2, 28);
        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);

        byte[][] nv12Slots = new byte[ringSize][];
        object[] locks = new object[ringSize];
        int[] slotAvail = new int[ringSize];
        int[] slotReady = new int[ringSize];
        for (int i = 0; i < ringSize; i++)
        {
            nv12Slots[i] = GC.AllocateUninitializedArray<byte>(nv12Bytes, pinned: true);
            locks[i] = new object(); slotAvail[i] = i; slotReady[i] = -1;
        }

        string audioArgs = (!string.IsNullOrEmpty(audioWav) && File.Exists(audioWav))
            ? $"-i \"{audioWav}\" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest "
            : "-an ";

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning -f rawvideo -pix_fmt nv12 -colorspace bt709 -s {w}x{h} -r {fps} -i - " +
                audioArgs +
                $"-c:v h264_nvenc -preset {preset} -tune hq -rc vbr -cq 19 -b:v 0 -movflags +faststart \"{outMp4}\"",
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true,
        };

        using var ffmpeg = Process.Start(psi)!;
        Task<string> stderrTask = ffmpeg.StandardError.ReadToEndAsync();
        Stream stdin = ffmpeg.StandardInput.BaseStream;

        int nextFrame = 0;
        Thread[] workers = new Thread[workersCount];
        for (int k = 0; k < workersCount; k++)
        {
            workers[k] = new Thread(() =>
            {
                byte[] lBgra = GC.AllocateUninitializedArray<byte>(bgraBytes, pinned: true);
                GCHandle pin = GCHandle.Alloc(lBgra, GCHandleType.Pinned);
                using var surf = SKSurface.Create(info, pin.AddrOfPinnedObject(), w * 4)!;
                using var localAssets = new SlidingAssetCache(epDir);
                int lastSc = -1;
                try
                {
                    byte* bPtr = (byte*)pin.AddrOfPinnedObject();
                    while (true)
                    {
                        int f = Interlocked.Increment(ref nextFrame) - 1;
                        if (f >= totalFrames) break;
                        double t = f / (double)fps;
                        int scIdx = FindSceneIndex(spec.Cenas, t);
                        if (scIdx != lastSc) { localAssets.UpdateWindow(scIdx, spec.Cenas); lastSc = scIdx; }

                        RenderEpisodeFrame(surf.Canvas, spec, scIdx, t, w, h, fonts, localAssets);
                        surf.Canvas.Flush();

                        int s = f % ringSize;
                        lock (locks[s]) { while (slotAvail[s] != f) Monitor.Wait(locks[s]); slotAvail[s] = -1; }
                        fixed (byte* nPtr = nv12Slots[s]) ConvertBgraToNv12Bt709(bPtr, nPtr, w, h);
                        lock (locks[s]) { slotReady[s] = f; Monitor.PulseAll(locks[s]); }
                    }
                }
                finally { if (pin.IsAllocated) pin.Free(); }
            }) { IsBackground = true };
            workers[k].Start();
        }

        for (int f = 0; f < totalFrames; f++)
        {
            int s = f % ringSize;
            lock (locks[s]) { while (slotReady[s] != f) Monitor.Wait(locks[s]); slotReady[s] = -1; }
            stdin.Write(nv12Slots[s], 0, nv12Bytes);
            lock (locks[s]) { slotAvail[s] = f + ringSize; Monitor.PulseAll(locks[s]); }
        }
        foreach (var t in workers) t.Join();
        stdin.Flush(); stdin.Close(); ffmpeg.WaitForExit();
        if (ffmpeg.ExitCode != 0) throw new InvalidOperationException(stderrTask.GetAwaiter().GetResult());
        totalSw.Stop();
        Console.WriteLine($"[MasterRenderer CPU {workersCount}T + NVENC] Total MP4: {totalSw.Elapsed.TotalSeconds:F2}s -> {outMp4}");
        return 0;
    }

    private static int FindSceneIndex(List<SceneSpec> cenas, double t)
    {
        for (int i = 0; i < cenas.Count; i++)
        {
            if (t < cenas[i].Fim || i == cenas.Count - 1) return i;
        }
        return 0;
    }

    // ==================== COMPOSITOR DECLARATIVO DE ALTA PRECISÃO ====================
    private static void RenderEpisodeFrame(SKCanvas canvas, EpisodeSpec ep, int scIdx, double globalT, int w, int h, FontPack fonts, SlidingAssetCache assets)
    {
        if (ep.Cenas.Count == 0) { canvas.Clear(ColBgMid); return; }
        var sc = ep.Cenas[scIdx];
        double localT = Math.Max(0.0, globalT - sc.Ini);
        double dur = Math.Max(0.2, sc.Fim - sc.Ini);
        SKColor accent = ParseCol(sc.CorAcento, "#38bdf8");

        float dirSign = (scIdx % 2 == 0) ? 1f : -1f;
        DrawBackground(
            canvas, w, h, globalT,
            Tween(localT, 0, dur, -90f * dirSign, 90f * dirSign, EaseLinear),
            Tween(localT, 0, dur, 45f * dirSign, -45f * dirSign, EaseLinear),
            Tween(localT, 0, dur, 0f, -180f, EaseLinear),
            Tween(localT, 0, dur, 0f, 120f * dirSign, EaseLinear)
        );

        // Cabeçalho universal com micro-animação limpa
        if (!string.IsNullOrWhiteSpace(sc.Kicker))
        {
            float kop = Tween(localT, 0.04, 0.30, 0f, 1f, EasePower2Out);
            float kdy = Tween(localT, 0.04, 0.30, 12f, 0f, EasePower2Out);
            DrawTextLine(canvas, sc.Kicker.ToUpperInvariant(), 160f, 88f + kdy, fonts.Inter800, fonts.Fallback, 19f, WithAlpha(accent, kop), 0.15f, 1.15f);
        }
        if (!string.IsNullOrWhiteSpace(sc.Titulo))
        {
            float top = Tween(localT, 0.10, 0.38, 0f, 1f, EasePower3Out);
            float tdy = Tween(localT, 0.10, 0.38, 18f, 0f, EasePower3Out);
            DrawTextLine(canvas, sc.Titulo.ToUpperInvariant(), 160f, 120f + tdy, fonts.Mont900, fonts.Fallback, 46f, WithAlpha(ColWhite, top), -0.02f, 1.08f);
        }
        if (!string.IsNullOrWhiteSpace(sc.Subtitulo))
        {
            float sop = Tween(localT, 0.18, 0.38, 0f, 1f, EasePower2Out);
            DrawTextLine(canvas, sc.Subtitulo, 160f, 178f, fonts.Inter400, fonts.Fallback, 25f, WithAlpha(ColTextBody, sop), 0f, 1.2f);
        }

        switch (sc.Tipo.ToLowerInvariant())
        {
            case "comparacao_3d":
            case "palco_3d_blocos":
            case "pilares_3d":
            case "colunas_3d":
                DrawArchetypeComparacao3D(canvas, sc, localT, dur, accent, fonts);
                break;
            case "queda_impacto_3d":
            case "fisica_3d":
            case "bloco_3d":
                DrawArchetypeQuedaImpacto3D(canvas, sc, localT, dur, accent, fonts);
                break;
            case "medidor_duplo":
                DrawArchetypeMedidorDuplo(canvas, sc, localT, dur, accent, fonts, assets);
                break;
            case "curva_fisica":
                DrawArchetypeCurvaFisica(canvas, sc, localT, dur, accent, fonts);
                break;
            case "barras_corrida":
                DrawArchetypeBarrasCorrida(canvas, sc, localT, accent, fonts);
                break;
            case "anatomia_radar":
                DrawArchetypeAnatomiaRadar(canvas, sc, localT, dur, accent, fonts, assets);
                break;
            case "triade_impacto":
                DrawArchetypeTriadeImpacto(canvas, sc, localT, accent, fonts, assets);
                break;
            case "foto_kenburns":
                DrawArchetypeFotoKenBurns(canvas, sc, localT, dur, w, h, accent, fonts, assets);
                break;
            default:
                if (sc.Itens.Any(x => x.Valor > 0))
                    DrawArchetypeComparacao3D(canvas, sc, localT, dur, accent, fonts);
                else
                    DrawArchetypeMedidorDuplo(canvas, sc, localT, dur, accent, fonts, assets);
                break;
        }

        // Rodapé técnico
        string footer = string.IsNullOrWhiteSpace(sc.Rodape) ? ep.RodapePadrao : sc.Rodape;
        if (!string.IsNullOrWhiteSpace(footer))
        {
            float fop = Tween(localT, 0.35, 0.40, 0f, 1f, EasePower2Out);
            DrawTextLine(canvas, footer.ToUpperInvariant(), 160f, 956f, fonts.Inter700, fonts.Fallback, 17f, WithAlpha(ColTextMuted, fop), 0.13f, 1.15f);
        }

        // Barra sutil de progresso global no rodapé (evita qualquer quadro estático e guia o olho)
        double epProg = Math.Clamp(globalT / Math.Max(0.1, ep.DuracaoTotal), 0.0, 1.0);
        using (var pbBg = new SKPaint { Color = new SKColor(255, 255, 255, 22) })
        using (var pbFg = new SKPaint { Color = WithAlpha(accent, 0.85f) })
        {
            canvas.DrawRect(new SKRect(0, h - 6, w, h), pbBg);
            canvas.DrawRect(new SKRect(0, h - 6, (float)(w * epProg), h), pbFg);
        }

        // Transições cinematográficas rápidas sem congelar ("continua" e "corte" não usam wipe escuro)
        string tr = (sc.Transicao ?? "wipe_h").ToLowerInvariant();
        if (tr != "corte" && tr != "continua" && tr != "sem_corte")
        {
            bool vert = tr == "wipe_v";
            if (scIdx > 0 && localT <= 0.30)
            {
                float off = Tween(localT, 0.0, 0.30, 0f, vert ? -(h + 80f) : -(w + 80f), EasePower3Out);
                DrawWipe(canvas, w, h, ColDarkWipe, vert ? 0f : off, vert ? off : 0f);
            }
            if (scIdx < ep.Cenas.Count - 1 && localT >= dur - 0.28)
            {
                float off = Tween(localT, dur - 0.28, 0.28, vert ? (h + 80f) : (w + 80f), 0f, EasePower3In);
                DrawWipe(canvas, w, h, ColDarkWipe, vert ? 0f : off, vert ? off : 0f);
            }
        }
    }

    private static double ResolveCueLocalSec(SceneSpec sc, string cue, double explicitEm, double fallbackLocalSec)
    {
        double dur = Math.Max(0.2, sc.Fim - sc.Ini);
        if (!string.IsNullOrWhiteSpace(cue) && _words.Words.Count > 0)
        {
            double fScene = _words.Cue(cue, 1, sc.Id, -1.0);
            if (fScene >= 0.0)
            {
                double gSec = fScene / _words.Fps;
                return Math.Clamp(gSec - sc.Ini, 0.04, Math.Max(0.08, dur - 0.25));
            }
            string q = WordTimeline.NormalizeToken(cue);
            if (!string.IsNullOrEmpty(q))
            {
                foreach (var w in _words.Words)
                {
                    if (w.StartSec < sc.Ini - 0.08 || w.StartSec > sc.Fim + 0.08) continue;
                    if (w.Normalized == q || (q.Length >= 4 && (w.Normalized.StartsWith(q, StringComparison.Ordinal) || q.StartsWith(w.Normalized, StringComparison.Ordinal))))
                        return Math.Clamp(w.StartSec - sc.Ini, 0.04, Math.Max(0.08, dur - 0.25));
                }
            }
        }
        if (explicitEm >= 0.0) return explicitEm;
        return fallbackLocalSec;
    }

    // 0A. COMPARAÇÃO 3D PINHOLE (PADRÃO): Colunas/prismas 3D sólidos sobre piso em perspectiva + câmera orbital Catmull-Rom + Cues por palavra
    private static void DrawArchetypeComparacao3D(SKCanvas canvas, SceneSpec sc, double t, double dur, SKColor accent, FontPack fonts)
    {
        double fLocal = t * 60.0;
        double fDur = Math.Max(12.0, dur * 60.0);

        // Câmera Pinhole 3D com Catmull-Rom e deriva linear sutil (nunca zera velocidade nas pontas!)
        double yaw = Camera3D.Spline(
            fLocal,
            (-30.0, -0.62),
            (0.0, -0.50),
            (fDur * 0.50, -0.04),
            (fDur, 0.36),
            (fDur + 30.0, 0.48)) + 0.03 * t;
        double pitch = Camera3D.Spline(
            fLocal,
            (-30.0, 0.39),
            (0.0, 0.36),
            (fDur * 0.55, 0.28),
            (fDur, 0.25),
            (fDur + 30.0, 0.23));
        double dist = Camera3D.Spline(
            fLocal,
            (-30.0, 8.9),
            (0.0, 8.5),
            (fDur * 0.55, 7.3),
            (fDur, 6.9),
            (fDur + 30.0, 6.7));

        V3 at = new(0.0, 1.05, 0.0);
        V3 eye = Camera3D.Orbit(at, yaw, pitch, dist);
        Cam3D cam = new(eye, at, 960.0, 640.0, 665.0);
        V3 lightDir = new(-0.48, 0.86, 0.54);

        Camera3D.DrawFloorGrid(canvas, cam, halfLines: 7, stepMeters: 0.92, groundY: 0.0, lineColor: accent, maxAlpha: 0.22f, strokeWidth: 1.8f);

        // Pontos de profundidade 3D no espaço ao redor do palco
        using (var dustP = new SKPaint { IsAntialias = true })
        {
            for (int d = 0; d < 18; d++)
            {
                double ang = d * 1.93 + t * 0.14;
                double rad = 2.4 + (d % 5) * 0.65;
                double py = 0.25 + ((d * 0.37 + t * 0.18) % 2.4);
                var pr = Camera3D.Project(cam, new V3(Math.Cos(ang) * rad, py, Math.Sin(ang) * rad));
                if (pr.Visible && pr.X is > 80f and < 1190f && pr.Y is > 210f and < 935f)
                {
                    dustP.Color = WithAlpha(accent, 0.22f);
                    canvas.DrawCircle(pr.X, pr.Y, Math.Clamp(pr.S * 0.014f, 1.4f, 3.6f), dustP);
                }
            }
        }

        int count = Math.Min(4, sc.Itens.Count);
        if (count == 0) return;

        double maxV = Math.Max(1e-6, sc.Itens.Take(count).Max(x => Math.Max(0.01, x.Valor)));
        double spacing = count <= 3 ? 1.58 : 1.26;
        double x0 = -0.5 * (count - 1) * spacing;

        var drawOrder = new List<(int idx, double depth, V3 basePos, double hMeters, double rise, double stSec, SKColor col)>(count);
        for (int i = 0; i < count; i++)
        {
            var it = sc.Itens[i];
            double stSec = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.16 + i * 0.30);
            double rise = Moves.Arrive(fLocal, stSec * 60.0, 32.0);
            double targetH = Math.Max(0.38, 2.55 * (Math.Max(0.01, it.Valor) / maxV));
            double hMeters = Math.Max(0.04, targetH * rise);
            double px = x0 + i * spacing;
            double pz = (i % 2 == 0) ? -0.16 : 0.16;
            V3 basePos = new(px, 0.0, pz);
            double depth = (cam.Eye - new V3(px, hMeters * 0.5, pz)).Length;
            SKColor col = ParseCol(it.Cor, i == 0 ? sc.CorAcento : "#38bdf8");
            drawOrder.Add((i, depth, basePos, hMeters, rise, stSec, col));
        }

        // Sombras de contato no solo (y = 0) antes dos sólidos
        double boxW = count <= 3 ? 0.96 : 0.80;
        foreach (var b in drawOrder)
        {
            if (b.rise <= 0.01) continue;
            Camera3D.DrawContactShadow(canvas, cam, b.basePos, boxW * 0.56, boxW * 0.56, (1.0 - b.rise) * 1.4, 1.4, 0.14f, 0.54f);
        }

        // Ordena pilares de trás para frente em relação à câmera Pinhole
        drawOrder.Sort((a, b) => b.depth.CompareTo(a.depth));
        foreach (var b in drawOrder)
        {
            if (b.rise <= 0.005) continue;
            SKColor topCol = Moves.MixColor(b.col, ColWhite, 0.28);
            var (verts, faces) = Camera3D.BuildBox(b.basePos, boxW, b.hMeters, boxW, b.col, topCol);
            double trace = Moves.Prog(fLocal, b.stSec * 60.0 + 4.0, 28.0);
            Camera3D.DrawSolidMesh(
                canvas, cam, verts, faces, lightDir,
                accentOverlay: ColWhite,
                accentAlpha: 0.10 * b.rise,
                edgeTraceProgress: trace,
                traceColor: Moves.MixColor(b.col, ColWhite, 0.55),
                traceWidth: 3.0f);
        }

        // Pílulas flutuantes projetadas acima do topo de cada prisma 3D (ordenadas da esquerda p/ direita na tela)
        foreach (var b in drawOrder.OrderBy(x => x.idx))
        {
            if (b.rise <= 0.08) continue;
            var it = sc.Itens[b.idx];
            var topProj = Camera3D.Project(cam, new V3(b.basePos.X, b.hMeters + 0.20, b.basePos.Z));
            if (!topProj.Visible) continue;

            float op = (float)Math.Clamp(b.rise * 1.15, 0.0, 1.0);
            string valTxt = FormatPtNumber(it.Valor * b.rise, it.Casas) + it.Sufixo;
            float vw = MeasureTrackedText(valTxt, fonts.Mont900, fonts.Fallback, 34f, -0.02f);
            string subLbl = !string.IsNullOrWhiteSpace(it.Rotulo) ? it.Rotulo.ToUpperInvariant() : it.Titulo.ToUpperInvariant();
            if (subLbl.Length > 16) subLbl = subLbl[..16];
            float lw = MeasureTrackedText(subLbl, fonts.Inter800, fonts.Fallback, 14f, 0.08f);
            float pillW = Math.Max(vw, lw) + 28f;
            float px = Math.Clamp(topProj.X - pillW * 0.5f, 120f, 1135f - pillW);
            float py = Math.Clamp(topProj.Y - 68f, 224f, 860f);

            var pill = new SKRect(px, py, px + pillW, py + 64f);
            using var pBg = new SKPaint { Color = new SKColor(6, 14, 28, (byte)(226 * op)), IsAntialias = true };
            using var pBd = new SKPaint { Color = WithAlpha(b.col, 0.65f * op), Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true };
            canvas.DrawRoundRect(pill, 12f, 12f, pBg);
            canvas.DrawRoundRect(pill, 12f, 12f, pBd);

            DrawTextLine(canvas, valTxt, pill.MidX - vw * 0.5f, pill.Top + 6f, fonts.Mont900, fonts.Fallback, 34f, WithAlpha(ColWhite, op), -0.02f, 1.0f);
            DrawTextLine(canvas, subLbl, pill.MidX - lw * 0.5f, pill.Top + 42f, fonts.Inter800, fonts.Fallback, 14f, WithAlpha(b.col, op), 0.08f, 1.0f);
        }

        // Coluna direita: Cartões sincronizados com cada Cue
        float rx = 1172f, ry = 244f;
        float cardStep = count <= 3 ? 212f : 162f;
        float cardH = count <= 3 ? 190f : 146f;
        for (int i = 0; i < count; i++)
        {
            var it = sc.Itens[i];
            double stSec = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.16 + i * 0.30);
            float op = Tween(t, stSec, 0.36, 0f, 1f, EasePower3Out);
            float dx = Tween(t, stSec, 0.36, 26f, 0f, EasePower3Out);
            if (op <= 0.001f) continue;

            var card = new SKRect(rx + dx, ry + i * cardStep, 1760f + dx, ry + i * cardStep + cardH);
            DrawGlassCard(canvas, card, op);
            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            using (var bar = new SKPaint { Color = WithAlpha(ic, op) })
                canvas.DrawRoundRect(new SKRect(card.Left, card.Top + 16f, card.Left + 6f, card.Bottom - 16f), 3f, 3f, bar);

            string topTag = !string.IsNullOrWhiteSpace(it.Rotulo)
                ? it.Rotulo.ToUpperInvariant()
                : (FormatPtNumber(it.Valor, it.Casas) + it.Sufixo).ToUpperInvariant();
            DrawTextLine(canvas, topTag, card.Left + 26f, card.Top + 16f, fonts.Inter800, fonts.Fallback, 16f, WithAlpha(ic, op), 0.12f, 1.1f);
            DrawTextLine(canvas, it.Titulo, card.Left + 26f, card.Top + 44f, fonts.Mont800, fonts.Fallback, 27f, WithAlpha(ColWhite, op), -0.01f, 1.1f);
            if (!string.IsNullOrWhiteSpace(it.Texto))
                DrawWrappedText(canvas, it.Texto, card.Left + 26f, card.Top + 82f, card.Width - 48f, fonts.Inter400, fonts.Fallback, count <= 3 ? 22f : 19f, WithAlpha(ColTextBody, op), 1.24f);
        }
    }

    // 0B. QUEDA E IMPACTO FÍSICO 3D (9,81 m/s²): Monólito 3D em queda livre reversa pousando cravado na palavra Cue + ondas de choque
    private static void DrawArchetypeQuedaImpacto3D(SKCanvas canvas, SceneSpec sc, double t, double dur, SKColor accent, FontPack fonts)
    {
        double fLocal = t * 60.0;
        double fDur = Math.Max(12.0, dur * 60.0);

        double landSec = ResolveCueLocalSec(sc, sc.Cue, -1.0, Math.Clamp(dur * 0.44, 0.80, 2.30));
        double landFrame = landSec * 60.0;
        double dropStartFrame = Math.Max(2.0, landFrame - 34.0);

        double liftY = Moves.FreeFallLiftMeters(fLocal, dropStartFrame, landFrame, 60.0, 9.81);
        double refDrop = Math.Max(0.6, Moves.FreeFallDropMeters(dropStartFrame, landFrame, 60.0, 9.81));

        double afterImpactSec = Math.Max(0.0, t - landSec);
        double shakeAmp = afterImpactSec is > 0.0 and < 0.45 ? 6.0 * Math.Exp(-afterImpactSec * 7.5) : 0.0;
        int shakePx = Moves.Jitter(fLocal, landFrame, shakeAmp, 2);

        double yaw = Camera3D.Spline(
            fLocal,
            (-30.0, -0.64),
            (0.0, -0.52),
            (landFrame, -0.06),
            (fDur, 0.40),
            (fDur + 30.0, 0.54)) + 0.03 * t;
        double pitch = Camera3D.Spline(
            fLocal,
            (-30.0, 0.40),
            (0.0, 0.37),
            (landFrame, 0.25),
            (fDur, 0.28),
            (fDur + 30.0, 0.30));
        double dist = Camera3D.Spline(
            fLocal,
            (-30.0, 8.6),
            (0.0, 8.1),
            (landFrame, 6.4),
            (fDur, 6.8),
            (fDur + 30.0, 7.0));

        V3 at = new(0.0, 0.82 + liftY * 0.28, 0.0);
        V3 eye = Camera3D.Orbit(at, yaw, pitch, dist);
        Cam3D cam = new(eye, at, 970.0, 620.0 + shakePx * 0.4, 665.0 + shakePx);

        Camera3D.DrawFloorGrid(canvas, cam, halfLines: 7, stepMeters: 0.90, groundY: 0.0, lineColor: accent, maxAlpha: 0.23f, strokeWidth: 1.8f);

        // Ondas de choque 3D no solo exatamente a partir de landFrame
        if (fLocal >= landFrame)
        {
            for (int r = 0; r < 2; r++)
            {
                double rp = Moves.Prog(fLocal, landFrame + r * 7.0, 38.0);
                if (rp <= 0.0 || rp >= 1.0) continue;
                double rad = 0.95 + rp * 2.55;
                float alpha = (float)((1.0 - rp) * 0.65);
                using var ringP = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 3.2f * (1f - 0.5f * (float)rp),
                    Color = WithAlpha(accent, alpha),
                };
                using var ringPath = new SKPath();
                const int segs = 36;
                for (int s = 0; s <= segs; s++)
                {
                    double ang = s * Math.PI * 2.0 / segs;
                    var pr = Camera3D.Project(cam, new V3(Math.Cos(ang) * rad, 0.01, Math.Sin(ang) * rad));
                    if (s == 0) ringPath.MoveTo(pr.X, pr.Y);
                    else ringPath.LineTo(pr.X, pr.Y);
                }
                canvas.DrawPath(ringPath, ringP);
            }
        }

        Camera3D.DrawContactShadow(canvas, cam, V3.Zero, 0.92, 0.92, liftY, refDrop, 0.14f, 0.60f);

        SKColor topCol = Moves.MixColor(accent, ColWhite, 0.30);
        var (verts, faces) = Camera3D.BuildBox(new V3(0.0, liftY, 0.0), 1.68, 1.48, 1.68, accent, topCol);
        double traceProg = Moves.Prog(fLocal, landFrame, 30.0);
        double flashAlpha = afterImpactSec is > 0.0 and < 0.55 ? 0.35 * Math.Exp(-afterImpactSec * 5.0) : 0.08;
        Camera3D.DrawSolidMesh(
            canvas, cam, verts, faces, new V3(-0.45, 0.86, 0.52),
            accentOverlay: ColWhite,
            accentAlpha: flashAlpha,
            edgeTraceProgress: traceProg,
            traceColor: Moves.MixColor(accent, ColWhite, 0.65),
            traceWidth: 4.0f);

        // Coluna direita: Telemetria + Cartões sincronizados
        float rx = 1164f, ry = 248f;
        float mop = Tween(t, 0.14, 0.36, 0f, 1f, EasePower3Out);
        double curVal = Moves.CountTo(fLocal, Math.Max(0.0, landFrame - 26.0), 28.0, sc.ValorDe, sc.ValorPara);
        if (!string.IsNullOrWhiteSpace(sc.RotuloMedidor))
            DrawTextLine(canvas, sc.RotuloMedidor.ToUpperInvariant(), rx, ry, fonts.Inter800, fonts.Fallback, 19f, WithAlpha(accent, mop), 0.13f, 1.1f);

        string bigVal = FormatPtNumber(curVal, sc.Casas) + sc.Sufixo;
        DrawTextLine(canvas, bigVal, rx, ry + 34f, fonts.Mont900, fonts.Fallback, 92f, WithAlpha(ColWhite, mop), -0.03f, 1.0f);
        ry += 140f;

        if (!string.IsNullOrWhiteSpace(sc.Unidade))
        {
            DrawTextLine(canvas, sc.Unidade.ToUpperInvariant(), rx, ry - 12f, fonts.Inter800, fonts.Fallback, 20f, WithAlpha(accent, mop), 0.12f, 1.1f);
            ry += 28f;
        }
        if (!string.IsNullOrWhiteSpace(sc.TextoDir))
            ry = DrawWrappedText(canvas, sc.TextoDir, rx, ry, 580f, fonts.Inter400, fonts.Fallback, 26f, WithAlpha(ColTextBody, mop), 1.28f) + 26f;

        for (int i = 0; i < Math.Min(3, sc.Itens.Count); i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, landSec + 0.12 + i * 0.30);
            float op = Tween(t, st, 0.36, 0f, 1f, EasePower3Out);
            float dx = Tween(t, st, 0.36, 24f, 0f, EasePower3Out);
            if (op <= 0.001f) continue;

            var cRect = new SKRect(rx + dx, ry + i * 156f, 1760f + dx, ry + i * 156f + 142f);
            DrawGlassCard(canvas, cRect, op);
            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            DrawTextLine(canvas, it.Rotulo.ToUpperInvariant(), cRect.Left + 24f, cRect.Top + 16f, fonts.Inter800, fonts.Fallback, 16f, WithAlpha(ic, op), 0.12f, 1.1f);
            DrawTextLine(canvas, it.Titulo, cRect.Left + 24f, cRect.Top + 44f, fonts.Mont800, fonts.Fallback, 27f, WithAlpha(ColWhite, op), -0.01f, 1.1f);
            if (!string.IsNullOrWhiteSpace(it.Texto))
                DrawWrappedText(canvas, it.Texto, cRect.Left + 24f, cRect.Top + 82f, cRect.Width - 48f, fonts.Inter400, fonts.Fallback, 21f, WithAlpha(ColTextBody, op), 1.22f);
        }
    }

    // 1. MEDIDOR DUPLO: Dial de Telemetria 270° à esquerda + Cartões/Métricas à direita
    private static void DrawArchetypeMedidorDuplo(SKCanvas canvas, SceneSpec sc, double t, double dur, SKColor accent, FontPack fonts, SlidingAssetCache assets)
    {
        var leftCard = new SKRect(160f, 236f, 920f, 906f);
        DrawGlassCard(canvas, leftCard, Tween(t, 0.12, 0.35, 0f, 1f, EasePower2Out));

        float cx = leftCard.MidX, cy = leftCard.MidY - 38f, radius = 195f;
        float sweepProg = Tween(t, 0.22, Math.Min(1.6, dur * 0.55), 0f, 1f, EasePower3Out);
        double curVal = sc.ValorDe + (sc.ValorPara - sc.ValorDe) * sweepProg;

        // Trilha de fundo do arco 270° (135° .. 405°)
        var arcRect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
        using (var trk = new SKPaint { Color = new SKColor(148, 163, 184, 38), Style = SKPaintStyle.Stroke, StrokeWidth = 26f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
            canvas.DrawArc(arcRect, 135f, 270f, false, trk);

        // Brilho pulsante térmico no arco ativo
        float pulse = 0.85f + 0.15f * (float)Math.Sin(t * 7.5);
        using (var glow = new SKPaint { Color = WithAlpha(accent, 0.28f * pulse), Style = SKPaintStyle.Stroke, StrokeWidth = 44f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
            canvas.DrawArc(arcRect, 135f, 270f * sweepProg, false, glow);

        using (var fg = new SKPaint { Color = accent, Style = SKPaintStyle.Stroke, StrokeWidth = 26f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
            canvas.DrawArc(arcRect, 135f, Math.Max(2f, 270f * sweepProg), false, fg);

        // Marcas graduadas ao redor do arco
        using (var tickP = new SKPaint { Color = new SKColor(255, 255, 255, 90), StrokeWidth = 2.5f, IsAntialias = true })
        {
            for (int i = 0; i <= 18; i++)
            {
                double ang = (135.0 + i * 15.0) * Math.PI / 180.0;
                float r0 = (i % 3 == 0) ? radius - 42f : radius - 32f;
                float r1 = radius - 22f;
                canvas.DrawLine(cx + (float)Math.Cos(ang) * r0, cy + (float)Math.Sin(ang) * r0, cx + (float)Math.Cos(ang) * r1, cy + (float)Math.Sin(ang) * r1, tickP);
            }
        }

        // Ponteiro vivo com micro-vibração física no topo
        double jitter = (sweepProg > 0.92f) ? Math.Sin(t * 28.0) * 1.1 : 0.0;
        double needleDeg = 135.0 + 270.0 * sweepProg + jitter;
        double needleRad = needleDeg * Math.PI / 180.0;
        using (var np = new SKPaint { Color = ColWhite, StrokeWidth = 5f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
        {
            canvas.DrawLine(cx, cy, cx + (float)Math.Cos(needleRad) * (radius - 36f), cy + (float)Math.Sin(needleRad) * (radius - 36f), np);
        }
        using (var hub = new SKPaint { Color = accent, IsAntialias = true }) canvas.DrawCircle(cx, cy, 12f, hub);

        // Valor e unidade posicionados livres abaixo do vão inferior do arco (sem tocar ponteiro nem pontas)
        string numTxt = FormatPtNumber(curVal, sc.Casas) + sc.Sufixo;
        float nw = MeasureTrackedText(numTxt, fonts.Mont900, fonts.Fallback, 72f, -0.03f);
        DrawTextLine(canvas, numTxt, cx - nw * 0.5f, cy + 168f, fonts.Mont900, fonts.Fallback, 72f, ColWhite, -0.03f, 1.0f);

        if (!string.IsNullOrWhiteSpace(sc.Unidade))
        {
            float uw = MeasureTrackedText(sc.Unidade.ToUpperInvariant(), fonts.Inter800, fonts.Fallback, 20f, 0.12f);
            DrawTextLine(canvas, sc.Unidade.ToUpperInvariant(), cx - uw * 0.5f, cy + 252f, fonts.Inter800, fonts.Fallback, 20f, accent, 0.12f, 1.1f);
        }
        if (!string.IsNullOrWhiteSpace(sc.RotuloMedidor))
        {
            float rw = MeasureTrackedText(sc.RotuloMedidor.ToUpperInvariant(), fonts.Inter700, fonts.Fallback, 18f, 0.12f);
            DrawTextLine(canvas, sc.RotuloMedidor.ToUpperInvariant(), cx - rw * 0.5f, leftCard.Top + 26f, fonts.Inter700, fonts.Fallback, 18f, ColTextMuted, 0.12f, 1.1f);
        }

        // Coluna direita: Lottie opcional ou Cartões de especificações escalonados
        var anim = assets.GetLottie(sc.Lottie);
        if (anim != null)
        {
            RenderLottieFit(canvas, anim, t, true, new SKRect(980f, 236f, 1760f, 560f));
        }

        float startY = anim != null ? 590f : 252f;
        if (!string.IsNullOrWhiteSpace(sc.DestaqueDir))
        {
            float dop = Tween(t, 0.30, 0.40, 0f, 1f, EasePower3Out);
            DrawTextLine(canvas, sc.DestaqueDir, 980f, startY, fonts.Mont900, fonts.Fallback, 56f, WithAlpha(ColWhite, dop), -0.02f, 1.05f);
            startY += 74f;
        }
        if (!string.IsNullOrWhiteSpace(sc.TextoDir))
        {
            float top2 = Tween(t, 0.38, 0.40, 0f, 1f, EasePower2Out);
            startY = DrawWrappedText(canvas, sc.TextoDir, 980f, startY, 760f, fonts.Inter400, fonts.Fallback, 27f, WithAlpha(ColTextBody, top2), 1.30f) + 28f;
        }

        for (int i = 0; i < sc.Itens.Count; i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.45 + i * 0.32);
            float op = Tween(t, st, 0.38, 0f, 1f, EasePower3Out);
            float dx = Tween(t, st, 0.38, 28f, 0f, EasePower3Out);
            if (op <= 0.001f) continue;

            var card = new SKRect(980f + dx, startY + i * 154f, 1760f + dx, startY + i * 154f + 136f);
            DrawGlassCard(canvas, card, op);
            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            using (var bar = new SKPaint { Color = WithAlpha(ic, op) })
                canvas.DrawRoundRect(new SKRect(card.Left, card.Top + 18f, card.Left + 6f, card.Bottom - 18f), 3f, 3f, bar);

            DrawTextLine(canvas, it.Rotulo.ToUpperInvariant(), card.Left + 28f, card.Top + 18f, fonts.Inter800, fonts.Fallback, 17f, WithAlpha(ic, op), 0.12f, 1.1f);
            DrawTextLine(canvas, it.Titulo, card.Left + 28f, card.Top + 46f, fonts.Mont800, fonts.Fallback, 29f, WithAlpha(ColWhite, op), -0.01f, 1.1f);
            if (!string.IsNullOrWhiteSpace(it.Texto))
                DrawWrappedText(canvas, it.Texto, card.Left + 28f, card.Top + 84f, card.Width - 52f, fonts.Inter400, fonts.Fallback, 21f, WithAlpha(ColTextBody, op), 1.2f);
        }
    }

    // 2. CURVA FÍSICA: Gráfico X/Y progressivo com playhead luminoso + Pinos sincronizados + Métrica lateral
    private static void DrawArchetypeCurvaFisica(SKCanvas canvas, SceneSpec sc, double t, double dur, SKColor accent, FontPack fonts)
    {
        var plotCard = new SKRect(160f, 236f, 1140f, 906f);
        DrawGlassCard(canvas, plotCard, Tween(t, 0.10, 0.32, 0f, 1f, EasePower2Out));

        var plot = new SKRect(plotCard.Left + 74f, plotCard.Top + 64f, plotCard.Right - 56f, plotCard.Bottom - 70f);

        // Eixos e linhas tracejadas
        using (var axP = new SKPaint { Color = new SKColor(148, 163, 184, 95), StrokeWidth = 2.5f, IsAntialias = true })
        {
            canvas.DrawLine(plot.Left, plot.Top, plot.Left, plot.Bottom, axP);
            canvas.DrawLine(plot.Left, plot.Bottom, plot.Right, plot.Bottom, axP);
        }
        using (var dashP = new SKPaint { Color = new SKColor(148, 163, 184, 34), StrokeWidth = 1.5f, PathEffect = SKPathEffect.CreateDash(new[] { 8f, 8f }, 0f) })
        {
            for (int r = 1; r <= 3; r++)
            {
                float py = plot.Top + plot.Height * (r / 4f);
                canvas.DrawLine(plot.Left, py, plot.Right, py, dashP);
            }
        }

        // Pontos normalizados [0..1, 0..1] (0,0 = canto inf esq; 1,1 = canto sup dir)
        var pts = sc.Pontos.Count >= 2
            ? sc.Pontos.Select(p => new SKPoint(plot.Left + Math.Clamp(p[0], 0f, 1f) * plot.Width, plot.Bottom - Math.Clamp(p[1], 0f, 1f) * plot.Height)).ToArray()
            : new[]
            {
                new SKPoint(plot.Left, plot.Top + 20f),
                new SKPoint(plot.Left + plot.Width * 0.28f, plot.Top + plot.Height * 0.42f),
                new SKPoint(plot.Left + plot.Width * 0.62f, plot.Top + plot.Height * 0.82f),
                new SKPoint(plot.Right, plot.Bottom - 8f),
            };

        float prog = Tween(t, 0.22, Math.Min(2.0, dur * 0.62), 0f, 1f, EasePower2Out);
        using var fullPath = BuildSmoothPath(pts);
        using var pm = new SKPathMeasure(fullPath, false);
        float totalLen = pm.Length;
        float curLen = totalLen * prog;

        using var segPath = new SKPath();
        if (curLen > 1f && pm.GetSegment(0f, curLen, segPath, true))
        {
            using (var glow = new SKPaint { Color = WithAlpha(accent, 0.28f), Style = SKPaintStyle.Stroke, StrokeWidth = 18f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
            using (var line = new SKPaint { Color = accent, Style = SKPaintStyle.Stroke, StrokeWidth = 6.5f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
            {
                canvas.DrawPath(segPath, glow);
                canvas.DrawPath(segPath, line);
            }
            if (pm.GetPosition(curLen, out var headPt))
            {
                float pulse = 10f + 3f * (float)Math.Sin(t * 10.0);
                using var hpGlow = new SKPaint { Color = WithAlpha(accent, 0.42f), IsAntialias = true };
                using var hpCore = new SKPaint { Color = ColWhite, IsAntialias = true };
                canvas.DrawCircle(headPt, pulse * 1.9f, hpGlow);
                canvas.DrawCircle(headPt, 8.5f, hpCore);
            }
        }

        // Pinos no gráfico com pílula escura protetora (nunca cruza a curva!)
        for (int pi = 0; pi < sc.Pinos.Count; pi++)
        {
            var pin = sc.Pinos[pi];
            double pinSt = ResolveCueLocalSec(sc, pin.Cue, pin.Em, 0.35 + pi * 0.45);
            float pop = Tween(t, pinSt, 0.32, 0f, 1f, p => EaseBackOut(p, 1.5));
            if (pop <= 0.01f) continue;
            float a = Math.Clamp(pop, 0f, 1f);
            float px = plot.Left + Math.Clamp(pin.X, 0f, 1f) * plot.Width;
            float py = plot.Bottom - Math.Clamp(pin.Y, 0f, 1f) * plot.Height;
            SKColor pc = ParseCol(pin.Cor, "#ffd166");
            string pTxt = pin.Texto.ToUpperInvariant();
            float tw = MeasureTrackedText(pTxt, fonts.Inter800, fonts.Fallback, 17f, 0.08f);
            float pillW = tw + 24f;
            float pillX = (px + 18f + pillW <= plot.Right - 8f) ? (px + 18f) : Math.Max(plot.Left + 8f, px - 18f - pillW);
            var pillR = new SKRect(pillX, py - 21f, pillX + pillW, py + 15f);
            using var pillBg = new SKPaint { Color = new SKColor(6, 14, 28, (byte)(228 * a)), IsAntialias = true };
            using var pillBd = new SKPaint { Color = WithAlpha(pc, 0.55f * a), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
            canvas.DrawRoundRect(pillR, 10f, 10f, pillBg);
            canvas.DrawRoundRect(pillR, 10f, 10f, pillBd);
            using var pp = new SKPaint { Color = WithAlpha(pc, a), IsAntialias = true };
            canvas.DrawCircle(px, py, 8.5f * a, pp);
            DrawTextLine(canvas, pTxt, pillX + 12f, py - 11f, fonts.Inter800, fonts.Fallback, 17f, WithAlpha(pc, a), 0.08f, 1.1f);
        }

        // Coluna direita: Métrica de impacto + Cartões com quebra de linha segura
        float rx = 1196f, ry = 252f;
        float mop = Tween(t, 0.28, 0.42, 0f, 1f, EasePower3Out);
        double curVal = sc.ValorDe + (sc.ValorPara - sc.ValorDe) * Tween(t, 0.28, 1.1, 0f, 1f, EasePower3Out);
        if (!string.IsNullOrWhiteSpace(sc.RotuloMedidor))
            DrawTextLine(canvas, sc.RotuloMedidor.ToUpperInvariant(), rx, ry, fonts.Inter800, fonts.Fallback, 19f, WithAlpha(accent, mop), 0.13f, 1.1f);

        string bigVal = FormatPtNumber(curVal, sc.Casas) + sc.Sufixo;
        DrawTextLine(canvas, bigVal, rx, ry + 34f, fonts.Mont900, fonts.Fallback, 92f, WithAlpha(ColWhite, mop), -0.03f, 1.0f);
        ry += 144f;

        if (!string.IsNullOrWhiteSpace(sc.TextoDir))
            ry = DrawWrappedText(canvas, sc.TextoDir, rx, ry, 560f, fonts.Inter400, fonts.Fallback, 27f, WithAlpha(ColTextBody, mop), 1.30f) + 30f;

        for (int i = 0; i < sc.Itens.Count; i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.65 + i * 0.35);
            float op = Tween(t, st, 0.38, 0f, 1f, EasePower3Out);
            if (op <= 0.001f) continue;
            var cRect = new SKRect(rx, ry + i * 162f, 1760f, ry + i * 162f + 148f);
            DrawGlassCard(canvas, cRect, op);
            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            DrawTextLine(canvas, it.Rotulo.ToUpperInvariant(), cRect.Left + 24f, cRect.Top + 18f, fonts.Inter800, fonts.Fallback, 16f, WithAlpha(ic, op), 0.12f, 1.1f);
            DrawTextLine(canvas, it.Titulo, cRect.Left + 24f, cRect.Top + 46f, fonts.Mont800, fonts.Fallback, 28f, WithAlpha(ColWhite, op), -0.01f, 1.1f);
            if (!string.IsNullOrWhiteSpace(it.Texto))
                DrawWrappedText(canvas, it.Texto, cRect.Left + 24f, cRect.Top + 84f, cRect.Width - 48f, fonts.Inter400, fonts.Fallback, 21f, WithAlpha(ColTextBody, op), 1.22f);
        }
    }

    // 3. BARRAS DE CORRIDA: Comparação direta de escala com números vivos
    private static void DrawArchetypeBarrasCorrida(SKCanvas canvas, SceneSpec sc, double t, SKColor accent, FontPack fonts)
    {
        if (sc.Itens.Count == 0) return;
        double maxV = Math.Max(1e-6, sc.Itens.Max(x => x.Valor));
        int count = Math.Min(4, sc.Itens.Count);
        float rowH = count <= 3 ? 195f : 155f;
        float top0 = 262f;

        for (int i = 0; i < count; i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.18 + i * 0.28);
            float op = Tween(t, st, 0.35, 0f, 1f, EasePower2Out);
            float grow = Tween(t, st, 0.85, 0f, 1f, EasePower3Out);
            if (op <= 0.001f) continue;

            float y = top0 + i * rowH;
            SKColor bc = ParseCol(it.Cor, i == 0 ? sc.CorAcento : "#64748b");
            DrawTextLine(canvas, it.Titulo.ToUpperInvariant(), 160f, y, fonts.Mont800, fonts.Fallback, 26f, WithAlpha(ColWhite, op), 0.02f, 1.15f);
            if (!string.IsNullOrWhiteSpace(it.Texto))
                DrawTextLine(canvas, it.Texto, 620f, y + 3f, fonts.Inter400, fonts.Fallback, 22f, WithAlpha(ColTextMuted, op), 0f, 1.15f);

            float fullW = Math.Max(84f, (float)(1160.0 * (it.Valor / maxV)));
            float curW = Math.Max(16f, fullW * grow);
            var barBg = new SKRect(160f, y + 44f, 1340f, y + 110f);
            var barFg = new SKRect(160f, y + 44f, 160f + curW, y + 110f);

            using (var pBg = new SKPaint { Color = new SKColor(15, 23, 42, (byte)(170 * op)), IsAntialias = true })
                canvas.DrawRoundRect(barBg, 16f, 16f, pBg);
            using (var pFg = new SKPaint { Color = WithAlpha(bc, op), IsAntialias = true })
                canvas.DrawRoundRect(barFg, 16f, 16f, pFg);

            string vStr = FormatPtNumber(it.Valor * grow, it.Casas) + it.Sufixo;
            DrawTextLine(canvas, vStr, 1372f, y + 44f, fonts.Mont900, fonts.Fallback, 54f, WithAlpha(bc, op), -0.02f, 1.15f);
        }
    }

    // 4. ANATOMIA / RADAR: Núcleo concêntrico vivo + varredura 360° + 3 etapas à direita
    private static void DrawArchetypeAnatomiaRadar(SKCanvas canvas, SceneSpec sc, double t, double dur, SKColor accent, FontPack fonts, SlidingAssetCache assets)
    {
        var leftRect = new SKRect(160f, 236f, 900f, 906f);
        DrawGlassCard(canvas, leftRect, Tween(t, 0.10, 0.30, 0f, 1f, EasePower2Out));

        var anim = assets.GetLottie(sc.Lottie);
        if (anim != null)
        {
            RenderLottieFit(canvas, anim, t, true, new SKRect(leftRect.Left + 36f, leftRect.Top + 36f, leftRect.Right - 36f, leftRect.Bottom - 36f));
        }
        else
        {
            float cx = leftRect.MidX, cy = leftRect.MidY;
            for (int r = 1; r <= 4; r++)
            {
                float rad = r * 64f + 6f * (float)Math.Sin(t * 3.2 + r);
                using var rp = new SKPaint { Color = WithAlpha(accent, 0.14f + 0.06f * (4 - r)), Style = SKPaintStyle.Stroke, StrokeWidth = r == 2 ? 3.5f : 1.8f, IsAntialias = true };
                canvas.DrawCircle(cx, cy, rad, rp);
            }
            float sweepAng = (float)((t * 140.0) % 360.0);
            var swRect = new SKRect(cx - 256f, cy - 256f, cx + 256f, cy + 256f);
            using (var swP = new SKPaint { Color = WithAlpha(accent, 0.22f), Style = SKPaintStyle.Fill, IsAntialias = true })
                canvas.DrawArc(swRect, sweepAng - 38f, 38f, true, swP);

            double curV = sc.ValorDe + (sc.ValorPara - sc.ValorDe) * Tween(t, 0.2, Math.Min(1.5, dur * 0.55), 0f, 1f, EasePower3Out);
            string centerStr = FormatPtNumber(curV, sc.Casas) + sc.Sufixo;
            float cw = MeasureTrackedText(centerStr, fonts.Mont900, fonts.Fallback, 66f, -0.03f);
            DrawTextLine(canvas, centerStr, cx - cw * 0.5f, cy - 34f, fonts.Mont900, fonts.Fallback, 66f, ColWhite, -0.03f, 1.0f);
            if (!string.IsNullOrWhiteSpace(sc.Unidade))
            {
                float uw = MeasureTrackedText(sc.Unidade.ToUpperInvariant(), fonts.Inter800, fonts.Fallback, 20f, 0.12f);
                DrawTextLine(canvas, sc.Unidade.ToUpperInvariant(), cx - uw * 0.5f, cy + 44f, fonts.Inter800, fonts.Fallback, 20f, accent, 0.12f, 1.1f);
            }
        }

        for (int i = 0; i < Math.Min(3, sc.Itens.Count); i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.28 + i * 0.36);
            float op = Tween(t, st, 0.40, 0f, 1f, EasePower3Out);
            float dx = Tween(t, st, 0.40, 26f, 0f, EasePower3Out);
            if (op <= 0.001f) continue;

            var card = new SKRect(956f + dx, 236f + i * 228f, 1760f + dx, 236f + i * 228f + 200f);
            DrawGlassCard(canvas, card, op);
            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            DrawTextLine(canvas, it.Rotulo.ToUpperInvariant(), card.Left + 28f, card.Top + 22f, fonts.Inter800, fonts.Fallback, 17f, WithAlpha(ic, op), 0.14f, 1.1f);
            DrawTextLine(canvas, it.Titulo, card.Left + 28f, card.Top + 52f, fonts.Mont800, fonts.Fallback, 32f, WithAlpha(ColWhite, op), -0.01f, 1.12f);
            DrawWrappedText(canvas, it.Texto, card.Left + 28f, card.Top + 98f, 740f, fonts.Inter400, fonts.Fallback, 24f, WithAlpha(ColTextBody, op), 1.28f);
        }
    }

    // 5. TRÍADE DE IMPACTO: Fechamento de alta retenção em 3 colunas + selo giratório
    private static void DrawArchetypeTriadeImpacto(SKCanvas canvas, SceneSpec sc, double t, SKColor accent, FontPack fonts, SlidingAssetCache assets)
    {
        // Selo orbital vivo à esquerda do headline
        float scx = 248f, scy = 312f;
        float rot = (float)(t * 55.0);
        using (var ring1 = new SKPaint { Color = WithAlpha(accent, 0.65f), Style = SKPaintStyle.Stroke, StrokeWidth = 4f, PathEffect = SKPathEffect.CreateDash(new[] { 18f, 10f }, rot), IsAntialias = true })
            canvas.DrawCircle(scx, scy, 74f, ring1);
        using (var ring2 = new SKPaint { Color = new SKColor(255, 209, 102, 180), Style = SKPaintStyle.Stroke, StrokeWidth = 3f, IsAntialias = true })
            canvas.DrawCircle(scx, scy, 50f + 4f * (float)Math.Sin(t * 5.0), ring2);

        if (!string.IsNullOrWhiteSpace(sc.Badge))
        {
            float bw = MeasureTrackedText(sc.Badge, fonts.Mont900, fonts.Fallback, 28f, -0.02f);
            DrawTextLine(canvas, sc.Badge, scx - bw * 0.5f, scy - 16f, fonts.Mont900, fonts.Fallback, 28f, ColWhite, -0.02f, 1.1f);
        }

        float hop = Tween(t, 0.16, 0.40, 0f, 1f, EasePower3Out);
        if (!string.IsNullOrWhiteSpace(sc.DestaqueDir))
            DrawTextLine(canvas, sc.DestaqueDir, 364f, 254f, fonts.Mont900, fonts.Fallback, 50f, WithAlpha(ColWhite, hop), -0.02f, 1.08f);
        if (!string.IsNullOrWhiteSpace(sc.TextoDir))
            DrawWrappedText(canvas, sc.TextoDir, 364f, 322f, 1380f, fonts.Inter400, fonts.Fallback, 28f, WithAlpha(ColTextBody, hop), 1.28f);

        int n = Math.Min(3, sc.Itens.Count);
        float colW = 506f, gap = 40f;
        for (int i = 0; i < n; i++)
        {
            var it = sc.Itens[i];
            double st = ResolveCueLocalSec(sc, it.Cue, it.Em, 0.34 + i * 0.22);
            float op = Tween(t, st, 0.42, 0f, 1f, EasePower3Out);
            float dy = Tween(t, st, 0.42, 26f, 0f, EasePower3Out);
            float grow = Tween(t, st, 0.80, 0f, 1f, EasePower3Out);
            if (op <= 0.001f) continue;

            float x = 160f + i * (colW + gap);
            var card = new SKRect(x, 456f + dy, x + colW, 896f + dy);
            DrawGlassCard(canvas, card, op);

            SKColor ic = ParseCol(it.Cor, sc.CorAcento);
            string vTxt = FormatPtNumber(it.Valor * grow, it.Casas) + it.Sufixo;
            DrawTextLine(canvas, vTxt, card.Left + 34f, card.Top + 38f, fonts.Mont900, fonts.Fallback, 72f, WithAlpha(ic, op), -0.03f, 1.0f);
            DrawTextLine(canvas, it.Titulo.ToUpperInvariant(), card.Left + 34f, card.Top + 132f, fonts.Mont800, fonts.Fallback, 27f, WithAlpha(ColWhite, op), 0.02f, 1.15f);
            DrawWrappedText(canvas, it.Texto, card.Left + 34f, card.Top + 182f, colW - 68f, fonts.Inter400, fonts.Fallback, 25f, WithAlpha(ColTextBody, op), 1.32f);
        }
    }

    // 6. FOTO KEN BURNS 2 ESTÁGIOS + VINHETA + OVERLAYS
    private static void DrawArchetypeFotoKenBurns(SKCanvas canvas, SceneSpec sc, double t, double dur, int w, int h, SKColor accent, FontPack fonts, SlidingAssetCache assets)
    {
        var img = assets.GetImage(sc.Imagem);
        if (img != null)
        {
            float scale = Tween(t, 0, dur, 1.04f, 1.18f, EaseLinear);
            float panX = Tween(t, 0, dur, -24f, 24f, EaseLinear);
            canvas.Save();
            canvas.Translate(w * 0.5f + panX, h * 0.5f);
            canvas.Scale(scale);
            canvas.Translate(-w * 0.5f, -h * 0.5f);
            canvas.DrawImage(img, new SKRect(0, 0, w, h));
            canvas.Restore();

            using var vig = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { new SKColor(3, 8, 16, 210), new SKColor(3, 8, 16, 60), new SKColor(3, 8, 16, 220) }, new[] { 0f, 0.5f, 1f }, SKShaderTileMode.Clamp);
            using var vp = new SKPaint { Shader = vig };
            canvas.DrawRect(new SKRect(0, 0, w, h), vp);
        }
        DrawArchetypeMedidorDuplo(canvas, sc, t, dur, accent, fonts, assets);
    }

    private static SKPath BuildSmoothPath(SKPoint[] pts)
    {
        var path = new SKPath();
        path.MoveTo(pts[0]);
        for (int i = 0; i < pts.Length - 1; i++)
        {
            var p0 = pts[i];
            var p1 = pts[i + 1];
            float mx = (p0.X + p1.X) * 0.5f;
            path.CubicTo(mx, p0.Y, mx, p1.Y, p1.X, p1.Y);
        }
        return path;
    }

    private static void DrawGlassCard(SKCanvas canvas, SKRect r, float op)
    {
        if (op <= 0.001f) return;
        using var fill = new SKPaint { Color = WithAlpha(ColCardBg, op), IsAntialias = true };
        using var border = new SKPaint { Color = WithAlpha(ColCardBorder, op), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        canvas.DrawRoundRect(r, 22f, 22f, fill);
        canvas.DrawRoundRect(r, 22f, 22f, border);
    }

    private static void DrawWipe(SKCanvas canvas, int w, int h, SKColor col, float dx, float dy)
    {
        using var p = new SKPaint { Color = col };
        canvas.DrawRect(new SKRect(-50f + dx, -50f + dy, w + 50f + dx, h + 50f + dy), p);
    }

    private static void InitStarfieldAndBg(int w, int h)
    {
        var rng = new Random(2026);
        _stars = new (float, float, float, byte)[58];
        for (int i = 0; i < _stars.Length; i++)
            _stars[i] = ((float)(rng.NextDouble() * w), (float)(rng.NextDouble() * h * 0.84), (float)(1.0 + rng.NextDouble() * 1.8), (byte)rng.Next(45, 155));

        using (var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul))!)
        {
            using var sh = SKShader.CreateRadialGradient(new SKPoint(w * 0.5f, h * 0.34f), w * 0.68f, new[] { ColBgInner, ColBgMid, ColBgOuter }, new[] { 0f, 0.68f, 1f }, SKShaderTileMode.Clamp);
            using var p = new SKPaint { Shader = sh };
            s.Canvas.DrawRect(new SKRect(0, 0, w, h), p);
            _cachedBaseBg = s.Snapshot();
        }
        using (var s = SKSurface.Create(new SKImageInfo(1280, 1280, SKColorType.Bgra8888, SKAlphaType.Premul))!)
        {
            s.Canvas.Clear(SKColors.Transparent);
            using var sh = SKShader.CreateRadialGradient(new SKPoint(640, 640), 640, new[] { new SKColor(56, 189, 248, 34), new SKColor(56, 189, 248, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp);
            using var p = new SKPaint { Shader = sh };
            s.Canvas.DrawCircle(640, 640, 640, p);
            _cachedGlowCyan = s.Snapshot();
        }
        using (var s = SKSurface.Create(new SKImageInfo(1280, 1280, SKColorType.Bgra8888, SKAlphaType.Premul))!)
        {
            s.Canvas.Clear(SKColors.Transparent);
            using var sh = SKShader.CreateRadialGradient(new SKPoint(640, 640), 640, new[] { new SKColor(255, 107, 44, 30), new SKColor(255, 107, 44, 0) }, new[] { 0f, 1f }, SKShaderTileMode.Clamp);
            using var p = new SKPaint { Shader = sh };
            s.Canvas.DrawCircle(640, 640, 640, p);
            _cachedGlowWarm = s.Snapshot();
        }
        using (var s = SKSurface.Create(new SKImageInfo(w + 96, h + 96, SKColorType.Bgra8888, SKAlphaType.Premul))!)
        {
            s.Canvas.Clear(SKColors.Transparent);
            using var gp = new SKPaint { Color = new SKColor(56, 189, 248, 17), StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke, IsAntialias = true };
            for (float x = 0; x <= w + 96; x += 48f) s.Canvas.DrawLine(x, 0, x, h + 96, gp);
            for (float y = 0; y <= h + 96; y += 48f) s.Canvas.DrawLine(0, y, w + 96, y, gp);
            _cachedGridTile = s.Snapshot();
        }
    }

    private static void DrawBackground(SKCanvas canvas, int w, int h, double globalT, float gDx, float gDy, float grDx, float grDy)
    {
        canvas.DrawImage(_cachedBaseBg!, 0, 0);
        using (var sp = new SKPaint { IsAntialias = true })
        {
            for (int i = 0; i < _stars.Length; i++)
            {
                var st = _stars[i];
                float tw = 0.65f + 0.35f * (float)Math.Sin(globalT * 2.5 + i * 0.9);
                sp.Color = new SKColor(226, 232, 240, (byte)(st.A * tw));
                canvas.DrawCircle(st.X, st.Y, st.R, sp);
            }
        }
        using (var pp = new SKPaint { BlendMode = SKBlendMode.Plus })
        {
            canvas.DrawImage(_cachedGlowCyan!, 460f + gDx - 640f, 380f + gDy - 640f, pp);
            canvas.DrawImage(_cachedGlowWarm!, 1480f + gDx - 640f, 720f + gDy - 640f, pp);
        }
        float gx = ((grDx % 48f) + 48f) % 48f - 48f;
        float gy = ((grDy % 48f) + 48f) % 48f - 48f;
        canvas.DrawImage(_cachedGridTile!, gx, gy);
    }

    private static void RenderLottieFit(SKCanvas canvas, Animation anim, double t, bool loop, SKRect box)
    {
        double dur = Math.Max(0.01, anim.Duration.TotalSeconds);
        double ts = loop ? (t % dur) : Math.Clamp(t, 0, Math.Max(0, dur - 0.001));
        anim.SeekFrameTime(ts);
        float aw = Math.Max(1f, anim.Size.Width), ah = Math.Max(1f, anim.Size.Height);
        float sc = Math.Min(box.Width / aw, box.Height / ah);
        float dw = aw * sc, dh = ah * sc;
        anim.Render(canvas, new SKRect(box.Left + (box.Width - dw) * 0.5f, box.Top + (box.Height - dh) * 0.5f, box.Left + (box.Width + dw) * 0.5f, box.Top + (box.Height + dh) * 0.5f));
    }

    // Cache SKTextBlob (zero re-shaping de letra a cada frame!)
    private sealed record BlobKey(string Text, IntPtr Tf, float Size, int TrackM, int LineHM);
    private sealed record ShapedLine(SKTextBlob? Blob, float Width, float BaseOff);
    private static readonly ConcurrentDictionary<BlobKey, ShapedLine> _blobs = new();

    private static ShapedLine GetShaped(string text, SKTypeface pri, SKTypeface fb, float size, float trackEm, float lineHM)
    {
        var key = new BlobKey(text, pri.Handle, size, (int)Math.Round(trackEm * 1000f), (int)Math.Round(lineHM * 1000f));
        return _blobs.GetOrAdd(key, _ =>
        {
            using var pf = new SKFont(pri, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
            using var ff = new SKFont(fb, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
            using var pm = new SKPaint(pf);
            using var fm = new SKPaint(ff);
            var m = pf.Metrics;
            float baseOff = (size * lineHM - (-m.Ascent + m.Descent)) * 0.5f - m.Ascent;
            float trk = trackEm * size, cx = 0f;
            using var b = new SKTextBlobBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                ushort g = pri.GetGlyph(text[i]);
                bool ok = g != 0;
                if (!ok) g = fb.GetGlyph(text[i]);
                var run = b.AllocatePositionedRun(ok ? pf : ff, 1);
                run.GetGlyphSpan()[0] = g;
                run.GetPositionSpan()[0] = new SKPoint(cx, 0f);
                cx += (ok ? pm : fm).MeasureText(text[i].ToString()) + (i < text.Length - 1 ? trk : 0f);
            }
            return new ShapedLine(b.Build(), cx, baseOff);
        });
    }

    private static float DrawTextLine(SKCanvas canvas, string text, float x, float topY, SKTypeface pri, SKTypeface fb, float size, SKColor col, float trackEm, float lineHM)
    {
        if (string.IsNullOrEmpty(text) || col.Alpha == 0) return 0f;
        var sh = GetShaped(text, pri, fb, size, trackEm, lineHM);
        if (sh.Blob != null)
        {
            using var p = new SKPaint { Color = col, IsAntialias = true };
            canvas.DrawText(sh.Blob, x, topY + sh.BaseOff, p);
        }
        return sh.Width;
    }

    private static float MeasureTrackedText(string text, SKTypeface pri, SKTypeface fb, float size, float trackEm) =>
        string.IsNullOrEmpty(text) ? 0f : GetShaped(text, pri, fb, size, trackEm, 1f).Width;

    private static float DrawWrappedText(SKCanvas canvas, string text, float x, float topY, float maxW, SKTypeface pri, SKTypeface fb, float size, SKColor col, float lineHM)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float lh = size * lineHM, cy = topY;
        string cur = "";
        foreach (string w in words)
        {
            string cand = string.IsNullOrEmpty(cur) ? w : $"{cur} {w}";
            if (MeasureTrackedText(cand, pri, fb, size, 0f) > maxW && !string.IsNullOrEmpty(cur))
            {
                DrawTextLine(canvas, cur, x, cy, pri, fb, size, col, 0f, lineHM);
                cy += lh; cur = w;
            }
            else cur = cand;
        }
        if (!string.IsNullOrEmpty(cur)) { DrawTextLine(canvas, cur, x, cy, pri, fb, size, col, 0f, lineHM); cy += lh; }
        return cy;
    }

    private static unsafe void ConvertBgraToNv12Bt709(byte* bgra, byte* nv12, int width, int height)
    {
        byte* yPlane = nv12;
        byte* uvPlane = nv12 + (width * height);
        for (int y = 0; y < height; y += 2)
        {
            byte* r0 = bgra + (y * width * 4), r1 = r0 + (width * 4);
            byte* y0 = yPlane + (y * width), y1 = y0 + width;
            byte* uv = uvPlane + ((y >> 1) * width);
            for (int x = 0; x < width; x += 2)
            {
                int i0 = x * 4, i1 = i0 + 4;
                int b00 = r0[i0], g00 = r0[i0 + 1], cr00 = r0[i0 + 2];
                int b01 = r0[i1], g01 = r0[i1 + 1], cr01 = r0[i1 + 2];
                int b10 = r1[i0], g10 = r1[i0 + 1], cr10 = r1[i0 + 2];
                int b11 = r1[i1], g11 = r1[i1 + 1], cr11 = r1[i1 + 2];

                y0[x]     = (byte)(((47 * cr00 + 157 * g00 + 16 * b00 + 128) >> 8) + 16);
                y0[x + 1] = (byte)(((47 * cr01 + 157 * g01 + 16 * b01 + 128) >> 8) + 16);
                y1[x]     = (byte)(((47 * cr10 + 157 * g10 + 16 * b10 + 128) >> 8) + 16);
                y1[x + 1] = (byte)(((47 * cr11 + 157 * g11 + 16 * b11 + 128) >> 8) + 16);

                int ra = (cr00 + cr01 + cr10 + cr11 + 2) >> 2;
                int ga = (g00 + g01 + g10 + g11 + 2) >> 2;
                int ba = (b00 + b01 + b10 + b11 + 2) >> 2;
                uv[x]     = (byte)(((-26 * ra -  87 * ga + 112 * ba + 128) >> 8) + 128);
                uv[x + 1] = (byte)(((112 * ra - 102 * ga -  10 * ba + 128) >> 8) + 128);
            }
        }
    }

    private static string FindFontsDir(string exeDir, string epDir)
    {
        string[] candidates =
        {
            Path.Combine(epDir, "assets", "fonts"),
            Path.Combine(exeDir, "fonts"),
            PathExt.FullPathOrSelf(Path.Combine(exeDir, "..", "..", "..", "fonts")),
            @"D:\Desktop\MASTER CREATE\motor\csharp_master\fonts",
            @"D:\Desktop\MASTER CREATE\exemplos\demo_falcon9_pouso_30s\assets\fonts",
        };
        foreach (string c in candidates) if (Directory.Exists(c)) return c;
        throw new DirectoryNotFoundException("Pasta de fontes não encontrada.");
    }

    private static FontPack LoadFonts(string dir)
    {
        SKTypeface F(string name) => SKTypeface.FromFile(Path.Combine(dir, name))!;
        var fb = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
        return new FontPack
        {
            Mont900 = F("montserrat-v31-latin_latin-ext-900.ttf"),
            Mont800 = F("montserrat-v31-latin_latin-ext-800.ttf"),
            Inter800 = F("inter-v20-latin_latin-ext-800.ttf"),
            Inter700 = F("inter-v20-latin_latin-ext-700.ttf"),
            Inter400 = F("inter-v20-latin_latin-ext-regular.ttf"),
            Fallback = fb,
        };
    }

    private static string FormatPtNumber(double v, int decimals) =>
        v.ToString($"N{Math.Clamp(decimals, 0, 3)}", new CultureInfo("pt-BR"));

    private static SKColor ParseCol(string hex, string def) =>
        SKColor.TryParse(string.IsNullOrWhiteSpace(hex) ? def : hex, out var c) ? c : SKColor.Parse(def);

    private static SKColor WithAlpha(SKColor c, float op) =>
        c.WithAlpha((byte)Math.Clamp((int)Math.Round(c.Alpha * Math.Clamp(op, 0f, 1f)), 0, 255));

    private static float Tween(double t, double st, double dur, float from, float to, Func<double, double> ease) =>
        t <= st ? from : (t >= st + dur || dur <= 0 ? to : (float)(from + (to - from) * ease(Math.Clamp((t - st) / dur, 0, 1))));

    private static double EaseLinear(double p) => p;
    private static double EasePower2Out(double p) => 1.0 - Math.Pow(1.0 - p, 3.0);
    private static double EasePower3Out(double p) => 1.0 - Math.Pow(1.0 - p, 4.0);
    private static double EasePower3In(double p) => Math.Pow(p, 4.0);
    private static double EaseBackOut(double p, double o) => 1.0 + (o + 1.0) * Math.Pow(p - 1.0, 3.0) + o * Math.Pow(p - 1.0, 2.0);
}

internal static class PathExt
{
    public static string FullPathOrSelf(string p) { try { return Path.GetFullPath(p); } catch { return p; } }
}
