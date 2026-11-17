using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace MasterCreateGpuHost;

/// <summary>Raiz do projeto MASTER CREATE (pasta com `CLAUDE.md` e `motor/`), achada subindo a partir do .exe; evita caminho absoluto fixo.</summary>
public static class MasterPaths
{
    public static readonly string Root = Find();

    private static string Find()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "CLAUDE.md")) && Directory.Exists(Path.Combine(d.FullName, "motor")))
                    return d.FullName;
        }
        throw new DirectoryNotFoundException("Raiz do MASTER CREATE não encontrada (pasta com CLAUDE.md e motor/).");
    }

    public static string Acervo => Path.Combine(Root, "acervo");
    public static string Fonts => Path.Combine(Root, "motor", "csharp_master", "fonts");
}

/// <summary>
/// Casca reutilizável GPU OpenGL WGL (4x MSAA na GTX 1660) + Ring Buffer Assíncrono NV12 BT.709 + h264_nvenc passe único.
/// Para qualquer animação vetorial sob medida (ex: helicóptero, foguete, personagem), basta copiar esta pasta
/// e implementar apenas o callback Action&lt;SKCanvas, int, double&gt; drawFrame — sem reescrever P/Invoke WGL nem NV12!
/// </summary>
public static class GpuVideoHost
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

    public static unsafe int Render(
        string outMp4,
        string? audioWav,
        int w,
        int h,
        int fps,
        double durationSeconds,
        Action<SKCanvas, int, double> drawFrame,
        string nvencPreset = "p2")
    {
        int totalFrames = Math.Max(1, (int)Math.Round(durationSeconds * fps));
        var swTotal = Stopwatch.StartNew();

        IntPtr hwnd = CreateWindowExW(0, "STATIC", "MasterGpuHost", 0x80000000u, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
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
            throw new InvalidOperationException("Falha ao criar contexto OpenGL WGL.");

        try
        {
            using var glIf = GRGlInterface.Create();
            using var grCtx = GRContext.CreateGl(glIf) ?? throw new InvalidOperationException("Falha GRContext.CreateGl.");
            var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            // IMPORTANTE GTX 1660: manter sampleCount = 4 (4x MSAA em hardware evita máscara por software e dobra o FPS!)
            using var gpuSurface = SKSurface.Create(grCtx, true, info, 4, GRSurfaceOrigin.TopLeft)
                ?? SKSurface.Create(grCtx, true, info)!;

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

            var psi = BuildFfmpegPsi(outMp4, audioWav, w, h, fps, nvencPreset);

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
                            if (f >= totalFrames) break;
                            int s = f % ringSize;
                            lock (locks[s]) { while (bgraReady[s] != f) Monitor.Wait(locks[s]); bgraReady[s] = -1; }
                            byte* bPtr = (byte*)bgraPins[s].AddrOfPinnedObject();
                            fixed (byte* nPtr = nv12Ring[s]) ConvertBgraToNv12Bt709(bPtr, nPtr, w, h);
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
                        for (int f = 0; f < totalFrames; f++)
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

                for (int f = 0; f < totalFrames; f++)
                {
                    int s = f % ringSize;
                    lock (locks[s]) { while (slotAvail[s] != f) Monitor.Wait(locks[s]); slotAvail[s] = -1; }

                    drawFrame(gpuSurface.Canvas, f, f / (double)fps);
                    gpuSurface.Flush();
                    gpuSurface.ReadPixels(info, bgraPins[s].AddrOfPinnedObject(), w * 4, 0, 0);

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
            Console.WriteLine($"[GpuVideoHost 4xMSAA + NVENC] Raster GPU: {gpuSec:F2}s ({totalFrames / gpuSec:F1} fps) | Total MP4: {swTotal.Elapsed.TotalSeconds:F2}s -> {outMp4}");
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

    /// <summary>Único lugar que define como o NV12 vira MP4 (nvenc, cq 19, aac 192k): GPU e fallback de CPU usam o mesmo comando.</summary>
    public static ProcessStartInfo BuildFfmpegPsi(string outMp4, string? audioWav, int w, int h, int fps, string nvencPreset = "p2")
    {
        string audioArgs = (!string.IsNullOrWhiteSpace(audioWav) && File.Exists(audioWav))
            ? $"-i \"{audioWav}\" -map 0:v:0 -map 1:a:0 -c:a aac -b:a 192k -shortest "
            : "-an ";

        return new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments =
                $"-y -hide_banner -loglevel warning " +
                $"-f rawvideo -pix_fmt nv12 -colorspace bt709 -s {w}x{h} -r {fps} -i - " +
                audioArgs +
                $"-c:v h264_nvenc -preset {nvencPreset} -tune hq -rc vbr -cq 19 -b:v 0 -movflags +faststart \"{outMp4}\"",
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
    }

    public static unsafe void ConvertBgraToNv12Bt709(byte* bgra, byte* nv12, int width, int height)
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
