# Guia Definitivo de Fontes Externas de Modelos 3D & SVG (`acervo/FONTES.md`)

Este documento ensina **exatamente onde buscar, baixar e converter modelos 3D gratuitos da internet** para usar direto no motor C# GPU Skia (`ModelKit3D.cs`), **sem modelar vértices na mão e sem gastar créditos pagos**.

> **Regra de ouro da IA ao criar qualquer cena:**
> 1. Primeiro consulte o que já está no disco: `python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" consultar <termo>`
> 2. Se não existir localmente, **busque nas fontes gratuitas indexadas abaixo** com `buscar-online` (consulta em milissegundos no cache local `acervo/cache_indices/`).
> 3. Baixe e normalize automaticamente para `.m3d.json` com `baixar-modelo`.
> 4. Só parta para `MeshBuilder` / `RigNode` paramétrico se precisar de animação mecânica articulada sob medida ou se o objeto for ultra-específico.

---

## 1. Mapa das 6 Fontes Primárias (100% Gratuitas, Sem API Key, Verificadas)

Todas as 6 fontes abaixo já estão **integradas e indexadas automaticamente** pelo [`scripts/acervo_cli.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/acervo_cli.py) + [`scripts/gltf_importer.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/gltf_importer.py) (e catalogadas em [`acervo/fontes_externas.json`](file:///D:/Desktop/MASTER%20CREATE/acervo/fontes_externas.json)):

| ID na CLI | Fonte Real / Repositório | Qtd. Verificada | Licença | Estilo & Quando Escolher | Peso / Observação Técnica |
|---|---|---|---|---|---|
| **`kenney`** | **[shorepine/kenney](https://github.com/shorepine/kenney)** (49 kits 3D oficiais do Kenney.nl) | **4.812 `.glb`** | **CC0 1.0** (Domínio Público) | **Escolha nº 1** para carros, trens, aviões, navios, foguetes modulares, prédios, ruas, móveis, piratas, armas sci-fi e natureza geométrica | Low-poly limpo (100–2.500 tris). O importador busca automaticamente a textura externa `Textures/colormap.png` e preserva pivôs de rodas/spoilers! |
| **`quaternius`** | **[trebeljahr/quaternius-showcase](https://github.com/trebeljahr/quaternius-showcase)** (32 packs Quaternius) | **1.545 `.glb`** | **CC0 1.0** (conferido em `LICENSES.md`) | **Escolha nº 1** para animais (raposa, lobo, cavalo, vaca), dinossauros, peixes, mechs, monstros, cyberpunk, medieval e personagens estilizados | Low-poly expressivo (300–3.000 tris). Modelos com esqueleto (`skin`) são extraídos em pose base com `baseColorFactor` sRGB corrigido. |
| **`toxsam`** | **[ToxSam/open-source-3D-assets](https://github.com/ToxSam/open-source-3D-assets)** (Polygonal Mind CC0) | **991 `.glb`** | **CC0 1.0** | Props de parque, cenários urbanos/fantasia, estandes retrô, itens medievais e objetos estilizados cel-shaded | Leve (200–2.500 tris). O importador remove automaticamente materiais auxiliares `BlackOutline` (casca invertida) para manter o contorno limpo do `ModelKit3D`. |
| **`nasa`** | **[nasa/NASA-3D-Resources](https://github.com/nasa/NASA-3D-Resources)** (Acervo Oficial NASA) | **257 `.glb/.gltf`** (+ `.obj/.stl`) | **Domínio Público NASA** (uso comercial/editorial livre; não sugerir endosso da NASA) | **Insubstituível** para ciência e espaço real: helicóptero Ingenuity, Hubble, JWST, Saturn V, Módulo Lunar Apollo, rovers, satélites e asteroides | Malhas densas (3k–100k tris) com compressão **Draco (`KHR_draco_mesh_compression`)** e WebP embutido — nosso importador decodifica Draco via `DracoPy` e dizima com `--max-faces 750..1000`. |
| **`polyhaven`** | **[Poly Haven API](https://api.polyhaven.com/assets?t=models)** (`api.polyhaven.com`) | **522 `.gltf`** | **CC0 1.0** | Objetos realistas industriais, barris, ferramentas, móveis, câmeras, pedras, árvores e alimentos | Alta densidade — a CLI puxa automaticamente o pacote leve `1k` (`.gltf` + `.bin` + `.jpg`) e dizima via Vertex Clustering para `--max-faces 600..900`. |
| **`bootstrap_svg`** | **[twbs/icons](https://github.com/twbs/icons)** (Bootstrap Icons preenchidos) | **2.078 `.svg`** | **MIT** | Ícones, logotipos, setas, engrenagens, foguetes, ferramentas e diagramas extrudados instantaneamente em sólido 3D | Ultra leve (50–400 faces). Sempre prefira nomes terminados em **`-fill`** (contorno fechado sólido ideal para extrusão `svg-para-3d`). |

**Total pronto sem API key:** **10.205 modelos e ícones** pesquisáveis offline após a primeira indexação!

---

## 2. Comandos Prontos para o Agente (Passo a Passo)

### Passo 1 — Consultar o acervo local (sempre antes de baixar)
```bash
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" consultar <termo>
```

### Passo 2 — Buscar nas 6 fontes da internet (cache local rápido)
```bash
# Busca em todas as fontes ao mesmo tempo:
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online <termo_em_ingles> --limite 15

# Filtrando por uma fonte específica:
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online "ambulance" --fonte kenney
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online "dinosaur" --fonte quaternius
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online "hubble" --fonte nasa
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online "chair" --fonte polyhaven
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online "lightning-charge-fill" --fonte bootstrap_svg

# Forçar atualização do índice da internet (o cache expira sozinho a cada 7 dias):
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online rocket --atualizar
```
> **Dica de busca:** os repositórios internacionais usam termos em **inglês** (`car`, `truck`, `plane`, `helicopter`, `ship`, `rocket`, `satellite`, `tree`, `house`, `building`, `robot`, `fox`, `shark`, `gear`, `barrel`, `microscope`). O JSON retornado por `buscar-online` já traz o campo pronto `"comando_baixar"`.

### Passo 3 — Baixar, converter e catalogar em 1 linha (`baixar-modelo`)
```bash
# Exemplo Kenney (veículo com textura externa + pivôs):
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo kenney "3d/car/sedan-sports.glb" --nome kenney_sedan_sports --categoria veiculos --altura 1.0 --max-faces 900

# Exemplo Quaternius (animal CC0):
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo quaternius "public/glb/animals_pack/Fox.glb" --nome quaternius_raposa --categoria personagens --altura 1.1 --max-faces 900

# Exemplo NASA (Draco .glb dizimado para ~850 faces):
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo nasa "3D Models/Ingenuity Mars Helicopter/Ingenuity Mars Helicopter.glb" --nome nasa_ingenuity --categoria veiculos --altura 1.2 --max-faces 900

# Exemplo Poly Haven (.gltf 1k + .bin + .jpg dizimado):
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo polyhaven "Barrel_02" --nome polyhaven_barril --categoria objetos --altura 1.0 --max-faces 600

# Exemplo Bootstrap SVG -> Sólido 3D extrudado:
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo bootstrap_svg "rocket-takeoff-fill" --nome svg_foguete_icone --categoria engenharia --altura 1.1 --profundidade 0.22
```

### Passo 4 — Importar qualquer `.glb` / `.gltf` / `.obj` / `.svg` avulso (URL direta ou disco)
```bash
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" importar-glb "https://exemplo.com/modelo.glb" --nome meu_modelo --categoria objetos --altura 1.2 --max-faces 800
```
- **Para preservar as cores originais do modelo da internet:** padrão (`role: "raw"`, `cor: "#RRGGBB"`). Ele ainda recebe iluminação Lambertiana, sombra projetada e contorno `CelOutline`/`BlueprintWire` do `WorldTheme` do vídeo!
- **Para recolorir 100% na paleta do `WorldTheme` (look técnico/CAD):** adicione `--tematico`.

### Passo 5 — Usar em 1 linha no C# GPU (`ShowhowEngine.cs` + `ModelKit3D.cs`)
```csharp
var carro = MeshAssetIO.LoadM3dJson(@"D:\Desktop\MASTER CREATE\acervo\modelos\veiculos\kenney_sedan_sports.m3d.json");
carro.Position = new V3(0, 0, 0);
carro.RotYDeg = -30;
batch.SubmitRig(carro, theme, Mat4.Identity);
```

---

## 3. Guia Rápido de Escolha por Assunto do Vídeo

| O que o roteiro pediu | Fonte recomendada | Termos de busca sugeridos | Observação para Painter's Algorithm |
|---|---|---|---|
| **Carros, caminhões, ambulância, ônibus, trem, navio, avião** | `kenney` | `sedan`, `truck`, `ambulance`, `train`, `ship`, `plane` | Já vem em blocos low-poly perfeitos (`--max-faces 800..1000`). |
| **Foguetes, sondas, satélites, rovers, telescópios reais** | `nasa` (real) ou `kenney` (estilizado) | `ingenuity`, `hubble`, `jwst`, `apollo`, `saturn`, `rocket` | Para `nasa`, use `--max-faces 800..1200` para manter `150+ fps`. |
| **Animais, dinossauros, criaturas, cavaleiros, mechs** | `quaternius` | `fox`, `wolf`, `trex`, `triceratops`, `mech`, `knight`, `shark` | Excelente leitura de silhueta em câmera orbital 3/4. |
| **Prédios, casas, árvores, cidade, móveis de parque** | `kenney` ou `toxsam` | `building`, `skyscraper`, `tree`, `bench`, `lamp`, `bridge` | Combine peças modulares com `RigNode` para montar bairros inteiros em segundos. |
| **Objetos cotidianos / oficina / indústria realista** | `polyhaven` ou `kenney` | `barrel`, `chair`, `wrench`, `camera`, `crate`, `table` | Em `polyhaven`, deixe a CLI puxar o `1k` + `--max-faces 600..800`. |
| **Ícones 3D para infográficos, pílulas e símbolos** | `bootstrap_svg` | `rocket-takeoff-fill`, `lightning-fill`, `gear-fill`, `cpu-fill`, `globe` | Adicione `--tematico` (padrão no `svg-para-3d`) para herdar a cor exata do `WorldTheme`. |

---

## 4. Fontes Secundárias (Quando precisar de algo raríssimo fora das 6 principais)

1. **Poly Pizza (`https://api.poly.pizza/v1.1`, ~10.700+ modelos low-poly `.glb`):**
   - Mistura **CC0** e **CC-BY 4.0** (se usar CC-BY, creditar o autor na descrição do vídeo). Exige chave gratuita de conta em `poly.pizza/settings/api`.
2. **Smithsonian Open Access 3D (`https://3d.si.edu`, CC0 1.0):**
   - Escaneamentos de museu (fósseis, esqueletos de mamute/dinossauro, cápsula Apollo 11, artefatos históricos) para download em `.glb` e conversão direta via `importar-glb --max-faces 1000`.
3. **3D Valley (`https://3dvalley.com`, ~9.840 `.glb` CC0) e Grab3D (`https://grab3d.com`, ~2.506 `.glb` CC0):**
   - Portais web com downloads diretos `.glb` em escala métrica real (`1 unidade = 1 metro`) — baixe e rode `importar-glb`.

---

## 5. Limites Técnicos do Motor Skia Painter's Algorithm (Por que normalizamos)

O `ShowhowEngine.cs` / `ModelKit3D.cs` ordena polígonos na GPU via **Painter's Algorithm + Backface Culling**, entregando `150–200+ fps` em `1080p60 4× MSAA` sem shader complexo:
- **Orçamento ideal por modelo:** `150 a 900 faces` (modelos pesados como NASA/Poly Haven devem ser dizimados com `--max-faces 700..1000`).
- **Altura normalizada padrão:** `y = 0` na base do chão, centro `XZ = (0, 0)`, altura `1.0 m` (ajuste na cena apenas com `rig.Scale`!).
- **Validação visual obrigatória:** após importar qualquer modelo novo da internet, gere 1 frame/prancha PNG e inspecione visualmente antes de fechar a cena para garantir que não houve rosto invertido ou escala torta.
