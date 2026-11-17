# Anti-IA na narração (stop-slop pt-BR para fala — com proteção de Fio)

Adaptado de `vendor/stop-slop` (Hardik Pandya, MIT) para narração falada em pt-BR: amigo contando, direto, seco, com ironia — **sem jamais quebrar a costura causal de vídeos longos**.

## Regra de ouro para vídeos de 10+ min: Proteja o Fio Causal

Passar anti-IA cegamente num texto de 1.800+ palavras arranca as pontes entre frases e transforma o roteiro numa lista picotada de frases telegráficas ("sem flow"). Por isso:
- **Aplique bloco por bloco**, logo ao escrever cada bloco — nunca num único passe JSON gigante no fim.
- **Sempre ANTES da revisão final de Fio (Etapa 4):** se mexer no texto, o revisor separado de fluxo lê de novo.
- **Conectores causais são SAGRADOS (nunca cortar):** `"só que"`, `"por causa disso"`, `"foi aí que"`, `"o problema é que"`, `"e aí"`, `"resultado:"`, `"pior:"`, `"enquanto isso"`. Eles são a cola que impede dois blocos de trocarem de lugar.

## O que cortar sem dó
1. **Muleta vazia de abertura (que anuncia em vez de contar):** fora `"A verdade é que"`, `"O detalhe é"`, `"E aqui vem a parte"`, `"Veja bem"`, `"Agora presta atenção"`, `"Ou seja"`, `"Em outras palavras"`, `"Basicamente"`, `"No fim das contas"`, `"Vale lembrar que"`, `"É importante dizer"`. Diga o fato ou use conector de causa real.
2. **Advérbio de enchimento:** fora `"simplesmente"`, `"literalmente"`, `"realmente"`, `"basicamente"`, `"praticamente"`, `"absolutamente"`, `"totalmente"`, `"justamente"`, `"de fato"`, `"na verdade"`, `"sem dúvida"`. Advérbio de tempo, lugar ou quantidade real fica.
3. **Fórmula artificial de contraste de IA:** nada de `"Não é X, é Y"`, `"Não X. Não Y. Z."`, `"X? Não. Y."` Diga o Y direto.
4. **Lista de três por reflexo:** dois itens concretos bastam; três só quando são três coisas reais e necessárias.
5. **Fragmento dramático em série:** `"Silêncio. Escuridão. Nada."` vira uma ação concreta na cena.
6. **Frase de efeito de Instagram:** fora `"E isso muda tudo."`, `"Esse é o preço."`, `"E ninguém estava preparado."` Troque pelo que aconteceu de verdade.
7. **Coisa agindo como gente / voz passiva:** coisa não `"decide"`, `"revela"` ou `"esconde"`. Diga quem fez, na voz ativa.
8. **Abstração sem imagem:** `"As consequências foram enormes"` vira o estrago concreto com nome e número por extenso.
9. **Narrador distante:** `"Ninguém imaginava"` vira o `"você"` vendo, ouvindo ou pagando a conta na cena.
10. **Metrônomo robótico:** varie o tamanho das frases (respeitando o teto de ≤ 32 palavras da [`porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py)) e não termine todo bloco com frase curta de efeito.
11. **Meta-narração:** fora `" Neste vídeo"`, `"Agora vamos ver"`, `"Mas calma"`, `"Já já eu te conto"`, `"Spoiler:"`, `"Plot twist"`.
12. **Subestimar quem ouve:** não explique a piada e não repita a mesma ideia com outras palavras para encher tempo.

## Tom: gente conversando, não texto lido
- Português falado natural do Brasil: `"a gente"`, `"pra"`, `"tá"`, `"né"`, `"cê vê"`, `"olha o tamanho disso"`, `"imagina a cara dele"` (com moderação: no máximo 1 marca oral a cada 4–5 frases).
- Pergunta rápida no meio da conta (`"sabe quanto dá isso?"`) com resposta imediata.
- Comparação física brasileira no lugar de jargão técnico.
- Proibido vocabulário de redação: `"ademais"`, `"contudo"`, `"todavia"`, `"diante disso"`, `"nesse cenário"`, `"vale ressaltar"`, `"outrossim"`.

## O que fica intacto
- Todos os fatos confirmados, nomes, datas e comparações do dossiê.
- Todas as **pontes causais** que ligam o fim de um bloco ao começo do próximo.
- Gancho, aposta/laço aberto e o fechamento voltando à aposta.
- Todos os números e unidades escritos **por extenso**, como se fala.

## Nota de 1 a 10 (abaixo de 35 de 50, reescreve — fiscalizado em `porta_roteiro.py`)
Direto (afirma sem anunciar?) · Ritmo (natural e falável?) · Confiança (sem explicar piada?) · Humano (soa gente conversando, com fio causal vivo?) · Densidade (zero gordura?)
