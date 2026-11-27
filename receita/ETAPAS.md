# Etapas da receita (gerado de receita.json — rode `python scripts/sincronizar_receita.py`)

MASTER CREATE é uma receita autônoma e soberana: cada etapa entrega um artefato validado por porta para a próxima, e NENHUM vídeo completo é produzido sem antes aprovar o Piloto de 1 Minuto (`piloto-1min/`) quando houver roteiro/narração longa. As etapas são fixas; o que muda de um estilo para outro mora na ficha do estilo (`estilos/<estilo>/`). Ferramentas externas (get-brolls, HyperFrames, Flow, ElevenLabs, helpers avulsos) são apenas braços de execução e nunca pulam as portas desta pasta.

## Decisões que valem para tudo

- Autonomia total da receita: nenhum script externo em caixa-preta pode pular `porta_roteiro.py`, `porta_tts.py`, `porta_midia.py` ou `portas.py`.
- TRILHO EXPRESSO POR TIPO DE PEDIDO (para máxima velocidade sem retrabalho): (A) Explicativo/Comparação 3D curto ou narrado -> Modo 1 (`MasterRenderer.exe` via `produzir.py`, zero compilação, ~15s); (B) Cena 3D / Stickman / Animação Livre sem narração longa (≤ 90s) -> Modo 2 com `_batch.Clear()` reutilizado + `acervo_cli.py consultar`/`baixar-modelo` + `sugerir-visual` + 1 única prévia `--preview-only` (4 PNGs) antes do MP4 (~13s por 30s a 135+ fps); (C) Episódio narrado completo ou vídeo longo (2–20 min) -> Trava obrigatória do Piloto de 1 Minuto + `30 fps` em vídeos > 2 min (corta frames pela metade mantendo fluidez) + blocos paralelos.
- TRAVA OBRIGATÓRIA DO PILOTO DE 1 MINUTO (em episódios narrados/longos): antes de gerar todas as fotos/vídeos e toda a narração de um episódio, produza SOMENTE o primeiro minuto completo (`piloto-1min/`, 60–75 s: ~4 blocos de voz + ~10–15 ativos + edição + render de 1 min) e envie ao dono. Só escale os 90% restantes após o dono aprovar roteiro, naturalidade da narração, limpeza visual e nível de edição (salvo pedidos curtos sem narração ou se o dono pedir explicitamente 'faz direto sem piloto').
- Você aprova nos pontos certos: o tema (etapa 1), o Piloto de 1 Minuto pronto (etapa 4.5) e a folha de contato antes do render pesado final (etapa 11).
- Crédito pago (ElevenLabs, Kie, OpenAI): estime antes (`narrar_blocos.py --estimar`) e peça OK. Os blocos de voz aprovados no Piloto de 1 Minuto ficam salvos em cache (`--cache-piloto`) e nunca são pagos duas vezes.
- Narração fluida sem picote nem gagueira: frases conversadas (média ≥ 10 palavras/frase, zero dois-pontos ':' na fala), sintetizadas em blocos curtos (≤ 440 caracteres) auditados um a um por `porta_tts.py` e com pausas internas > 0,26 s enxugadas suavemente para 0,20 s em NumPy (1.0x nativo, sem `atempo` nem `silenceremove`), preservando `palavras.json` exato para `Cue('palavra')`.
- Zero objeto duplicado com o fundo: proibido sobrepor `ob_*` (cama, sofá, TV, máquina de raio-X, navio, guindaste, avião) sobre um `bg_*` que já traz o mesmo móvel/veículo desenhado (`porta_midia.py` bloqueia automaticamente).
- Edição cirúrgica antes de refazer tudo: se o visual já está bom e só o roteiro/narração precisa mudar, use `edicao_cirurgica.py renarrar` (zero re-render). Se só algumas cenas têm objeto duplicado, use `edicao_cirurgica.py janelas-corte` para re-renderizar apenas os micro-trechos cercados por `corte`.
- Imagem e vídeo real só de fonte com licença clara (NASA, Wikimedia, Pexels, Pixabay) pelo get-brolls — tanto em vídeos curtos quanto em vídeos longos (10–20+ min) — com crédito na descrição.
- MOTOR PADRÃO GPU C# + 3D PINHOLE OBRIGATÓRIO (`motor/csharp_master`): todo vídeo novo usa por padrão o motor nativo C# Skia OpenGL `4× MSAA` + `NV12` + `h264_nvenc` na GTX 1660 (~135–240 fps, `Scene3DBatch` paralelo com *frustum culling* e projeção por vértice — SEMPRE reutilize `_batch.Clear()` entre frames). Sempre que uma cena envolver escala, comparação, volume, peso, física, camadas ou mecânica, o 3D Pinhole entra por padrão. Só use HyperFrames se exigir globo WebGL 3D / `<video>` DOM.
- ACERTO DE PRIMEIRA EM CENAS 3D (zero idas e vindas de câmera): modelos Kenney/Stickman têm frente em `+Z` (`RotY=+90` aponta `+X` / esquerda na tela; `RotY=-90` aponta `-X` / direita na tela); câmera no lado `-Z` olhando `+Z` usa `camYaw` em torno de `Math.PI` (não `0`), `camDist >= 9.5` para corpo inteiro (~1.72m) e ZERO postes/objetos altos entre `eye.Z` e o protagonista; carros em escala `1.12–1.25`.
- PORTA DE MOVIMENTO ATIVA POR PADRÃO: `portas.py` executa automaticamente `porta_movimento.py` em todo MP4 (barrando chicote de câmera, quase-parada seguida de pulo, transição espremida em ≤ 10 frames e palco vazio, além de `--mundo-continuo` para zero cortes secos em planos-sequência 3D).
- VARIETY AUDIT, CONTRASTE WCAG E DERIVAÇÃO SHORTS 9:16 + MATRIZ DE GANCHOS: `porta_midia.py` fiscaliza anti-repetição de cenas adjacentes (`checa_variedade_cenas` + `acervo_cli.py sugerir-visual --n-cenas`); `porta_layout.py` mede contraste real WCAG (`4.5:1` corpo / `3.0:1` títulos), desvio cromático CIELAB `ΔE` (`--paleta`/`--tema`) e Safe Zones `16:9`, `9:16` (topo 12%, base 20%, lados 6%), `4:5` e `1:1`; e `edicao_cirurgica.py extrair-shorts` / `variantes-gancho` extraem cortes verticais autossuficientes (nota 0–15 + Standalone Test) e costuram testes A/B de ganchos (0–3 s × 1 corpo) sem re-renderizar o vídeo.
- Em vídeos longos (10+ min), nunca reescreva o roteiro inteiro num JSON único nem inspecione 100+ imagens numa folha só: escreva/revise por blocos encadeados, renderize em lotes/cenas independentes com `30 fps` e confira mídia em pranchas paginadas de até 12 imagens.

## Pré-produção

### 0. Vídeo-régua

**Objetivo:** Medir um vídeo que deu certo e transformar em ficha do estilo em `estilos/<estilo>/`.
**Recebe:** Link de um vídeo ou canal de referência · **Entrega:** Ficha do estilo preenchida a partir de `estilos/_modelo/FICHA.md`

**Passos**
1. Escolher 1 vídeo com views muito acima da média do próprio canal
2. Extrair áudio, legenda inteira e quadros a cada 8 s (ou rodar analisador de referência)
3. Marcar a linha do tempo do roteiro: gancho, perguntas, viradas, respostas, laço aberto e fecho
4. Contar nos quadros a mistura visual real (% diagrama, globo/mapa, foto/vídeo real, tela de número, ator)
5. Medir palavras por minuto no vídeo todo e na abertura, separando o medido do decidido para voz sintética
6. Definir o regime de trilha sonora (1 faixa contínua ou climas por ato) e o teto de duração de cena
7. Escrever a ficha em `estilos/<estilo>/` separando o medido do decidido e listando o que não copiar

**Regras**
- Copie a técnica; nunca tema, frases, analogias, exemplos ou imagens da régua
- Corte por fusão engana detector automático: confira a troca de ideias no olho
- Análise pesada de vídeo longo: limite workers para não travar o PC

**Pronto quando:** A ficha tem mistura, janela de palavras/min, fatos/min, estrutura, look, regime de música e o que não copiar.
**Ferramenta:** `estilos/_modelo/FICHA.md` + `ffprobe`/`ffmpeg` + analisador de referência
**Erro comum:** Copiar exemplos ou analogias da régua em vez da estrutura.

### 1. Ideia

**Objetivo:** Escolher um tema que já nasce com clique, prova visual e fôlego para a duração alvo.
**Recebe:** Pedido do dono ou pauta de temas · **Entrega:** `01-ideia.md`: pergunta central, promessa, escala em atos, título e capa de rascunho

**Passos**
1. Escrever a pergunta central numa frase simples ('Por que...?', 'E se...?')
2. Testar os 3 filtros: dá para mostrar em cena? Tem fato verificável? Escala sozinho até a duração alvo?
3. Escrever a promessa: o que quem assiste vai saber ou sentir no fim
4. Esboçar os degraus da escada causal (cada ato piorando ou aprofundando o anterior)
5. Rascunhar título (até ~60 caracteres) e capa (1 imagem clara, até 3 palavras)
6. Você aprova o tema (salvo modo 'não me pergunte nada')

**Regras**
- Pergunta que quem assiste já se fez ou entende em 2 segundos
- Título e capa se completam e nunca repetem a mesma frase
- A promessa do título/capa tem de ser cumprida no vídeo

**Pronto quando:** `01-ideia.md` tem pergunta, promessa, escada de atos, título e capa aprovados.
**Ferramenta:** Ficha do estilo (`estilos/<estilo>/`)
**Erro comum:** Tema de 3 minutos esticado à força para 10+ minutos com curiosidades soltas.

### 2. Pesquisa

**Objetivo:** Juntar fatos suficientes e encadeáveis para sustentar toda a duração, todos com fonte.
**Recebe:** `01-ideia.md` + duração alvo · **Entrega:** `02-dossie.md` (ou campo `fontes` validado) + mapa visual preliminar

**Passos**
1. Listar as perguntas e objeções que cada ato do roteiro vai responder
2. Buscar de 2 a 3 fatos confirmados por minuto de vídeo (ex.: 20–30 fatos para 10 min; 30–45 para 15 min), cada um com fonte primária ou confiável
3. Marcar cada fato: confirmado, incerto (só entra dito como dúvida) ou descartado
4. Achar pelo menos 1 cena histórica concreta com data, lugar e nome
5. Achar âncoras brasileiras reais e comparações físicas do dia a dia para números grandes
6. Separar o que existe em foto/vídeo real com licença (get-brolls) do que vira motion/IA

**Regras**
- Fato sem fonte verificável sai imediatamente
- Número sempre acompanhado de unidade, contexto e ano
- Fato verdadeiro mas fora da escada causal do vídeo fica de fora (não vira enchimento)

**Pronto quando:** `02-dossie.md` tem ≥ 2 fatos confirmados com fonte por minuto de vídeo, âncoras brasileiras e lista visual.
**Ferramenta:** Busca web + get-brolls (consulta preliminar de acervo real)
**Erro comum:** Juntar só 10 fatos para um vídeo de 12 minutos e obrigar o roteiro a enrolar.

### 3. Roteiro

**Objetivo:** Escrever o texto falado fluido e conversado em blocos causalmente presos, sem frases telegráficas picotadas.
**Recebe:** `02-dossie.md` + ficha do estilo + `ANTISLOP.md` · **Entrega:** `03-roteiro.json` com blocos curtos (≤ 440 chars), falas conversadas, pontes causais e lista `fontes`

**Passos**
1. Montar primeiro a espinha dorsal dos blocos: o que cada bloco abre, complica e deixa em aberto para o próximo
2. Escrever o gancho (1ª frase no cotidiano ou tensão direta + paradoxo na 2ª; zero 'neste vídeo') e plantar a aposta/laço aberto até os 20 s
3. Escrever de forma conversada (média de 10 a 24 palavras por frase), ligando ações curtas com conectores naturais ('só que', 'aí', 'enquanto', 'tanto que') em vez de pontos finais a cada 3 palavras
4. Escrever um bloco por vez (≤ 440 caracteres por parágrafo de TTS): a 1ª frase de todo bloco pega o problema que a última frase do anterior deixou aberto
5. Limitar a no máximo 2 números por bloco, sempre com comparação concreta de casa
6. Aplicar o `ANTISLOP.md` por bloco preservando 100% os conectores causais e a fluidez de conversa
7. Escrever todos os números, anos, siglas e unidades por extenso no campo `fala`, ZERO dois-pontos ':' no texto falado, e fechar respondendo o laço aberto da abertura

**Regras**
- 2ª pessoa ('você' vivendo a cena), frase conversada e falável (média ≥ 10 palavras/frase, máx 36 palavras), zero estilo telegráfico picotado
- Proibido dois-pontos ':' no texto falado (faz o TTS reiniciar prosódia e repetir palavras na pergunta)
- Teste da troca: se dois blocos puderem trocar de lugar sem quebrar o sentido, falta ponte causal — reescreva
- Zero algarismo (`0-9`) ou símbolo (`%`, `km`, `R$`) solto no texto falado

**Pronto quando:** Contagem de palavras bate `minutos × palavras/min da ficha (±10%)`, média ≥ 10 palavras/frase, zero ':' ou dígitos na fala e todas as fontes listadas.
**Ferramenta:** Ficha do estilo + `estilos/cartoon/ANTISLOP.md`
**Erro comum:** Escrever frases telegráficas de 3 palavras ('Dia um. Você acorda. Café, almoço, janta.') que deixam a narração cheia de pausas robóticas.

### 4. Direção do roteiro (Porta 1)

**Objetivo:** Auditar gancho, fio narrativo, fluidez conversacional, anti-IA e ritmo antes de gastar voz.
**Recebe:** `03-roteiro.json` + `02-dossie.md` · **Entrega:** `04-direcao.json` com notas do revisor separado + aprovação de `porta_roteiro.py`

**Passos**
1. Um revisor separado (contexto limpo, nunca quem acabou de escrever) lê o texto corrido em voz alta de ponta a ponta
2. Testar gancho nos primeiros 15 s, aposta/laço aberto, fluidez de conversa (sem picote) e virada a cada ≤ 2 min
3. Auditar o Fio: listar qualquer salto entre blocos onde falte causa-e-efeito ou haja curiosidade solta
4. Conferir cada número e fato contra `02-dossie.md` e cortar frase abstrata que não dê para mostrar
5. Dar notas rigorosas: `nota_gancho` (≥ 8), `nota_video` (≥ 8), `nota_fluxo` (≥ 8) e `anti_ia` nas 5 dimensões (≥ 35/50)
6. Rodar `python scripts/porta_roteiro.py 03-roteiro.json --estilo <estilo> --alvo-s <seg> --avaliacao 04-direcao.json`

**Regras**
- Quem revisa não é quem escreveu
- O passe de `ANTISLOP` sempre acontece ANTES desta auditoria final de fluxo — se mexer no texto, reaudite o fluxo
- Devolve no máximo 2 vezes; reprovou na porta, não gera nem o piloto

**Pronto quando:** `porta_roteiro.py` retorna código 0 (`nota_gancho ≥ 8`, `nota_video ≥ 8`, `nota_fluxo ≥ 8`, `anti_ia ≥ 35/50`, zero picote, zero ':' e zero dígitos).
**Ferramenta:** `python scripts/porta_roteiro.py`
**Erro comum:** Dar nota 7/7 por bondade ou aprovar texto telegráfico cheio de pontos finais curtos.

## Piloto de 1 Minuto (Trava de Aprovação)

### 4.5. Piloto de 1 Minuto (Trava Obrigatória antes da Produção Completa)

**Objetivo:** Produzir, auditar e aprovar com o dono APENAS os primeiros 60–75 segundos completos antes de gastar fotos, voz e render no resto do vídeo.
**Recebe:** `03-roteiro.json` aprovado na Porta 1 (ou vídeo existente para re-narração piloto) · **Entrega:** `piloto-1min/piloto-1min.mp4` aprovado nas portas automáticas + OK explícito do dono

**Passos**
1. Estimar créditos apenas do 1º minuto (`python scripts/narrar_blocos.py --roteiro ... --saida-dir piloto-1min --piloto-1min --estimar`)
2. Gerar SOMENTE os ~3 a 4 blocos iniciais de voz (`--piloto-1min`, blocos ≤ 440 chars), validando cada bloco com `porta_tts.py` (zero repetição/gagueira) e enxugando pausas > 0,26 s -> 0,20 s em NumPy
3. Mapear apenas as ~15–22 cenas do 1º minuto e gerar/recortar SOMENTE os ~10–15 ativos visuais usados nelas (ou, se for re-narração de vídeo já pronto, usar `edicao_cirurgica.py renarrar --ate-cena` sem re-renderizar)
4. Rodar `porta_midia.py` no mapa do piloto (garantindo zero caixa branca, zero âncora fora da cena e zero objeto duplicado com o fundo)
5. Montar motion + mixagem (-16 LUFS) do 1º minuto, renderizar `piloto-1min.mp4` (`--workers 3`) e validar em `python scripts/portas.py piloto-1min/piloto-1min.mp4 --piloto`
6. Enviar `piloto-1min.mp4` ao dono e AGUARDAR APROVAÇÃO de: (1) tom do roteiro, (2) fluidez/pausas da narração, (3) limpeza das cenas e (4) nível de edição

**Regras**
- PROIBIDO gerar as 100+ imagens ou os 15 minutos de voz antes do dono aprovar o Piloto de 1 Minuto (salvo pedido explícito 'faz direto sem piloto')
- Se o dono pedir ajuste no piloto, corrija ali mesmo em minutos (gastando ~7% do custo) até ficar redondo
- Quando aprovado, os blocos de áudio de `piloto-1min/blocos_tts` são reaproveitados via `--cache-piloto` na Etapa 5 sem pagar duas vezes

**Pronto quando:** `piloto-1min.mp4` passou em `porta_tts.py`, `porta_midia.py` e `portas.py --piloto`, e o dono respondeu aprovando seguir para o vídeo completo.
**Ferramenta:** `scripts/narrar_blocos.py --piloto-1min` + `scripts/porta_tts.py` + `scripts/porta_midia.py` + `scripts/portas.py --piloto`
**Erro comum:** Gerar 180 imagens e renderizar 15 minutos inteiros antes de o dono ouvir 1 minuto e descobrir que o ritmo ou a edição não estavam no tom.

## Produção Completa (após OK no Piloto)

### 5. Narração Completa (Validada por Bloco)

**Objetivo:** Escalar a narração aprovada no piloto para o restante do roteiro com zero gagueira, zero repetição e pausas naturais.
**Recebe:** `03-roteiro.json` + cache aprovado `piloto-1min/blocos_tts` · **Entrega:** `voz/voz.wav` + `voz/transcript.json` + `voz/palavras.json` aprovados na `porta_tts.py`

**Passos**
1. Estimar créditos dos blocos restantes e confirmar OK do dono
2. Sintetizar em blocos curtos (≤ 440 caracteres / ~25–35 s cada) via `scripts/narrar_blocos.py --cache-piloto piloto-1min/blocos_tts`
3. Auditar CADA bloco imediatamente após gerar com `porta_tts.py` (se repetir palavra na emenda ou engolir trecho, o script descarta e regera sozinho)
4. Aplicar enxugamento suave de pausas internas (> 0,26 s -> 0,20 s com crossfade em NumPy, mantendo velocidade e timbre 1.0x originais)
5. Rodar auditoria global `python scripts/porta_tts.py <PASTA>` e normalizar na mixagem a -16 LUFS / pico ≤ -1 dBFS

**Regras**
- Proibido mandar blocos longos (> 450 caracteres / > 55 s) de uma vez para o TTS: motores como Darkvi/ElevenLabs quebram internamente e repetem palavras ('trabalhar. Trabalhar')
- Proibido usar `ffmpeg silenceremove` agressivo (come consoantes) ou `atempo` alto (deixa voz robótica/apressada)
- Proibido usar `edge-tts` como voz final: `.rascunho_voz` trava a entrega

**Pronto quando:** `porta_tts.py` retorna `passou: true` (0 repetições, precisão ≥ 95%, cobertura ≥ 95%), ritmo na janela da ficha e `palavras.json` alinhado.
**Ferramenta:** `python scripts/narrar_blocos.py` + `python scripts/porta_tts.py`
**Erro comum:** Gerar áudio longo num bloco único sem auditar transcrição contra o roteiro e deixar passar frase repetida.

### 6. Mapa de cenas

**Objetivo:** Amarrar cada trecho da narração completa a uma cena visual limpa, sem objetos duplicados com o fundo.
**Recebe:** `voz/palavras.json` + `03-roteiro.json` + ficha do estilo · **Entrega:** `06-mapa-de-cenas.json` (ou `cenas.base.json`) cobrindo 100% do áudio sem buracos nem colisões

**Passos**
1. Dividir a linha do tempo de `palavras.json` em cenas respeitando o teto da ficha (4–15 s no explicativo; 1,8–5,5 s, máx 8 s no cartoon)
2. Definir `ini` e `fim` de cada cena colados na cena anterior (buraco máximo permitido: 0,15 s)
3. Prender entradas, números e beats a palavras EXATAS dentro da janela `[ini, fim]` da própria cena
4. Garantir ZERO colisão semântica entre `ob_*` e `bg_*`: se o fundo já mostra cama, sofá, TV, raio-X, porto com navios ou pista com avião, não coloque outro `ob_*` igual por cima (ou use fundo vazio / palco `{cor, oval}`)
5. Escrever título curto (3–6 palavras no explicativo), termos de busca literal para o get-brolls e prompts separados por prefixo (`bg_`, `ob_`, `ilu_`)
6. Conferir se a proporção de tipos bate ±10% com a mistura da ficha e se o lugar/cenário muda a cada ~15 s

**Regras**
- Âncora é casamento de palavra inteira normalizada DENTRO de `[ini, fim]` da cena — proibido casar prefixo ('mar' ≠ 'março') ou buscar no áudio global
- Zero móvel/veículo duplicado (`COLISOES_FUNDO_OBJ` fiscalizado por `porta_midia.py`)
- O get-brolls atende tanto vídeos curtos quanto vídeos longos (10–20+ min): planeje B-rolls reais ao longo do vídeo inteiro

**Pronto quando:** 100% da fala coberta sem buracos, todas as âncoras dentro da janela da própria cena e zero colisão `bg_*` × `ob_*`.
**Ferramenta:** Planejador de cenas + `ROTEIRO.md` do get-brolls (curtos e longos)
**Erro comum:** Colocar `ob_cama` em cima de `bg_quarto_manha` e criar duas camas na mesma cena.

### 7. Busca, geração e recorte de mídia

**Objetivo:** Obter os ativos restantes do episódio íntegros, licenciados, recortados sem halo branco e conferidos no olho.
**Recebe:** `06-mapa-de-cenas.json` (reaproveitando os ativos já aprovados no Piloto de 1 Minuto) · **Entrega:** Pasta `assets/` completa + manifesto de licenças + pranchas visuais conferidas

**Passos**
1. Mídia real (vídeos curtos ou longos): rodar get-brolls (`init/search/preview/approve/permit/fetch`) priorizando fonte literal (NASA, Wikimedia, Pexels, Pixabay)
2. Ver prévia do get-brolls, registrar licença e autor para a descrição; sem licença clara, converter a cena para diagrama/IA
3. Imagens de IA no Flow: rodar em lotes SEPARADOS por prefixo — primeiro só `bg_*` (fundos 16:9), depois só `ob_*` (objetos isolados em fundo chapado uniforme), depois só `ilu_*` (cenas cheias)
4. Recortar todos os `ob_*.png` com `python scripts/recortar_objeto.py assets/ob_*.png` (flood-fill adaptativo pelos 4 cantos + erosão de halo)
5. Gerar pranchas paginadas em xadrez (`python scripts/porta_midia.py ... --gerar-pranchas revisao/pranchas`, até 12 imagens por página)
6. Inspecionar CADA prancha com visão: caçar objeto errado gerado pela IA (ex.: avião salvo como `ob_rodotrem`), caixa branca, texto torto ou marca d'água
7. Refazer apenas os arquivos reprovados (1 volta) e salvar ativos limpos na biblioteca

**Regras**
- Nunca misture `bg_`, `ob_` e `ilu_` na mesma leva paralela do Flow
- Proibido threshold cego `RGB > 240` para transparência
- Máximo 12 imagens por prancha para enxergar defeitos reais
- Nada de rosto humano realista gerado por IA nem marca d'água de banco pago

**Pronto quando:** Todos os ativos existem, MD5 únicos, recortes `ob_*.png` limpos no xadrez, licenças anotadas e pranchas aprovadas.
**Ferramenta:** get-brolls (`D:/Desktop/Edição Projetos/get-brolls`) + Flow + `python scripts/recortar_objeto.py` + `python scripts/porta_midia.py --gerar-pranchas`
**Erro comum:** Imagem trocada em lote paralelo, caixa branca em PNG mal recortado ou objeto errado (avião em vez de caminhão) indo para o render.

## Pós-produção

### 8. Montagem e Porta de Mídia (Porta 2)

**Objetivo:** Travar a sincronia cena-fala-arquivo e barrar duplicatas visuais antes do motion e do render.
**Recebe:** `06-mapa-de-cenas.json` + `assets/` + `voz/palavras.json` · **Entrega:** Timeline validada por `porta_midia.py` com 0 erros

**Passos**
1. Verificar vínculo de cada cena ao seu ativo em `assets/` com extensão real conferida (`.png`, `.jpg`, `.mp4`)
2. Confirmar que todo `<video>` ou imagem tem dimensões válidas no `ffprobe`/Pillow e zero bytes corrompidos
3. Rodar `python scripts/porta_midia.py --cenas 06-mapa-de-cenas.json --assets assets --palavras voz/palavras.json --max-cena <teto>`
4. Corrigir qualquer colisão `bg_*` × `ob_*`, âncora fora da janela da cena, buraco de timeline, MD5 duplicado ou PNG sem transparência real

**Regras**
- Nenhum render começa com `porta_midia.py` vermelho
- Prefixo manda no formato: `ob_*` exige PNG com canal alfa real; `bg_*`/`ilu_*` exige imagem ou vídeo 16:9 íntegro
- Zero colisão semântica de objeto recortado com móvel/veículo já desenhado no fundo
- Mudança visual na tela a cada ~3–5 s

**Pronto quando:** `porta_midia.py` retorna código 0 (zero arquivo faltando/corrompido, zero caixa branca, zero duplicata `bg_*`+`ob_*`, zero âncora órfã, zero buraco).
**Ferramenta:** `python scripts/porta_midia.py` + eval de montagem do get-brolls
**Erro comum:** Descobrir só depois de 40 minutos de render que uma cena ficou com duas camas ou uma foto falhou ao carregar.

### 9. Motion e Animação 3D Pinhole Padrão (GPU C# ou WebGL)

**Objetivo:** Construir a animação determinística a 60fps na GPU GTX 1660 (`motor/csharp_master`) usando 3D Pinhole + `Cue('palavra')` por padrão sempre que houver escala, física, volume ou comparação.
**Recebe:** `06-mapa-de-cenas.json` (ou `episodio.json`) aprovado na Porta 2 + `voz/palavras.json` · **Entrega:** Cena pronta no `MasterRenderer.exe` (`episodio.json`), animação 3D/vetorial `GpuVideoHost.cs` + `ShowhowEngine.cs` ou projeto HyperFrames validado em quadros de prova

**Passos**
1. POR PADRÃO, use `motor/csharp_master` (`README.md`): Modo 1 declarativo (`episodio.json` + `produzir.py`, usando por padrão `comparacao_3d` e `queda_impacto_3d` com `cue`), ou Modo 2 (`GpuVideoHost.cs` + `ShowhowEngine.cs`) para animação 3D Pinhole / vetorial sob medida
2. SEMPRE que a cena mostrar escala, comparação, volume, peso, queda, camadas ou mecânica, use projeção 3D Pinhole (`Camera3D`, piso em perspectiva, sombra de contato, iluminação Lambertiana e câmera orbital Catmull-Rom) — proibido desenhar barras/caixas 2D chapadas onde 3D fizer sentido
3. Somente se o vídeo exigir globo geográfico 3D WebGL (`motor/explicativo/gen.py`) ou clipes `<video>` em DOM, use HyperFrames (lendo a skill `hyperframes` antes)
4. Ancorar entradas, subidas de colunas e impactos físicos (`FreeFallLiftMeters`) no frame exato da palavra falada (`Cue('palavra')`), garantindo movimento interno contínuo em toda cena
5. Animar câmera orbital Catmull-Rom (`Camera3D.Spline`) com chaves fantasma ou deriva sutil nas pontas para velocidade nunca zerar nem chicotear
6. Extrair quadros `.png` de prova e inspecionar visualmente (zero objeto flutuando fora do chão, zero sobreposição de textos e 100% dentro da área segura 1920x1080); se usar HyperFrames, rodar também `porta_layout.py` e `npx hyperframes check`

**Regras**
- Proibido reescrever boilerplate OpenGL WGL / Ring Buffer NV12 do zero: use `MasterRenderer.exe` ou `GpuVideoHost.cs` + `ShowhowEngine.cs` mantendo `4× MSAA` na GTX 1660
- Proibido entregar retângulos/barras 2D estáticas quando o conteúdo pede volume, escala ou física 3D
- Se usar HyperFrames: zero conflito CSS `transform` vs GSAP e `@font-face` real obrigatório
- Texto e números sempre dentro da área segura (`x: 96..1824`, `y: 72..990` em 1920x1080) e zero rótulo atravessado por curva/seta sem pílula opaca

**Pronto quando:** Quadros `.png` de prova mostram geometria 3D, sombras de contato, textos e física limpos (e `porta_layout.py` / `hyperframes check` dão 0 erros quando aplicável).
**Ferramenta:** `motor/csharp_master/produzir.py` + `GpuVideoHost.cs` + `ShowhowEngine.cs` (ou HyperFrames + `porta_layout.py` se WebGL)
**Erro comum:** Desenhar 2D chapado quando cabia 3D Pinhole, cair no Chrome/HyperFrames lento (~12 fps) sem necessidade ou deixar texto/pílula colidindo sem olhar os quadros `.png`.

### 10. Edição e Mixagem

**Objetivo:** Dar acabamento humano de ritmo, respiros, trilha e efeitos sonoros na duração exata do vídeo.
**Recebe:** Timeline de cenas + `voz/` + trilhas/SFX · **Entrega:** Áudio masterizado e timeline final sincronizada

**Passos**
1. Aplicar o regime musical da ficha do estilo: no **explicativo**, 1 trilha contínua do início ao fim com `-stream_loop -1` e curva suave medida; no **cartoon**, trilha por ato com ≥ 4 climas (`compor.py`), sem repetir loop curto de 37 s
2. Mixar música a -33 LUFS (~17 dB abaixo da voz a -16 LUFS), baixando antes de revelações e zerando efeitos em frases sérias
3. Espaçar efeitos sonoros (respeitando intervalo mínimo e abaixo da voz)
4. Se a etapa de edição inserir respiros na voz (como no cartoon), RE-RODAR `porta_midia.py` sobre o `cenas.json` editado para garantir que nenhuma cena esticou além do teto
5. Marcar capítulos a cada ~3 min em vídeos > 5 min e reservar tela final limpa para os sugeridos do YouTube

**Regras**
- Em vídeo longo (10–20+ min), a trilha NUNCA pode acabar no meio deixando minutos mudos (`mix.py` usa `-stream_loop -1` + fade de saída)
- Voz final cravada em -16 LUFS (±1) e true peak abaixo de -1 dBFS
- Revalidar durações de cena sempre que respiros forem abertos pós-direção

**Pronto quando:** Mix contínuo até o último segundo a -16 LUFS, capítulos prontos e `porta_midia.py` continua verde pós-respiros.
**Ferramenta:** `motor/csharp_master/produzir.py` ou `scripts/gerar_voz_cues.py` ou `python motor/explicativo/mix.py` + `porta_midia.py`
**Erro comum:** Trilha de 3 min acabando num vídeo de 10 min ou abertura de pausas estourando cena acima de 8 s.

### 11. Revisão final e entrega (Porta 3 + Movimento)

**Objetivo:** Renderizar em alta velocidade na GPU sem saturar a CPU, passar todas as portas físicas e de fluidez de movimento no MP4 final e montar o pacote de publicação.
**Recebe:** Projeto pronto + mix final · **Entrega:** `video_final.mp4` aprovado em `portas.py` (incluindo `porta_movimento.py` ativo por padrão) + folha de contato + `publicar/` (capa, título, descrição com créditos e capítulos, `.srt`)

**Passos**
1. Renderizar por padrão na GPU GTX 1660 via `MasterRenderer.exe` / `GpuVideoHost.cs` + `ShowhowEngine.cs` (`Skia 4× MSAA + h264_nvenc`, ~165–240 fps); se for projeto HyperFrames, limitar a `--workers 3`
2. Rodar a Porta 3 completa (que já aciona `porta_movimento.py` automaticamente): `python scripts/portas.py video_final.mp4 --alvo <seg> --fundo-escuro` (adicione `--mundo-continuo` em planos-sequência 3D sem cortes)
3. Gerar folha de contato / prancha de transições (`--prancha-transicoes`) e quadros de prova do MP4 renderizado para aprovação do dono
4. Gerar legenda `.srt` em arquivo separado (nunca queimada sobre quadros que já têm títulos/balões)
5. Montar `publicar/descricao.txt` com capítulos e crédito de toda mídia real do get-brolls

**Regras**
- Porta 3 reprovada não entrega: corrige a causa (áudio, freeze, chicote, transição espremida ou palco pelado) e re-renderiza no máximo 1 vez
- Se existir `voz/.rascunho_voz` em entrega final oficial, `portas.py` reprova automaticamente
- Ao embutir vídeos `.mp4` ou imagens no chat T3 Code, copie para pasta sem espaço no caminho (`C:/Users/Anon/.t3/userdata/attachments/...`) para o CommonMark renderizar o player inline
- Nada de publicar ou fazer commit sem pedido explícito do dono

**Pronto quando:** `portas.py` retorna 0 (0 preto indevido, parado ≤ 20% e ≤ 2,5 s, `movimento.passou: true`, -16 LUFS ±1, pico < -1 dBFS, duração ±10%) e dono aprovou.
**Ferramenta:** `motor/csharp_master/bin/Release/net8.0/MasterRenderer.exe` + `python scripts/portas.py` (`porta_movimento.py` embutida)
**Erro comum:** Entregar sem rodar `portas.py` no MP4 final ou embutir caminho com espaço em `![video](...)` quebrando o player do chat.

## Melhoria

### 12. Aprendizado

**Objetivo:** Transformar cada erro ou queda de retenção em blindagem permanente na receita.
**Recebe:** Correções do dono + métricas de 48 h e 7 dias · **Entrega:** Atualização em `estilos/`, `scripts/` ou `motor/` + registro em `regua/`

**Passos**
1. Cruzar curva de retenção (48 h / 7 dias) ou feedback do dono com o minuto exato do roteiro e das cenas
2. Identificar a causa-raiz: foi falta de fatos na pesquisa, quebra de fio, âncora frouxa, recorte ruim ou motion parado?
3. Transformar a correção em verificação automática em `scripts/` ou regra na ficha do estilo
4. Sincronizar `ETAPAS.md` rodando `python scripts/sincronizar_receita.py`
5. Registrar o aprendizado datado em `NN-aprendizado.md` e em `regua/`

**Regras**
- Nunca consertar só um episódio na mão sem blindar a receita
- Mudar uma variável por vez ao testar hipótese de retenção

**Pronto quando:** A regra ou porta nova está gravada, testada e sincronizada.
**Ferramenta:** `python scripts/sincronizar_receita.py` + `regua/`
**Erro comum:** Anotar a lição num markdown solto que nenhum script fiscaliza.

## Ficha do estilo (o que cada estilo precisa preencher)

Uma ficha por estilo em `estilos/<estilo>/`; toda etapa e toda porta consultam seus parâmetros.

- **regua**: O vídeo aprovado que todo vídeo novo imita na técnica (nunca no conteúdo)
- **formato_e_duracao**: 16:9 ou 9:16, minutos alvo, janela de palavras/min (`ppm_alvo`, `ppm_min`, `ppm_max`) e fatos/min
- **narracao**: Voz (padrão Marcelo Costa / ElevenLabs), tom, velocidade real e política de pausas
- **visual**: Paleta com significado fixo, estilo gráfico, fontes com `@font-face`, com ou sem personagem
- **mistura**: % de palco 3D Pinhole/diagrama, globo/mapa, foto/vídeo real (get-brolls) e IA (Flow)
- **ritmo**: Duração mín/máx de cena, mudança visual a cada X s, transições permitidas
- **motion**: Padrão 3D Pinhole quando aplicável, movimento interno obrigatório por cena, Cues por palavra e câmera orbital Catmull-Rom
- **musica_e_som**: Regime de trilha (1 faixa contínua com loop vs climas por ato), LUFS (-16) e regra de efeitos
- **custo**: Estimativa de créditos por minuto e travas antes de gastar
- **proibido**: Lista explícita do que reprova o vídeo naquele estilo
