# Critério de qualidade do estilo Cartoon / Histórias

Régua: vídeo que uma pessoa assiste até o fim sem perceber que foi feito por máquina (`h0007`, aprovado em 2026-10-31; técnica medida em Crayon Capital em 2026-10-30). Copiamos técnica, nunca personagens, quadros ou roteiros.

> **Soberania da MASTER CREATE:** mesmo quando ferramentas externas auxiliarem na geração, nenhum episódio avança sem passar nas 3 portas desta pasta ([`porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py), [`porta_midia.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_midia.py) e [`portas.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/portas.py)).

## Portas obrigatórias (reprovou, não segue; volta no máximo 1 vez)

### 1. Roteiro — `porta_roteiro.py --estilo cartoon`
- **Pesquisa escalada:** pelo menos 2 a 3 fatos confirmados com fonte por minuto de vídeo (nada de esticar 8 fatos por 12 minutos).
- **Gancho:** 1ª frase já abre na tensão ou paradoxo; proibido `"neste vídeo"`, `"hoje vamos"` ou cumprimento.
- **Concretude e fôlego:** pelo menos um objeto, número ou ação desenhável por frase; nenhuma frase falada acima de 32 palavras; zero dígitos ou símbolos soltos (`0-9`, `%`, `R$`) no campo `fala`.
- **Ritmo:** janela obrigatória de **135 a 165 palavras por minuto** (alvo: **150 ppm**). 184 ppm ficou corrido demais e foi reprovado.
- **Fio e notas mínimas (`regua/h0010-aprendizado.md`):** revisado por leitor separado (depois do `ANTISLOP` por bloco); exige **`nota_gancho ≥ 8`**, **`nota_video ≥ 8`**, **`nota_fluxo ≥ 8`** e **`anti_ia ≥ 35/50`**. Nota 7 reprova (o `h0010` passou com 7/7 e saiu desconexo). Todo bloco abre puxando a ponta aberta do anterior; máximo 2 números por bloco; trocar dois blocos de lugar tem de quebrar a história.

### 2. Cenas e Mídia — `recortar_objeto.py` + `porta_midia.py --max-cena 8`
- **Âncora exata na janela da cena:** toda âncora (`de`, `em`, `ate`) casa palavra inteira normalizada **dentro de `[ini, fim]` da própria cena** (proibido casar prefixo ou buscar no áudio inteiro).
- **Duração de cena:** média entre `1,8 e 5,5 s`; **nenhuma cena acima de `8,0 s`** — inclusive **depois** da etapa de edição abrir respiros na voz (obrigatório re-rodar `porta_midia.py` pós-edição!).
- **Sem barra de progresso:** proibido (parece vídeo carregando); contador de dia/calorias é permitido quando o tema escala por etapas.
- **Atuação real:** o boneco atua por código na maioria das cenas; imagem inteira parada com zoom só em cena grandiosa (`ilu_*` em no máximo 1 a cada 5 cenas).
- **Variedade visual:** ≥ 1 mudança visual a cada 3 s; ≥ 4 tipos de plano por minuto (≥ 30% fechados, ≤ 50% abertos); nunca 3 cenas seguidas com mesmo fundo e plano; fundo liso nunca vazio por > 0,5 s; sem plano de costas.
- **Lotes separados no Flow:** gere separado `bg_*`, `ob_*` e `ilu_*`. `porta_midia.py` bloqueia arquivos com mesmo MD5 (troca de arquivo em geração paralela).
- **Recorte PNG limpo:** todo `ob_*.png` passa por [`scripts/recortar_objeto.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/recortar_objeto.py) (flood-fill adaptativo nos 4 cantos + erosão de halo). `porta_midia.py` reprova qualquer `ob_*.png` com borda branca/cinza opaca ou `< 3%` de área visível.
- **Inspeção visual nítida:** gere pranchas com `--gerar-pranchas` (**máximo 12 imagens por página sobre xadrez**) e confira cada uma no olho da IA (nome × conteúdo, texto borrado, objeto cobrindo rosto).
- **Mídia real (`get-brolls`):** permitida em vídeos curtos e longos quando a fala cita algo real documental, sempre com licença verificada e crédito na descrição.
- **Clipes `<video>` (Veo ou `get-brolls`):** declarados dentro de `.clip` com `data-start`, `data-duration` e `muted playsinline preload="auto"` no HyperFrames.

### 3. Dono e Direitos
- Elenco, estilo ou personagem inédito gera folha `para_aprovar.jpg` antes do render pesado (personagem já aprovado na biblioteca segue direto).
- Música gerada por código (`compor.py`, sem amostra de terceiros e sem MusicGen não comercial), efeitos livres (Pixabay), fonte Caveat Brush (OFL) com `@font-face` real, e créditos de toda mídia real na descrição.

### 4. Edição (vídeos acima de 5 min)
- Pelo menos 1 respiro ≥ 0,55 s a cada 15–40 s de fala — **seguido de nova checagem em `porta_midia.py --max-cena 8`**.
- Pelo menos 1 capítulo a cada ~3 min (cartão de 2 s + lista idêntica na descrição).
- Trilha por ato com **≥ 4 climas** (6 a 10 em 13 min), continuando de onde parou; proibido loop curto repetindo 20+ vezes. Música some na revelação; frase séria fica em silêncio sem efeito.
- Tela final limpa com espaço à direita para vídeos sugeridos; legenda em `.srt` externo (sem queimar por cima de balões/selos).

### 5. Vídeo Pronto — `portas.py`
- Zero erro no `npx hyperframes check` e zero trava `voz/.rascunho_voz`.
- Sem preto indevido.
- Quadro parado `≤ 20%` no total e nenhum trecho parado `> 2,5 s`.
- Som em **-16 LUFS (±1)**, pico `< -1 dBFS`, música 17 dB abaixo da voz (15 dB em trecho rápido, nunca menos de 12 dB).
- Duração dentro de `±10%` do alvo e transcrição batendo `≥ 90%` com o roteiro.
