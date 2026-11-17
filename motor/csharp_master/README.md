# Motor C# GPU Skia (`4× MSAA`) + `h264_nvenc` (`motor/csharp_master`)

Motor nativo `.NET 8` + `SkiaSharp` OpenGL WGL na **GTX 1660** com ring-buffer assíncrono `BGRA -> NV12 BT.709` (6 threads) + `h264_nvenc` em passagem única (`~165 a 243 fps` em `1920×1080 @ 60fps`).

> **Regra de Hardware Obrigatória (GTX 1660):**
> Sempre mantenha `sampleCount = 4` (`4× MSAA`) em `SKSurface.Create(grCtx, true, info, 4, GRSurfaceOrigin.TopLeft)` e evite abuso de `SKMaskFilter.CreateBlur` em dezenas de objetos por frame (prefira gradientes radiais `SKShader.CreateRadialGradient` para brilhos/luzes — roda 3× mais rápido na GPU). No SkiaSharp `2.88.9`, use `SKClipOperation.Intersect` (e não `SKClipOp`).

---

## Regra de Ouro Visual: 3D Pinhole + `Cue("palavra")` como Padrão Obrigatório

Sempre que uma cena envolver **escala, volume, massa, impacto físico, camadas, comparação entre grandezas ou mecânica**, é **PROIBIDO** desenhar retângulos/barras 2D chapadas estáticas:
- **Modo 1 (`MasterRenderer.exe` via `produzir.py`):** o tipo padrão de cena já é **`comparacao_3d`** (prismas sólidos Lambertianos sobre piso em perspectiva + sombra de contato + câmera orbital Catmull-Rom + sincronia por `"cue": "palavra"`), acompanhado de **`queda_impacto_3d`** (queda livre reversa sob $9{,}81\text{ m/s}^2$ cravada em `"cue"` + ondas de choque 3D). Use tipos 2D (`curva_fisica`, `medidor_duplo`, `foto_kenburns`) apenas quando o dado for puramente 2D (ex.: gráfico temporal X/Y, dial circular ou foto real).
- **Modo 2 (`template_animacao_livre/`):** toda cena espacial/física/mecânica usa obrigatoriamente `ShowhowEngine.cs` (`Camera3D`, `Orbit`, `Spline`/`SplineV3`, `DrawFloorGrid`, `DrawContactShadow`, `BuildBox`, `DrawSolidMesh`, `Moves`, `FreeFallLiftMeters` e `WordTimeline.Cue`).

---

## Modo 1 — Vídeos Explicativos / Dados + Palco 3D Rápidos (0 compilação, ~15s no PC)

Use o binário já compilado `bin/Release/net8.0/MasterRenderer.exe` via `produzir.py` (que já exporta `palavras.json` com `WordBoundary` e passa nas portas incluindo `porta_movimento.py`):

```bash
python "D:/Desktop/MASTER CREATE/motor/csharp_master/produzir.py" <pasta/episodio.json> --portas
```

### Tipos de cena prontos (`tipo` em `cenas[]`, com suporte universal a `"cue": "palavra"`):
1. **`comparacao_3d` *(PADRÃO)*** (aliases: `palco_3d_blocos`, `pilares_3d`, `colunas_3d`) — Colunas/prismas 3D sólidos com iluminação Lambertiana, *backface culling*, sombras de contato no solo, piso em perspectiva, câmera orbital Catmull-Rom e pílulas projetadas subindo no frame exato de cada `itens[].cue`.
2. **`queda_impacto_3d`** (aliases: `fisica_3d`, `bloco_3d`) — Monólito 3D solto em queda livre reversa ($9{,}81\text{ m/s}^2$) tocando `y = 0` no frame exato de `cena.cue`, disparando ondas de choque 3D no chão, traçado neon nas arestas e telemetria lateral.
3. `medidor_duplo` — Velocímetro/medidor circular `270°` animado + até 3 cartões laterais (`itens[]` sincronizados por `cue` ou `em`).
4. `curva_fisica` — Gráfico Bézier animado (`pontos`: `[[x,y], ...]`) + `pinos[]` (`cue`/`em`) + número gigante e cartão à direita.
5. `anatomia_radar` — Radar orbital `360°` (ou animação `.json` `lottie` via `Skottie`) à esquerda + 3 etapas à direita.
6. `foto_kenburns` — Imagem de fundo (`imagem`) com zoom/pan suave + vinheta + painel de dados por cima.
7. `barras_corrida` / `triade_impacto` — Mantidos apenas como *fallback* 2D quando o dono pedir explicitamente layout plano (por padrão prefira sempre `comparacao_3d`).

> **Transições (`transicao`):** `"wipe_h"` (padrão), `"wipe_v"`, `"corte"` ou `"continua"` (sem barra de wipe, ideal para encadear cenas 3D contínuas).

Exemplo completo pronto para copiar: `D:\Desktop\MASTER CREATE\exemplos\demo_freio_f1_15s\episodio.json`.

---

## Modo 2 — Animação Vetorial / 3D Pinhole sob Medida (ex.: Helicóptero, Foguete, Mundo 3D Contínuo)

Quando o dono pedir **um desenho/animação inédita cena a cena** ou **mundo 3D contínuo sem cortes** (como `D:\Desktop\MASTER CREATE\exemplos\teste_ab_showhow_10s\` ou `D:\Desktop\MASTER CREATE\exemplos\demo_helicoptero_pouso_15s\`):

1. **NUNCA reescreva o boilerplate OpenGL WGL / Ring Buffer NV12 / FFmpeg!**
2. Referencie `template_animacao_livre/GpuVideoHost.cs` + `template_animacao_livre/ShowhowEngine.cs` + `template_animacao_livre/ModelKit3D.cs` no seu `.csproj`:
   - **`Camera3D`**: projeção pinhole 3D (`Project`, `Orbit`, `Prepare`), curvas Catmull-Rom sem paradas intermediárias (`Spline`, `SplineV3` — sempre inclua chaves fantasma externas ou deriva linear sutil para não zerar velocidade nos extremos), piso em perspectiva (`DrawFloorGrid`), sombra de contato física (`DrawContactShadow`) e malha sólida com *backface culling* + iluminação Lambertiana.
   - **`Scene3DBatch` (Paralelo + Frustum Culling + Zero-GC):** SEMPRE declare `private static readonly Scene3DBatch _batch = new();` fora de `DrawVideoFrame` e chame `_batch.Clear();` no início do frame (nunca `new Scene3DBatch()` por quadro). Cenas urbanas densas rodam a **`~135+ fps`** (`~13s` por 30s em `1080p60`).
   - **`Moves`**: leis exponenciais por frame (`Arrive`, `Leave`, `Prog`, `CountTo`, `Jitter`, `Stagger`) e **física reversa gravitacional** (`FreeFallDropMeters`, `FreeFallLiftMeters`) para soltar do repouso sob $9{,}81\text{ m/s}^2$ e tocar `y = 0` no frame exato da palavra falada.
   - **`WordTimeline`**: carrega `palavras.json` (`WordTimeline.Load`) e expõe `Cue("impacto")`, `CueEnd("impacto")` e `EndsOn("impacto", durFrames)`.
3. **Convenções de Acerto de Primeira (evite perder rodadas corrigindo câmera):**
   - Frente padrão de Stickman e modelos Kenney = **`+Z`**: `RotY = +90°` aponta para `+X` (**esquerda** na tela quando câmera está em `-Z` olhando `+Z`); `RotY = -90°` aponta para `-X` (**direita** na tela — caminhada natural esquerda -> direita).
   - Câmera no lado `-Z` olhando para `+Z` deve orbitar com `camYaw` em torno de **`Math.PI`** (ex.: `Math.PI - 0.3` a `Math.PI + 0.3`), nunca `0.0`.
   - Para corpo inteiro (`~1.72m`) sem cortar pés/cabeça: `camDist = 9.8..12.0`, `at.Y = 1.0..1.2`, e **ZERO postes/árvores entre `eye.Z` e o protagonista**.
   - Escalas calibradas: humano `~1.72m`, carros Kenney `1.12–1.25`, árvores `3.6–4.2`, postes `4.4`, prédios `4.8–15.0`.
   - Use `30 fps` em vídeos longos narrados (`> 2 min`) e `60 fps` em clipes curtos (`≤ 90 s`).
4. Para gerar locução enxuta sem cortar sílabas + `palavras.json` + mix `-16 LUFS` em um comando:
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/gerar_voz_cues.py" --texto "..." --saida-dir <pasta> --alvo-s 15
   ```
5. Rode **1 única passagem** `--preview-only` (gera 4 `.png` em `< 1s`), confira via `view_file` e renderize o MP4 completo + valide com `scripts/portas.py <mp4> --alvo <S> --fundo-escuro` (adicione `--mundo-continuo` quando for plano-sequência 3D sem cortes).


