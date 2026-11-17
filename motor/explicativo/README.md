# Motor do Estilo Explicativo (`motor/explicativo/`)

Este diretório contém o motor reutilizável e parametrizado do estilo **Explicativo Científico** (1 a 20+ minutos).
**Regra:** nunca chumbe conteúdo de um episódio específico dentro desta pasta. Para fazer um vídeo novo, aponte `--ep <pasta_do_episodio>` ou copie os scripts para o episódio e alimente-os via JSON.

## Fluxo dos arquivos no episódio

```text
<episodio>/
├── 03-roteiro.json          # falas com id, beat, texto e texto_falado (números por extenso)
├── 06-mapa-de-cenas.json    # cenas declarativas + câmeras/marcas opcionais do globo
├── cenas_custom.py          # opcional: funções `c_<id>(c, spec)` p/ diagramas SVG sob medida
├── musica/
│   └── trilha.ogg           # trilha única contínua (o mix.py faz loop limpo se o vídeo > trilha)
├── voz/
│   ├── voz.wav              # gerada por narrar.py (-16 LUFS)
│   ├── falas.json           # início e fim de cada fala
│   └── palavras.json        # tempo exato de cada palavra
└── video/
    ├── hyperframes.json
    ├── index.html
    ├── compositions/        # terra.html + s01.html ... sNN.html
    └── assets/              # terra4k.jpg, lua.jpg, fotos/vídeos reais licenciados, mix.wav
```

## Formato mínimo de `03-roteiro.json`

```json
{
  "titulo": "Título do episódio",
  "fatos": [
    {"fato": "Descrição objetiva com número e ano", "fonte": "https://..."}
  ],
  "notas": {"gancho": 9, "video": 8, "fluxo": 9},
  "notas_anti_ia": {"direto": 8, "ritmo": 8, "confianca": 8, "humano": 8, "densidade": 8},
  "falas": [
    {
      "id": "f1",
      "beat": "gancho",
      "texto": "Você está a 1.670 km/h agora mesmo.",
      "texto_falado": "Você está a mil seiscentos e setenta quilômetros por hora agora mesmo."
    }
  ]
}
```

## Formato de `06-mapa-de-cenas.json`

Cada cena tem `id`, `fala` (ou `ini`), `titulo` (3 a 6 palavras em CAIXA ALTA) e `tipo` (`globo`, `foto`, `video`, `numero`, `perguntas`, `comparacao_barras`, `tela_final` — ou diagrama customizado via `cenas_custom.py`):

```json
{
  "globo_marcas": [
    {"id": "sp", "lat": -23.55, "lon": -46.63, "t0": 12.4, "t1": 21.0, "txt": "SÃO PAULO", "val": "1.500 KM/H", "tv": 14.0}
  ],
  "cenas": [
    {
      "id": "s01",
      "fala": "f1",
      "tipo": "globo",
      "titulo": "VOCÊ ESTÁ EM MOVIMENTO",
      "globo": {"lat": -14, "lon": -48, "R": 430, "cx": 640},
      "elementos": [
        {"tipo": "numero", "valor": 1670, "unidade": "KM/H", "em": "mil", "x": 1150, "y": 420}
      ]
    },
    {
      "id": "s02",
      "fala": "f2",
      "tipo": "foto",
      "titulo": "A PROVA EM PARIS",
      "arquivo": "panteao.jpg",
      "foco_em": "bola",
      "credito": "Foto: Wikimedia Commons (CC BY 2.0)",
      "revelacao": "onze",
      "elementos": [
        {"tipo": "tag", "texto": "PARIS · 1851", "em": "paris", "x": 80, "y": 900}
      ]
    }
  ]
}
```

## Comandos na ordem das portas

1. **Porta do roteiro (antes de gastar voz):**
   `python scripts/porta_roteiro.py <EP>/03-roteiro.json --minutos 10 --estilo explicativo`
2. **Narração (estimar antes, depois rodar com OK):**
   `python motor/explicativo/narrar.py --ep <EP> --estimar`
   `python motor/explicativo/narrar.py --ep <EP> --ok-creditos`
3. **Porta de mídia e âncoras (antes de montar/renderizar):**
   `python scripts/porta_midia.py --cenas <EP>/06-mapa-de-cenas.json --palavras <EP>/voz/palavras.json --assets <EP>/video/assets --estilo explicativo --gerar-pranchas <EP>/revisao/pranchas`
4. **Gerar composições HyperFrames + Mixagem -16 LUFS:**
   `python motor/explicativo/gen.py --ep <EP>`
   `python motor/explicativo/mix.py --ep <EP>`
5. **Checar HyperFrames, gerar folha de aprovação, renderizar e passar portas finais:**
   `npx hyperframes check <EP>/video`
   `python scripts/portas.py <EP>/video.mp4 --alvo 600 --fundo-escuro --projeto <EP>/video`
