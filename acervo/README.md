# Acervo Reutilizável, Fontes Externas CC0 & Motor Anti-Mesmice (`D:\Desktop\MASTER CREATE\acervo\`)

> **Quer puxar modelos prontos da internet sem modelar na mão?** Leia [`acervo/FONTES.md`](file:///D:/Desktop/MASTER%20CREATE/acervo/FONTES.md) (10.205 modelos `.glb`/`.gltf` e ícones `.svg` CC0 / Domínio Público / MIT já indexados e prontos via CLI).

## Regra de Ouro antes de criar qualquer cena 3D

1. **Consultar o catálogo local em milissegundos:**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" consultar <termo>
   ```
2. **Não achou no disco? Buscar nas 6 fontes gratuitas da internet (cache local offline após 1ª busca):**
   ```bash
   python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" buscar-online <termo_ingles> --limite 15
   python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" baixar-modelo <fonte> "<id_ou_caminho>" --nome <id> --categoria <cat> --max-faces 850
   ```
   Fontes integradas sem API key: `kenney` (4.812 CC0), `quaternius` (1.545 CC0), `toxsam` (991 CC0), `nasa` (257+ Domínio Público), `polyhaven` (522 CC0), `bootstrap_svg` (2.078 SVGs MIT -> 3D).
3. **Regra de Decisão (Puxar Local -> Baixar da Internet -> Kitbashing -> Gerar):**
   - **Puxar do Acervo / Baixar Online:** Carregue qualquer `.m3d.json` com `MeshAssetIO.LoadM3dJson(...)` (ou `AcervoRigs.*`) e passe pelo `WorldTheme` do vídeo atual (iluminação, sombra, piso e contorno `CelOutline`/`BlueprintWire` se adaptam automaticamente).
   - **Importar `.glb`/`.gltf`/`.obj`/`.svg` avulso (disco ou URL):**
     - `python scripts/acervo_cli.py importar-glb <arquivo_ou_url.glb> --nome id --categoria <cat> --max-faces 850`
     - `python scripts/acervo_cli.py importar-obj modelo.obj --nome id --categoria <cat> --max-faces 800`
     - `python scripts/acervo_cli.py svg-para-3d arquivo.svg --nome id --categoria <cat>`
   - **Kitbashing:** Combine peças/pivôs (`RigNode.AddChild(...)`) ou misture um `.glb` importado da internet com um rotor/roda/engrenagem paramétrica de `MeshBuilder`.
   - **Validação obrigatória:** sempre confira 1 frame/prancha PNG antes de fechar a cena.

## Motor Anti-Mesmice (Nunca repetir a cara de dois vídeos seguidos)

Antes de iniciar um vídeo novo:
```bash
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" sugerir-visual
```
O seletor consulta [`historico_uso.json`](file:///D:/Desktop/MASTER%20CREATE/acervo/historico_uso.json) e escolhe um tema inédito entre os 6 Mundos (`blueprint_claro`, `maquete_editorial`, `industrial_forja`, `oceano_abissal`, `cosmos_deep`, `estudio_pastel`), variando fundo, piso 3D (`MillimeterPaper`, `PedestalDisc`, `TerrainLowPoly`, `WaterWaves`, `Grid`, `CleanShadowPlane`), estilo de malha (`LambertClean`, `CelOutline`, `BlueprintWire`, `FlatEditorial`) e preset de câmera.

Ao finalizar o vídeo, registre o uso:
```bash
python "D:/Desktop/MASTER CREATE/scripts/acervo_cli.py" registrar-uso --episodio <nome> --tema <id> --modelos <m1,m2>
```
