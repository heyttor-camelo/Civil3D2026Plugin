# Contexto do módulo QTO (handoff de 16/11/2026)

> Cópia do handoff que o Heyvid preparou antes de levar o QTO para o Claude. O código já avançou
> depois disto (QTO 0.18+: painel `C3DQTO`, `QTOTODOS`, tolerância ajustável; ver `CHANGELOG.md`),
> então números de versão e comandos abaixo podem estar desatualizados. O que continua valendo são as
> regras de "não regredir": valores exportados certos acima de tudo; "OK <= 5%" é só consistência
> interna; filtro pelo handle do corredor; reparo conservador LT/RT do New Jersey (v0.16); nunca voltar a
> correção geométrica larga da v0.15; arquivo `.FOR` de fórmulas SEM GUID; espessuras Pave1/2/3 a
> confirmar com ele antes de mudar.

---

# HANDOFF TÉCNICO — CIVIL 3D 2026 / QTO

**Exportado em:** 2026-11-16  
**Objetivo:** permitir continuar e finalizar o módulo QTO no Claude sem perder o contexto técnico, decisões, testes e problemas já resolvidos.

> **LEIA PRIMEIRO:** o arquivo de código atualmente considerado base é `QTO.cs` **v0.16**. O arquivo de fórmulas correto para continuar os testes é `config/QTO_GERAL_REV4_FORMULAS_SEM_GUID.for`. **NÃO usar** o antigo `QTO_GERAL_REV4_FORMULAS_CORRIGIDO.for` com hashes/GUIDs embutidos no `FormulaText`; isso reintroduziu erro de fórmula.

---

## 1. Ambiente e arquitetura obrigatórios

O usuário trabalha com:

- Civil 3D **2026.2**, build 13.8.1516.0.
- Visual Studio 2022.
- `.NET 8`, target `net8.0-windows`.
- plataforma `x64`.
- uma única DLL: **`Civil3D2026Plugin.dll`**.
- build usual: `dotnet build -c Debug -p:Platform=x64`.

O QTO **não é projeto separado**. Ele deve continuar como módulo dentro do projeto mestre `Civil3D2026Plugin`.

Regras arquiteturais que não devem ser quebradas:

- não criar segunda DLL Civil 3D;
- não criar segundo `ExtensionApplication`;
- não criar solution/projeto paralelo para o QTO;
- para atualizações normais do QTO, entregar **somente um `QTO.cs` de substituição**;
- mexer no `.csproj` somente se realmente indispensável;
- manter `net8.0-windows`, x64 e referências Autodesk/Civil existentes;
- manter aliases já usados no projeto para conflitos como `Application`, `Color`, `Exception` etc.;
- o ciclo de teste é: alterar `QTO.cs` → compilar → fechar Civil → abrir Civil → `NETLOAD` da mesma DLL.

O usuário prefere código pronto para substituir, sem instruções vagas do tipo “adicione isso em algum lugar”.

---

## 2. Comandos do módulo QTO

No estado atual o banner mostra:

```text
QTO v0.16
QTOESTUDO | QTOGEOTESTE | QTOHELP | TESTEQTO
```

O comando principal em evolução é `QTOESTUDO`.

Fluxo atual:

1. usuário seleciona um `Corridor`;
2. seleciona um `Alignment` de referência;
3. informa intervalo de estacas, normalmente 20 m;
4. a rotina chama `QTOUtility.GenerateXMLReport()` para:
   - Alignment inteiro;
   - DrawingExtent;
   - cada intervalo de estacas;
5. lê o XML Detailed Report;
6. filtra pelo Corridor selecionado;
7. soma por Pay Item;
8. compara intervalos × total do Alignment × DrawingExtent;
9. gera memória XLSX + CSVs + resumo TXT + XMLs.

---

## 3. Estratégia de cálculo já validada

### 3.1. Por que não usar engine geométrica própria como padrão

Foi testada geometria direta via:

- `BaselineRegion.AppliedAssemblies`;
- `AppliedAssembly.GetLinksByCode(...)`;
- `CalculatedPoint.StationOffsetElevationToBaseline`;
- `Alignment.PointLocation`;
- `Baseline.MainBaselineFeatureLines`;
- `CorridorFeatureLine`.

Ela funcionou em casos simples, mas intersections/rotatórias/múltiplas Baselines tornam clipping/topologia muito mais complexo.

A estratégia preferida passou a ser o **Takeoff nativo do Civil 3D**, fracionado por estação.

### 3.2. Validação antiga muito boa

No Viaduto, a versão de estudo fracionando por 20 m fechou praticamente exato contra o total nativo:

- Regularização: ~4633.07 vs 4633.04;
- Sub-base: ~667.97 vs 667.95;
- New Jersey: praticamente igual;
- diferenças na ordem de milésimos de %.

Isso validou a arquitetura:

```text
GenerateXMLReport por intervalo
→ parse XML
→ somar por Pay Item
→ comparar com total do Alignment
```

### 3.3. Importante: auditoria interna NÃO prova correção geométrica absoluta

Esse é um aprendizado recente e crítico.

Se `AlignmentId + StartStation + EndStation` estiver capturando links a mais, tanto a soma dos intervalos quanto o total do Alignment podem ficar errados **e ainda assim fechar entre si**.

Portanto:

- `Status OK <= 5%` significa consistência entre relatórios nativos;
- não significa automaticamente que a geometria/Code da Assembly está correta;
- quando houver dúvida, usar checagem independente por Surface/área conhecida e comparação com memórias antigas isoladas.

---

## 4. 2D × 3D

A API não respeitou de forma confiável a tentativa de forçar `Compute2D` ou `Compute3D`; os resultados continuaram essencialmente os mesmos.

Decisão atual:

- não forçar 2D/3D;
- total e intervalos usam o mesmo `QTOUtility`;
- auditoria compara a mesma dimensão nativa.

Diferenças pequenas entre área 2D/3D são aceitas.

Exemplo recente no Acesso 01:

- Surface do trecho 0–20 com Link de SubBase:
  - área 3D = **223.02 m²**;
  - área 2D = **222.97 m²**;
- largura quase constante ≈ **11.13 m**;
- valores geométricos coerentes para 20 m.

---

## 5. Filtro multi-Corridor

O DWG atual possui vários Corridors (6 no teste do Viaduto).

A partir da v0.13 o QTO deixou de confiar apenas no relatório global e passou a filtrar o XML Detailed Report.

Regra atual:

```text
AutoCADObjectHandle == Handle do Corridor selecionado
→ inclui

item sem Handle, mas baselineName pertence ao Corridor selecionado
→ fallback seguro, inclui

Handle diferente / baseline desconhecida
→ descarta
```

Se o Handle do Corridor não aparecer no `TOTAL_ALIGNMENT`, a rotina deve abortar, não gerar memória misturada.

Teste do Viaduto:

- Handle selecionado: `6BBB27`;
- 124 itens detalhados;
- 124 pertenciam ao Corridor;
- 0 fallback;
- 0 sem Handle descartado;
- 0 objetos de outros Corridors.

Isso mostrou que o isolamento por Handle funciona naquele caso.

**Ainda não considerar automaticamente provado para todo tipo de Corridor sem novos testes.**

---

## 6. Bug do New Jersey e solução atual da v0.16

Pay Item antigo usado no teste:

- `05.03.01` — `BARREIRA RIGIDA / NEW JERSEY`;
- fonte: `Corridor Feature Line: NJ_QTO`;
- unidade: m.

Problema:

- em um intervalo o Civil devolveu apenas ~20 m quando a seção tinha NJ nos dois lados;
- os trechos vizinhos davam ~40 m;
- diferença total ≈ uma estaca (~20 m).

Tentativa v0.15:

- correção geométrica ampla pelas Corridor Feature Lines;
- **ERRO:** em trecho com Baselines sobrepostas gerou ~80 m, duplicando geometria;
- total chegou ~749 m contra ~579.565 m real.

Solução v0.16:

- abandonar correção geométrica ampla;
- reparo conservador por continuidade **LT/RT**;
- só corrige intervalo isolado quando:
  - falta LT ou RT naquele intervalo;
  - intervalos anterior e posterior possuem ambos os lados;
  - o candidato de correção explica o déficit em relação ao total nativo do Alignment;
- nunca aplicar uma correção em sequência sem evidência.

Resultado validado no Viaduto:

```text
Correções automáticas: 1
Acréscimo: 19.899 m
Total intervalos: 579.565 m
Takeoff Alignment: 579.565 m
Diferença: 0
```

**Não regredir essa lógica.**

---

## 7. Formulas `.FOR` — histórico do bug e estado correto

Esse ponto deu vários falsos positivos e precisa ser preservado.

### 7.1. Arquivo com GUID/hash embutido no FormulaText — ERRADO

Exemplo que causou falha:

```text
{Item Area}*A993060195564826826A1E4C3A1B4CB6SubBaseDepth
```

O Civil passou a tratar alguns volumes como se fossem apenas a área, sem aplicar a espessura.

Sintoma observado:

- SubBase em m³ igual ao valor de área em m²;
- Base idem em alguns testes;
- Pave2 idem.

### 7.2. Formato correto

Usar nomes simples, sem hash/GUID:

```text
{Item Area}*RefSubGrade
{Item Area}*SubBaseDepth
{Item Area}*BaseDepth
{Item Area}*Pave1Depth
{Item Area}*Pave2Depth
{Item Area}*Pave3Depth
{Item Area}*EP
{Item Area}*EBP
```

Arquivo correto incluído neste pacote:

`config/QTO_GERAL_REV4_FORMULAS_SEM_GUID.for`

### 7.3. ALERTA ainda não fechado: valores default do Pave1/Pave2/Pave3

O `.FOR` SEM_GUID atualmente salvo contém defaults:

- `SubBaseDepth = 0.20`
- `BaseDepth = 0.20`
- `Pave1Depth = 0.10`
- `Pave2Depth = 0.10`
- `Pave3Depth = 0.10`
- `EP = 0.07`
- `EBP = 0.05`

Porém os relatórios mais recentes do Civil mostram, por exemplo:

```text
PAVIMENTO1 = 203.02 m²
CAMADA ASFÁLTICA 1 = 10.15 m³
```

que corresponde a **0.05 m**, não 0.10 m.

Isso sugere que o valor efetivo pode estar salvo/ajustado no QTO Manager do DWG, ou que o `.FOR` precisa ter seus defaults revisados para o projeto atual.

**Claude deve confirmar a espessura desejada e de onde o Civil está lendo o parâmetro antes de mudar os defaults. Não assumir 0.10.**

---

## 8. Lista QTO REV4

A lista corrente está em:

- `config/QTO_GERAL_REV4.csv`
- `config/QTO_GERAL_REV4_CATEGORIAS.xml`

A lista foi limpa com base no XLSX REV2 em que o usuário marcou itens de vermelho.

Itens/grupos removidos:

- `01.02.01`;
- drenagem estrutural/subterrânea antiga `04.01` a `04.06`;
- grupo `06 - SINALIZAÇÃO`;
- grupo `07 - TRANSPORTES`.

Sinalização deverá futuramente vir do **SINC**, talvez integrada apenas no resumo/consolidador.

Novos itens adicionados na revisão:

- área de talude de corte;
- área de talude de aterro;
- vala/valeta/sarjetão de drenagem superficial — extensão;
- meio-fio/guia sem sarjeta reto;
- meio-fio/guia sem sarjeta curvo;
- meio-fio/guia com sarjeta reto;
- meio-fio/guia com sarjeta curvo;
- extensão de passeio/calçada.

O antigo item genérico de meio-fio foi removido para evitar duplicidade com as variantes específicas.

---

## 9. Excel / memória de cálculo — layout aprovado

O usuário aprovou o visual chamado “vintage técnico”. Preservar.

Paleta/regras:

- fonte Consolas;
- marrom escuro `#6B5B4D`;
- bege `#D8CBB8`;
- creme `#F4F0E6`;
- creme alternado `#F1EBDD`;
- borda `#A99A88`;
- texto `#40382F`;
- azul de nota `#D9EAF7`.

Workbook individual aprovado com 3 abas:

1. `QTO por Estaca`
2. `Resumo QTO`
3. `Metadados`

`QTO por Estaca` deve continuar flat/filterável e PROCX-friendly, com colunas semelhantes a:

```text
Trecho
Estaca Inicial
Estaca Final
Pay Item
Descrição
Code / Fonte
Unidade
Quantidade
Área m²
Volume m³
Compr. m
Chave
```

`Chave = Trecho|Pay Item`.

O usuário quer que cálculos derivados apareçam como **fórmulas do Excel** quando for adequado, para auditoria/editabilidade.

Na v0.13+ foram tornados fórmulas:

- Área/Volume/Comprimento derivado;
- Chave;
- Soma por Estacas via `SUMIFS`;
- diferenças absolutas;
- diferença %;
- Status contra tolerância.

O XLSX deve forçar recálculo ao abrir.

Se o XLSX destino estiver aberto no Excel, v0.16 salva com sufixo `__ATUALIZADA_<data_hora>` em vez de abortar.

---

## 10. Saída de orçamento limpa

Arquivo individual:

`RESUMO_ORCAMENTO.csv`

Não deve expor detalhes internos do Civil desnecessários ao orçamentista.

Preferido:

```text
DWG
Corredor
Eixo
Extensão Eixo
Estaca Inicial
Estaca Final
Serviço
Unidade
Quantidade
Diferença %
Status
```

Usar termo **Eixo**, não `Alignment`, nas folhas/saídas voltadas ao orçamento.

Não colocar Handle/XML/Code interno/Pay Item técnico em resumo limpo quando não for necessário.

---

## 11. QTOConsolidador

Existe conceito/utilitário externo para consolidar memórias já validadas.

Fluxo desejado:

```text
Civil 3D
→ memória individual por Corridor
→ validação individual
→ QTOConsolidador
→ resumo geral
```

O consolidado não deve recalcular geometria; deve apenas agregar saídas validadas.

Objetivo futuro do resumo geral:

- serviços nas linhas;
- Corridor/Eixo nas colunas ou base flat adequada;
- Total Geral;
- depois cálculos de orçamento/pavimentação em Excel.

Já houve um `QTOConsolidador` inicial com erros de compilação (`SearchOption`, escopo de `Inv`, escape de strings). Isso não é o foco atual, mas pode ser retomado depois que o QTO estiver confiável.

---

## 12. Acesso 01 — caso de validação geométrica mais importante atualmente

Este é o caso que revelou que uma auditoria interna pode fechar e ainda haver Code indevido na Assembly.

### 12.1. Referência geométrica independente

Usuário criou uma Surface somente com o Link de SubBase no trecho da primeira estaca do Acesso 01:

```text
0+0.00 → 1+0.00
comprimento ≈ 20 m
largura ≈ 11.13 m
Surface 3D = 223.02 m²
Surface 2D = 222.97 m²
```

Volume correto com espessura 0.20 m:

```text
223.02 × 0.20 = 44.604 m³
```

### 12.2. Causa encontrada na Assembly

Havia links do meio-fio/elementos laterais “acima” da subassembly do pavimento também contendo Code `SubBase` (e situação semelhante afetava Base).

O usuário decidiu remover/ajustar esses Codes na Assembly.

### 12.3. Resultado depois da alteração

Relatório atual incluído em `testes_atuais`:

Primeira estaca:

```text
Regularização = 223.02 m²
SubBase = 44.60 m³
Base = 40.60 m³
PAVIMENTO1 = 203.02 m²
Asfalto 1 = 10.15 m³
Asfalto 2 = 10.15 m³
Calçada = 40.00 m²
Concreto calçada = 2.80 m³
```

Isso é extremamente coerente:

```text
SubBase: 223.02 × 0.20 = 44.604 m³  ≈ 44.60
Base:    203.02 × 0.20 = 40.604 m³  ≈ 40.60
Asfalto: 203.02 × 0.05 = 10.151 m³  ≈ 10.15
```

Totais atuais do Acesso 01:

```text
Regularização = 1487.87 m²
SubBase       = 297.55 m³
Base          = 271.83 m³
Tratamento    = 1359.20 m²
Asfalto 1     = 67.98 m³
Asfalto 2     = 67.98 m³
Calçada       = 358.57 m²
Concreto calç.= 25.10 m³
```

Alignment e DrawingExtent passaram a fechar praticamente idênticos para esses itens.

### 12.4. Comparação com memória isolada antiga do Acesso 01

Valores antigos usados como referência antes da alteração da Assembly:

```text
SubBase ≈ 324.98 m³
Base ≈ 298.95 m³
Pavimento/Tratamento ≈ 1359.20 m²
Asfalto 1 ≈ 67.96 m³
Calçada ≈ 358.57 m²
```

Depois da limpeza de Codes:

```text
SubBase = 297.55 m³  (~ -27.43 m³)
Base    = 271.83 m³  (~ -27.12 m³)
```

Enquanto os demais itens permaneceram praticamente iguais.

Interpretação atual: a diferença antiga estava concentrada nos links/codes que foram alterados, e a checagem independente por Surface favorece os valores novos.

---

## 13. Memórias isoladas antigas — usar como baseline de comparação

O usuário considera muito importante comparar os novos relatórios (DWG com vários Corridors / Assembly atual) com as memórias geradas quando os Corridors estavam isolados.

As memórias XLSX estão incluídas em `referencias_isoladas/`.

Valores previamente extraídos das memórias isoladas (usar o XLSX anexado como fonte final se houver dúvida):

| Corridor | SubBase m³ | Base m³ | Pavimento/Tratamento m² | Asfalto 1 m³ | Calçada m² |
|---|---:|---:|---:|---:|---:|
| Acesso 01 antigo | 324.98 | 298.95 | 1359.20 | 67.96 | 358.57 |
| Acesso 02 | 357.12 | 326.77 | 1633.96 | 81.70 | 337.86 |
| Acesso 03 | 313.58 | 278.41 | 1392.09 | 69.60 | 439.79 |
| Acesso 04 | 254.65 | 227.37 | 1136.79 | 56.84 | 398.70 |
| Rotatória | 218.83 | 208.39 | 1041.86 | 52.09 | 30.76 |

### Regra de interpretação

Não tratar toda diferença como bug.

Comparar sempre:

```text
1. memória isolada antiga
2. memória atual
3. alteração conhecida na Assembly/target
4. quando necessário, checagem independente por Surface
```

Se (2) divergir de (1), mas (2) bater com a geometria atual e houver alteração de Assembly, considerar mudança legítima.

---

## 14. Rotatória — exceção esperada na calçada

O usuário alterou a subassembly e **adicionou/ajustou um target de calçada** depois da memória isolada antiga da Rotatória.

Portanto:

- é esperado que o quantitativo de `PASSEIO / CALÇADA - ÁREA` da Rotatória mude;
- não marcar essa diferença isoladamente como erro da DLL;
- conferir os demais itens contra a memória isolada, salvo outras alterações conhecidas na Assembly.

---

## 15. Viaduto — referências importantes

O Viaduto foi o principal caso de validação do motor e do reparo NJ.

Dados importantes já observados:

- Corridor: `Viaduto Av. Presidente Vargas`;
- duas Baselines no Corridor;
- vários trechos com NJ dos dois lados;
- Handle observado: `6BBB27`;
- total NJ validado após reparo v0.16: **579.565 m**;
- um único reparo pontual LT/RT: **+19.899 m**;
- não usar a correção geométrica ampla da v0.15.

Também foi onde se confirmou que o XML Detailed traz:

- `baselineName`;
- `side` (`LT`/`RT`);
- station/offset;
- `quantity`;
- `remarks`;
- `AutoCADObjectHandle`.

A soma dos `<quantity>` detalhados reproduz o `estimatedQuantity` com diferenças mínimas de arredondamento.

---

## 16. Pontos de atenção no código atual `QTO.cs` v0.16

Preservar:

- filtro por Corridor Handle;
- fallback restrito por baselineName;
- abortar quando não houver evidência do Corridor no TOTAL_ALIGNMENT;
- reparo NJ conservador por continuidade LT/RT;
- saída com Excel vintage;
- fórmulas Excel explícitas;
- pasta estável por DWG + Corridor;
- proteção quando XLSX estiver aberto;
- `RESUMO_ORCAMENTO.csv` limpo;
- tolerância de auditoria 5%.

Rever/aperfeiçoar:

1. **Comparação automática com baseline isolado** não existe no código; hoje é manual. Pode ser útil um modo de auditoria externa, mas não deve tornar o QTO dependente das memórias antigas.
2. Criar um indicador que destaque `Alignment Takeoff` × `DrawingExtent filtrado` quando divergirem materialmente. Esse desvio ajudou a detectar a SubBase antes da correção da Assembly.
3. Não usar `OK <= 5%` como prova de geometria correta; é apenas consistência interna.
4. Confirmar valores efetivos de espessura das fórmulas, principalmente Pave1/Pave2/Pave3.
5. Validar Acesso 02, Acesso 03, Acesso 04 e Rotatória contra as memórias isoladas.
6. Só depois partir para `QTOTODOS`/batch de todos os Corridors.

---

## 17. Próxima evolução desejada depois da validação

Quando os Corridors estiverem validados individualmente:

### `QTOTODOS`

Objetivo:

- processar todos os Corridors do DWG;
- gerar memória individual de cada Corridor;
- manter o mesmo filtro por Handle;
- permitir definir/alocar Alignment de referência corretamente por Corridor;
- não assumir automaticamente o Alignment errado em Corridor com várias Baselines;
- opcionalmente gerar resumo conjunto do DWG.

O usuário já expressou interesse em:

```text
memória conjunta + resumo por Corridor
ou apenas Corridor selecionado no início
```

Prioridade: confiabilidade antes de automação em lote.

---

## 18. Arquivos deste handoff

```text
QTO_HANDOFF_CLAUDE/
├─ CONTEXTO_QTO_PARA_CLAUDE.md
├─ QTO.cs                              ← código atual v0.16
├─ config/
│  ├─ QTO_GERAL_REV4.csv
│  ├─ QTO_GERAL_REV4_CATEGORIAS.xml
│  └─ QTO_GERAL_REV4_FORMULAS_SEM_GUID.for ← usar este
├─ referencias_isoladas/
│  ├─ ACESSO_01_MEMORIA_ISOLADA_ANTIGA.xlsx
│  ├─ ACESSO_02_MEMORIA_ISOLADA.xlsx
│  ├─ ACESSO_03_MEMORIA_ISOLADA.xlsx
│  ├─ ACESSO_04_MEMORIA_ISOLADA.xlsx
│  ├─ ROTATORIA_MEMORIA_ISOLADA.xlsx
│  └─ VIADUTO_MEMORIA_ISOLADA.xlsx
└─ testes_atuais/
   ├─ ACESSO_01_AUDITORIA_ATUAL.csv
   ├─ ACESSO_01_INTERVALOS_ATUAL.csv
   ├─ ACESSO_01_MEMORIA_ATUAL.xlsx
   └─ ACESSO_01_RESUMO_ATUAL.txt
```

---

## 19. Pedido direto ao Claude para continuar

Sugestão de prompt ao abrir este pacote:

> Leia `CONTEXTO_QTO_PARA_CLAUDE.md` inteiro e inspecione `QTO.cs` v0.16 antes de propor alterações. Preserve a arquitetura de uma única DLL e um único `QTO.cs`. Compare os novos testes dos Corridors com as memórias em `referencias_isoladas`, levando em conta alterações conhecidas de Assembly/targets. Não reintroduza o `.FOR` com GUIDs no FormulaText. Não reintroduza a correção geométrica ampla do New Jersey da v0.15. Trate a auditoria <=5% como consistência interna, não como prova absoluta de geometria. Primeiro finalize a validação individual dos Corridors; só depois implemente `QTOTODOS`.

---

## 20. Estado considerado “bom” neste momento

- **QTO.cs:** v0.16.
- **Filtro multi-Corridor:** funcionando nos testes feitos.
- **New Jersey:** reparo v0.16 validado no Viaduto.
- **`.FOR`:** usar versão **SEM_GUID**.
- **Acesso 01:** após ajuste da Assembly, SubBase da primeira estaca bate com Surface independente (44.60 m³ vs 223.02 m² × 0.20).
- **Acesso 01:** total atual SubBase 297.55 m³ e Base 271.83 m³; diferenças antigas são compatíveis com Codes removidos da Assembly.
- **Rotatória:** diferença de calçada é esperada por alteração de target.
- **Próximo trabalho:** validar Acesso 02/03/04/Rotatória contra memórias isoladas e investigar somente divergências que não sejam explicadas por alterações de modelagem.

