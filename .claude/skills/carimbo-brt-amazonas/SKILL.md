---
name: carimbo-brt-amazonas
description: Verifica e corrige o carimbo e a codificação de um DWG do BRT Amazonas (pasta OFICINA BH, PBH/SUDECAP) - nome do arquivo, nome das abas, textos do carimbo, numeração PRANCHA n/total e arquivos de emissão. Use quando o Heyvid pedir para "ajustar o carimbo", "ajustar a codificação", "ajustar a numeração de prancha" ou "formatar o nome do arquivo" de um trecho (Sinfrônio, Levindo Coelho, Nélio Cerqueira etc.).
---

# Carimbo e codificação dos DWGs do BRT Amazonas

Tudo é feito sem a tela do Civil, pelo `accoreconsole.exe`, com o utilitário em `tool/` desta skill.
Converse com o Heyvid em português simples e mostre o resultado numa tabela "antes / agora".

## Onde ficam as coisas

- Projetos: `G:\Meu Drive\1 FDX ENGENHARIA\1 - Projetos\7 - 2026\12 OFICINA BH\<n> <TRECHO>\`.
- Planilha da regra: `...\12 OFICINA BH\BRT Amazonas - Critérios de codificação de arquivos v3.xlsx` (aba "Padrões").
- Modelo aprovado por ele: `2 SINFRÔNIO BROCHADO\VR742-PB-SL11-GEO-PLA-001-006-R00.dwg` (pode ainda estar com o nome sem a faixa). O AutoCAD instalado pode rodar em .NET 8 ou 10; o `Carimbo.csproj` escolhe sozinho.

## A regra

Código: `VR742-ETAPA-UNIDADE-DISCIPLINA-TIPODOC-SEQ-REV`.

| Parte | Valor |
|---|---|
| Etapa | IP, ES, FU, AP, PB, PE (os geométricos entregues até aqui são PB) |
| Unidade | SL11 Sinfrônio Brochado, SL12 Visconde de Ibituruna, SL13 Waldyr Soeiro Emrich, SL15 Boaventura Costa, SL16 José Gonçalves, SL19 Nélio Cerqueira, SL20 Senador Levindo Coelho, SL22 Praça Dep. José Raimundo. Outras: ver a planilha |
| Disciplina | GEO geométrico, DRE drenagem, SIN sinalização, GER geral... |
| Tipo de documento | PLA planta, PER perfil, SEC seção... |

- **Nome do DWG** (guarda todas as pranchas): leva a faixa, `VR742-PB-SL20-GEO-PLA-001-003-R00.dwg`. Com **uma prancha só**, apenas `-001-` (`...-PLA-001-R00.dwg`), nunca `001-001`.
- **Aba de cada prancha** e **campo do carimbo**: o código só com o número dela, `VR742-PB-SL20-GEO-PLA-002-R00`.
- O carimbo não é bloco com atributos: são TEXT/MTEXT soltos, nas mesmas coordenadas em todas as pranchas.

## Etapas

### 1. Achar o arquivo e ver se está aberto

- Liste a pasta do trecho. Arquivo novo costuma ser cópia de outro trecho, ainda com o nome e o carimbo do trecho de origem.
- Está aberto se existir `<nome>.dwl` / `.dwl2` na pasta ou se o arquivo não abrir em modo exclusivo. **Nunca grave em arquivo aberto no Civil**: peça para ele fechar e avisar. Ler uma cópia pode.

### 2. Ler o estado atual (não grava nada)

Compile o utilitário uma vez e leia uma cópia do DWG no scratchpad:

```powershell
dotnet build .claude\skills\carimbo-brt-amazonas\tool\Carimbo.csproj -c Release -v:q -nologo -o <scratch>\carimbo
$env:CAR_DWG='<scratch>\copia.dwg'; $env:CAR_OUT='<scratch>\leitura.txt'
# ler.scr:  FILEDIA / 0 / SECURELOAD / 0 / NETLOAD / "<scratch>\carimbo\Carimbo.dll" / CARLER / _.QUIT / _Y   (um item por linha)
& 'C:\Program Files\Autodesk\AutoCAD 2026\accoreconsole.exe' /s <scratch>\ler.scr /l en-US
```

A saída lista `#PEDE-RECOVER`, cada `#ABA` (ordem, nome, page setup) e os textos `aba|T ou M|x|y|CAMPO|texto`.

### 3. Conferir cada item (a lista de verificação)

| Item | Onde no carimbo (x, y aprox.) | Deve estar |
|---|---|---|
| Nome do DWG | — | código com a faixa `001-0NN` (ou só `001`) |
| Nome das abas | — | código com o número da prancha, na ordem das abas, sem "(2)" |
| Campo vertical à direita | 840.7, 19 (tem CAMPO) | igual ao nome da aba |
| `PRANCHA: nnn/ttt` | 828.7, 89 | número da prancha / total de pranchas do arquivo |
| `CONTEÚDO: SLxx` (faixa vertical) | 834.7, 43.5 | unidade do trecho |
| `TIPO: xxx` | 828.7, 19 | disciplina (GEO) |
| `ETAPA: xx` | 834.7, 19 | etapa (PB) |
| Título do projeto (MTEXT) | 661.7, 186.5 | `PROJETO BÁSICO AV. <NOME DA VIA>` |
| `LOGRADOURO: ...` | 663.7, 163.4 | `AV. <NOME DA VIA>` |
| Título da planta (MTEXT na área do desenho) | varia | `PLANTA BAIXA - AV. <NOME DA VIA>` |
| `FORMATO`, `REVISÃO`, `COD. ARQUIVAMENTO: VR 742` | faixa vertical | iguais ao modelo |
| `ART Nº` do projetista | 661.7, 20.5 | só `ART Nº ` (sem `XX00000000000`) |
| REGIONAL | rótulo em 751.2, 157 e **valor em texto separado** em 766.7, 157 | `CENTRO-SUL E OESTE` (igual ao modelo; não está em branco) |
| `#PEDE-RECOVER` | — | `False`. Se `True`, veja "Arquivo pedindo RECOVER" |

Procure também sobras do trecho de origem: qualquer texto com o nome da outra via ou outra unidade SL.
Não mexa no desenho, nos perfis nem no mapa-chave.

### 4. Backup e nome novo

- Copie o DWG para `C:\Temp\<trecho>-backup\<nome>_antes-<data-hora>.dwg` e confira o hash.
- Renomeie o DWG para o código com a faixa. **Leve junto o `.mms`** (`<nome do dwg>_<código>.mms`, superfície grande guardada fora do DWG), trocando só o prefixo; sem ele a superfície abre vazia. Renomeie também `<nome>-C3DIFC.json`. Não toque em `.dwl`, `.bak`.

### 5. Corrigir

Arquivo de trocas (UTF-8), uma por linha, `de=>para`. TEXT precisa do texto inteiro; MTEXT basta um trecho. Ponha as linhas mais específicas antes da genérica:

```
PROJETO BÁSICO AV. SENADOR LEVINDO COELHO=>PROJETO BÁSICO AV. NÉLIO CERQUEIRA
LOGRADOURO: AV. SENADOR LEVINDO COELHO=>LOGRADOURO: AV. NÉLIO CERQUEIRA
CONTEÚDO: SL20=>CONTEÚDO: SL19
AV. SENADOR LEVINDO COELHO=>AV. NÉLIO CERQUEIRA
```

```powershell
$env:CAR_SUBS='<scratch>\subs.txt'; $env:CAR_PRE='VR742-PB-SL19-GEO-PLA-'; $env:CAR_SUF='-R00'
# corrigir.scr:  FILEDIA / 0 / SECURELOAD / 0 / NETLOAD / "<dll>" / CARSUBS / CARNUM / _.QSAVE / _.QUIT / _Y
# campo.scr:     FILEDIA / 0 / SECURELOAD / 0 / NETLOAD / "<dll>" / CARCAMPO / _.QSAVE / _.QUIT / _Y   (segunda rodada, mesmo comando abaixo com campo.scr)
& 'C:\Program Files\Autodesk\AutoCAD 2026\accoreconsole.exe' /i "<dwg já renomeado>" /s <scratch>\corrigir.scr /l en-US
```

`CARNUM` numera `PRANCHA n/total` e renomeia as abas. `CARCAMPO` religa o campo do carimbo ao nome de cada aba e **tem de rodar numa segunda chamada do accoreconsole, depois de salvar**: na mesma sessão em que a aba foi renomeada o campo continua com o nome antigo (testado). Os logs devem ter `CARSUBS-OK`, `CARNUM-OK` e `CARCAMPO-OK`, sem `AVISO`, e cada linha `CAMPO` deve mostrar o nome novo da aba.

### 6. Conferir

Rode `CARLER` de novo no arquivo gravado: abas, campo, PRANCHA e textos certos em todas as pranchas, nenhuma sobra do trecho antigo, `#PEDE-RECOVER False`.

### 7. Emissão (só quando ele pedir ou disser que as pranchas estão prontas)

- Pasta `EMISSÃO\MM.DD.AA\` do trecho (mês primeiro), com tudo no nome do DWG: `<nome>.pdf` (um PDF com todas as pranchas), `<nome>.ifc`, `<nome> - PONTO BASE.dwg`. O IFC e o ponto base saem do Civil dele; se já existirem com o nome antigo, renomeie.
- PDF sem a tela do Civil: arquivo `.dsd` com uma seção `[DWF6Sheet:<aba>]` por prancha e `[Target] Type=6`, e no script `BACKGROUNDPLOT` 0 e `-PUBLISH` com o caminho do `.dsd` **sem aspas**; rode o accoreconsole com `/product C3D /p "<<C3D_Metric>>"`. Gere no scratchpad, confira as páginas e só então copie para a EMISSÃO.
- Conferir as páginas: não há `pdftoppm`; use pdf.js numa página servida por `localhost` e salve imagens. Avise que o PDF foi gerado sem a tela do Civil e que sai colorido (ele aceitou assim na Levindo).

### 8. Relatar

Tabela antes/agora, onde está o backup, o que não foi feito e por quê. Só diga que um campo está vazio depois de procurar o valor em texto separado ao lado do rótulo.

## Arquivo pedindo RECOVER

Se `#PEDE-RECOVER True` ou houver `#OBJETOS-ILEGIVEIS`, não grave. Costuma ser o bloco do mapa-chave feito por versão do plugin anterior à 2.162.0: ele abre com RECOVER, carrega o plugin atual, refaz o mapa-chave (Aplicar) e salva. Depois disso, siga as etapas.

## Alternativa dentro do Civil

Com o DWG já no nome certo, `C3DPRANCHACODIGO` (plugin 2.162.4 em diante) renomeia as abas e liga o campo do carimbo. Ele não troca os outros textos nem o `PRANCHA n/total`.
