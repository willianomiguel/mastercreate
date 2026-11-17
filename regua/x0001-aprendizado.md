# 12. Aprendizado — x0001 "Por que você não sente a Terra girar?" (11/11/2026)

Primeiro vídeo feito de ponta a ponta pela receita v1 (estilo explicativo). Métricas do YouTube ainda não existem (não publicado); este registro é das correções feitas no caminho. Cada uma virou regra, porta ou ajuste, como a receita manda.

| # | O que aconteceu | Onde | Virou |
|---|---|---|---|
| A1 | Roteiro saiu com 821 palavras e anti-IA 34/50; a Direção (outro agente) devolveu com 10 mudanças, 4 delas fato errado (bolacha, labirinto, "primeiro furacão" sem ressalva, Porto Alegre < 1.500 km/h) | etapa 4 | **Porta mantida**: revisor ≠ autor pegou erros reais. Regra nova: o autor conta palavras com `texto_falado` antes de mandar (estimei 640, eram 821). |
| A2 | Voz edge-tts a +0% deu 160 ppm reais (o teste curto deu 176) e o vídeo ia a 4:42 | etapa 5 | **Regra**: calibrar a velocidade com o roteiro inteiro, não com um trecho. Antonio a +10% = 168 ppm. |
| A3 | "onde hoje é Omã" soou "onde hoje é humana" | etapa 5 | **Porta** de transcrição pegou. Regra: nome curto depois de "é" vira "fica o/a". |
| A4 | Whisper `small` pulou 60 palavras numa passada de 4 min (o áudio estava certo) | etapa 5/11 | **Ajuste**: transcrever em metades de ~2 min e normalizar números antes de comparar. |
| A5 | NASA devolveu fotos "Cyclone Oscar, Índico" para "Catarina" | etapa 7 | **Porta** "a IA confere cada imagem pelo nome" pegou. A certa veio do Commons pelo nome exato. Data da foto varia entre fontes: na tela, só o mês. |
| A6 | `compor.py` gerava toda faixa **muda** | etapa 10 | **Bug corrigido** (motor): uma edição sem commit reaproveitou o nome `tipo` no laço dos acordes. Teste `testes/test_compor.py` (14 faixas com som). |
| A7 | Voz mono duplicada em estéreo subiu 3 dB na medida (mix a -12,9 LUFS) | etapa 10 | **Ajuste** em `mix.py`: -3,01 dB ao abrir a voz em estéreo. |
| A8 | Cenas sem globo (Lua, concha) ficaram 2,7 s e 4,4 s "paradas" | etapa 11 | **Regra na gramática**: toda cena tem um movimento próprio além da câmera. Re-render: maior trecho 2,47 s. |
| A9 | Duração 4:23,4 contra teto de 4:24 | etapa 11 | **Regra**: tela final de 5 s conta na duração; mirar o roteiro em ~660 palavras para 4 min no explicativo. |

## Números finais
708→725 palavras · 168,6 palavras/min · 28 cenas + tela final · 10 cenários-base · 4 fotos reais (~14% do tempo) · 8 climas de trilha · -15,8 LUFS · parado 12,8% · transcrição 97,6% · render 5 min (GTX 1660, 3 workers).

## O que olhar quando publicar
Retenção nos primeiros 30 s (o gancho é só o café) e na cena do labirinto (desenho fraco, é o primeiro suspeito se houver queda em 1:33).

---

# v2 (11/11/2026, depois da revisão do dono)

O dono reprovou a v1: "pouco movimento, motion mal feito, devagar, música sem sentido (tensão do nada), voz ruim". Ele tinha razão nos cinco pontos.

| # | Correção do dono | Causa na v1 | Virou |
|---|---|---|---|
| B1 | Pouco movimento, motion feio | Diagrama parado + zoom lento em tudo (o guia de motion do HyperFrames chama isso de "cara de gerado"); desenho tosco (labirinto, avião, concha) | **Regra**: um beat por palavra-chave; transição com causa (o disco de areia vira a Terra, a foto do Catarina abre a partir do ponto de SC); mídia real onde o desenho é fraco (vídeo do pêndulo, ilustração do ouvido, fóssil). **Motor**: palco 3D contínuo da Terra em WebGL (luz do Sol, noite, atmosfera, Equador, Lua, marcadores presos em lat/lon) |
| B2 | Devagar | 168 palavras/min e ideia nova a cada 4–14 s | Voz a ~184 palavras/min (ElevenLabs + 5%); vídeo caiu de 4:23 para 4:01 |
| B3 | Música sem sentido | 8 faixas diferentes emendadas, uma delas "tensão" no meio do mito | **Regra**: UMA trilha do começo ao fim, energia subindo devagar (medir a curva antes de usar) |
| B4 | Voz ruim | edge-tts grátis | Voz Marcelo Costa (ElevenLabs v4), a mesma que o dono usa no Canal de Histórias |
| B5 | — | A porta de quadro parado reprovou a v2 três vezes (31%, 20%, 15% com trechos > 2,5 s) | **Regra**: movimento com intenção e sem "rabo" de ease longo; objeto pequeno mexendo não conta, precisa de área. Final: 13,6%, maior trecho 2,2 s |
| B6 | — | Globo mostrou a Austrália no lugar do Brasil | **Motor**: chave de câmera "travada" (lugar exato) x "livre" (só gira); marcador preso em lat/lon em vez de posição fixa na tela |
| B7 | — | Âncora "vinte" casou com "dois mil e vinte" | **Regra**: palavra que aparece em número composto pede a ocorrência certa (n=2) e conferência por foto |
| B8 | — | Música da ElevenLabs falhou 2× (plano gratuito?); trocada por Kevin MacLeod "Clean Soul" (CC BY 3.0, crédito obrigatório na descrição) | **Regra**: antes de gastar crédito em música, testar 1 faixa curta; ter fallback de licença livre com curva de energia medida |

**Status:** v2 aprovada pelo dono em 11/11/2026 e passa a ser a régua do estilo explicativo.

Gasto ElevenLabs: 258 (amostra) + 3.778 (narração) = 4.036 créditos confirmados; as 2 gerações de música falharam.
