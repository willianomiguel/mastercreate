# IntegraTube · Live 29/11 — versão SPLIT SCREEN

Recut do mesmo áudio (97 s) no formato de **tela dividida** que você pediu, usando o `222.mp4` como referência de linguagem — mas com acabamento, tipografia e motion bem acima.

## Entregas

| arquivo | uso |
| --- | --- |
| `integratube-live-split-1080.mp4` | master 1080×1920 · 30 fps (69,6 MB) |
| `integratube-live-split-whatsapp-720.mp4` | versão leve pro grupo 720×1280 (12,8 MB) |

## A mecânica da tela dividida

- **3 estados de layout** que se alternam no ritmo da fala:
  - **full** — vídeo em tela cheia (gancho, punchlines, CTA final)
  - **split** — palco gráfico em cima (900 px) + rosto embaixo (1020 px)
  - **graphic** — vídeo sai de cena, tela 100% motion (Black Friday)
- A transição assinatura: o vídeo **desliza** para a faixa de baixo enquanto o palco entra por cima (0,6 s, `power3.inOut`), com as legendas subindo junto.
- O rosto é reenquadrado por `object-position` para nunca cortar o queixo na faixa.

## As 18 cenas (todas com timing na fala)

| tempo | cena |
| --- | --- |
| 0–3,4 | **Gancho** "VEM AÍ" em card de vidro |
| 3,5–7,5 | **Calendário**: 29 gigante + NOV + DOMINGO + 18:00 |
| 7,6–13,4 | **Live especial** / encontro comigo |
| 13,5–18,3 | **Pipeline** com 4 telas reais do produto: Roteiro → Cortes → Descrição → Thumbnail |
| 18,4–22,1 | **Logo animado** INTE⚡GRA / TUBE com o raio entrando com glow |
| 22,2–27,8 | **Black Friday** full graphic, com varredura de luz e "OFICIAL" |
| 27,9–32,5 | **Etiqueta de preço** vermelha balançando |
| 32,6–38,8 | **Hero** 5%? → 10%? riscado → "VAI SER MUITO MAIS QUE ISSO" |
| 38,9–44,6 | **Leque 3D** com telas do produto |
| 44,7–54,4 | **Grade de recursos** + selo "MUITA COISA NOVA VINDO" |
| 54,5–59,4 | **Barras** + PODER / + VÍDEOS / − CUSTO (a de custo encolhe) |
| 63,1–68,1 | **Chat**: bolhas com o link caindo no grupo |
| 68,1–71,9 | **Card YouTube**: thumbnail real + play |
| 72,0–76,5 | **Faixa diagonal** MEGA DESCONTO |
| 76,5–82,5 | **Hero 2**: A MELHOR FERRAMENTA → DISPARADO → NENHUMA CHEGA PERTO |
| 82,6–88,7 | **Roadmap**: V2 + barra de atualização |
| 88,8–92,9 | **Cupom** picotado BLACK FRIDAY |
| 93,0–97,0 | **CTA final**: TE ESPERO LÁ + mascote |

## O que está melhor que o exemplo

- **Tipografia de verdade**: Raleway 800/900 no lugar de texto fino; hierarquia clara (kicker mono → título → detalhe).
- **Telas reais do IntegraTube** em vez de mockups genéricos.
- **Legendas karaokê** com pílula vermelha na palavra falada e tamanho automático (nunca quebra linha nem estoura a margem).
- **Ritmo**: 18 cenas sincronizadas na fala, alternando full/split/graphic pra não cansar.
- **Consistência de marca**: `#ff2040`, fundo `#0c0e13`, Raleway + JetBrains Mono, raio e mascote oficiais.
- **Acabamento de vídeo**: upscale Lanczos + CAS, curva S, correção de cor, grão, punch-ins e áudio a −14 LUFS.

## Como ajustar

```bash
cd "C:/Users/Anon/orca/workspaces/MASTER CREATE/leatherback/videos/integratube-live-29-11-split"
python build.py                      # regera cenas, HTML e timeline
npx hyperframes render public --skill=talking-head-recut -o output.mp4 --fps 30
```

- Cenas, textos e tempos: lista `SCENES` em `build.py`.
- Transições de layout: lista `TRANS`.
- Design: bloco `CSS` em `build.py`.
- Legendas: `words.json` + `build_lines()`.
