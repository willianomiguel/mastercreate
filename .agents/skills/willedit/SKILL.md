---
name: willedit
description: "Comando /willedit (MASTER CREATE) — Receita suprema e autônoma para criar, animar, editar, re-narrar ou auditar qualquer vídeo: usa por padrão o motor nativo C# GPU Skia 4x MSAA + h264_nvenc (~200 fps) com projeção 3D Pinhole + câmera orbital Catmull-Rom + Cue('palavra') obrigatórios sempre que couber (proibido 2D chapado), Piloto de 1 minuto, TTS sem gagueira, get-brolls e portas físicas + movimento."
user-invocable: true
---

# `/willedit` — MASTER CREATE (`D:\Desktop\MASTER CREATE`)

Esta é a **receita suprema e autônoma** de criação e edição de vídeos (acionada por `/willedit` ou sempre que o dono pedir para criar, editar, re-narrar ou auditar um vídeo). Ela não é acoplada a nenhum estúdio externo: qualquer agente segue estas etapas, o **Piloto Obrigatório de 1 Minuto** e as **4 Portas Automáticas**. Ferramentas externas (`get-brolls`, `HyperFrames`, `Flow`, `ElevenLabs` ou scripts auxiliares) entram apenas como braços de execução subordinados — nenhum script caixa-preta pode pular as portas daqui.

Se algo fora desta pasta contradizer o que está escrito aqui, **vale o que está em `D:\Desktop\MASTER CREATE`**.

## Comece por aqui

1. Leia [`receita/ETAPAS.md`](file:///D:/Desktop/MASTER%20CREATE/receita/ETAPAS.md) (sincronizado de [`receita/receita.json`](file:///D:/Desktop/MASTER%20CREATE/receita/receita.json) via `python "D:/Desktop/MASTER CREATE/scripts/sincronizar_receita.py"`).
2. Abra a ficha do estilo pedido:
   - **Explicativo científico** (palco 3D Pinhole padrão, globo 3D, números, documentário ágil): [`estilos/explicativo/GRAMATICA.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/explicativo/GRAMATICA.md), [`estilos/explicativo/gramatica.yaml`](file:///D:/Desktop/MASTER%20CREATE/estilos/explicativo/gramatica.yaml) e [`motor/csharp_master/README.md`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/README.md).
   - **Cartoon / histórias** (boneco atuando por código, objetos recortados, comédia seca): [`estilos/cartoon/RECEITA.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/RECEITA.md), [`estilos/cartoon/CRITERIO.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/CRITERIO.md), [`estilos/cartoon/ANTISLOP.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/ANTISLOP.md) e [`estilos/cartoon/LINGUAGEM.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/LINGUAGEM.md).
   - **Estilo novo:** pare tudo e faça a Etapa 0 usando [`estilos/_modelo/FICHA.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/_modelo/FICHA.md).
3. Consulte [`regua/`](file:///D:/Desktop/MASTER%20CREATE/regua/README.md) (especialmente [`h0007-edicao-piloto-aprendizado.md`](file:///D:/Desktop/MASTER%20CREATE/regua/h0007-edicao-piloto-aprendizado.md)) para ver os erros já proibidos pelo dono.

---

## Protocolo Turbo: Escolha o Trilho Certo (Máxima Velocidade + Qualidade)

Ao receber um pedido de vídeo, **classifique em 5 segundos** em qual dos 3 trilhos ele entra para não gastar minutos em etapas desnecessárias nem repetir render:

| Trilho | Quando usar | Receita enxuta | Meta de tempo |
|---|---|---|---|
| **Trilho A — Explicativo / Comparação 3D Rápida** | Vídeo de dados, escala, física ou explicação com `episodio.json` (curto ou médio) | `acervo_cli.py sugerir-visual` → escreve `episodio.json` (`comparacao_3d` / `queda_impacto_3d` + `cue`) → `python motor/csharp_master/produzir.py episodio.json --portas` (0 compilação!) | **~30–60 s** |
| **Trilho B — Cena 3D / Stickman / Animação Livre (`≤ 90 s`, sem roteiro longo)** | Pedido direto visual (ex.: *"stickman andando na cidade"*, *"foguete pousando"*, *"helicóptero"*) | 1. `acervo_cli.py consultar` / `baixar-modelo` em lote único + `sugerir-visual`<br>2. Clona referência ouro (`exemplos/demo_stickman_cidade_30s/` ou `template_animacao_livre/`) com `private static readonly Scene3DBatch _batch = new();` + `_batch.Clear()`<br>3. Roda **1 única vez** `--preview-only` (4 PNGs em `< 1 s`) e valida com `view_file`<br>4. Renderiza MP4 em GPU (~135+ fps → 30s em **~13 s**) + `porta_movimento.py --mundo-continuo` + copia p/ `C:/Users/Anon/.t3/userdata/attachments/` | **~1,5–3 min** |
| **Trilho C — Episódio Narrado Completo / Longo (`2–20 min`)** | Vídeo completo com roteiro, pesquisa, TTS, cenas e edição | 1. `01-ideia.md` → `02-dossie.md` → `03-roteiro.json` → `porta_roteiro.py`<br>2. **Trava do Piloto de 1 Minuto** (`piloto-1min/` + aprovação)<br>3. Escala o resto em lotes paralelos reaproveitando `--cache-piloto`<br>4. Use **`30 fps`** em vídeos narrados `> 2 min` (corta tempo de render pela metade com fluidez ótima) + quebre cenas independentes concatenando via `ffmpeg -c copy` | Piloto em **~3–5 min**; Render 10 min a `30 fps` em **~2–4 min** |

### Checklist de Acerto de Primeira (Zero Idas e Vindas em Cenas 3D)
Antes de rodar até o `--preview-only` no Trilho B/C, aplique estas 5 regras já calibradas:
1. **Reutilize o batch:** `private static readonly Scene3DBatch _batch = new();` + `_batch.Clear();` (com *frustum culling* + `Parallel.For` nativos = **135+ fps**).
2. **Orientação padrão (`+Z` = frente em Stickman e modelos Kenney):** `RotY = +90°` aponta `+X` (**esquerda** na tela se câmera em `-Z`); `RotY = -90°` aponta `-X` (**direita** na tela — ideal para caminhada esquerda → direita).
3. **Câmera no lado `-Z` olhando `+Z`:** orbite com `camYaw` em torno de **`Math.PI`** (nunca `0.0`); para corpo inteiro (`~1.72 m`), use `camDist = 9.8..12.0` e `at.Y = 1.0..1.2`.
4. **Zero oclusão frontal:** nunca coloque postes, árvores ou bancos entre `eye.Z` e o protagonista.
5. **Escalas proporcionais:** humano `1.72 m`, carros Kenney `1.12–1.25`, árvores `3.6–4.2`, postes `4.4`, prédios `4.8–15.0`.

---

## Lei nº 1: Trava Obrigatória do Piloto de 1 Minuto (`piloto-1min/`)

**PROIBIDO gerar todas as 100+ imagens, todos os 15 minutos de voz ou renderizar o vídeo completo de uma vez.**

Sempre que for criar um vídeo novo (ou refazer roteiro/narração de um vídeo existente):
1. Planeje o arco completo (`01-ideia.md` → `02-dossie.md` → `03-roteiro.json`) e passe na `porta_roteiro.py` para garantir que o gancho e o laço aberto conectam de verdade com o final.
2. **PARE antes de produzir o vídeo todo** e monte somente **`piloto-1min/` (`60 a 75 s`)**:
   - Gere apenas os **~3 a 4 blocos iniciais de TTS** (`narrar_blocos.py --piloto-1min`, blocos `≤ 440` chars auditados por `porta_tts.py`).
   - Gere/recorte apenas os **~10 a 15 ativos visuais** daquele 1º minuto (ou, em re-narração sobre vídeo pronto, rode `edicao_cirurgica.py renarrar --ate-cena`).
   - Passe o piloto em `porta_midia.py` e `portas.py --piloto`, renderize `piloto-1min.mp4` (`≤ 3` workers) e **entregue ao dono**.
3. **Aguarde o "aprovado" do dono** avaliando de uma vez só: tom do roteiro, naturalidade/pausas da narração, cenas sem objetos duplicados e nível de edição.
4. Só após o OK, escale para o restante do vídeo reaproveitando 100% do cache do piloto (`--cache-piloto piloto-1min/blocos_tts`), sem gastar créditos duplicados. *(Única exceção: se o dono pedir explicitamente `"faz direto sem piloto"`).*

---

## Lei nº 2: 3D Pinhole + `Cue("palavra")` como Padrão Obrigatório (Zero 2D Chapado)

Sempre que uma cena envolver **comparação de grandezas, escala, volume, peso, impacto físico, camadas ou mecânica espacial**, **o 3D Pinhole entra por padrão** (é **PROIBIDO** entregar retângulos/barras 2D chapadas onde 3D fizer sentido):
- **Modo 1 (`MasterRenderer.exe` via `produzir.py`, zero compilação):** o tipo padrão já é **`comparacao_3d`** (prismas sólidos Lambertianos sobre piso em perspectiva + sombra de contato + câmera orbital Catmull-Rom + pílulas subindo em `itens[].cue`), acompanhado de **`queda_impacto_3d`** (queda livre gravitacional reversa sob $9{,}81\text{ m/s}^2$ cravada em `cena.cue` + ondas de choque 3D). Use tipos 2D (`curva_fisica`, `medidor_duplo`, `foto_kenburns`) apenas quando o dado for puramente 2D/temporal ou foto real.
- **Modo 2 (`template_animacao_livre/GpuVideoHost.cs` + `ShowhowEngine.cs`):** construa o mundo com `Camera3D` (`Project`, `Orbit`, `Spline`/`SplineV3`, `DrawFloorGrid`, `DrawContactShadow`, `BuildBox`, `DrawSolidMesh`), leis exponenciais `Moves` (`Arrive`, `Leave`, `FreeFallLiftMeters`) e `WordTimeline.Cue("palavra")`, mantendo chaves fantasma ou deriva linear sutil nas pontas das splines para nunca zerar a velocidade.

---

## As 4 Portas Automáticas (reprovou, não avança)

Nenhum vídeo (nem piloto, nem final) passa de fase no "olhômetro":

1. **Porta 1 — Roteiro Conversado e Anti-Picote (antes de gastar voz):**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/porta_roteiro.py" 03-roteiro.json --estilo <explicativo|cartoon> --alvo-s <SEGUNDOS> --avaliacao 04-direcao.json
   ```
   Bloqueia: WPM fora da janela, algarismos/símbolos não expandidos, **dois-pontos `:` na fala** (causa gagueira no TTS), **roteiro telegráfico picotado (`< 9` palavras/frase ou `> 28%` micro-frases `≤ 5` palavras)**, clichês `ANTISLOP`, frases `> 36` palavras, falta de fontes e notas `< 8` ou `anti_ia < 35/50`.
2. **Porta 1b — Narração / TTS sem Repetição nem Pausas Mortas (bloco a bloco e global):**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/narrar_blocos.py" --roteiro 03-roteiro.json --saida-dir piloto-1min --piloto-1min --ok-creditos
   python "D:/Desktop/MASTER CREATE/scripts/porta_tts.py" piloto-1min
   ```
   Sintetiza em parágrafos curtos (`≤ 440` chars — evita o bug de repetição em blocos `> 55 s`), audita **cada bloco** contra transcrição ASR barrando qualquer palavra repetida/inventada/omitida (ex.: *"toda comida, toda comida"* ou *"trabalhar. Trabalhar"*) com regeração automática, e enxuga silêncios internos `> 0,26 s -> 0,20 s` com crossfade suave em NumPy (`1.0x` nativo, sem `silenceremove` nem `atempo`).
3. **Porta 2 — Mídia, Recorte, Âncoras e Zero Duplicata com Fundo (antes do render e pós-respiros):**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/recortar_objeto.py" assets/ob_*.png
   python "D:/Desktop/MASTER CREATE/scripts/porta_midia.py" --cenas 06-mapa-de-cenas.json --assets assets --palavras voz/palavras.json --estilo <estilo> --gerar-pranchas revisao/pranchas
   python "D:/Desktop/MASTER CREATE/scripts/porta_layout.py" video --capturas revisao/layout
   ```
   Bloqueia: arquivo faltando/corrompido, prefixo trocado, MD5 repetido, `ob_*.png` com caixa branca/cinza, **colisão semântica `bg_*` × `ob_*`**, âncora fora da própria cena, cena acima do teto e — na **Porta 2b (`porta_layout.py`)** — **rótulo atravessado por seta/curva SVG (`svg/rotulo-sobre-rota`), sobreposição de textos (`layout/colisao-texto`), texto truncado ou fora da área segura 1920×1080**.
4. **Porta 3 — Vídeo Pronto + Fluidez de Movimento (no MP4 do Piloto e no MP4 Final):**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/portas.py" piloto-1min/piloto-1min.mp4 --piloto
   python "D:/Desktop/MASTER CREATE/scripts/portas.py" video_final.mp4 --alvo <SEGUNDOS> --voz-dir voz --fundo-escuro
   ```
   Bloqueia: trava `.rascunho_voz`, quadros pretos indevidos (`--fundo-escuro` p/ `#08111f`), quadro parado `> 20%` ou `> 2,5 s`, áudio fora de `-16 LUFS ±1`, pico `≥ -1 dBFS`, duração fora da janela, erro no `npx hyperframes check` e — **por padrão via `porta_movimento.py` integrada** — **chicote de câmera (`> 12.0`), quase-parada seguida de pulo, transição espremida em `≤ 10` frames, palco vazio e cortes secos em planos contínuos (`--mundo-continuo`)**.

---

## Edição Cirúrgica (Consertar sem Gerar Imagens Novas nem Re-renderizar Tudo)

Sempre verifique se o ajuste pedido pelo dono pode ser resolvido **cirurgicamente em minutos** usando [`scripts/edicao_cirurgica.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/edicao_cirurgica.py):
- **Refazer só roteiro + narração mantendo o vídeo já renderizado (`renarrar`):** gere a nova voz fluida em blocos (`narrar_blocos.py`), aprove primeiro 1 minuto (`--ate-cena`) e depois rode `edicao_cirurgica.py renarrar` — ele corta caudas mortas `> 0,38 s` em transições secas, retima o vídeo cena a cena em lotes leves de 25 (`ffmpeg trim + setpts`), aplica o novo `mix.wav` (`-16 LUFS`) e gera `.srt` novo com **zero re-render no HyperFrames**.
- **Consertar objeto duplicado ou cena pontual num MP4 já renderizado (`janelas-corte`):** remova o `ob_*` redundante (ou troque o fundo para `bg_*_vazia` / `{cor, oval}` sem gerar imagem nova), calcule as micro-janelas cercadas por `corte` com `edicao_cirurgica.py janelas-corte`, re-renderize apenas esses poucos segundos (`--workers 3`) e costure em `video_limpo.mp4`.
- **Extrair Shorts/Reels (`9:16`) de episódio pronto (`extrair-shorts`):** rode `edicao_cirurgica.py extrair-shorts --palavras voz/palavras.json --video video_final.mp4 --pasta-saida publicar/shorts --queimar-legenda` — aplica rubrica `0–15` + *Standalone Test* (barra inícios dependentes como *"E..."*, *"Mas..."*, *"Isso..."*), diversidade de 3 ganchos/blocos distantes, corte no respiro e reenquadramento `1080×1920` respeitando a Safe Zone `9:16` (topo `12%`, base `20%`, lados `6%`).
- **Testar N Ganchos (`0–3 s`) × 1 Corpo sem re-renderizar (`variantes-gancho`):** audite ganchos curtos (`pergunta`, `numero_prova`, `contrariano`, `historia_cena`) e costure `variante_H1.mp4`, `variante_H2.mp4`... em segundos trocando só `[0, corte_s]` via `edicao_cirurgica.py variantes-gancho`.

---

## Regras que não mudam

- **Crédito pago** (ElevenLabs, Kie, OpenAI): estime primeiro (`--estimar`) e peça OK antes de gastar.
- **Vídeos longos (10–20+ min) sem derreter:**
  - `get-brolls` vale para vídeos curtos **e** longos — nunca corte vídeos longos por achar que não aceita.
  - Pesquisa proporcional: **2 a 3 fatos confirmados com fonte por minuto**.
  - Roteiro escrito **bloco a bloco** (`≤ 440` chars), conversado e com ponte causal obrigatória na 1ª frase de cada bloco.
  - Revisão de Fio feita por **leitor separado** antes da Porta 1.
  - No Flow, gere em lotes separados por tipo (`bg_*` ≠ `ob_*` ≠ `ilu_*`) e inspecione em pranchas de **no máximo 12 imagens**.
- **PROIBIDO reescrever motor/boilerplate GPU C# do zero a cada vídeo** (leia sempre [`motor/csharp_master/README.md`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/README.md)):
  - **Modo 1 (Explicativo + Palco 3D rápido em ~15s):** use [`motor/csharp_master/bin/Release/net8.0/MasterRenderer.exe`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/bin/Release/net8.0/MasterRenderer.exe) via [`motor/csharp_master/produzir.py`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/produzir.py), escrevendo apenas o `episodio.json` (com `comparacao_3d` / `queda_impacto_3d` + `"cue"` por padrão).
  - **Modo 2 (Animação 3D Pinhole / vetorial sob medida, ex.: helicóptero, foguete, mundo 3D contínuo):** referencie [`motor/csharp_master/template_animacao_livre/GpuVideoHost.cs`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/template_animacao_livre/GpuVideoHost.cs) + [`ShowhowEngine.cs`](file:///D:/Desktop/MASTER%20CREATE/motor/csharp_master/template_animacao_livre/ShowhowEngine.cs) (`Camera3D`, `Spline`, `Moves`, `FreeFallLiftMeters`, `WordTimeline.Cue("palavra")`) e escreva **somente** o desenho `DrawFrame` (referências ouro: [`exemplos/teste_ab_showhow_10s/`](file:///D:/Desktop/MASTER%20CREATE/exemplos/teste_ab_showhow_10s/Program.cs) e [`exemplos/demo_helicoptero_pouso_15s/`](file:///D:/Desktop/MASTER%20CREATE/exemplos/demo_helicoptero_pouso_15s/Program.cs)).
  - **Modelos 3D prontos (zero modelagem na mão):** consulte [`acervo/FONTES.md`](file:///D:/Desktop/MASTER%20CREATE/acervo/FONTES.md) e rode `acervo_cli.py consultar` / `buscar-online` / `baixar-modelo` (10.205 modelos CC0/Domínio Público da internet já indexados) + `sugerir-visual --n-cenas N` (Motor Anti-Mesmice + Variety Audit).
- **Embutir vídeo/imagem no chat T3 Code:** caminhos com espaço (`MASTER CREATE`) quebram `![alt](...)` no CommonMark; sempre copie o `.mp4`/`.png` final para `C:/Users/Anon/.t3/userdata/attachments/<pasta_sem_espaco>/` ao embutir player inline na resposta.
- **Não saturar o PC:** no HyperFrames máximo 3 workers (`--workers 3`); no `csharp_master` o desenho roda na GPU OpenGL (`4× MSAA`) deixando a CPU livre.
- **Correção vira código ou regra** em `scripts/`, `motor/` ou `regua/`. Nada de commit/publicação sem pedido explícito.

## Ferramentas da receita (`D:\Desktop\MASTER CREATE`)

| Papel | Comando / Caminho |
|---|---|
| Motor Universal GPU Skia + NVENC + 3D Padrão (Modo 1 JSON + `palavras.json`) | `python "D:/Desktop/MASTER CREATE/motor/csharp_master/produzir.py" <episodio.json> --portas` |
| Casca GPU 4×MSAA + Câmera Pinhole 3D + Cues (Modo 2) | `D:\Desktop\MASTER CREATE\motor\csharp_master\template_animacao_livre\GpuVideoHost.cs` + `ShowhowEngine.cs` + `ModelKit3D.cs` |
| Acervo 3D + Fontes Externas CC0 (10.205 ativos) + Anti-Mesmice / Sequência Variada | [`acervo/FONTES.md`](file:///D:/Desktop/MASTER%20CREATE/acervo/FONTES.md) · `python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online\|baixar-modelo\|sugerir-visual --n-cenas 6` |
| Voz + Cues Palavra a Palavra (`tighten` + `-16 LUFS`) | `python "D:/Desktop/MASTER CREATE/scripts/gerar_voz_cues.py" --texto "..." --saida-dir <PASTA>` |
| Sincronizar `ETAPAS.md` | `python "D:/Desktop/MASTER CREATE/scripts/sincronizar_receita.py"` |
| Porta 1 (Roteiro + Fluidez + Anti-IA + `--short` Standalone Test + `ganchos_variantes`) | `python "D:/Desktop/MASTER CREATE/scripts/porta_roteiro.py"` |
| Narração por Blocos + Piloto 1 Min | `python "D:/Desktop/MASTER CREATE/scripts/narrar_blocos.py"` |
| Porta 1b (Auditoria TTS anti-gagueira/repetição) | `python "D:/Desktop/MASTER CREATE/scripts/porta_tts.py" <PASTA>` |
| Recorte PNG adaptativo sem halo | `python "D:/Desktop/MASTER CREATE/scripts/recortar_objeto.py"` |
| Porta 2 (Mídia + Zero Duplicata `bg×ob` + Variety Audit `--estrito-variedade`) | `python "D:/Desktop/MASTER CREATE/scripts/porta_midia.py"` |
| Porta 2b (Geometria DOM/SVG + Contraste WCAG `4.5:1` + Paleta `ΔE` + `--aspecto 9:16`) | `python "D:/Desktop/MASTER CREATE/scripts/porta_layout.py" <VIDEO_DIR>` |
| Porta de Movimento / Chicote / Snap / Prancha Cortes (já ativa em `portas.py`) | `python "D:/Desktop/MASTER CREATE/scripts/porta_movimento.py" <MP4> --mundo-continuo` |
| Mapa Visual Interativo de Arco/Pipeline (Archify) | `node "D:/Desktop/MASTER CREATE/.agents/skills/archify/bin/archify.mjs"` |
| Edição Cirúrgica (`renarrar` / `janelas-corte` / `extrair-shorts` / `variantes-gancho`) | `python "D:/Desktop/MASTER CREATE/scripts/edicao_cirurgica.py"` · `scripts/shorts_ganchos.py` |
| Mídia real licenciada (curtos e longos) | `D:\Desktop\Edição Projetos\get-brolls` (`python scripts/gb.py ...`) |
| Motor Explicativo (`narrar.py`, `gen.py`, `mix.py`) | `D:\Desktop\MASTER CREATE\motor\explicativo\` |
| Porta 3 (MP4 Piloto `--piloto` ou Final `--alvo` / `--mundo-continuo`) | `python "D:/Desktop/MASTER CREATE/scripts/portas.py"` |
| Auditar episódio/MP4 completo ("tá pronto pra postar?") | `python "D:/Desktop/MASTER CREATE/scripts/auditar.py" <PASTA_OU_MP4>` |



