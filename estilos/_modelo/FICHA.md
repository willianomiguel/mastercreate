# Ficha do estilo: <nome>

Feita na Etapa 0 antes de qualquer vídeo num estilo novo. Cada número diz explicitamente se foi **medido** na régua ou **decidido** por nós após teste.

## 1. Régua
- Link, canal, duração, views, data da medição e caminho dos quadros/legendas extraídos.

## 2. Formato, duração e pesquisa
- Proporção (`16:9` ou `9:16`) e duração alvo (curto ou longo de 10–20+ min).
- **Janela de palavras/min para `porta_roteiro.py`:** `ppm_medido_regua`, `ppm_alvo`, `ppm_min` e `ppm_max` (descontando tela final).
- **Densidade de pesquisa:** mínimo de fatos confirmados com fonte por minuto (padrão: `2 a 3 fatos/min`).

## 3. Narração
- Voz oficial (padrão: Marcelo Costa, ElevenLabs `with-timestamps`), tom, % do tempo com fala, política de respiros e números 100% por extenso.

## 4. Roteiro e Fio
- Linha do tempo medida na régua (gancho, perguntas/aposta, laço aberto, viradas, respostas, fecho).
- Regra de ponte causal entre blocos, limite de números por bloco (padrão: `≤ 2`) e notas mínimas na Porta 1 (`nota_gancho ≥ 8`, `nota_video ≥ 8`, `nota_fluxo ≥ 8`, `anti_ia ≥ 35/50`).

## 5. Visual: mistura e mídia
| Formato | Parte (%) | Quando entra | Fonte (` HyperFrames` / `get-brolls` / `Flow`) |
|---|---|---|---|

- Uso do `get-brolls` (válido tanto para vídeos curtos quanto longos) e regra de lotes separados no Flow (`bg_*`, `ob_*`, `ilu_*`) + recorte adaptativo (`recortar_objeto.py`).

## 6. Ritmo e janelas de cena
- Duração mínima e teto máximo por cena (`--max-cena` em `porta_midia.py`), mudança visual a cada N s e frequência de volta ao plano geral.

## 7. Motion
- Movimento interno obrigatório que ocupa área em toda cena (proibido zoom lento em diagrama estático), beats por palavra exata dentro da janela `[ini, fim]` da cena e transições com causa.

## 8. Look
- Fundo (indicar se exige `--fundo-escuro` na Porta 3), paleta com significado fixo, fontes com `@font-face` local e regras de área segura.

## 9. Música e efeitos
- **Regime da trilha:** `1 faixa contínua com loop seguro` (`mix.py`, ex.: explicativo) **ou** `climas por ato` (ex.: cartoon, `≥ 4 climas`).
- Alvo de mixagem (`-16 LUFS` voz, `-33 LUFS` música, pico `< -1 dBFS`) e onde a música silencia.

## 10. Custo
- Estimativa de créditos pagos por minuto de vídeo e o que roda local/grátis.

## 11. Portas específicas do estilo
- Parâmetros exatos passados para [`porta_roteiro.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_roteiro.py), [`porta_midia.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/porta_midia.py) e [`portas.py`](file:///D:/Desktop/MASTER%20CREATE/scripts/portas.py), somados às regras gerais do [`SKILL.md`](file:///D:/Desktop/MASTER%20CREATE/.agents/skills/willedit/SKILL.md).

## 12. Não copiar
- Tema, frases exatas, títulos, analogias, exemplos, imagens de arquivo e identidade visual/marca do canal-régua.
