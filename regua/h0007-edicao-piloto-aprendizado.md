# Aprendizado h0007 (15m33s) — Piloto de 1 Minuto, Narração sem Gagueira e Edição Cirúrgica

Data: 12/11/2026 · Episódio: `h0007-fome-13min` ("E SE SUA FOME DOBRASSE TODO DIA?")

## 1. Por que o Piloto de 1 Minuto virou regra obrigatória
Produzir direto 15 minutos (~244 cenas, ~180 imagens e ~30 blocos de voz) antes de o dono ver 60 segundos prontos esconde problemas de **tom de fala, ritmo de pausas, duplicata visual e nível de edição** até o momento mais caro do projeto.
- Com o **Piloto de 1 Minuto (`piloto-1min/`, 60–75 s)**, gastamos só ~7% dos créditos/tempo (~4 blocos de voz + ~10–15 ativos), validamos tudo na tela e, quando o dono aprova, reaproveitamos 100% do cache do minuto 1 (`--cache-piloto`) para o restante do episódio.

## 2. Causas-raiz descobertas e blindadas em código

| Sintoma real no vídeo | Causa-raiz | Blindagem permanente na MASTER CREATE |
|---|---|---|
| Ritmo picotado, pausas longas e voz caindo a cada 2 s | Frases telegráficas curtas (`"Dia um. Você acorda. Café, almoço, janta."`, `< 8` palavras/frase) + respiros mortos na cauda de cenas em `corte` | [`porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py) reprova média `< 9` palavras/frase ou `> 28%` micro-frases `≤ 5` palavras; [`narrar_blocos.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/narrar_blocos.py) enxuga silêncios `> 0,26 s -> 0,20 s` com crossfade suave em NumPy (`1.0x` sem `atempo` e sem `silenceremove`) |
| Gagueira logo na abertura (*"toda comida, toda comida do planeta"*) | Sinal de dois-pontos `:` no meio da pergunta (`"chuta rápido: em quantos dias..."`) faz o TTS reiniciar prosódia | [`porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py) bloqueia qualquer `:` no texto falado |
| Palavra repetida no meio do episódio (*"passa a trabalhar. Trabalhar só para te"*) | Bloco de TTS acima de ~55 s (`> 450` caracteres) sofre quebra interna no motor de voz e repete a palavra da emenda | [`narrar_blocos.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/narrar_blocos.py) fatia em blocos `≤ 440` chars, transcreve cada bloco na hora e roda [`porta_tts.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_tts.py) com regeração automática |
| Móveis/veículos duplicados na mesma cena (duas camas no quarto, dois sofás na sala, duas máquinas de raio-X, dois guindastes) | Objeto recortado `ob_*` colocado em cima de `bg_*` que já trazia o mesmo móvel/veículo desenhado | [`porta_midia.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_midia.py) (`COLISOES_FUNDO_OBJ`) bloqueia a colisão antes do render (exige remover o `ob_*` redundante ou usar `bg_*_vazia` / palco `{cor, oval}`) |
| Precisar ajustar roteiro/narração ou consertar 13 cenas num vídeo longo já renderizado | Re-renderizar 15 min inteiros ou gerar imagens novas sem necessidade | [`edicao_cirurgica.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/edicao_cirurgica.py): `janelas-corte` re-renderiza só micro-janelas cercadas por `corte` (~4% do vídeo) e `renarrar` sincroniza nova voz + `.srt` em lotes de 25 cenas com zero re-render |
