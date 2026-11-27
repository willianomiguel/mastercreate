# IntegraTube · Live 29/11 — recut com motion graphics

Recut do vídeo original (`WhatsApp Video 2026-11-24 at 22.40.58.mp4`, 480×848, 97 s) com identidade visual do IntegraTube.

## Entregas

| arquivo | uso |
| --- | --- |
| `integratube-live-29-11-1080.mp4` | master 1080×1920 · 30 fps · ~7,9 Mbps (91 MB) |
| `integratube-live-29-11-whatsapp-720.mp4` | versão leve p/ grupo 720×1280 · ~1,2 Mbps (15 MB) |

## O que foi feito

**Imagem**
- Upscale 480×848 → 1080×1920 com Lanczos + CAS (contrast adaptive sharpening) para recuperar microcontraste.
- Grade: curva S, +contraste, +saturação, correção do cast roxo, vinheta suave.
- Grão temporal leve para disfarçar a suavidade do upscale.
- Drift de 1.04× no enquadramento + 3 punch-ins sincronizados com as falas de impacto.

**Áudio**
- High-pass 80 Hz, normalização `loudnorm` para −14 LUFS / −1,5 dBTP (padrão de redes).
- Áudio preservado do original (sem dublagem, sem música por cima da voz).

**Motion (18 cards + legendas karaokê)**
- HUD fixo: marca INTEGRA⚡TUBE, "LIVE ESPECIAL · 29 NOV", chip 18H e barra de progresso.
- 15 cards de informação no topo (fora do rosto) em vidro escuro com acento vermelho da marca.
- 3 momentos "hero" com escurecimento do vídeo e tipografia gigante: `5%? / 10%? → VAI SER MUITO MAIS`, `A MELHOR FERRAMENTA → DISPARADO → NENHUMA CHEGA PERTO`, e o CTA final `TE ESPERO LÁ` com o mascote.
- Card de 3 linhas (`+ PODER DE CRIAÇÃO`, `+ MAIS VÍDEOS`, `− MUITO MENOS CUSTO`) com entrada sincronizada palavra por palavra.
- Legendas palavra-a-palavra (84 linhas) com pílula vermelha na palavra falada; tamanho automático para nunca quebrar linha.

## Identidade usada

Extraída do próprio produto (`integratube-frontend`):
- `--p-brand-500: #ff2040`, `#ff5566`, glow `rgba(255,32,64,.55)`
- fundo `#0c0e13`, superfície `#14171f`, texto `#f7f8fb`, secundário `#c9ced9`
- fontes Raleway (títulos) e JetBrains Mono (rótulos), iguais às da landing
- raio/bolt do logo em SVG + mascote oficial (`mascote/sucesso.webp`)

## Como refazer / ajustar

```bash
cd "C:/Users/Anon/orca/workspaces/MASTER CREATE/leatherback/videos/integratube-live-29-11"
python build.py                     # regera cards + index.html + legendas
npx hyperframes render public --skill=talking-head-recut -o output.mp4 --fps 30
```

- Textos e tempos dos cards: lista `CARDS` em `build.py`.
- Legendas: `words.json` + agrupamento em `build_lines()`.
- Design: bloco CSS dentro do template `INDEX` em `build.py`.
- Vídeo-base tratado: `public/input-video.mp4` (recriável pelo comando no histórico do projeto).
