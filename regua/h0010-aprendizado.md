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
