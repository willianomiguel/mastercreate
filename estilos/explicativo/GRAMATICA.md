# Gramática do estilo explicativo científico

Régua: "Por que o oceano não ESCOA para dentro da Terra?", do canal O Mundo e Tudo ao Redor (https://www.youtube.com/watch?v=Fdp4Pbyr40w). São 15 min 41 s e 260 mil views em 2 dias. Medido em 2026-11-10 (legenda inteira + 118 quadros a cada 8 s + análise dos primeiros 240 s) e calibrado em produção no `x0001 v2` em 2026-11-11 ([`regua/x0001-aprendizado.md`](file:///D:/Desktop/MASTER%20CREATE/regua/x0001-aprendizado.md)).

Vídeo novo copia a **técnica** da régua, nunca o tema, as frases, as analogias, os exemplos ou as imagens dela (ver seção 6).

A versão estruturada desta ficha está em [`gramatica.yaml`](file:///D:/Desktop/MASTER%20CREATE/estilos/explicativo/gramatica.yaml) e o motor parametrizado fica em [`motor/explicativo/`](file:///D:/Desktop/MASTER%20CREATE/motor/explicativo/README.md). Abaixo, cada regra separa o que foi **medido** na régua do que foi **decidido** por nós após teste real.

## 1. Roteiro e Pesquisa

### Linha do tempo da régua (medido, 15 min 41 s)

| Tempo | Bloco | Papel |
|---|---|---|
| 0:00 | Buraco na areia que enche × mar que não vaza | gancho do dia a dia + paradoxo |
| 0:15 | "Por que não escoa? Até onde desce? Por que nunca acabou?" | 3 perguntas em voz alta |
| 0:20 | "Ela desce, sim" + "4× mais água" + "um planeta aqui do lado" | resposta curta, promessa, laço aberto |
| 0:35 | Fevereiro de 1977, submarino Alvin, o homem que acharia o Titanic | cena histórica com data e nome |
| 1:45 | Terra do tamanho de uma bola de basquete, mar mais fino que papel | mudança de escala |
| 2:15 | Volta ao buraco na areia; Aquífero Guarani; pré-sal | mecanismo + exemplos brasileiros |
| 3:45 | "E o peso?" (piano na ponta do dedo); pergunta para comentários | objeção nova |
| 5:00 | Cordilheira, fontes quentes; "o mar respira pelo chão"; inscreva-se | descoberta + virada |
| 6:30 | Placa que afunda; sismógrafos de 2018; "4× mais" | resposta à 2ª pergunta (8:30) |
| 8:45 | "Deveria virar vapor"; diamante de Juína (MT); segundo oceano | problema novo + descoberta improvável |
| 11:00 | "A Terra é um cofre?"; volta pelos vulcões; Noronha | resposta à 3ª pergunta (12:40) |
| 13:00 | O calor acaba; Marte bebeu o próprio oceano | fecha o laço aberto (14:50) |
| 15:00 | "Pense na última chuva que caiu em você"; comentários | imagem pessoal + pergunta |

### Regras (decididas e fiscalizadas pela Porta 1)
- **Dossiê proporcional à duração:** junte **2 a 3 fatos confirmados com fonte por minuto** antes de abrir o roteiro (ex.: 20–30 fatos para 10 min; 30–45 para 15 min). Pouco fato em vídeo longo gera enrolação.
- **Gancho em 2 frases:** a 1ª frase traz algo concreto que quem assiste já viu ou fez; na 2ª entra o paradoxo. Zero "neste vídeo".
- **Perguntas e laço aberto até 20 s:** 2 ou 3 perguntas ditas em voz alta; cada uma é respondida depois anunciando ("Lembra da segunda pergunta? Essa é a resposta."). O laço aberto da abertura só fecha nos últimos 90 s.
- **Cena histórica até 60 s:** data, lugar e, quando existir, um nome conhecido.
- **Fio causal bloco a bloco:** escreva um bloco por vez. A 1ª frase de cada bloco pega a complicação deixada pela última frase do bloco anterior (`"só que"`, `"por causa disso"`, `"foi aí que"`, `"o problema é que"`). Se dois blocos puderem trocar de lugar sem quebrar o sentido, reescreva.
- **Objeção nova a cada ≤ 2 min** e descida progressiva de escala: superfície → quilômetros → interior oculto → outro lugar ou planeta.
- **Números domados:** no máximo **2 números por bloco**, todo número grande com comparação de casa, e **100% dos números/unidades por extenso** no campo `fala`.
- **Âncora brasileira** real a cada 3 a 4 min.
- **Anti-IA antes da revisão de fluxo:** passe [`estilos/cartoon/ANTISLOP.md`](file:///D:/Desktop/MASTER%20CREATE/estilos/cartoon/ANTISLOP.md) por bloco preservando os conectores causais; depois um revisor separado audita o texto inteiro.

## 2. Narração e Som
- **Velocidade:** na régua humana mediu-se 165 ppm (200 ppm na abertura). Porém, em teste real no `x0001`, 168 ppm na voz sintética ficou lento e foi reprovado. **Regra decidida:** alvo de **~180 palavras/min**, com janela obrigatória de **165 a 195 palavras/min** em [`scripts/porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py) (ex.: ~1.800 palavras para 10 min; ~2.700 palavras para 15 min, já descontando 5 s de tela final).
- **Voz padrão:** Marcelo Costa (ElevenLabs `with-timestamps` via [`motor/explicativo/narrar.py`](file:///D:/Desktop/MASTER%20CREATE/motor/explicativo/narrar.py)), tratada a **-16 LUFS** e pico abaixo de **-1 dBFS**. Rascunho grátis (`edge-tts`) só para teste interno; proibido na entrega.
- **Música:** **1 única trilha contínua** do começo ao fim, mixada a **-33 LUFS** (17 dB abaixo da voz) via [`motor/explicativo/mix.py`](file:///D:/Desktop/MASTER%20CREATE/motor/explicativo/mix.py) com `-stream_loop -1` (nunca fica mudo em vídeos de 10–20 min) e atenuação antes de revelações. Proibido emendar várias trilhas ou subir tensão do nada.

## 3. Visual e Motion

### Mistura (medida em 118 quadros + evoluída para Pinhole 3D na GPU)
| Formato | Parte | Quando |
|---|---|---|
| Palco 3D Pinhole (`ShowhowEngine.cs` / `comparacao_3d` / `queda_impacto_3d`) + diagrama em corte | ~45% | **PADRÃO** sempre que houver escala, volume, massa, física, camadas, fluxo ou comparação (proibido retângulo/barra 2D chapada quando 3D fizer sentido) |
| Globo 3D WebGL ou mapa de satélite | ~30% | lugar citado, mudança de escala geográfica |
| Foto ou vídeo real licenciado (`get-brolls`, curtos e longos) | ~15% | pessoa, máquina, lugar ou fenômeno real citado na fala |
| Tela de telemetria, curva X/Y ou pergunta | ~10% | gráfico temporal 2D (`curva_fisica`), medidor ou pergunta central |

Nenhum personagem e nenhum rosto.

### O sistema que faz parecer caro (medido + calibrado no `x0001 v2` + padrão 3D Showhow)
- **3D Pinhole como padrão sobre 2D chapado:** sempre que a cena comparar tamanhos/pesos/energias, mostrar blocos/camadas ou demonstrar gravidade/impacto/mecânica, use **projeção Pinhole 3D real** (`Camera3D` + piso em perspectiva + sombra de contato no solo + iluminação Lambertiana + câmera orbital Catmull-Rom em `ShowhowEngine.cs` ou `comparacao_3d`/`queda_impacto_3d` no `MasterRenderer.exe`), cravando entradas e impactos na palavra falada (`Cue("palavra")`).
- **Poucos cenários-base que crescem:** 6 a 10 cenários-base por vídeo, desenhados em código e reaproveitados, ganhando uma peça nova a cada ideia (preferindo *handover* contínuo de câmera Catmull-Rom entre cenas do mesmo mundo 3D).
- **O globo é a casa geográfica:** palco 3D contínuo em WebGL (`gen.py`) voltando a cada ≤ 6 cenas quando a escala geográfica ou o país/oceano muda, com marcadores presos em `lat/lon` e textura procedural de fallback caso a imagem da NASA falhe.
- **Movimento real em vez de zoom preguiçoso:** na régua havia aproximação lenta contínua, mas aplicar só zoom lento em diagrama 2D estático foi reprovado pelo dono ("motion mal feito" / "2D chapado") e estoura a porta de quadro parado. **Regra decidida:** toda cena tem **movimento interno 3D/vetorial que ocupa área** (prismas 3D subindo com sombra, queda física $9{,}81\text{ m/s}^2$, fluxo/partículas, globo girando, vídeo real rodando) **mais** câmera orbital Catmull-Rom intencional nos beats da palavra, fiscalizados automaticamente por `porta_movimento.py` dentro de `portas.py`.
- **Transição com causa:** na régua quase não há corte seco (4 no total). Em produção, troque de cena por **continuidade espacial de câmera (`Spline` / `transicao: "continua"`)**, `wipe_h` rápido ou **crossfade curto com blur (`0.28 s`)**; corte seco só em revelação. Nunca fade lento para preto nem palco vazio entre cenas.
- **Título em toda cena:** 3 a 6 palavras, caixa alta, branco, sem caixa atrás, no topo (dentro da área segura).
- **Número e impacto no beat exato (`Cue`):** entra contando ou toca o chão no frame exato da palavra dentro da janela `[ini, fim]` da cena, com unidade (`2.500 M`, `400 KG`, `71%`).
- **Etiqueta no rodapé** para lugar, data ou fonte (`OCEANO PACÍFICO · FEV. 1977`).

### Look
- Fundo: azul-marinho quase preto (`#08111f`) com estrelas sutis e vinheta forte.
- Cores com sentido fixo: água e frio = `#1f5d8c`; calor e magma = `#d9541e`; rocha = `#8a6a4a` e `#6b6f74`; texto = `#ffffff`. **Nunca inverta azul e laranja.**
- Fonte sans pesada (`Montserrat` / `Inter Bold`) declarada apenas com `@font-face` real existente na pasta.

## 4. As 3 Portas no Explicativo (reprovou, volta no máximo 1 vez)

1. **Porta 1 — Roteiro (`porta_roteiro.py --estilo explicativo`):**
   - `165 a 195 palavras/min` (alvo 180 ppm), zero dígitos na fala, `nota_gancho ≥ 8`, `nota_video ≥ 8`, `nota_fluxo ≥ 8`, `anti_ia ≥ 35/50`.
   - Perguntas nos primeiros 20 s, laço aberto fechando nos últimos 90 s, objeção a cada ≤ 2 min, comparação em números > 1.000, ≥ 1 âncora brasileira a cada 4 min, todas as fontes listadas.
2. **Porta 2 — Mídia e Cenas (`porta_midia.py --max-cena 15`):**
   - Toda cena tem título e dura entre `4 s` e `15 s`, sem buraco `> 0,15 s`.
   - Globo ou mapa a cada ≤ 6 cenas; no máximo 10 cenários-base.
   - Toda âncora bate em palavra inteira **dentro da janela `[ini, fim]` da própria cena**.
   - Fotos/vídeos do `get-brolls` (curtos ou longos) íntegros e licenciados; eventuais PNGs `ob_*` recortados por `recortar_objeto.py` e aprovados em pranchas de ≤ 12 imagens.
3. **Porta 3 — Vídeo Pronto (`portas.py --fundo-escuro`):**
   - 0 erro no `npx hyperframes check`, sem preto indevido, quadro parado `≤ 20%` (nenhum `> 2,5 s`), `-16 LUFS ±1`, pico `< -1 dBFS`, duração `±10%`, transcrição `≥ 90%`, sem `.rascunho_voz`.

## 5. Como produzir com o motor da receita
1. `python scripts/porta_roteiro.py <EP>/03-roteiro.json --estilo explicativo --alvo-s <SEG> --avaliacao <EP>/04-direcao.json`
2. `python motor/explicativo/narrar.py --ep <EP> --estimar` (depois `--ok-creditos`)
3. Buscar fotos/vídeos reais no `get-brolls` (funciona para curtos e longos) e validar com `python scripts/porta_midia.py --cenas <EP>/06-mapa-de-cenas.json --assets <EP>/video/assets --palavras <EP>/voz/palavras.json --estilo explicativo --max-cena 15 --gerar-pranchas <EP>/revisao/pranchas`
4. `python motor/explicativo/gen.py --ep <EP>`
5. `python motor/explicativo/mix.py --ep <EP>`
6. Render no HyperFrames (`--workers 3`) + `python scripts/portas.py <EP>/video_final.mp4 --alvo <SEG> --roteiro <EP>/03-roteiro.json --voz-dir <EP>/voz --projeto <EP>/video --fundo-escuro`

## 6. Não copiar
O tema, a história do Alvin e do Ballard, as frases e os títulos exatos ("ELA DESCE, SIM", "O MAR ENTRA NO CHÃO"), as analogias da régua (bola de basquete, piano no dedo, pão francês, sal no gelo, colher × panela), os exemplos dela (Aquífero Guarani, pré-sal, diamante de Juína, Noronha), as imagens de arquivo dela e o nome/marca do canal.
