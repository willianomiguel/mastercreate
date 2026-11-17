# Receita do estilo Cartoon / Histórias

Régua aprovada pelo dono em 2026-10-31: `h0007` ("E se sua fome dobrasse a cada dia?"). Vídeo novo copia a **técnica** dele, nunca o roteiro, exemplos ou piadas.

> **Como esta ficha funciona na MASTER CREATE:** esta receita é soberana. Se você usar qualquer gerador/CLI auxiliar para montar boneco ou cenas, **nunca rode um comando `tudo` de ponta a ponta no escuro**. Pare obrigatoriamente nas 3 portas da [`MASTER CREATE`](file:///D:/Desktop/MASTER%20CREATE/.agents/skills/willedit/SKILL.md) (`porta_roteiro.py`, `porta_midia.py` e `portas.py`).

## O que faz o vídeo funcionar (curto ou longo de 10–20 min)

### 1. Pesquisa e Roteiro (Portas antes da voz!)
- **Pesquisa proporcional:** junte 2 a 3 fatos confirmados com fonte por minuto de vídeo antes de escrever.
- **Tom:** 2ª pessoa (`"você"` vivendo o absurdo), amigo contando com ironia seca, zero lista solta de curiosidades.
- **Abertura:** 1ª frase já traz a tensão/paradoxo (zero `"neste vídeo"`); logo em seguida, plante uma aposta que só o fim responde (`"chuta: em quantos dias?"`) e volte a ela no clímax.
- **Escada causal (Fio — `regua/h0010-aprendizado.md`):** um fio único do começo ao fim; cada bloco muda a escala do problema (corpo → bolso → rua → país → planeta) e **abre pegando o pepino deixado pela última frase do bloco anterior** (`"só que"`, `"por causa disso"`, `"foi aí que"`). Se der para trocar dois blocos de lugar sem notar, falta ponte.
- **Limite de carga:** no máximo 2 números por bloco (conta grande em 3 passos com comparação de casa) e 100% dos números por extenso na fala. Trecho trágico/sério entra sem piada e sem imagem de vítima.
- **Ordem certa de revisão:**
  1. Escreva bloco a bloco aplicando [`ANTISLOP.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/ANTISLOP.md) **sem cortar os conectores causais**.
  2. Um **leitor separado** (nunca quem escreveu) lê tudo em voz alta, audita as pontes e dá notas (`nota_gancho ≥ 8`, `nota_video ≥ 8`, `nota_fluxo ≥ 8`, `anti_ia ≥ 35/50`).
  3. Rode `python scripts/porta_roteiro.py 03-roteiro.json --estilo cartoon --alvo-s <SEG> --avaliacao 04-direcao.json`. Só gere voz quando der verde (voz refeita custa crédito e horas).

### 2. Piloto de 1 Minuto (Trava Obrigatória antes da Produção Completa)
- **Regra de ouro:** depois de fechar a espinha dorsal e aprovar o roteiro na `porta_roteiro.py`, **NÃO gere todas as ~180 imagens nem os 15 minutos de voz de uma vez**.
- Produza primeiro **somente o primeiro minuto (`piloto-1min/`, 60–75 s)**:
  1. Gere apenas os ~4 blocos iniciais de voz com [`scripts/narrar_blocos.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/narrar_blocos.py) (`--piloto-1min`, blocos `≤ 440` chars, auditados um a um por [`scripts/porta_tts.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_tts.py)).
  2. Gere e recorte apenas os ~10–15 ativos visuais usados nesse 1º minuto e valide com `porta_midia.py`.
  3. Renderize `piloto-1min.mp4` (`≤ 3` workers), passe em `portas.py --piloto` e **entregue ao dono para aprovar** roteiro, naturalidade da narração, ausência de objetos duplicados e nível de edição.
  4. Só depois do **"aprovado"** escale mídia, voz (`--cache-piloto piloto-1min/blocos_tts`) e render para o resto do vídeo.

### 3. Narração Conversada e Anti-Gagueira
- **150 palavras por minuto** (janela `135–165 ppm`), corte a cada `3 a 4 s` (teto absoluto: `8,0 s` por cena).
- **Frases conversadas (`12–28` palavras, média `≥ 10` palavras/frase):** proibido estilo telegráfico picotado (`"Dia um. Você acorda. Café, almoço, janta."`) e **proibido dois-pontos `:` na fala** (causa repetição de palavras no TTS).
- **Blocos curtos (`≤ 440` chars):** blocos acima de ~55 s fazem o TTS repetir palavras na emenda interna. Use sempre `narrar_blocos.py` + `porta_tts.py` (enxuga pausas `> 0,26 s -> 0,20 s` em NumPy mantendo timbre `1.0x`, sem `silenceremove` nem `atempo`).
- Voz oficial: Marcelo Costa (ElevenLabs / Darkvi), tratada a **-16 LUFS** e pico `< -1 dBFS`.
- Proibido barra de progresso na tela (contador de dias/unidades só quando a história escala degrau a degrau).

### 4. Imagens, Recorte, Zero Duplicata e `get-brolls`
- **Boneco atuando por código** na maioria das cenas (anda, corre, come, cai, nega, fala em balão sincronizado); sem plano de costas (cabeça lisa vira disco).
- **Mistura típica em ~13 min:** ~50 fundos (`bg_*`), ~100 objetos recortados (`ob_*`), ~35 cenas grandiosas inteiras (`ilu_*`, máx 1 a cada 5 cenas) + mídia documental licenciada via `get-brolls` (que funciona tanto para vídeos curtos quanto para vídeos longos — não corte vídeos longos por limitação imaginária).
- **Zero objeto duplicado com o fundo (`COLISOES_FUNDO_OBJ` em `porta_midia.py`):** nunca sobreponha `ob_cama*` sobre `bg_quarto*` que já tem cama, nem `ob_sofa`/`ob_televisao` sobre `bg_sala_casa` mobiliada, nem `ob_maquina_raio_x` sobre `bg_sala_raio_x`, nem `ob_navio*`/`ob_guindaste*` sobre `bg_porto*`. Ou use só o móvel do próprio fundo, ou use fundo limpo (`bg_sala_vazia` / palco `{cor, oval}`).
- **Anti-bug no Flow e nos PNGs:**
  1. Gere em **lotes separados por prefixo** (`bg_*` separado de `ob_*` separado de `ilu_*`).
  2. Recorte todos os `ob_*.png` com [`scripts/recortar_objeto.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/recortar_objeto.py).
  3. Rode `python scripts/porta_midia.py --cenas cenas.base.json --assets assets --palavras voz/palavras.base.json --max-cena 8 --gerar-pranchas revisao/pranchas`.
  4. Confira todas as pranchas paginadas (**até 12 imagens por página sobre fundo xadrez**).

### 5. Edição, Respiros e Edição Cirúrgica (Sem Re-render Total)
- **Respiros:** abra respiros curtos (`≥ 0,55 s`) nas viradas a cada 15–40 s, mas corte caudas mortas (`> 0,38 s` sem fala) antes de transições secas (`corte`).
- **Trava obrigatória pós-edição:** re-rode `porta_midia.py --max-cena 8` no `cenas.json` pós-edição!
- **Edição Cirúrgica (`scripts/edicao_cirurgica.py`):**
  - Se precisar consertar objeto duplicado ou detalhe visual em cenas pontuais de um MP4 já pronto: use `edicao_cirurgica.py janelas-corte` para re-renderizar só as micro-janelas cercadas por `corte` e costurar em `video_limpo.mp4` sem gerar imagens novas nem re-renderizar o vídeo todo.
  - Se o dono pedir ajuste só de roteiro/narração num vídeo cujo visual já está bom: use `edicao_cirurgica.py renarrar` (primeiro num piloto de 1 min `--ate-cena`, depois no vídeo completo) sem re-renderizar HyperFrames.
- **Trilha, SFX e Fecho:** 6 a 10 climas por ato (`compor.py`), -16 LUFS na voz e música 17 dB abaixo; 3 s de reação após a última fala + 8 s de tela final com direita livre para sugeridos, capítulos a cada ~3 min e legenda em `.srt` externo.

## Ordem blindada de execução
`pesquisa -> roteiro conversado por blocos -> revisor separado + porta_roteiro.py -> PILOTO DE 1 MINUTO (narrar_blocos --piloto-1min + ~12 ativos + porta_midia + render 1 min + portas --piloto + OK DO DONO) -> escala restante (voz --cache-piloto + ativos em lotes separados + porta_midia + pranchas ≤12) -> edicao -> porta_midia (pós-respiro) -> hyperframes check -> render (≤3 workers) -> portas.py -> pacote`

## Armadilhas conhecidas
- Editar `cenas.json` gerado em vez de `cenas.base.json` perde tudo ao re-rodar a edição: conserte sempre na base e re-rode `edicao` + `porta_midia.py`.
- Alterar motor/CSS invalida o render inteiro: valide primeiro em 3–4 quadros de prova e no `npx hyperframes check`.

Regras detalhadas: [`CRITERIO.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/CRITERIO.md) · Sintaxe de cenas: [`LINGUAGEM.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/LINGUAGEM.md) · Anti-IA: [`ANTISLOP.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/ANTISLOP.md).
