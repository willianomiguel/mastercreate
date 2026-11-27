# h0010 "E se você tivesse investido 500 reais no Bitcoin em 2009?" (2026-11-11)

Vídeo de 10 min, estilo "E se?" do Canal de Histórias. O dono reprovou o **roteiro**: "desconexo, sem flow, a narração está ruim por causa do roteiro". Imagem, edição e portas de vídeo passaram (parado 3,4%, -16,1 LUFS, sem preto), então o defeito era só o texto.

## O que deu errado (medido no texto de 1.433 palavras)
- Uma abertura de ~25 frases só de números (salário, dólar, 1.309 bitcoins por dólar, 374 mil, 97 milhões de vezes, R$153 bi, Safra, Saverin, lucro por dia) antes de a história começar.
- Curiosidades que o "você" não vive (o primeiro preço calculado pela conta de luz, o Martti Malmi, "74 Marttis", corretora com 9 inscritos) interrompendo o fio.
- Blocos que dá para trocar de lugar: pizza, hack, corretora e HD eram cinco fatos paralelos, e cada um abria com a data ("Segundo teste, junho de...").
- O crítico automático deu gancho 7 e vídeo 7 em quatro rodadas e o anti-IA deu 8: nenhum olhava o encadeamento.

## O que virou regra
- `estilos/cartoon/RECEITA.md` e `CRITERIO.md`: regra do **fio** (ponte, escada, 2 números por bloco, fato solto sai) e revisão do fio por leitor separado.
- Motor `blocos/cartoon/diretor.py`: bloco FIO em `SALA` e `nota_fluxo` no `CRITICO`; o roteiro só passa com fluxo 8 ou mais. (Cópia do original antes da mudança na pasta de trabalho da sessão.)
- Ainda não existe porta automática de fluxo; a nota vem da IA. Medir contra o próximo vídeo.

## Operação (também aprendido)
- `--ep` do `cartoon longo` precisa de caminho absoluto; nome de pasta cria cópia solta em `blocos/cartoon/`.
- Voz refeita custa: só gerar depois de aprovado o fio do roteiro.

## v2 (2026-11-18) — roteiro refeito com o fio
Pasta: `MaestriChannel/estudio/episodios/historias/h0010v2-500-reais-bitcoin-2009/` (o original ficou intocado).
- Roteiro novo com 1.019 palavras (~7 min). Saíram salário mínimo, câmbio, lucro por dia, "74 Marttis" como tangente e a corretora com 9 inscritos. Ficou um fio só: comprar → pizza → centavo → Mt Gox → HD → recorde → Satoshi. Cada bloco abre pela ponta do anterior.
- Revisor separado, 2 rodadas: na 1ª deu vídeo 7 e achou 4 erros de fato/lógica nas pontes (preço "voltou no mesmo dia", Howells guardando o HD "depois" da Mt Gox, recorde punindo quem segurou, incerteza da taxa não dita). Na 2ª deu gancho 8, vídeo 8, fluxo 9 e anti-IA 38.
- TTS Darkvi gaguejou duas vezes em "outubro, quando o …" (a emenda depois da vírgula seguida de "quando o"). Passou depois de reescrever a frase sem essa construção. `porta_tts.py` pegou as duas.
- A revisão visual do MaestriChannel baixou os planos fechados de 35% para 20%, como o CRITÉRIO já previa. Também colocou `ob_computador_2009` sobre `bg_quarto_2009`, que já tem PC. As duas coisas foram corrigidas à mão.
- `porta_movimento` ("transição espremida") reprova pop/carimbo/soco do cartoon: 8 alertas no 1º minuto do h0007 aprovado e 15 no piloto. Está calibrada para 3D contínuo. Ver TD-010 no Obsidian.
- Vídeo completo (2026-11-18): 6min57s, 103 cenas, -16,0 LUFS, sem preto, 1,8% parado, fala 94,6%. Pacote em `publicar/`.
- `longo.py direcao --base` gera blocos com os mesmos IDs do piloto (`b1c…`). Renomeei o piloto para `p1c…` antes da revisão.
- Na revisão visual, a IA apagou balões das cenas que corrigiu e mexeu em cenas do piloto já aprovadas. Restaurei o piloto e repus os balões.
- A porta de balão não mede o trecho depois do último balão. Só 2 das 81 cenas novas tinham balão, e coloquei 25 à mão.
- Expressão fora do rig (`choro`) passa pela porta de direção, mas quebra o render no navegador (`EXP[nome]` undefined). As válidas são: neutro serio feliz riso surpresa medo panico raiva triste duvida esperto pensando morto.

## Piloto com humanizer (2026-11-18)
O dono viu o vídeo completo e achou o roteiro "meio estranho". Refiz o 1º minuto com a skill `blader/humanizer` (MIT). As marcas que ela encontrou no texto aprovado pelo revisor:
- lista forçada ("uma pizza, um hacker, uma corretora e um aterro"; "corretora, aplicativo, nem preço");
- frase de efeito no fim ("e cada um deles já levou a fortuna de alguém"; "e assim nasceu o primeiro preço");
- mesma abertura repetida ("e assim", "Foi assim que");
- todas as frases com 20 a 30 palavras.

A porta e o revisor deram 8/8/9 a esse texto, então nenhum deles pega essas marcas. Agora as frases variam de 4 a 26 palavras e a média segue acima de 9. Pasta: `h0010v2-.../piloto-humanizer/`.
Pendente: decidir se a passada do humanizer entra na receita, depois do ANTISLOP e antes do revisor.
