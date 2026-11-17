# Instruções Obrigatórias do Projeto — `MASTER CREATE` (`D:\Desktop\MASTER CREATE`)

Sempre que o usuário pedir para **criar, animar ou renderizar qualquer vídeo** nesta pasta (mesmo sem digitar `/willedit`), **USE POR PADRÃO o motor nativo C# GPU (`motor/csharp_master`)** na **GTX 1660 (`Skia OpenGL 4× MSAA` + `NV12` + `h264_nvenc` @ `60fps`)**.

**NÃO use HyperFrames (Chrome headless lento a ~12 fps) por padrão!** Só use HyperFrames se:
1. O usuário pedir explicitamente `"usa o HyperFrames"` / `"em HTML"`; ou
2. O vídeo exigir globo 3D WebGL (`motor/explicativo/gen.py`) ou clipes `<video>` `.mp4` em DOM ainda não cobertos pelo motor C#.

---

## Como renderizar qualquer vídeo aqui (`motor/csharp_master/README.md`)

### Modo 1 — Vídeo Explicativo / Dados / Fotos / Lottie (Entrega em ~1,5 min, ZERO compilação C#)
- **PROIBIDO** reescrever motor C# do zero.
- Escreva apenas o `episodio.json` (~60–150 linhas, seguindo `exemplos/demo_freio_f1_15s/episodio.json`) e rode **1 comando**:
  ```bash
  python "D:/Desktop/MASTER CREATE/motor/csharp_master/produzir.py" <pasta/episodio.json> --portas
  ```
- O `produzir.py` gera o TTS em paralelo (com retry + fallback local), mixa trilha/SFX a `-16 LUFS`, chama `motor/csharp_master/bin/Release/net8.0/MasterRenderer.exe` já compilado (~165–240 fps na GTX 1660) e passa nas portas físicas (`scripts/portas.py`).

### Modo 2 — Animação Vetorial Pura sob Medida (ex.: Helicóptero pousando, Foguete, Personagem)
- Quando o usuário quiser **desenho/animação física original cena a cena**, **NÃO reescreva boilerplate OpenGL WGL / Ring Buffer NV12 / FFmpeg**.
- Copie `motor/csharp_master/template_animacao_livre/GpuVideoHost.cs` + `AnimacaoLivre.csproj` para a pasta do vídeo e programe **somente** o método `DrawFrame(SKCanvas canvas, int frameIdx, double t)` (exemplo ouro: `exemplos/demo_helicoptero_pouso_15s/Program.cs`).
- Mantenha `sampleCount = 4` (`4× MSAA`) na GTX 1660, extraia 3–4 frames `.png` para validar visualmente (sem objetos flutuando ou textos colidindo) e rode `python "D:/Desktop/MASTER CREATE/scripts/portas.py" <mp4> --alvo <seg> --fundo-escuro`.

---

## Receita Completa e Vídeos Longos
- Para episódios narrados longos (> 1 min), siga sempre `.agents/skills/willedit/SKILL.md` e `receita/ETAPAS.md` (incluindo a **Trava Obrigatória do Piloto de 1 Minuto** antes de escalar).
- Para exibir o player de vídeo no chat do T3 Code, envolva sempre o caminho absoluto entre `< >` por causa do espaço em `MASTER CREATE`:
  `![Título](<D:/Desktop/MASTER CREATE/caminho/video.mp4>)`
