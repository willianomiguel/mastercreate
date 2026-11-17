using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace HeliPousoAnim;

internal static class Program
{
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

    private const int W = 1920;
    private const int H = 1080;
    private const int FPS = 60;
    private const double Duration = 15.0;
    private const int TotalFrames = 900;

    // Coordenadas fixas do heliporto no mundo
    private const float PadCenterX = 1140f;
    private const float PadSurfaceY = 828f;

    private struct Building
    {
        public float X, Width, TopY;
        public SKColor BodyCol;
        public int Layer;
        public List<(float rx, float ry, SKColor col)> Windows;
    }

    private static Building[] _buildings = Array.Empty<Building>();
    private static (float x, float y, float r, byte a, float phase)[] _stars = Array.Empty<(float, float, float, byte, float)>();
    private static double[] _rotorPhasePerFrame = Array.Empty<double>();
    private static double[] _rotorNormSpeed = Array.Empty<double>();

    public static int Main(string[] args)
    {
        string baseDir = args.Length > 0 ? args[0] : AppContext.BaseDirectory;
        string audioWav = args.Length > 1 ? args[1] : Path.Combine(baseDir, "heli_audio.wav");
        string outMp4 = args.Length > 2 ? args[2] : Path.Combine(baseDir, "pouso_heliporto_15s.mp4");

        InitWorldAndRotorKinematics();

        try
        {
            return RenderGpu(outMp4, audioWav);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Aviso GPU] {ex.Message} -> usando fallback CPU...");
            return RenderCpuFallback(outMp4, audioWav);
        }
    }

    private static void InitWorldAndRotorKinematics()
    {
        var rng = new Random(42026);
        _stars = new (float, float, float, byte, float)[85];
        for (int i = 0; i < _stars.Length; i++)
        {
            _stars[i] = (
                (float)(rng.NextDouble() * W),
                (float)(rng.NextDouble() * 540.0),
                (float)(0.9 + rng.NextDouble() * 1.7),
                (byte)rng.Next(70, 210),
                (float)(rng.NextDouble() * Math.PI * 2.0)
            );
        }

        // Skyline em 2 camadas de profundidade
        var bList = new List<Building>();
        float cx = -60f;
        while (cx < W + 120f)
        {
            float bw = rng.Next(75, 145);
            float bh = rng.Next(180, 420);
            float topY = 855f - bh;
            var wins = new List<(float, float, SKColor)>();
            for (float wy = topY + 18f; wy < 835f; wy += 22f)
            {
                for (float wx = cx + 12f; wx < cx + bw - 16f; wx += 18f)
                {
                    if (rng.NextDouble() < 0.36)
                    {
                        SKColor wc = rng.NextDouble() < 0.72
                            ? new SKColor(253, 224, 138, (byte)rng.Next(65, 145))
                            : new SKColor(125, 211, 252, (byte)rng.Next(55, 120));
                        wins.Add((wx, wy, wc));
                    }
                }
            }
            bList.Add(new Building { X = cx, Width = bw, TopY = topY, BodyCol = new SKColor(13, 23, 42), Layer = 0, Windows = wins });
            cx += bw - rng.Next(8, 22);
        }

        cx = -40f;
        while (cx < W + 100f)
        {
            float bw = rng.Next(90, 165);
            float bh = rng.Next(110, 280);
            // Deixa o horizonte mais aberto atrás do heliporto para destacar a silhueta do helicóptero
            if (cx > 820f && cx < 1420f) bh = rng.Next(85, 155);
            float topY = 885f - bh;
            var wins = new List<(float, float, SKColor)>();
            for (float wy = topY + 16f; wy < 865f; wy += 20f)
            {
                for (float wx = cx + 14f; wx < cx + bw - 18f; wx += 20f)
                {
                    if (rng.NextDouble() < 0.42)
                    {
                        SKColor wc = rng.NextDouble() < 0.78
                            ? new SKColor(254, 215, 120, (byte)rng.Next(90, 185))
                            : new SKColor(56, 189, 248, (byte)rng.Next(70, 150));
                        wins.Add((wx, wy, wc));
                    }
                }
            }
            bList.Add(new Building { X = cx, Width = bw, TopY = topY, BodyCol = new SKColor(18, 31, 54), Layer = 1, Windows = wins });
            cx += bw + rng.Next(6, 28);
        }
        _buildings = bList.ToArray();

        // Pré-integra a fase exata do rotor a 60fps para desaceleração física suave após o toque (t = 10.8s..15.0s)
        _rotorPhasePerFrame = new double[TotalFrames];
        _rotorNormSpeed = new double[TotalFrames];
        double phase = 0.0;
        double dt = 1.0 / FPS;
        for (int f = 0; f < TotalFrames; f++)
        {
            double t = f * dt;
            double normRpm;
            if (t < 11.0)
            {
                normRpm = 1.0;
            }
            else
            {
                double u = Math.Clamp((t - 11.0) / 4.0, 0.0, 1.0);
                // Desacelera de 100% até 14% da rotação nos segundos finais
                normRpm = 1.0 - 0.86 * (u * u * (3.0 - 2.0 * u));
            }
            _rotorNormSpeed[f] = normRpm;
            _rotorPhasePerFrame[f] = phase;
            // ~7.3 voltas/s visuais evita efeito estroboscópico feio em 60fps e mostra giro contínuo limpo
            phase += normRpm * 7.35 * Math.PI * 2.0 * dt;
        }
    }

    private static unsafe int RenderGpu(string outMp4, string audioWav)
    {
        var swTotal = Stopwatch.StartNew();
        IntPtr hwnd = CreateWindowExW(0, "STATIC", "HeliGpuCtx", 0x80000000u, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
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
            throw new InvalidOperationException("wglCreateContext falhou");

        try
        {
            using var glIf = GRGlInterface.Create();
            using var grCtx = GRContext.CreateGl(glIf) ?? throw new InvalidOperationException("GRContext falhou");
            var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var gpuSurface = SKSurface.Create(grCtx, true, info, 4, GRSurfaceOrigin.TopLeft)
                ?? SKSurface.Create(grCtx, true, info)!;

            int bgraBytes = W * H * 4;
            int nv12Bytes = W * H * 3 / 2;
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

            string audioArgs = File.Exists(audioWav)
                ? $"-i \"{audioWav}\" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest "
                : "-an ";

            var psi = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments =
                    $"-y -hide_banner -loglevel warning " +
                    $"-f rawvideo -pix_fmt nv12 -colorspace bt709 -s {W}x{H} -r {FPS} -i - " +
                    audioArgs +
                    $"-c:v h264_nvenc -preset p2 -tune hq -rc vbr -cq 19 -b:v 0 -movflags +faststart \"{outMp4}\"",
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true,
            };

            var swGpu = Stopwatch.StartNew();
            double gpuSec;
            try
            {
                using var ffmpeg = Process.Start(psi)!;
                Task<string> errTask = ffmpeg.StandardError.ReadToEndAsync();
                Stream stdin = ffmpeg.StandardInput.BaseStream;

                int nextConv = 0;
                Thread[] convs = new Thread[6];
                for (int c = 0; c < convs.Length; c++)
                {
                    convs[c] = new Thread(() =>
                    {
                        while (true)
                        {
                            int f = Interlocked.Increment(ref nextConv) - 1;
                            if (f >= TotalFrames) break;
                            int s = f % ringSize;
                            lock (locks[s]) { while (bgraReady[s] != f) Monitor.Wait(locks[s]); bgraReady[s] = -1; }
                            byte* bPtr = (byte*)bgraPins[s].AddrOfPinnedObject();
                            fixed (byte* nPtr = nv12Ring[s]) ConvertBgraToNv12Bt709(bPtr, nPtr, W, H);
                            lock (locks[s]) { nv12Ready[s] = f; Monitor.PulseAll(locks[s]); }
                        }
                    }) { IsBackground = true };
                    convs[c].Start();
                }

                Exception? wErr = null;
                Thread writer = new Thread(() =>
                {
                    try
                    {
                        for (int f = 0; f < TotalFrames; f++)
                        {
                            int s = f % ringSize;
                            lock (locks[s]) { while (nv12Ready[s] != f) Monitor.Wait(locks[s]); nv12Ready[s] = -1; }
                            stdin.Write(nv12Ring[s], 0, nv12Bytes);
                            lock (locks[s]) { slotAvail[s] = f + ringSize; Monitor.PulseAll(locks[s]); }
                        }
                    }
                    catch (Exception ex) { wErr = ex; }
                }) { IsBackground = true };
                writer.Start();

                for (int f = 0; f < TotalFrames; f++)
                {
                    int s = f % ringSize;
                    lock (locks[s]) { while (slotAvail[s] != f) Monitor.Wait(locks[s]); slotAvail[s] = -1; }

                    DrawSceneFrame(gpuSurface.Canvas, f);
                    gpuSurface.Flush();
                    gpuSurface.ReadPixels(info, bgraPins[s].AddrOfPinnedObject(), W * 4, 0, 0);

                    lock (locks[s]) { bgraReady[s] = f; Monitor.PulseAll(locks[s]); }
                }
                gpuSec = swGpu.Elapsed.TotalSeconds;

                foreach (var th in convs) th.Join();
                writer.Join();
                if (wErr != null) throw wErr;
                stdin.Flush(); stdin.Close();
                ffmpeg.WaitForExit();
                string err = errTask.GetAwaiter().GetResult();
                if (ffmpeg.ExitCode != 0) throw new InvalidOperationException(err);
            }
            finally
            {
                for (int i = 0; i < ringSize; i++) if (bgraPins[i].IsAllocated) bgraPins[i].Free();
            }

            swTotal.Stop();
            Console.WriteLine($"[HeliPouso GPU 4xMSAA + NVENC] Raster GPU: {gpuSec:F2}s ({TotalFrames / gpuSec:F1} fps) | Total MP4: {swTotal.Elapsed.TotalSeconds:F2}s -> {outMp4}");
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

    private static unsafe int RenderCpuFallback(string outMp4, string audioWav)
    {
        string audioArgs = File.Exists(audioWav)
            ? $"-i \"{audioWav}\" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest "
            : "-an ";
        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = $"-y -hide_banner -loglevel warning -f rawvideo -pix_fmt nv12 -colorspace bt709 -s {W}x{H} -r {FPS} -i - {audioArgs}-c:v h264_nvenc -preset p2 -rc vbr -cq 19 -b:v 0 \"{outMp4}\"",
            UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true,
        };
        using var ff = Process.Start(psi)!;
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        byte[] nv12 = new byte[W * H * 3 / 2];
        using var surf = SKSurface.Create(info)!;
        for (int f = 0; f < TotalFrames; f++)
        {
            DrawSceneFrame(surf.Canvas, f);
            using var pix = surf.PeekPixels();
            fixed (byte* nPtr = nv12) ConvertBgraToNv12Bt709((byte*)pix.GetPixels(), nPtr, W, H);
            ff.StandardInput.BaseStream.Write(nv12, 0, nv12.Length);
        }
        ff.StandardInput.Close();
        ff.WaitForExit();
        return ff.ExitCode;
    }

    // ==================== CENA COMPLETA: HELICÓPTERO POUSANDO NO HELIPORTO ====================
    private static void DrawSceneFrame(SKCanvas canvas, int frameIdx)
    {
        double t = frameIdx / (double)FPS;
        double rotorPhase = _rotorPhasePerFrame[frameIdx];
        float rotorSpeed = (float)_rotorNormSpeed[frameIdx];

        // Cinemática física do helicóptero (aproximação -> flare de frenagem -> hover -> descida suave -> pouso e amortecimento)
        GetHelicopterPose(t, out float heliX, out float heliY, out float pitchDeg, out float skidSquish, out float groundEffect);

        // Câmera cinematográfica suave (leve enquadramento progressivo rumo ao heliporto durante o pouso)
        float camZoom = 1.0f + 0.11f * SmoothStep(3.5f, 11.8f, (float)t);
        float camFocusX = Lerp(940f, 1110f, SmoothStep(0f, 10.5f, (float)t));
        float camFocusY = Lerp(540f, 650f, SmoothStep(2.0f, 11.5f, (float)t));

        canvas.Save();
        canvas.Translate(W * 0.5f, H * 0.5f);
        canvas.Scale(camZoom);
        canvas.Translate(-camFocusX, -camFocusY);

        // 1. Céu crepuscular profundo + estrelas cintilantes + nuvens suaves
        DrawTwilightSky(canvas, t);

        // 2. Skyline da cidade ao fundo com paralaxe sutil
        DrawCitySkyline(canvas, t);

        // 3. Estrutura do prédio-sede, torre de apoio, biruta física e heliporto iluminado ("H")
        float windStrength = groundEffect * rotorSpeed;
        DrawHelipadStructure(canvas, t, heliX, heliY, windStrength);

        // 4. Feixe volumétrico do farol de pouso (acende na aproximação, apaga suave após pousar em t=12.6s)
        float lightAlpha = 1.0f - SmoothStep(12.2f, 13.0f, (float)t);
        if (lightAlpha > 0.01f)
        {
            DrawLandingSearchlight(canvas, heliX, heliY, pitchDeg, lightAlpha);
        }

        // 5. Vórtice de vento (downwash) soprando sobre a laje do heliporto quando próximo do solo
        if (windStrength > 0.02f)
        {
            DrawRotorDownwash(canvas, t, heliX, windStrength);
        }

        // 6. Helicóptero vetorial detalhado (fuselagem, cabine com piloto, esquis com amortecedor, rotor 4 pás com coning/droop e rotor de cauda)
        DrawHelicopter(canvas, t, heliX, heliY, pitchDeg, skidSquish, rotorPhase, rotorSpeed, lightAlpha);

        canvas.Restore();

        // Vinheta cinematográfica sutil nas bordas da lente
        using var vigShader = SKShader.CreateRadialGradient(
            new SKPoint(W * 0.5f, H * 0.5f), W * 0.68f,
            new[] { new SKColor(0, 0, 0, 0), new SKColor(2, 6, 14, 95) },
            new[] { 0.62f, 1.0f }, SKShaderTileMode.Clamp);
        using var vigPaint = new SKPaint { Shader = vigShader };
        canvas.DrawRect(new SKRect(0, 0, W, H), vigPaint);
    }

    private static void GetHelicopterPose(double t, out float x, out float y, out float pitchDeg, out float skidSquish, out float groundEffect)
    {
        // Altura de toque exata: base do esqui sem compressão fica em +76px do centro (heliY).
        // Quando heliY = PadSurfaceY - 76 = 752, os esquis tocam exatamente o "H" em Y = 828!
        const float TouchY = PadSurfaceY - 76f; // 752f

        if (t < 4.4)
        {
            // Fase 1: Vem voando da esquerda (X=110 -> 1030) e faz o FLARE (levanta o nariz para frear no ar!)
            float u = (float)(t / 4.4);
            float easeOut = 1f - MathF.Pow(1f - u, 2.7f);
            x = Lerp(110f, 1035f, easeOut);
            y = Lerp(245f, 520f, SmoothStep(0f, 1f, u));

            // Inclina para frente (+6.5°) no voo rápido e levanta o nariz (-10.5°) no flare de frenagem entre 1.8s e 3.8s
            float flare = SmoothBell((float)t, 1.4f, 2.9f, 4.4f);
            float fwd = (1f - SmoothStep(0.8f, 2.4f, (float)t)) * 6.5f;
            pitchDeg = fwd - 10.5f * flare;
            skidSquish = 0f;
        }
        else if (t < 7.2)
        {
            // Fase 2: Alinhamento fino e voo pairado (hover) sobre o centro do heliporto
            float u = (float)((t - 4.4) / 2.8);
            float s = SmoothStep(0f, 1f, u);
            x = Lerp(1035f, PadCenterX, s) + 3.5f * MathF.Sin((float)t * 2.1f) * (1f - 0.5f * s);
            y = Lerp(520f, 610f, s) + 3.0f * MathF.Sin((float)t * 3.1f);
            pitchDeg = Lerp(-1.8f, 0.6f, s) + 0.9f * MathF.Sin((float)t * 2.4f);
            skidSquish = 0f;
        }
        else if (t < 10.6)
        {
            // Fase 3: Descida vertical controlada até beijar o heliporto em t = 10.6s
            float u = (float)((t - 7.2) / 3.4);
            // Desce suave e amortece nos últimos centímetros (colchão de ar / efeito solo)
            float s = u < 0.75f
                ? SmoothStep(0f, 1f, u / 0.75f) * 0.86f
                : 0.86f + 0.14f * (1f - MathF.Pow(1f - (u - 0.75f) / 0.25f, 2.4f));

            float hoverWobble = (1f - s) * 2.2f * MathF.Sin((float)t * 3.3f);
            x = PadCenterX + (1f - s) * 2.0f * MathF.Cos((float)t * 2.0f);
            y = Lerp(610f, TouchY, s) + hoverWobble;
            pitchDeg = (1f - s) * (0.8f * MathF.Sin((float)t * 2.6f));
            skidSquish = 0f;
        }
        else
        {
            // Fase 4: Toque dos esquis no heliporto + compressão real do amortecedor e estabilização
            float dtTouch = (float)(t - 10.6);
            float settle = 1f - MathF.Exp(-dtTouch * 4.5f) * MathF.Cos(dtTouch * 7.5f);
            skidSquish = Math.Clamp(4.8f * settle, 0f, 6.2f);
            x = PadCenterX;
            y = TouchY + skidSquish; // A cabine desce 4.8px enquanto a barra do esqui permanece cravada em Y=828!
            pitchDeg = 0.45f * MathF.Exp(-dtTouch * 3.8f) * MathF.Sin(dtTouch * 9.0f);
        }

        float alt = Math.Max(0f, TouchY - y);
        groundEffect = Math.Clamp(1f - alt / 340f, 0f, 1f);
    }

    private static void DrawTwilightSky(SKCanvas canvas, double t)
    {
        using (var skyShader = SKShader.CreateLinearGradient(
            new SKPoint(0, -120), new SKPoint(0, H + 80),
            new[]
            {
                new SKColor(7, 13, 28),
                new SKColor(15, 30, 58),
                new SKColor(34, 52, 84),
                new SKColor(68, 56, 82)
            },
            new[] { 0f, 0.45f, 0.76f, 1.0f }, SKShaderTileMode.Clamp))
        using (var skyPaint = new SKPaint { Shader = skyShader })
        {
            canvas.DrawRect(new SKRect(-250, -200, W + 250, H + 200), skyPaint);
        }

        // Brilho quente de pôr do sol residual no horizonte esquerdo
        using (var sunGlow = SKShader.CreateRadialGradient(
            new SKPoint(420f, 790f), 680f,
            new[] { new SKColor(251, 146, 60, 58), new SKColor(244, 63, 94, 22), new SKColor(15, 23, 42, 0) },
            new[] { 0f, 0.48f, 1f }, SKShaderTileMode.Clamp))
        using (var glowPaint = new SKPaint { Shader = sunGlow })
        {
            canvas.DrawRect(new SKRect(-200, 120, 1300, 1080), glowPaint);
        }

        // Estrelas cintilando suavemente
        using var starPaint = new SKPaint { IsAntialias = true };
        foreach (var st in _stars)
        {
            float tw = 0.65f + 0.35f * MathF.Sin((float)t * 2.6f + st.phase);
            starPaint.Color = new SKColor(240, 249, 255, (byte)(st.a * tw));
            canvas.DrawCircle(st.x, st.y, st.r, starPaint);
        }

        // Nuvens estratificadas lentas
        DrawSoftCloudBand(canvas, 280f + (float)t * 4.5f, 240f, 440f, 32f, new SKColor(148, 163, 184, 22));
        DrawSoftCloudBand(canvas, 1320f - (float)t * 3.2f, 195f, 520f, 38f, new SKColor(148, 163, 184, 18));
        DrawSoftCloudBand(canvas, 760f + (float)t * 2.8f, 365f, 390f, 26f, new SKColor(251, 146, 60, 18));
    }

    private static void DrawSoftCloudBand(SKCanvas canvas, float cx, float cy, float rx, float ry, SKColor col)
    {
        using var p = new SKPaint { Color = col, IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14f) };
        canvas.DrawOval(cx, cy, rx * 0.5f, ry, p);
        canvas.DrawOval(cx - rx * 0.25f, cy + 8f, rx * 0.35f, ry * 0.75f, p);
        canvas.DrawOval(cx + rx * 0.28f, cy + 6f, rx * 0.32f, ry * 0.7f, p);
    }

    private static void DrawCitySkyline(SKCanvas canvas, double t)
    {
        using var bPaint = new SKPaint { IsAntialias = true };
        using var wPaint = new SKPaint { IsAntialias = false };

        for (int layer = 0; layer <= 1; layer++)
        {
            foreach (var b in _buildings)
            {
                if (b.Layer != layer) continue;
                bPaint.Color = b.BodyCol;
                canvas.DrawRect(new SKRect(b.X, b.TopY, b.X + b.Width, 940f), bPaint);

                foreach (var w in b.Windows)
                {
                    wPaint.Color = w.col;
                    canvas.DrawRect(new SKRect(w.rx, w.ry, w.rx + 7f, w.ry + 10f), wPaint);
                }
            }
        }

        // Neblina atmosférica na base dos prédios para destacar o heliporto em primeiro plano
        using var haze = SKShader.CreateLinearGradient(
            new SKPoint(0, 700f), new SKPoint(0, 960f),
            new[] { new SKColor(15, 23, 42, 0), new SKColor(10, 18, 34, 210), new SKColor(6, 11, 22, 255) },
            new[] { 0f, 0.65f, 1f }, SKShaderTileMode.Clamp);
        using var hp = new SKPaint { Shader = haze };
        canvas.DrawRect(new SKRect(-250, 700f, W + 250, H + 200), hp);
    }

    private static void DrawHelipadStructure(SKCanvas canvas, double t, float heliX, float heliY, float windStrength)
    {
        // Topo do edifício principal sob o heliporto
        var roofRect = new SKRect(620f, 836f, 1780f, 1180f);
        using (var roofGrad = SKShader.CreateLinearGradient(
            new SKPoint(0, 836f), new SKPoint(0, 1080f),
            new[] { new SKColor(30, 41, 59), new SKColor(15, 23, 42), new SKColor(8, 13, 24) },
            new[] { 0f, 0.35f, 1f }, SKShaderTileMode.Clamp))
        using (var rp = new SKPaint { Shader = roofGrad, IsAntialias = true })
        {
            canvas.DrawRoundRect(roofRect, 14f, 14f, rp);
        }

        // Vigas metálicas de sustentação da plataforma elevada do heliporto
        using (var trussPaint = new SKPaint { Color = new SKColor(51, 65, 85), StrokeWidth = 6f, Style = SKPaintStyle.Stroke, IsAntialias = true })
        {
            for (float tx = 790f; tx <= 1490f; tx += 100f)
            {
                canvas.DrawLine(tx, 828f, tx - 20f, 862f, trussPaint);
                canvas.DrawLine(tx, 828f, tx + 20f, 862f, trussPaint);
            }
        }

        // Torre lateral de controle / radar à direita (X = 1580..1710)
        using (var towerPaint = new SKPaint { Color = new SKColor(24, 35, 52), IsAntialias = true })
        {
            canvas.DrawRoundRect(new SKRect(1585f, 675f, 1705f, 855f), 6f, 6f, towerPaint);
            canvas.DrawRect(new SKRect(1568f, 650f, 1722f, 682f), towerPaint);
        }
        using (var glassTower = new SKPaint { Color = new SKColor(56, 189, 248, 95), IsAntialias = true })
        {
            canvas.DrawRect(new SKRect(1576f, 656f, 1714f, 676f), glassTower);
        }

        // Antena + Luz vermelha de obstáculo aéreo piscando no topo da torre
        using (var mastPaint = new SKPaint { Color = new SKColor(148, 163, 184), StrokeWidth = 3.5f, IsAntialias = true })
        {
            canvas.DrawLine(1645f, 650f, 1645f, 596f, mastPaint);
        }
        float beaconPulse = 0.35f + 0.65f * MathF.Max(0f, MathF.Sin((float)t * 4.2f));
        using (var bGlow = new SKPaint { Color = new SKColor(239, 68, 68, (byte)(120 * beaconPulse)), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 10f) })
        using (var bCore = new SKPaint { Color = new SKColor(254, 202, 202, (byte)(255 * beaconPulse)), IsAntialias = true })
        {
            canvas.DrawCircle(1645f, 594f, 13f, bGlow);
            canvas.DrawCircle(1645f, 594f, 4.5f, bCore);
        }

        // Mastro e BIRUTA (Windsock) à esquerda do heliporto (X = 720) — reage fisicamente ao vento do rotor!
        DrawWindsock(canvas, 718f, 838f, t, windStrength);

        // Plataforma elíptica 3D do Heliporto centrada em (PadCenterX = 1140, PadSurfaceY = 828)
        float padRx = 355f;
        float padRy = 66f;

        // Borda estrutural espessa da laje
        using (var rimSide = new SKPaint { Color = new SKColor(30, 41, 59), IsAntialias = true })
        {
            canvas.DrawOval(PadCenterX, PadSurfaceY + 12f, padRx + 12f, padRy + 10f, rimSide);
        }
        using (var padAsphalt = new SKPaint
        {
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(PadCenterX, PadSurfaceY - 6f), padRx,
                new[] { new SKColor(58, 70, 88), new SKColor(39, 49, 64), new SKColor(26, 34, 46) },
                new[] { 0f, 0.72f, 1f }, SKShaderTileMode.Clamp),
            IsAntialias = true
        })
        {
            canvas.DrawOval(PadCenterX, PadSurfaceY, padRx, padRy, padAsphalt);
        }

        // Anel amarelo de segurança em perspectiva
        using (var yellowRing = new SKPaint { Color = new SKColor(250, 204, 21, 215), Style = SKPaintStyle.Stroke, StrokeWidth = 5.5f, IsAntialias = true })
        {
            canvas.DrawOval(PadCenterX, PadSurfaceY, padRx * 0.83f, padRy * 0.80f, yellowRing);
        }

        // Letra "H" branca pintada em perspectiva real na pista
        canvas.Save();
        canvas.Translate(PadCenterX, PadSurfaceY);
        canvas.Scale(1.0f, 0.23f); // escorço vertical 3D da pista vista de lado
        using (var hPaint = new SKPaint { Color = new SKColor(241, 245, 249, 220), IsAntialias = true })
        {
            canvas.DrawRect(new SKRect(-78f, -95f, -44f, 95f), hPaint);
            canvas.DrawRect(new SKRect(44f, -95f, 78f, 95f), hPaint);
            canvas.DrawRect(new SKRect(-48f, -18f, 48f, 18f), hPaint);
        }
        canvas.Restore();

        // Sombra projetada pelo helicóptero sobre a laje do heliporto (converge exatamente sob os esquis no toque!)
        float alt = Math.Max(0f, (PadSurfaceY - 76f) - heliY);
        if (heliX > 650f && alt < 450f)
        {
            float shFactor = Math.Clamp(1f - alt / 420f, 0f, 1f);
            float shRx = Lerp(195f, 138f, shFactor);
            float shRy = Lerp(30f, 19f, shFactor);
            float shX = Math.Clamp(heliX, PadCenterX - 240f, PadCenterX + 240f);
            using var shPaint = new SKPaint
            {
                Color = new SKColor(4, 8, 16, (byte)(185 * shFactor)),
                IsAntialias = true,
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Lerp(18f, 4f, shFactor))
            };
            canvas.DrawOval(shX, PadSurfaceY + 2f, shRx, shRy, shPaint);
        }

        // 14 Luzes verdes/âmbar de balizamento noturno ao redor do heliporto
        int numLights = 14;
        for (int i = 0; i < numLights; i++)
        {
            float ang = (float)(i * Math.PI * 2.0 / numLights);
            float lx = PadCenterX + MathF.Cos(ang) * (padRx * 0.94f);
            float ly = PadSurfaceY + MathF.Sin(ang) * (padRy * 0.94f);
            float wave = 0.65f + 0.35f * MathF.Sin((float)t * 5.0f - i * 0.6f);

            using var lgGlow = new SKPaint
            {
                Color = new SKColor(34, 197, 94, (byte)(135 * wave)),
                IsAntialias = true,
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 7f)
            };
            using var lgCore = new SKPaint { Color = new SKColor(187, 247, 208, (byte)(245 * wave)), IsAntialias = true };
            canvas.DrawCircle(lx, ly, 8f, lgGlow);
            canvas.DrawCircle(lx, ly, 3.2f, lgCore);
        }
    }

    private static void DrawWindsock(SKCanvas canvas, float baseX, float baseY, double t, float windStrength)
    {
        // Poste metálico
        using (var pole = new SKPaint { Color = new SKColor(148, 163, 184), StrokeWidth = 4f, IsAntialias = true })
        {
            canvas.DrawLine(baseX, baseY, baseX, baseY - 82f, pole);
        }

        // Como o helicóptero está à direita da biruta (X ~ 1140 > 718), o vento do rotor sopra para a ESQUERDA (-X)!
        float blow = Math.Clamp(0.22f + 0.78f * windStrength, 0.22f, 1.0f);
        float flutter = MathF.Sin((float)t * (12f + 18f * blow)) * (2.5f + 4.5f * blow);
        float len = 46f;
        float droopY = Lerp(28f, 4f, blow);

        float tipX = baseX - len * blow;
        float tipY = (baseY - 78f) + droopY + flutter;

        using var sockPath = new SKPath();
        sockPath.MoveTo(baseX - 2f, baseY - 83f);
        sockPath.LineTo(tipX, tipY - 4f);
        sockPath.LineTo(tipX, tipY + 5f);
        sockPath.LineTo(baseX - 2f, baseY - 72f);
        sockPath.Close();

        using var orangeP = new SKPaint { Color = new SKColor(249, 115, 22), IsAntialias = true };
        canvas.DrawPath(sockPath, orangeP);

        // Faixas brancas reflexivas da biruta
        using var stripeP = new SKPaint { Color = new SKColor(248, 250, 252), StrokeWidth = 5f, IsAntialias = true };
        float mx1 = Lerp(baseX - 2f, tipX, 0.38f);
        float my1 = Lerp(baseY - 78f, tipY, 0.38f);
        canvas.DrawLine(mx1, my1 - 4.5f, mx1, my1 + 4.5f, stripeP);
        float mx2 = Lerp(baseX - 2f, tipX, 0.72f);
        float my2 = Lerp(baseY - 78f, tipY, 0.72f);
        canvas.DrawLine(mx2, my2 - 3.5f, mx2, my2 + 3.5f, stripeP);
    }

    private static void DrawLandingSearchlight(SKCanvas canvas, float heliX, float heliY, float pitchDeg, float alpha)
    {
        float rad = pitchDeg * MathF.PI / 180f;
        // Origem do farol sob o nariz do helicóptero (local +122, +34)
        float cos = MathF.Cos(rad), sin = MathF.Sin(rad);
        float lx = heliX + 122f * cos - 34f * sin;
        float ly = heliY + 122f * sin + 34f * cos;

        float beamAngle = (28f + pitchDeg * 0.7f) * MathF.PI / 180f;
        float beamLen = 520f;
        float endX = lx + MathF.Cos(beamAngle) * beamLen;
        float endY = ly + MathF.Sin(beamAngle) * beamLen;

        using var path = new SKPath();
        path.MoveTo(lx, ly);
        path.LineTo(endX - 95f, endY + 25f);
        path.LineTo(endX + 125f, endY - 35f);
        path.Close();

        using var sh = SKShader.CreateLinearGradient(
            new SKPoint(lx, ly), new SKPoint(endX, endY),
            new[] { new SKColor(254, 249, 195, (byte)(115 * alpha)), new SKColor(254, 249, 195, (byte)(28 * alpha)), new SKColor(254, 249, 195, 0) },
            new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp);
        using var p = new SKPaint { Shader = sh, IsAntialias = true };
        canvas.DrawPath(path, p);
    }

    private static void DrawRotorDownwash(SKCanvas canvas, double t, float heliX, float strength)
    {
        // Filetes de vento e névoa soprando para os dois lados sobre a laje do heliporto
        using var windPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };

        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 6; i++)
            {
                float cyc = (float)((t * 2.4 + i * 0.17) % 1.0);
                float dist = Lerp(45f, 340f, cyc);
                float segLen = Lerp(32f, 75f, cyc);
                float a = strength * MathF.Sin(cyc * MathF.PI) * 0.42f;
                if (a <= 0.01f) continue;

                float yOff = -4f - 14f * MathF.Sin(cyc * MathF.PI) * (i % 3) * 0.45f;
                float x0 = heliX + side * dist;
                float x1 = x0 + side * segLen;
                float y0 = PadSurfaceY + yOff;
                float y1 = y0 - 6f * cyc;

                windPaint.StrokeWidth = 2.2f + (i % 2);
                windPaint.Color = new SKColor(226, 232, 240, (byte)(255 * a));

                using var pth = new SKPath();
                pth.MoveTo(x0, y0);
                pth.QuadTo((x0 + x1) * 0.5f, y0 + 4f, x1, y1);
                canvas.DrawPath(pth, windPaint);
            }
        }
    }

    private static void DrawHelicopter(
        SKCanvas canvas, double t, float heliX, float heliY, float pitchDeg,
        float skidSquish, double rotorPhase, float rotorSpeed, float lightAlpha)
    {
        canvas.Save();
        canvas.Translate(heliX, heliY);
        canvas.RotateDegrees(pitchDeg);

        float skidY = 76f - skidSquish; // Quando heliY = TouchY + skidSquish, heliY + skidY == PadSurfaceY cravado!

        // 1. TREM DE POUSO (Esquis metálicos + hastes amortecedoras)
        using (var strutPaint = new SKPaint { Color = new SKColor(100, 116, 139), StrokeWidth = 5.5f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
        using (var skidPaint = new SKPaint { Color = new SKColor(148, 163, 184), StrokeWidth = 6.5f, StrokeCap = SKStrokeCap.Round, Style = SKPaintStyle.Stroke, IsAntialias = true })
        {
            // Hastes dianteira e traseira flexionando com o peso no toque
            canvas.DrawLine(-48f, 38f, -56f, skidY, strutPaint);
            canvas.DrawLine(46f, 38f, 54f, skidY, strutPaint);

            // Esqui horizontal com ponta dianteira curvada para cima
            using var skidPath = new SKPath();
            skidPath.MoveTo(-96f, skidY);
            skidPath.LineTo(106f, skidY);
            skidPath.QuadTo(122f, skidY, 128f, skidY - 14f);
            canvas.DrawPath(skidPath, skidPaint);
        }

        // 2. CONE DE CAUDA + DERIVA VERTICAL (Estabilizador traseiro)
        using (var tailPath = new SKPath())
        {
            tailPath.MoveTo(-68f, -24f);
            tailPath.LineTo(-244f, -15f);
            tailPath.LineTo(-266f, -72f); // topo da deriva vertical
            tailPath.LineTo(-280f, -68f);
            tailPath.LineTo(-264f, -8f);
            tailPath.LineTo(-254f, 18f);  // quilha ventral protetora
            tailPath.LineTo(-240f, -2f);
            tailPath.LineTo(-68f, 16f);
            tailPath.Close();

            using var tailGrad = SKShader.CreateLinearGradient(
                new SKPoint(-150f, -65f), new SKPoint(-150f, 20f),
                new[] { new SKColor(226, 232, 240), new SKColor(148, 163, 184), new SKColor(71, 85, 105) },
                new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp);
            using var tp = new SKPaint { Shader = tailGrad, IsAntialias = true };
            canvas.DrawPath(tailPath, tp);
        }

        // Faixa laranja/vermelha de alta visibilidade na cauda + estabilizador horizontal
        using (var stripePaint = new SKPaint { Color = new SKColor(239, 68, 68), IsAntialias = true })
        {
            using var band = new SKPath();
            band.MoveTo(-162f, -19f);
            band.LineTo(-184f, -18f);
            band.LineTo(-190f, 2f);
            band.LineTo(-168f, 4f);
            band.Close();
            canvas.DrawPath(band, stripePaint);

            // Aleta estabilizadora horizontal
            canvas.DrawRoundRect(new SKRect(-208f, -13f, -176f, -6f), 3f, 3f, new SKPaint { Color = new SKColor(51, 65, 85), IsAntialias = true });
        }

        // 3. FUSELAGEM AERODINÂMICA PRINCIPAL (Design executivo/resgate branco-pérola, azul-marinho e faixa laranja)
        using var bodyPath = new SKPath();
        bodyPath.MoveTo(150f, 16f); // bico aerodinâmico
        bodyPath.CubicTo(148f, -8f, 118f, -34f, 68f, -45f); // para-brisa inclinado
        bodyPath.LineTo(-66f, -45f); // teto da cabine
        bodyPath.CubicTo(-94f, -44f, -104f, -10f, -90f, 24f); // traseira da cabine
        bodyPath.CubicTo(-76f, 42f, -40f, 45f, 95f, 44f); // barriga plana
        bodyPath.CubicTo(128f, 43f, 151f, 30f, 150f, 16f);
        bodyPath.Close();

        using (var bodyShader = SKShader.CreateLinearGradient(
            new SKPoint(0, -48f), new SKPoint(0, 46f),
            new[] { new SKColor(248, 250, 252), new SKColor(219, 228, 238), new SKColor(30, 58, 138), new SKColor(15, 23, 42) },
            new[] { 0f, 0.54f, 0.58f, 1f }, SKShaderTileMode.Clamp))
        using (var bodyPaint = new SKPaint { Shader = bodyShader, IsAntialias = true })
        {
            canvas.DrawPath(bodyPath, bodyPaint);
        }

        // Faixa estilizada laranja/dourada ao longo da cintura da fuselagem
        canvas.Save();
        canvas.ClipPath(bodyPath, SKClipOperation.Intersect, true);
        using (var accentStripe = new SKPaint { Color = new SKColor(249, 115, 22), StrokeWidth = 7f, Style = SKPaintStyle.Stroke, IsAntialias = true })
        {
            canvas.DrawLine(-100f, 8f, 154f, 14f, accentStripe);
        }
        canvas.Restore();

        // 4. CARENAGEM SUPERIOR DAS TURBINAS + BOCAL DE ESCAPAMENTO METÁLICO
        using (var cowlingPath = new SKPath())
        {
            cowlingPath.MoveTo(-76f, -44f);
            cowlingPath.CubicTo(-70f, -64f, -40f, -65f, 26f, -62f);
            cowlingPath.CubicTo(48f, -60f, 58f, -50f, 64f, -44f);
            cowlingPath.Close();

            using var cowlPaint = new SKPaint { Color = new SKColor(203, 213, 225), IsAntialias = true };
            canvas.DrawPath(cowlingPath, cowlPaint);
        }
        // Bocal escuro da turbina
        using (var exhaustPaint = new SKPaint { Color = new SKColor(30, 41, 59), IsAntialias = true })
        {
            canvas.DrawRoundRect(new SKRect(-84f, -58f, -64f, -46f), 4f, 4f, exhaustPaint);
        }

        // 5. JANELAS DA CABINE + SILHUETA DO PILOTO + REFLEXO NO VIDRO
        using (var glassShader = SKShader.CreateLinearGradient(
            new SKPoint(60f, -40f), new SKPoint(120f, 10f),
            new[] { new SKColor(56, 189, 248, 210), new SKColor(14, 116, 144, 225), new SKColor(15, 23, 42, 240) },
            new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp))
        using (var glassPaint = new SKPaint { Shader = glassShader, IsAntialias = true })
        {
            // Para-brisa dianteiro do piloto
            using var ws = new SKPath();
            ws.MoveTo(52f, -38f);
            ws.CubicTo(95f, -36f, 128f, -14f, 138f, 8f);
            ws.LineTo(52f, 5f);
            ws.Close();
            canvas.DrawPath(ws, glassPaint);

            // Silhueta discreta do capacete/piloto no cockpit
            using var pilotP = new SKPaint { Color = new SKColor(15, 23, 42, 210), IsAntialias = true };
            canvas.DrawCircle(82f, -12f, 9.5f, pilotP);
            canvas.DrawRoundRect(new SKRect(70f, -2f, 94f, 6f), 4f, 4f, pilotP);

            // Reflexo diagonal branco suave no para-brisa
            using var glareP = new SKPaint { Color = new SKColor(255, 255, 255, 70), StrokeWidth = 4f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
            canvas.DrawLine(76f, -30f, 114f, -4f, glareP);

            // Janelas laterais dos passageiros
            canvas.DrawRoundRect(new SKRect(-2f, -33f, 42f, 4f), 6f, 6f, glassPaint);
            canvas.DrawRoundRect(new SKRect(-52f, -31f, -10f, 3f), 6f, 6f, glassPaint);
        }

        // Contorno sutil da fuselagem para nitidez máxima
        using (var bodyStroke = new SKPaint { Color = new SKColor(15, 23, 42, 120), Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true })
        {
            canvas.DrawPath(bodyPath, bodyStroke);
        }

        // 6. LUZES DE NAVEGAÇÃO (Beacon vermelho na barriga, strobe branco na cauda, farol no nariz)
        if (lightAlpha > 0.05f)
        {
            using var noseLamp = new SKPaint { Color = new SKColor(254, 249, 195, (byte)(255 * lightAlpha)), IsAntialias = true };
            canvas.DrawCircle(124f, 33f, 4.5f, noseLamp);
        }

        float bellyFlash = MathF.Pow(MathF.Max(0f, MathF.Sin((float)t * 6.5f)), 4f);
        if (bellyFlash > 0.05f)
        {
            using var redGlow = new SKPaint { Color = new SKColor(239, 68, 68, (byte)(185 * bellyFlash)), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9f) };
            using var redCore = new SKPaint { Color = new SKColor(254, 202, 202, (byte)(255 * bellyFlash)), IsAntialias = true };
            canvas.DrawCircle(12f, 45f, 12f, redGlow);
            canvas.DrawCircle(12f, 45f, 3.8f, redCore);
        }

        // Luz verde de navegação a boreste (lado direito visível)
        using (var navGreen = new SKPaint { Color = new SKColor(34, 197, 94, 230), IsAntialias = true })
        {
            canvas.DrawCircle(62f, 20f, 3.2f, navGreen);
        }

        // 7. MASTRO + ROTOR PRINCIPAL DE 4 PÁS (com coning aerodinâmico em voo e relaxamento/droop ao desacelerar!)
        float hubX = -10f;
        float hubY = -84f;
        using (var mastP = new SKPaint { Color = new SKColor(71, 85, 105), StrokeWidth = 8f, IsAntialias = true })
        using (var linkP = new SKPaint { Color = new SKColor(148, 163, 184), StrokeWidth = 2.5f, IsAntialias = true })
        {
            canvas.DrawLine(hubX, -60f, hubX, hubY, mastP);
            // Hastes de comando do prato cíclico (swashplate)
            canvas.DrawLine(hubX - 9f, -62f, hubX - 9f, -77f, linkP);
            canvas.DrawLine(hubX + 9f, -62f, hubX + 9f, -77f, linkP);
            canvas.DrawRoundRect(new SKRect(hubX - 15f, -76f, hubX + 15f, -71f), 2f, 2f, new SKPaint { Color = new SKColor(100, 116, 139), IsAntialias = true });
        }

        // Disco de motion-blur translúcido proporcional à rotação
        float bladeRadius = 236f;
        float liftFactor = (t < 10.6) ? 1.0f : Math.Clamp(1.0f - (float)((t - 10.6) / 1.4), 0f, 1f);
        // Em voo as pontas sobem levemente (+7px acima do cubo = -7 em Y); no chão sem sustentação cedem levemente (+4.5px em Y)
        float tipBendY = Lerp(4.5f, -7.5f, liftFactor * rotorSpeed);

        if (rotorSpeed > 0.35f)
        {
            float discAlpha = SmoothStep(0.35f, 0.95f, rotorSpeed);
            using var blurDisc = new SKPaint
            {
                Color = new SKColor(203, 213, 225, (byte)(52 * discAlpha)),
                IsAntialias = true
            };
            canvas.DrawOval(hubX, hubY + tipBendY * 0.6f, bladeRadius, 11f, blurDisc);
        }

        // As 4 pás individuais girando em perspectiva 3D
        for (int b = 0; b < 4; b++)
        {
            double ang = rotorPhase + b * (Math.PI * 0.5);
            float ca = (float)Math.Cos(ang);
            float sa = (float)Math.Sin(ang);

            float tipX = hubX + ca * bladeRadius;
            float tipY = hubY + sa * 12f + tipBendY;
            float ctrlX = hubX + ca * (bladeRadius * 0.55f);
            float ctrlY = hubY + sa * 6f + tipBendY * 0.35f;

            float depthAlpha = 0.72f + 0.28f * ((sa + 1f) * 0.5f);
            using var bladeP = new SKPaint
            {
                Color = new SKColor(30, 41, 59, (byte)(240 * depthAlpha)),
                StrokeWidth = 5.0f + 2.2f * MathF.Abs(sa),
                StrokeCap = SKStrokeCap.Round,
                Style = SKPaintStyle.Stroke,
                IsAntialias = true
            };
            using var bladePath = new SKPath();
            bladePath.MoveTo(hubX, hubY);
            bladePath.QuadTo(ctrlX, ctrlY, tipX, tipY);
            canvas.DrawPath(bladePath, bladeP);

            // Ponta amarela de segurança em cada pá do rotor!
            float yStartX = Lerp(ctrlX, tipX, 0.86f);
            float yStartY = Lerp(ctrlY, tipY, 0.86f);
            using var tipYellow = new SKPaint
            {
                Color = new SKColor(250, 204, 21, (byte)(245 * depthAlpha)),
                StrokeWidth = bladeP.StrokeWidth,
                StrokeCap = SKStrokeCap.Round,
                IsAntialias = true
            };
            canvas.DrawLine(yStartX, yStartY, tipX, tipY, tipYellow);
        }

        // Calota central do cubo do rotor
        using (var hubCap = new SKPaint { Color = new SKColor(51, 65, 85), IsAntialias = true })
        {
            canvas.DrawOval(hubX, hubY, 15f, 7f, hubCap);
        }

        // 8. ROTOR DE CAUDA GIRANDO (em X = -263, Y = -40)
        float trX = -263f, trY = -40f, trR = 38f;
        if (rotorSpeed > 0.3f)
        {
            using var trDisc = new SKPaint { Color = new SKColor(226, 232, 240, (byte)(55 * rotorSpeed)), IsAntialias = true };
            canvas.DrawCircle(trX, trY, trR, trDisc);
            using var trRing = new SKPaint { Color = new SKColor(250, 204, 21, (byte)(110 * rotorSpeed)), Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, IsAntialias = true };
            canvas.DrawCircle(trX, trY, trR - 1.5f, trRing);
        }
        double trPhase = rotorPhase * 3.1;
        using (var trBlade = new SKPaint { Color = new SKColor(30, 41, 59, 225), StrokeWidth = 4.2f, StrokeCap = SKStrokeCap.Round, IsAntialias = true })
        {
            for (int tb = 0; tb < 4; tb++)
            {
                double a = trPhase + tb * (Math.PI * 0.5);
                canvas.DrawLine(trX, trY, trX + (float)Math.Cos(a) * trR, trY + (float)Math.Sin(a) * trR, trBlade);
            }
        }
        canvas.DrawCircle(trX, trY, 6f, new SKPaint { Color = new SKColor(148, 163, 184), IsAntialias = true });

        canvas.Restore();
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / Math.Max(1e-5f, edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float SmoothBell(float x, float start, float peak, float end)
    {
        if (x <= start || x >= end) return 0f;
        return x < peak ? SmoothStep(start, peak, x) : 1f - SmoothStep(peak, end, x);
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
}
