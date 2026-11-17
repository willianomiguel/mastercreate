# Linguagem das cenas (`cenas.json`)

Coordenadas em `1920x1080` (mantenha textos, balões e selos na área segura `x: 96..1824`, `y: 72..990`).

## Regra estrita de âncoras (auditada por `porta_midia.py`)
Tudo se ancora em palavras da narração, mas **sempre preso à janela `[ini, fim]` da própria cena**:
- `"em": "gruda"` casa a **palavra inteira normalizada** `"gruda"` dentro de `[ini, fim]` daquela cena (nunca casa prefixo como `"gru"` nem busca no áudio inteiro de 10 minutos).
- `"gruda+0.2"` desloca `+0.2 s` a partir da palavra na cena; `"~1.2"` é relativo ao início da cena.
- Âncora que não existe dentro da janela da própria cena é **erro bloqueante** em [`scripts/porta_midia.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_midia.py).

## Cena
`{"id","de","ini","fim","trans","dir","fundo","cam","clima","itens":[...],"acoes":[...]}`
- `de`: trecho exato em que a cena começa (a 1ª cena começa em `0`). Cenas em ordem contínua; buraco `> 0.15 s` reprova na porta. Nenhuma cena pode passar de `8.0 s` (inclusive após inserir respiros na edição).
- `trans`: `corte` (padrão, a maioria), `whip` (mudança de lugar ou tempo; `dir` `1` ou `-1`), `empurra`, `iris`, `queda`. Máximo 1 transição diferente de corte a cada 4 cenas.
- `fundo`: `{"img":"bg_x"}` (16:9 íntegro em `assets/`), `{"video":"bg_x"}` (clipe `<video>` em `.clip` com `data-start`, `data-duration`, `muted playsinline preload="auto"`), `{"cor":"#..","oval":"#.."}` (ideias, close e detalhe), ou `{"cor":"#fbf7ec"}` para letra digitada.
- `cam`: `push`, `pull`, `pan_d`, `pan_e`, `zoom` (mais forte), `fixo` (só em texto digitado). **Importante no DOM:** não misture `transform: translate(...)` no CSS com GSAP no mesmo nó (use wrapper ou `xPercent`/`yPercent` no GSAP).
- `amb` (som de ambiente dali em diante): `sala guerra plateia selva rua nenhum`.
- `clima` (muda a trilha dali em diante): `curioso guerra virada triunfo alivio fim tensao triste silencio`. `silencio` zera a música antes de piada seca ou revelação.

## Itens (a ordem da lista é a ordem de desenho Z)
- **Ator:** `{"t":"ator","id":"a","ficha":"coover","plano":"medio","x":620,"exp":"feliz","pose":"mostra","olha":0.8,"entra":"anda","de_x":-240,"passo":0.3,"em":"~0.1","segura":{"d":{"img":"ob_x","w":60,"cy":0.7}}}`
  - `plano`: `geral` (corpo pequeno), `conjunto`, `medio` (cintura), `americano`, `close` (cabeça), `detalhe`. **Proibido plano de costas** (cabeça vira disco liso). `esc` e `pes` ajustam escala/chão.
  - `exp`: `neutro serio feliz riso surpresa medo panico raiva triste duvida esperto pensando morto`.
  - `pose`: `comer frente palma empurra puxa carrega celular nuca barriga bracos_baixos neutro cintura aponta_d aponta_e alto_d alto_e celebra abre ombros panico cabeca queixo orelha mostra mostra_e dois joga pinga acena dedo_d cruza escreve levanta`. `_d` = mão direita da tela.
  - `olha`: `-1` a `1` (dois atores em cena devem se olhar).
  - `entra`: `corre` (de `de_x`), `anda` (de `de_x`; ~900 px cabem em ~1,5 s), `sobe`, `cai`, `pop`, `desliza_e`, `desliza_d`.
  - `segura`: objeto `ob_*` na mão `e` ou `d`, `w` (40 a 90), `cy` (0 topo, 1 base) — **nunca cobrindo o rosto**.
- **Objeto:** `{"t":"obj","id":"c1t","img":"ob_x","x":960,"y":520,"w":560,"em":"cola","entra":"pop","rot":8,"gira":360}`. `x,y` = centro; IDs únicos no vídeo inteiro (comece pelo `id` da cena). Todo `ob_x.png` precisa ter sido recortado por [`scripts/recortar_objeto.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/recortar_objeto.py) com canal alfa limpo.
- **Balão sincronizado:** `{"t":"balao","quem":"a","fala":"não serve pra nada.","tam":80,"chars":14,"lado":"d","ate":"..."}`. `fala` deve ser trecho exato da narração naquela cena; fora da narração use `"txt"` + `"em"`. `tam` entre `66` e `96`.
- **Texto digitado:** `{"t":"digita","fala":"Por funcionar bem demais.","x":170,"y":450,"tam":130,"chars":30,"cor":"#111"}` (trecho exato da narração na cena).
- **Letreiro grande:** `{"t":"placa","txt":"1942","tam":330,"cor":"#f5ecd4","x":0,"y":-130,"em":"mil"}` (`x,y` deslocam do centro; repare que a âncora na fala está por extenso: `"mil"`).
- **Etiqueta / selo:** `{"t":"selo","txt":"Harry Coover","x":1090,"y":300,"tam":80,"em":"harry","rot":-3,"fundo":"#fff","cor":"#111","ate":"..."}` (obrigatório na 1ª menção de pessoa nomeada).
- **Marca na cabeça:** `{"t":"marca","tipo":"suor","quem":"a","em":"..."}` (`suor exclama interroga raiva ideia estrelas`).
- **Pensamento:** `{"t":"pensa","quem":"a","img":"ob_x","em":"...","w":520,"lado":"d"}` ou `"txt"`.
- **Multidão:** `{"t":"multidao","id":"pl","filas":4,"y":1060,"esc":0.95,"tom":"#6d6d72"}` (`tom` hex de 6 dígitos); reage com `{"quem":"pl","faz":"pula"}`.
- **Efeito:** `{"t":"fx","tipo":"linhas","x":960,"y":520,"cor":"#a44e22","em":"cola","dura":1.4}` (outros: `gota`, `faiscas`, `spray`, `fumaca`, `poeira`).
- **Risco à mão:** `{"t":"risco","d":"M100,100 C..","em":"demais","dur":0.3,"cor":"#d0342c","w":12}`.
- **Painéis de quadrinho:** `{"t":"painel","id":"c11p2","em":"...","pol":[[640,0],[1280,0],[1240,1080],[600,1080]],"vem":"c","dx":0,"fundo":{...},"cam":"push","itens":[...],"acoes":[...]}` (`dx`: `-640` esq, `640` dir; `vem`: `e d c b`).

## Ações (`acoes`)
- **Ator:** `{"em":"...","quem":"a","pose":"..","exp":"..","olha":0.5,"faz":"pula"}`; `faz`: `pula treme encolhe solta inclina anda corre come ri nega sim dupla suspira tonto danca desanima anima cochila palmas acena discute escreve digita bate_na_mesa cai levanta senta sobe`. Nascer sentado: `"sentado": 1` com a mesa desenhada depois dele. **Todo personagem em cena faz alguma ação: proibido ficar estático só no zoom.**
- **Objeto:** `{"em":"...","obj":"c1t","faz":"joga","dx":500,"dy":-300}`; `faz`: `some cai joga treme balanca pulsa move arco mostra`.
- **Câmera:** `{"em":"...","cam":"soco","e":1.08}` ou `{"cam":"treme","dura":0.4,"a":12}`.
- **Som avulso:** `{"em":"...","som":"dinheiro","g":0.7}` (`passos pisada gota estalo spray lixeira dinheiro torcida helicoptero roupa chocalho pop ping chime sparkle whoosh whoosh-short whoosh-cinematic impact-bass-1 impact-bass-2 click click-soft key-press typing notification error riser glitch-1`).

## Ativos visuais e variedade
- Gere `bg_*`, `ob_*` e `ilu_*` em lotes separados, recorte `ob_*.png` com `scripts/recortar_objeto.py` e valide tudo em `scripts/porta_midia.py` antes do render.
- Em vídeo longo, nunca repita a mesma pose/ação em cenas seguidas. Ator escalado (`esc` 4 a 8) sobre cenário menor resolve escala gigante sem depender de imagem estática.
