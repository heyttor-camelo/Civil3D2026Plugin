using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.EditorInput;

namespace Civil3D2026Plugin.Infrastructure;

/// <summary>
/// Catalogo central dos modulos e comandos.
///
/// Esta e a fonte de dados compartilhada por:
/// - arvore exibida no NETLOAD/C3DHELP;
/// - Ribbon gerada automaticamente;
/// - futuras interfaces graficas.
///
/// Ao adicionar um comando novo, cadastre-o aqui uma unica vez.
/// </summary>
public static class CommandCatalog
{
    public sealed record CommandDefinition(
        string Name,
        string Title,
        string Description,
        bool ShowInRibbon = true,
        IReadOnlyList<SubmenuItem>? Submenu = null);

    /// <summary>
    /// Item de submenu na Ribbon: roda o comando do pai seguido de <paramref name="Argument"/>
    /// (palavra-chave). O botao do pai vira um botao com lista (split button).
    /// </summary>
    public sealed record SubmenuItem(string Title, string Argument, string Description);

    public sealed record ModuleDefinition(
        string Category,
        string Name,
        string? Version,
        IReadOnlyList<CommandDefinition> Commands,
        bool ShowInRibbon = true);

    public static IReadOnlyList<ModuleDefinition> Modules { get; } =
        new List<ModuleDefinition>
        {
            new(
                "Geral",
                "Plugin",
                C3DVersions.Plugin,
                new[]
                {
                    new CommandDefinition(
                        C3DCommands.Core.Help,
                        "Ajuda / comandos",
                        "Mostra a arvore atual de modulos, comandos, versoes e DLL carregada."),

                    new CommandDefinition(
                        C3DCommands.Core.Modulos,
                        "Modulos",
                        "Marque quais modulos aparecem na Ribbon e na lista de comandos (e iniciam seus servicos na proxima carga)."),

                    new CommandDefinition(
                        C3DCommands.Core.Log,
                        "Log do plugin",
                        "Janela com o log de todos os plugins (comandos, avisos, erros e tempos) para copiar e mandar; nas janelas dos plugins, Ctrl+Shift+L."),

                    new CommandDefinition(
                        C3DCommands.Core.Ribbon,
                        "Mostrar Ribbon",
                        "Cria ou reativa a aba C3D Tools da Ribbon.",
                        ShowInRibbon: false),

                    new CommandDefinition(
                        C3DCommands.Core.RibbonReset,
                        "Reconstruir Ribbon",
                        "Remove e recria a aba C3D Tools usando o catalogo atual.",
                        ShowInRibbon: false)
                }),

            new(
                "Geral",
                "Alinhamentos e perfis",
                C3DVersions.Perfis,
                new[]
                {
                    new CommandDefinition(
                        C3DCommands.Geometria.CopiarPerfil,
                        "Copiar perfil",
                        "Copia um perfil para outro alinhamento como perfil de layout editavel, com PVIs e curvas verticais. Estacas por projecao em planta, mesma estaca ou proporcional; corta no limite do destino. U desfaz.")
                }),

            new(
                "Geral",
                "Referencias (data shortcuts)",
                C3DVersions.Referencias,
                new[]
                {
                    new CommandDefinition(
                        C3DCommands.Referencias.Painel,
                        "Referencias",
                        "Lista as referencias de data shortcut do desenho e o desenho de origem de cada uma. Troca a origem de uma vez (sugere o arquivo da revisao atual) e remove as copias duplicadas como \"RUA 01 (1)\" que nao tem nada ligado.")
                }),

            new(
                "Hydro",
                "Apoio a Pipe Network",
                C3DVersions.Hydro,
                new[]
                {
                    new CommandDefinition(C3DCommands.Hydro.Painel, "Painel HYDRO",
                        "Janela de apoio a Pipe Network: redes, planilha de estruturas e tubos (montante > jusante) com edicao em lote, bacias, calculo racional + Manning, verificacao e saidas."),
                    new CommandDefinition(C3DCommands.Hydro.Redes, "Redes", "Abre o painel na categoria Redes (todas as Pipe Networks do desenho, planta esquematica)."),
                    new CommandDefinition(C3DCommands.Hydro.Estruturas, "Estruturas", "Abre o painel na planilha de estruturas da rede ativa (tampa, fundo, profundidade, tubos, bacias)."),
                    new CommandDefinition(C3DCommands.Hydro.Tubos, "Tubos", "Abre o painel na planilha de tubos (de > para, diametro, declividade, fundos, recobrimento, Q, lamina, V)."),
                    new CommandDefinition(C3DCommands.Hydro.Bacias, "Bacias", "Abre o painel nas bacias (catchments): area, C, Tc e estrutura de destino."),
                    new CommandDefinition(C3DCommands.Hydro.Calculo, "Calculo", "Abre o painel nos parametros de calculo: IDF, periodo de retorno, Tc minimo e criterios."),
                    new CommandDefinition(C3DCommands.Hydro.Verificacao, "Verificacao", "Abre o painel nas violacoes (lamina, velocidade, recobrimento, degrau, declividade, sentido)."),
                    new CommandDefinition(C3DCommands.Hydro.Saidas, "Saidas", "Abre o painel na planilha de dimensionamento e exportacoes."),
                    new CommandDefinition(C3DCommands.Hydro.Aplicar, "Aplicar edicoes do painel", "Comando interno: executa as edicoes pedidas pelo painel (um UNDO por operacao).", ShowInRibbon: false)
                }),

            new(
                "Hydro",
                "Edicao no model",
                C3DVersions.Hydro,
                new[]
                {
                    new CommandDefinition(C3DCommands.Hydro.Fundo, "Fundo da estrutura", "Clique a estrutura e digite o fundo (ou +/-dz); os tubos ligados seguram a outra ponta ou a declividade."),
                    new CommandDefinition(C3DCommands.Hydro.Tampa, "Tampa", "Tampa das estruturas selecionadas pela superficie, por valor ou rebaixando X."),
                    new CommandDefinition(C3DCommands.Hydro.Decliv, "Declividade do tubo", "Clique o tubo e digite a declividade (%), segurando montante ou jusante."),
                    new CommandDefinition(C3DCommands.Hydro.Trocar, "Trocar familia / tamanho", "Troca a familia e o tamanho de tubos ou estruturas pela parts list da rede, mantendo as conexoes e os fundos."),
                    new CommandDefinition(C3DCommands.Hydro.Igualar, "Igualar propriedades", "Copia declividade/profundidade, familia e tamanho ou rule set de uma peca para as outras."),
                    new CommandDefinition(C3DCommands.Hydro.Conectar, "Conectar / desconectar", "Liga a ponta clicada do tubo a uma estrutura (Enter desliga)."),
                    new CommandDefinition(C3DCommands.Hydro.Inverter, "Inverter sentido", "Inverte o sentido do fluxo dos tubos selecionados."),
                    new CommandDefinition(C3DCommands.Hydro.Mover, "Mover estrutura", "Arrasta a estrutura; os tubos ligados acompanham mantendo a declividade ou os fundos."),
                    new CommandDefinition(C3DCommands.Hydro.Inserir, "Inserir estrutura no tubo", "Divide o tubo no ponto clicado com uma estrutura nova (declividade mantida)."),
                    new CommandDefinition(C3DCommands.Hydro.Remover, "Remover estrutura", "Remove a estrutura e emenda os dois tubos."),
                    new CommandDefinition(C3DCommands.Hydro.Caminho, "Caminho entre estruturas", "Seleciona o caminho mais curto entre duas estruturas (para perfil, calculo ou edicao em lote)."),
                    new CommandDefinition(C3DCommands.Hydro.Regra, "Regra de medida", "Clique a estrutura, escolha a medida (SIL, SIW, tampa, fundo...) e digite a regra (ex. dmax + 2*0,15); a peca se refaz sozinha quando os tubos mudam."),
                    new CommandDefinition(C3DCommands.Hydro.Regras, "Atualizar regras", "Recalcula as regras das estruturas selecionadas (Enter = todas) e refaz as que mudaram."),
                    new CommandDefinition(C3DCommands.Hydro.RegrasAuto, "Regras automaticas", "Liga/desliga o recalculo das regras no fim de cada comando (desligado: so no HYREGRAS).")
                }),

            new(
                "Hydro",
                "Bacias",
                C3DVersions.Hydro,
                new[]
                {
                    new CommandDefinition(C3DCommands.Hydro.Bacia, "Bacia por polilinha", "Cria catchments a partir de polilinhas fechadas, com grupo, C, Tc e estrutura de engolimento."),
                    new CommandDefinition(C3DCommands.Hydro.LigarBacia, "Ligar bacia a estrutura", "Clique a bacia e a estrutura de engolimento (Enter desliga); repete ate Enter."),
                    new CommandDefinition(C3DCommands.Hydro.Tc, "Tempo de concentracao", "Kirpich, Ven Te Chow, Dooge ou Kerby pelo talvegue e desnivel de cada bacia, com o minimo de projeto; grava no catchment.")
                }),

            new(
                "Hydro",
                "Calculo e verificacao",
                C3DVersions.Hydro,
                new[]
                {
                    new CommandDefinition(C3DCommands.Hydro.Calcular, "Calcular a rede", "Metodo racional acumulado (m3/s) + Manning em cada trecho; grava vazao, HGL/EGL nativos e o Property Set HYDRO."),
                    new CommandDefinition(C3DCommands.Hydro.Verificar, "Verificar", "Lamina, velocidade, recobrimento, degrau, declividade, sentido e fundo das estruturas contra os criterios; abre o painel na Verificacao."),
                    new CommandDefinition(C3DCommands.Hydro.Dimensionar, "Dimensionar", "Menor diametro comercial que atende por trecho, com previa; aplica (aumentar ou todos) e recalcula."),
                    new CommandDefinition(C3DCommands.Hydro.Tabela, "Tabela no desenho", "Insere uma tabela AutoCAD com a planilha de dimensionamento (nao associativa).")
                }),

            new(
                "Hydro",
                "Lancamento",
                C3DVersions.Hydro,
                new[]
                {
                    new CommandDefinition(C3DCommands.Hydro.Lancar, "Lancar PV > tubo > PV", "Cadeia de estruturas e tubos com linha elastica; fundo e declividade automaticos, [Desfazer] volta um, Enter termina. Numerar (DRENNUM) e importar planilha (DRENEXCEL) sao acoes da categoria Redes do painel."),
                    new CommandDefinition(C3DCommands.Hydro.Catalogo, "Catalogo de pecas CSBIM", "Catalogos ativos do desenho, apontar para os CSBIM saneados (SETPIPENETWORKCATALOG), reindexar (PARTCATALOGREGEN) e importar familias/tamanhos para uma parts list por capitulo.")
                }),

            new(
                "Drenagem",
                "Excel de drenagem",
                C3DVersions.DrenExcel,
                new[]
                {
                    new CommandDefinition(C3DCommands.Drenagem.Excel, "Aplicar Excel", "Le e aplica o dimensionamento da planilha."),
                    new CommandDefinition(C3DCommands.Drenagem.ExcelPreview, "Previa Excel", "Le e valida sem alterar o desenho."),
                    new CommandDefinition(C3DCommands.Drenagem.ExcelHelp, "Ajuda Excel", "Mostra a ajuda do modulo DRENEXCEL.")
                }),

            new(
                "Drenagem",
                "Numeracao hidraulica",
                C3DVersions.DrenNum,
                new[]
                {
                    new CommandDefinition(C3DCommands.Drenagem.Num, "Numerar rede", "Janela com a planta da rede: numera estruturas e tubos pelo fluxo, um contador por prefixo (tipos diferentes com o mesmo prefixo sem conflito), so estruturas, so tubos ou so um tipo."),
                    new CommandDefinition(C3DCommands.Drenagem.NumPreview, "Previa numeracao", "Abre a mesma janela do DRENNUM (Fechar nao muda nada)."),
                    new CommandDefinition(C3DCommands.Drenagem.NumClassico, "Numerar (janela antiga)", "A janela de numeracao anterior, por linha de comando."),
                    new CommandDefinition(C3DCommands.Drenagem.NumHelp, "Ajuda numeracao", "Mostra a ajuda do modulo DRENNUM.")
                }),

            new(
                "Pavimento",
                "Pavimento",
                C3DVersions.Pavimento,
                new[]
                {
                    new CommandDefinition(C3DCommands.Pavimento.Painel, "Painel de pavimentacao", "Solucao de pavimentacao por faixa: visor em planta, trechos, faixas, solucoes, pendencias e configuracao."),
                    new CommandDefinition(C3DCommands.Pavimento.Trecho, "Novo trecho", "Clique na faixa (numeros na tela), marque inicio e fim; a area fecha ao vivo e vira hachura da solucao."),
                    new CommandDefinition(C3DCommands.Pavimento.Numerar, "Numerar faixa", "Troca o numero de uma faixa clicando nela."),
                    new CommandDefinition(C3DCommands.Pavimento.Unir, "Juntar faixas e areas", "Clique na faixa de destino e depois nas faixas e areas vizinhas que passam a ser dela, com previa e m2; clique numa area para so uni-la ou isola-la. Separar desfaz."),
                    new CommandDefinition(C3DCommands.Pavimento.Apagar, "Apagar trecho", "Apaga os trechos das hachuras selecionadas, com confirmacao."),
                    new CommandDefinition(C3DCommands.Pavimento.Hachuras, "Redesenhar hachuras", "Refaz a hachura de todos os trechos."),
                    new CommandDefinition(C3DCommands.Pavimento.Reler, "Ler o desenho", "Le de novo o Corridor e os xrefs e remonta as faixas (nao altera o Corridor)."),
                    new CommandDefinition(C3DCommands.Pavimento.Layer, "Layer do xref", "Clique numa linha do xref para usar o layer dela como divisa de faixa ou bordo existente."),
                    new CommandDefinition(C3DCommands.Pavimento.Selecionar, "Selecionar em planta", "Clique nos trechos, faixas ou areas no desenho (ou selecione as hachuras antes) para marca-los no painel."),
                    new CommandDefinition(C3DCommands.Pavimento.Importar, "Importar nota de servico", "Le a nota de servico em .xlsx (Faixa, Estaca inicial, Estaca final, Solucao) e cria os trechos, com confirmacao."),
                    new CommandDefinition(C3DCommands.Pavimento.Implantar, "Implantacao na via toda", "Propoe um trecho de Alargamento para cada intervalo com pavimento novo, nas faixas e nas areas, e cria os marcados."),
                    new CommandDefinition(C3DCommands.Pavimento.Solidos, "Solidos das camadas", "Gera um solido 3D por camada de cada trecho, abaixo da surface do topo do pavimento, com Property Set."),
                    new CommandDefinition(C3DCommands.Pavimento.Diagrama, "Diagrama linear no DWG", "Desenha o diagrama linear do pavimento no desenho: estacas, uma linha por faixa e a barra de cada trecho com Property Set. Acompanha os trechos; station tracking com a planta."),
                    new CommandDefinition(C3DCommands.Pavimento.TextoFaixas, "Texto das faixas", "Insere por clique o texto que identifica a faixa (prefixo + numero), com previa no cursor e no sentido da faixa; opcao Todas. Acompanha a numeracao das faixas."),
                    new CommandDefinition(C3DCommands.Pavimento.Legenda, "Legenda das solucoes", "Desenha a legenda das solucoes com trecho lancado: amostra da hachura, nome e descricao, com a area se pedido. Acompanha os trechos."),
                    new CommandDefinition(C3DCommands.Pavimento.Zerar, "Zerar dados do desenho", "Volta a Configuracao do pavimento ao padrao neste desenho (DWG copiado de outro viario) ou apaga tambem os trechos, hachuras, diagrama, textos e legenda, com confirmacao."),
                    new CommandDefinition(C3DCommands.Pavimento.Prolongar, "Prolongar faixas", "Faixa cuja linha de fora acaba antes do pavimento segue pela paralela ao eixo; baia encostada numa faixa sem meio-fio entre elas passa a ser da faixa. Mostra o que muda e pede confirmacao; U desfaz.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Pavimento.DivisaManual, "Divisa manual", "Desenha por cliques, com previa, uma divisa de faixa no layer PAV-DIVISA (divide sempre) ou um bordo no PAV-BORDO, e rele as faixas. Para quando a leitura automatica erra."),
                    new CommandDefinition(C3DCommands.Pavimento.Executar, "Acao do painel", "Executa a acao pedida no painel de pavimentacao.", ShowInRibbon: false)
                }),

            new(
                "QTO",
                "QTO",
                C3DVersions.Qto,
                new[]
                {
                    new CommandDefinition(C3DCommands.Qto.Painel, "Painel QTO", "Abre o painel de quantitativos: corredores, eixo, intervalo, tolerancia e botoes de gerar."),
                    new CommandDefinition(C3DCommands.Qto.Estudo, "Quantitativos por estaca", "Memoria de calculo dos Pay Items do corredor, trecho a trecho, em Excel."),
                    new CommandDefinition(C3DCommands.Qto.Todos, "Total de todos os corredores", "Quantitativos de todos os corredores do desenho, com conferencia contra o total do Civil."),
                    new CommandDefinition(C3DCommands.Qto.GeoTeste, "Teste geometrico QTO", "Executa diagnostico geometrico do QTO.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Qto.Teste, "Teste QTO", "Executa teste de carga do modulo QTO.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Qto.Help, "Ajuda QTO", "Mostra a ajuda do modulo QTO.")
                }),

            new(
                "Corridor",
                "Divisao de Corridor",
                C3DVersions.CorridorSplit,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.Split, "Dividir corredor",
                        "Copia ou transfere regioes entre corredores, preservando baselines, frequencias, targets e transitions compativeis.")
                }),

            new(
                "Corridor",
                "Rebaixos de meio-fio",
                C3DVersions.MfRebaixo,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoPainel, "Painel de rebaixos", "Explorador dos rebaixos: planta geral com codigo/nome, lista, edicao, nome, avisos da NBR 9050 e secoes do corredor."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixo, "Rebaixo de meio-fio", "Cria Transition Sets de rebaixo no Corridor."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoHachura, "Redesenhar hachuras dos rebaixos", "Refaz a hachura em planta de todos os rebaixos do desenho e mostra quantas sairam."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessia, "Travessia entre rebaixos", "Lombofaixa elevada ou semi-elevada ligando dois rebaixos frente a frente: platô 3D sobre a superfície de topo do corredor, tampa de concreto na sarjeta, hachura, faixa e triângulos em planta; acerta a altura e centraliza os rebaixos."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaUnir, "Unir travessias do cruzamento", "Une as travessias de um cruzamento num plato so, limitado pelo meio-fio; em cada travessia fica so a rampa de fora. Tambem separa."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaCruzamento, "Travessia: cruzamento inteiro", "Clique 2 pontos nos meios-fios de cada entrada/saida (onde comeca a rampa); o plato fecha a regiao entre as bordas pelo meio-fio, com rampas para fora, faixas nos rebaixos e grelha so no meio-fio rebaixado. Opcao Automatico: um clique no meio. U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaSelecionar, "Selecionar lombofaixas no desenho", "Seleciona no desenho (grips) as pecas das travessias, todas ou clicando, com filtro (tudo, solidos, plato, grelhas, vigas, sinalizacao, planta): para exportar IFC, mudar layer, isolar."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoSelecionarPainel, "Selecionar no desenho o marcado no painel", "Usado pelo botao Selecionar no desenho do painel de rebaixos: seleciona (grips) os objetos marcados no painel."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaPlanta, "Ocultar/mostrar lombofaixas em planta", "Oculta ou mostra a representacao das travessias em planta (hachuras do plato, rampas, faixa e triangulos); os solidos 3D ficam. Clique de novo para voltar."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaApagar, "Apagar travessia clicando", "Clique na lombofaixa (plato, grelha, viga, faixa) de uma ou mais travessias e confirme: os solidos saem. U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfTravessiaRefazer, "Refazer travessias", "Redesenha as travessias depois de mexer no corredor ou nos rebaixos."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoApagar, "Remover rebaixo clicando", "Clique em cima de um ou mais rebaixos no desenho (hachura ou meio-fio) e confirme: saem os Transition Sets, as secoes e a hachura. U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoAcertar, "Acertar altura final", "Refaz os rebaixos cuja altura obtida no trecho difere da pedida (mais de 2 mm): com MFSARJETA 1.27+ grava a altura final direta, com peca antiga acerta o REB secao por secao. Mostra a lista e pede confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoReconstruir, "Reconstruir e finalizar pendentes", "Modo de Rebuild manual: um Rebuild por corredor dos rebaixos lancados sem Rebuild e a finalizacao deles (altura final, hachuras, aviso das travessias). Mostra a lista e pede confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoRenumerar, "Renumerar rebaixos", "Os rebaixos tem numero fixo (dado na insercao). Renumera por ordem de insercao (fecha os buracos) ou por posicao (corredor, baseline, estaca), a partir de um numero inicial; as travessias ligadas trocam o rotulo. Lista e confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoSemAlvo, "Ignorar alvo do topo do meio-fio", "Nas regioes do corredor da inicial ate a final, tira o alvo de elevacao do topo do meio-fio (TOPO_ELEV do MFSARJETA): o meio-fio fica com a altura da subassembly. Escolhe o lado; lista e confirmacao; o mapeamento fica guardado no desenho e a opcao Restaurar devolve; U desfaz."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoModoRebuild, "Rebuild automatico / manual", "Troca o modo de Rebuild dos rebaixos: automatico (cada rebaixo faz o Rebuild) ou manual (fica pendente ate Reconstruir pendentes). No manual, oferece desligar o Rebuild automatico do Civil nos corredores."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoLimpar, "Limpar rebaixos removidos", "Apaga de vez os Transition Sets de rebaixos removidos ou presos a uma peca que nao existe mais."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoCfg, "Configurar rebaixo", "Configura presets do MFREBAIXO."),
                    new CommandDefinition(C3DCommands.Corridor.MfRebaixoHelp, "Ajuda rebaixo", "Mostra a ajuda do MFREBAIXO.")
                }),

            new(
                "Corridor",
                "Array associativo de solidos",
                C3DVersions.SolidArray,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.SolidArray, "Array de solidos", "Distribui Solid3d nos vertices de AutoCorridorFeatureLine."),
                    new CommandDefinition(C3DCommands.Corridor.SolidCfg, "Configurar offsets", "Define offsets XYZ padrao do array."),
                    new CommandDefinition(C3DCommands.Corridor.SolidAtualizar, "Atualizar array", "Atualiza os solidos existentes no proprio objeto (apagados continuam fora) ou recria o conjunto."),
                    new CommandDefinition(C3DCommands.Corridor.SolidEditar, "Editar conjunto", "Edita offsets do conjunto."),
                    new CommandDefinition(C3DCommands.Corridor.SolidItem, "Editar item", "Edita, desassocia ou reassocia um unico solido."),
                    new CommandDefinition(C3DCommands.Corridor.SolidHelp, "Ajuda array", "Mostra a ajuda do C3DSOLIDARRAY.")
                }),

            new(
                "Corridor",
                "Ligacao tubular entre linhas",
                C3DVersions.SolidLink,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.SolidLigar, "Ligar linhas", "Liga N pontos de duas linhas com estais Solid3d: desconto % nas pontas, material, layer proprio e Property Set C3D_ESTAI."),
                    new CommandDefinition(C3DCommands.Corridor.SolidLigarEditar, "Editar ligacao", "Altera pontos, descontos, diametro, material, area, layer ou sentido de um conjunto e recria os estais."),
                    new CommandDefinition(C3DCommands.Corridor.SolidLigarAtualizar, "Atualizar ligacoes", "Atualiza os estais existentes no proprio objeto (apagados continuam fora) ou recria o conjunto."),
                    new CommandDefinition(C3DCommands.Corridor.SolidLigarTooltip, "Tooltip estais", "Liga ou desliga o tooltip com os dados do Property Set C3D_ESTAI ao passar o cursor."),
                    new CommandDefinition(C3DCommands.Corridor.SolidLigarHelp, "Ajuda ligacao", "Mostra a ajuda do C3DSOLIDLIGAR.")
                }),

            new(
                "Corridor",
                "Solidos em planta / 3D",
                C3DVersions.PlanVisibility,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.OcultarPlanta, "Solidos em planta", "Em planta, solidos dos layers configurados ficam ocultos ou so com arestas visiveis (linhas ocultas removidas, mesmo em 2D Wireframe e na plotagem); normais no 3D."),
                    new CommandDefinition(C3DCommands.Corridor.PlantaAtualizar, "Atualizar planta", "Recalcula as arestas visiveis em planta de todos os solidos (modo Exato).")
                }),

            new(
                "Corridor",
                "Ordem dos fills",
                C3DVersions.FillOrder,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.OrdemFill, "Ordem dos fills", "Escolhe qual Material Area Fill do Code Set Style fica por cima em planta: o plugin redesenha o Corridor na tela e na plotagem com os fills na ordem da lista (so com o plugin carregado).")
                }),

            new(
                "Corridor",
                "Passagem semi-elevada",
                C3DVersions.RaisedCrossing,
                new[]
                {
                    new CommandDefinition(C3DCommands.Corridor.Passagem, "Criar passagem", "Cria um unico Solid3d para duas vias com canteiro: 4 Feature Lines, rampas nas vias e conector central sem rampas."),
                    new CommandDefinition(C3DCommands.Corridor.PassagemEditar, "Editar passagem", "Edita plato, extensao, rampas, altura H, posicao ou ancoragem e atualiza o Property Set."),
                    new CommandDefinition(C3DCommands.Corridor.PassagemGrupo, "Editar em grupo", "Aplica parâmetros comuns e atualiza várias passagens selecionadas."),
                    new CommandDefinition(C3DCommands.Corridor.PassagemAtualizar, "Atualizar passagens", "Reconstrói passagens após alteração das 4 Feature Lines e atualiza o Property Set C3D_PASSAGEM."),
                    new CommandDefinition(C3DCommands.Corridor.PassagemCfg, "Configurar passagem", "Configura extensão transversal, comprimento padrão das rampas e passo de amostragem."),
                    new CommandDefinition(C3DCommands.Corridor.PassagemHelp, "Ajuda passagem", "Mostra as regras e comandos do módulo de passagem semi-elevada.")
                }),

            new(
                "Quadros",
                "Quadro de ruas",
                C3DVersions.QuadroRuas,
                new[]
                {
                    new CommandDefinition(C3DCommands.Quadros.Ruas, "Quadro de ruas",
                        "Exporta o quadro de ruas (.xlsx): nome, estaqueamento, extensao, largura, area e coordenadas geograficas DMS de inicio e fim, a partir dos eixos.")
                }),

            new(
                "Viario",
                "Rede viaria",
                C3DVersions.Viario,
                new[]
                {
                    new CommandDefinition(C3DCommands.Viario.Painel, "Painel viario",
                        "Janela flutuante com todos os comandos da rede viaria (icones e ilustracoes), secoes com corte transversal, lista de eixos com mapa, sinalizacao previa, Civil e configuracao."),
                    new CommandDefinition(C3DCommands.Viario.Eixo, "Lancar eixo",
                        "Lanca eixos (retas e arcos) com preview: bordos, meio-fio, calcada, canteiro e esquinas aparecem enquanto desenha."),
                    new CommandDefinition(C3DCommands.Viario.Faixas, "Secao por faixas",
                        "Clique na via e monte a secao faixa a faixa (rolamento, onibus, ciclofaixa, estacionamento, canteiro, calcada), com largura, sentido e o corte cotado na hora; avisa quando passa da largura disponivel."),
                    new CommandDefinition(C3DCommands.Viario.Corte, "Corte ao vivo",
                        "Painel viario com o corte transversal da via na estaca do cursor, medido na rede: alargamentos, conversoes, ilhas e esquinas aparecem com a largura que tem ali."),
                    new CommandDefinition(C3DCommands.Viario.Vista3D, "Cruzamento em 3D",
                        "Painel viario com a rede em 3D, refeita enquanto voce desenha ou arrasta um eixo: elevacoes pelo Profile ou pela Surface, raios, rampas, caimentos e pontos baixos; o raio muda no proprio 3D."),
                    new CommandDefinition(C3DCommands.Viario.Raio, "Raio de esquina",
                        "Muda o raio de uma esquina, de uma ilha inteira ou de todas as esquinas de um eixo, arrastando o mouse com preview."),
                    new CommandDefinition(C3DCommands.Viario.Modelos, "Modelos de intersecao",
                        "Janela com intersecoes parametrizadas (cruz, T, Y, gotas, faixas livres, conversao, rotatorias) e insercao com ponto e rotacao."),
                    new CommandDefinition(C3DCommands.Viario.Ponto, "Ponto de alargamento",
                        "Alarga a via puxando o meio-fio: clique nele, arraste o ponto e a pista abre ate ali, concordada com raio de 3 m; os pontos se arrastam, se apagam e aceitam a largura digitada."),
                    new CommandDefinition(C3DCommands.Viario.Super, "Superelevacao",
                        "Superelevacao das curvas: clique na curva e confirme a taxa que a velocidade pede, ou digite outra; a transicao sai pronta e pode ser digitada. O 3D, a Surface, os Profiles dos bordos e a Superelevation dos Alignments acompanham."),
                    new CommandDefinition(C3DCommands.Viario.Alargar, "Alargamento / taper",
                        "Faixa adicional (conversao a direita/esquerda) na aproximacao, com armazenamento arrastavel e taper reto ou suave."),
                    new CommandDefinition(C3DCommands.Viario.Gota, "Gota",
                        "Ilha em gota na aproximacao (Tipo II), com alargamento da pista em volta."),
                    new CommandDefinition(C3DCommands.Viario.Conversao, "Conversao no canteiro",
                        "Faixa de conversao a esquerda tirada do canteiro central (Tipo IV)."),
                    new CommandDefinition(C3DCommands.Viario.Abertura, "Abertura de canteiro",
                        "Abertura do canteiro central para retorno, no meio da quadra."),
                    new CommandDefinition(C3DCommands.Viario.Livre, "Faixa livre a direita",
                        "Esquina com faixa livre de conversao a direita e ilha triangular (Tipo III)."),
                    new CommandDefinition(C3DCommands.Viario.ElemRemover, "Remover elemento",
                        "Remove alargamento, gota, conversao, abertura, faixa livre ou superelevacao clicando perto dele."),
                    new CommandDefinition(C3DCommands.Viario.Rede, "Rede viaria",
                        "Secoes (pista, canteiro, sarjeta, meio-fio, calcada, raio), rotatoria, adicionar/atribuir/remover eixos, desvincular/revincular linhas, atualizar e ligar/desligar a atualizacao automatica (redes grandes)."),
                    new CommandDefinition(C3DCommands.Viario.Civil, "Objetos do Civil",
                        "Gera e mantem os objetos do Civil da rede: Alignments (eixos, bordos LD/LE e curb returns), Profiles (greide, chegada nas principais, bordos e esquinas) e uma Surface da rede inteira."),
                    new CommandDefinition(C3DCommands.Viario.Ilha, "Eliminar ilha",
                        "Clique dentro de uma ilha (anel de meio-fio, canteiro ou gota) para elimina-la; Restaurar/Todas desfaz."),
                    new CommandDefinition(C3DCommands.Viario.Sinal, "Sinalizacao horizontal",
                        "Sinalizacao horizontal previa num bloco unico (divisoria, faixas, faixas de pedestres, retencao) que acompanha a rede."),
                    new CommandDefinition(C3DCommands.Viario.Placas, "Placas verticais (SinC)",
                        "Importa as placas de um projeto (JSON/CSV) e insere cada uma no padrao do SinC (bloco T-xxx_SV com os atributos e linha de chamada), amarrada ao eixo mais proximo: eixo, estaca e lado; nomeia os eixos pela rota/trecho das placas."),
                    new CommandDefinition(C3DCommands.Viario.Atrativos, "Atrativos turisticos (KMZ)",
                        "Importa os pontos de um KML/KMZ (atrativos turisticos) como blocos VIARIO-ATRATIVO: circulo com hachura transparente, raio = escala do bloco, nome e categoria em atributos; lista no painel viario."),
                    new CommandDefinition(C3DCommands.Viario.Copiar, "Copiar rede para outro desenho",
                        "Leva eixos escolhidos (ou todos) para outro desenho aberto, com secoes, raios de esquina, faixas livres, ilhas eliminadas e configuracao; a rede e refeita la."),
                    new CommandDefinition(C3DCommands.Viario.Hachura, "Hachura do pavimento",
                        "Hachura unica so da regiao de pavimento (contorno pelas faces de meio-fio; quadras, canteiros e ilhas como furos), que acompanha a rede."),
                    new CommandDefinition(C3DCommands.Viario.Cotar, "Cotar faixas",
                        "Um clique sobre o eixo cria a cadeia de cotas da secao naquela estaca (faixas, canteiro, passeio) e a largura total."),
                    new CommandDefinition(C3DCommands.Viario.Teste, "Autoteste",
                        "Confere os Alignments, os Profiles e a Surface do Civil contra a rede e grava relatorio em %TEMP%."),
                    new CommandDefinition(C3DCommands.Viario.Diag, "Diagnostico API Civil",
                        "Lista por reflexao o que a API do Civil expoe para alinhamentos, perfis offset, intersecoes e curb returns (somente leitura).")
                }),

            new(
                "Feature Lines",
                "Feature Lines",
                null,
                new[]
                {
                    new CommandDefinition(C3DCommands.FeatureLines.ZSet, "Ajustar Z", "Ferramenta de elevacao de Feature Line."),
                    new CommandDefinition(C3DCommands.FeatureLines.SetPv, "Editar vertices", "Seleciona e altera elevacoes de vertices."),
                    new CommandDefinition(C3DCommands.FeatureLines.RenomearCorte, "Renomear por corte", "Renomeia Feature Lines selecionadas por ordem de corte."),
                    new CommandDefinition(C3DCommands.FeatureLines.CopiarGeometria, "Feature line: copiar geometria de polilinha", "A feature line existente passa a ter a geometria em planta de uma polilinha, sem ser recriada (mesmo handle: corredores continuam ligados). Elevacao pela antiga; a ultima regiao do corredor vai ate o novo fim. Resumo, confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.FeatureLines.Origem, "Feature line: mudar o ponto de origem", "Numa feature line fechada, a estaca 0 passa para o ponto clicado, sem mudar geometria, elevacoes nem o objeto; regioes, transicoes/rebaixos, secoes extras e overrides do corredor vao junto (mesmo lugar fisico). Confere se e fechada de verdade. Resumo, confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.FeatureLines.Fechadas, "Feature lines que parecem fechadas", "Lista as feature lines abertas com as pontas coladas (parecem fechadas) e oferece fechar de verdade (mesmo objeto). Confirmacao; U desfaz."),
                    new CommandDefinition(C3DCommands.FeatureLines.Weed, "Weed so de pontos de elevacao", "Copia do WEEDFEATURES do Civil 3D (mesma janela, criterios, contagem e preview) com a opcao Weed only elevation points: ligada, nenhum PI e removido. U desfaz."),
                    new CommandDefinition(C3DCommands.FeatureLines.ElevPerfil, "Elevacoes pelo perfil", "Edita a elevacao de varios pontos da feature line de uma vez, escolhendo o trecho no profile view (o do QUICKPROFILE ou outro): ponto inicial e final como no Set Grade/Slope Between Points, marcas nos pontos, e as opcoes Grade (rampa, talude, elevacao ou diferenca), Elevation, Raise, Flatten, Surface e Profile (trecho paralelo a um greide de referencia, com declividade constante). Curve faz a concordancia vertical entre duas tangentes, com previa ao vivo ao puxar o cursor. Undo dentro do comando; U desfaz tudo.")
                }),

            new(
                "Superficies",
                "Superficies",
                null,
                new[]
                {
                    new CommandDefinition(C3DCommands.Superficies.ReadScheme, "Ler esquema", "Le o esquema de analise da superficie."),
                    new CommandDefinition(C3DCommands.Superficies.ColorAuto, "Cores automaticas", "Aplica faixas de cor de corte/aterro."),
                    new CommandDefinition(C3DCommands.Superficies.SlopeFilter, "Filtro de talude", "Filtra a superficie pela inclinacao."),
                    new CommandDefinition(C3DCommands.Superficies.TrimLines, "Recortar linhas", "Recorta linhas usando a geometria da superficie."),
                    new CommandDefinition(C3DCommands.Superficies.Cortar1Mm, "Fresta 1 mm", "Cria boundary de 1 mm para corte localizado.")
                }),

            new(
                "Geometria",
                "Diagnostico geometrico",
                null,
                new[]
                {
                    new CommandDefinition(C3DCommands.Geometria.PointNormalDebug, "Normal de plano", "Diagnostica o vetor normal definido por tres pontos.")
                }),

            new(
                "Corridor",
                "Exportar IFC 4.3",
                C3DVersions.Ifc,
                new[]
                {
                    new CommandDefinition(C3DCommands.Ifc.Exportar, "Exportar IFC 4.3",
                        "Exporta IFC 4.3 escolhendo os objetos (corredores, alinhamentos, lombofaixas, superfícies, redes) e a classe IFC de cada layer ou estilo. Grava apenas o arquivo .ifc."),
                    new CommandDefinition(C3DCommands.Ifc.Relatorio, "Resumo da exportacao IFC",
                        "Executado pelo C3DIFC ao final da exportação: grava o nome do projeto e do local no IFC e gera o resumo.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Ifc.CodeSet, "Acertar Code Set para o IFC",
                        "Acerta o Code Set Style dos corredores para o IFC: cria o item da sarjeta (shape SARJETA, link BASICO) e poe Render Material (concreto no meio-fio, sarjeta e calcada; asfalto no pavimento). Mostra a lista antes e pede confirmacao; U desfaz.")
                }),

            new(
                "Corridor",
                "Visualizador de secao",
                C3DVersions.Secao,
                new[]
                {
                    new CommandDefinition(C3DCommands.Secao.Painel, "Visualizador de secao",
                        "Janela propria (fora da viewport) com o corte de uma caixa - linha em planta, profundidades e faixa de elevacao - por superficies, corredores, tubos, solidos, blocos, feature lines e pontos, com faixa de vista por elemento; secao do corredor estaca a estaca, comparacao e vista 3D recortada na caixa."),
                    new CommandDefinition(C3DCommands.Secao.Corte, "Nova caixa de corte",
                        "Linha de corte por pontos ou polilinha existente, com profundidades a frente e atras; a polilinha (layer SECAO-CORTE) guarda a caixa e a janela acompanha os grips."),
                    new CommandDefinition(C3DCommands.Secao.Desenhar, "Desenhar secao no model",
                        "Leva a secao mostrada na janela para o desenho como polilinhas 2D, com moldura, elevacoes e distancias.")
                }),

            new(
                "Layouts",
                "Explorador de layouts",
                C3DVersions.Layouts,
                new[]
                {
                    new CommandDefinition(C3DCommands.Layouts.Painel, "Explorador de layouts",
                        "Janela no molde do Project Explorer: layouts com miniatura e viewports, renomear/reordenar/copiar/excluir, viewports (travar, ligar, escala), numeracao de pranchas, layer state nas viewports e carimbo em lote."),
                    new CommandDefinition(C3DCommands.Layouts.Viewports, "Viewports", "Abre o explorador na categoria Viewports."),
                    new CommandDefinition(C3DCommands.Layouts.LayerState, "Layer state nas viewports", "Abre o explorador na categoria Layer state."),
                    new CommandDefinition(C3DCommands.Layouts.Carimbo, "Carimbo em lote", "Abre o explorador na categoria Carimbo."),
                    new CommandDefinition(C3DCommands.Layouts.PageSetup, "Page setup em lote",
                        "Abre o explorador na categoria Page setup: aplicar page setup nomeado ou plotter/papel/CTB em varios layouts, importar de DWG/DWT."),
                    new CommandDefinition(C3DCommands.Layouts.MapaChave, "Mapa-chave",
                        "[Janela/Base/Corredor/Mascara/Espessura/Area/Inserir/preVia/Mover/Gerar/Atualizar/Remover/Painel]: mapa-chave em cada layout com contorno e numero das folhas e hachura da folha atual, atualizado sozinho.",
                        Submenu: new[]
                        {
                            new SubmenuItem("Previa e ajuste", "Janela", "Janela com a previa do mapa: rotacao e tamanho ao vivo, seta do norte, aplicar nas pranchas e apagar."),
                            new SubmenuItem("Painel do mapa-chave", "Painel", "Abre o explorador de layouts na aba Mapa-chave (aparencia por prancha, estilos)."),
                            new SubmenuItem("Base no Model", "Base", "Seleciona no Model os objetos do mapa (eixos, quadras, corredor...)."),
                            new SubmenuItem("Corredor no mapa", "Corredor", "Escolhe as feature lines e as hachuras de links/shapes dos corredores da base."),
                            new SubmenuItem("Mascara", "MAscara", "Contorno no Model que recorta a base; o mapa mostra e enquadra so o que esta dentro."),
                            new SubmenuItem("Espessura das linhas", "Espessura", "Espessura (mm) das linhas da base e do contorno das folhas."),
                            new SubmenuItem("Lugar em todas as pranchas", "Area", "Caixa do mapa no papel, igual para todas as pranchas."),
                            new SubmenuItem("Lugar so nesta prancha", "Inserir", "Caixa propria do mapa no layout atual (vale em prancha sem viewport)."),
                            new SubmenuItem("Previa", "preVia", "Mostra o mapa numa caixa do layout atual, sem gravar nada."),
                            new SubmenuItem("Reler a base do Model", "Gerar", "Refaz a base a partir dos objetos do Model (depois de mudar o corredor ou a base) e redesenha os mapas."),
                            new SubmenuItem("Redesenhar mapas", "Atualizar", "Redesenha os mapas com a base atual (folhas, numeros e destaque)."),
                            new SubmenuItem("Apagar mapa-chave", "Remover", "Apaga o mapa-chave de todas as pranchas (a base e as escolhas ficam guardadas).")
                        }),
                    new CommandDefinition(C3DCommands.Layouts.Pranchas, "Pranchas do eixo",
                        "[Painel/Atualizar/PontoPerfis]: frames ao longo do eixo no tamanho da viewport de planta, uma prancha por frame e um perfil por folha no tamanho da viewport de perfil; mover o frame atualiza tudo."),
                    new CommandDefinition(C3DCommands.Layouts.Prancha, "Inserir prancha",
                        "Bloco de prancha (A0 a A4 ou livre) com estendimentos, margens e dobras, na origem ou no ponto clicado; configuracao na aba Prancha do explorador."),
                    new CommandDefinition(C3DCommands.Layouts.Numerar, "Numerar pranchas",
                        "[Configurar/Atualizar]: numero e total nos textos marcados (busca com filtros no explorador ou clique no Configurar), na ordem das abas."),
                    new CommandDefinition(C3DCommands.Layouts.CodigoPrancha, "Codigo da prancha",
                        "O texto do carimbo que mostrava o nome do arquivo passa a mostrar o nome da aba de cada prancha (campo); oferece renomear as abas para o codigo com o sequencial antes da revisao (arquivo ...-PLA-R00, aba ...-PLA-001-R00)."),
                    new CommandDefinition(C3DCommands.Layouts.Renumerar, "Renumerar layouts",
                        "Renomeia todas as abas, na ordem, para prefixo + numero (pergunta o prefixo, os algarismos e o numero inicial). U desfaz."),
                    new CommandDefinition(C3DCommands.Layouts.Norte, "Seta do norte",
                        "[Tamanho/Girar]: insere a seta do norte (Arrow10 do Civil) no ponto clicado do layout, girada pela viewport embaixo dela; Girar acerta todos os nortes pelas viewports (as sheets do Plan & Profile fazem sozinhas)."),
                    new CommandDefinition(C3DCommands.Layouts.EscalaGrafica, "Escala grafica",
                        "Escala grafica pela escala da viewport escolhida (ex-ESCALAGRAF_V2.LSP): ate quantos metros, altura do texto e o canto inferior esquerdo da barra."),
                    new CommandDefinition(C3DCommands.Layouts.Conjunto, "Malha, norte e escala",
                        "Malha de coordenadas, norte e escala grafica de uma vez, direto no layout, pelo padrao lido de uma viewport ajustada a mao."),
                    new CommandDefinition(C3DCommands.Layouts.Replicar, "Replicar nas pranchas",
                        "Copia os objetos selecionados no layout atual para as pranchas marcadas numa lista, na mesma posicao do papel ou deslocados (ponto base e destino); Substituir refaz as copias anteriores; palavra-chave Remover na selecao apaga so as copias do plugin."),
                    new CommandDefinition(C3DCommands.Layouts.GirarLeaders, "Leaders pela viewport",
                        "Gira o texto dos leaders (MLEADER e LEADER) para ficar horizontal na viewport com vista girada: todos os visiveis na viewport ou os selecionados. As setas ficam no lugar.")
                }),

            new(
                "PEDs",
                "Locacao de PEDs",
                C3DVersions.Peds,
                new[]
                {
                    new CommandDefinition(C3DCommands.Peds.Ficha, "Ficha do PED",
                        "Janela que acompanha a selecao: clique num bloco PED e veja a ficha (larguras atual x proposta, abrigo, embarques, distancias, obs, foto do local e mapa)."),
                    new CommandDefinition(C3DCommands.Peds.Importar, "Importar PEDs",
                        "Le a planilha de proposta (.xlsx) e o KMZ: insere o bloco PED em cada ponto (dados em atributos) e a ficha em tabela com foto e mapa num multileader preso ao simbolo (arrasta pelo grip, layers por PED)."),
                    new CommandDefinition(C3DCommands.Peds.Atualizar, "Atualizar da planilha",
                        "Rele a planilha gravada (nova revisao) e as imagens, sem mexer na posicao dos blocos ja inseridos."),
                    new CommandDefinition(C3DCommands.Peds.Locar, "Locar / mover PED",
                        "Insere ou move um PED clicando no ponto (para os que nao estao no KMZ), com rotacao opcional."),
                    new CommandDefinition(C3DCommands.Peds.Vista, "Ponto / ficha / foto",
                        "Troca a vista dos PEDs (todos ou selecionados): so o simbolo, simbolo + ficha, ou ficha + foto e mapa, ligando/desligando as layers de cada PED (o mesmo que se faz sem o plugin)."),
                    new CommandDefinition(C3DCommands.Peds.Campos, "Itens da ficha",
                        "Escolhe quais linhas da ficha (cabecalho, larguras, complementares, obs) e se foto/mapa aparecem nos multileaders; refaz todas as fichas.")
                }),

            new(
                "LISPs",
                "Utilitarios (ex-LISP)",
                C3DVersions.Utilitarios,
                new[]
                {
                    new CommandDefinition(C3DCommands.Utilitarios.AllToRgb, "Cores ACI para RGB", "Converte a cor ACI para RGB: dos objetos, das layers deles ou dos dois.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.Tlen, "Comprimento total", "Soma o comprimento das curvas selecionadas.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.JobeCount, "Numerar textos", "Acrescenta numero sequencial aos textos, na ordem de leitura.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.SmartHatch, "Hachura ignorando gaps", "Hachura SOLID clicando dentro de area com aberturas no contorno.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.LsLayouts, "Layer state em layouts", "Abre o explorador de layouts na categoria Layer state.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.Moff, "Varios offsets", "Varios offsets em polilinhas fechadas, para dentro ou para fora.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.MoffSet, "Varios offsets (alias)", "Mesmo que MOFF.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.SeparaCurvas, "Separar curvas por raio", "Quebra polilinhas em retos, curvas acima e ate o raio limite.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.Kb, "Marcacao de meio-fio", "Face do meio-fio e linha central tracejada na layer Kerb Line.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.Pp, "Unir polilinhas", "PEDIT Join com tolerancia 0,01.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.ObjLayers, "Copiar Object Layers", "Copia so a aba Object Layers das Drawing Settings de outro DWG/DWT.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.OrdemDesenho, "Copiar ordem de desenho", "Copia a ordem de desenho (draw order) de outro DWG/DWT, por layer ou por objeto."),
                    new CommandDefinition(C3DCommands.Utilitarios.CopiarLayers, "Importar propriedades de layer", "Copia as propriedades globais das layers (On, Freeze, Lock, Color, Linetype, Lineweight, Transparency, Plot) de outro DWG/DWT; xrefs de nomes diferentes sao casados na janela de correspondencia."),
                    new CommandDefinition(C3DCommands.Utilitarios.UnirHachuras, "Unir hachuras picadas", "Remonta o contorno de hachuras quebradas em pedacos encostados (ex.: filled regions do Revit) e troca por uma hachura associativa.", ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.Utilitarios.ByBlock, "Conteudo do bloco em ByBlock", "Passa o conteudo do bloco (e dos blocos de dentro) para ByBlock: cor, tipo de linha, espessura, transparencia e estilo de plotagem; layer mantida ou unica; opcao de explodir os aninhados.")
                }),

            new(
                "LISPs",
                "LISPs embutidas",
                C3DVersions.LispTools,
                new[]
                {
                    new CommandDefinition(C3DCommands.LispTools.Painel, "Ferramentas e LISPs",
                        "Lista de todas as ferramentas (nativas e LISPs) com icone, nome, comando e descricao; duplo clique executa."),
                    new CommandDefinition(C3DCommands.LispTools.Lista, "Lista na linha de comando",
                        "Mostra as LISPs embutidas com explicacao e modo de uso na linha de comando.",
                        ShowInRibbon: false),
                    new CommandDefinition(C3DCommands.LispTools.Carregar, "Recarregar LISPs",
                        "Regrava as LISPs na pasta local e registra os comandos de novo no desenho atual.",
                        ShowInRibbon: false)
                }),

            new(
                "Diagnostico",
                "Plugin / sessao",
                null,
                new[]
                {
                    new CommandDefinition(C3DCommands.Diagnostico.TesteDll, "Teste DLL", "Confirma o carregamento basico da DLL."),
                    new CommandDefinition(C3DCommands.FeatureLines.Descarregar, "Aviso de recarga", "Comando legado; explica que a DLL .NET nao e descarregada na sessao atual.")
                },
                ShowInRibbon: false)
        };

    /// <summary>Modulos que vao para a Ribbon: marcados pelo usuario (C3DMODULOS) e com comandos de Ribbon.</summary>
    public static IEnumerable<ModuleDefinition> RibbonModules =>
        Modules.Where(module =>
            module.ShowInRibbon &&
            ModuleSettings.IsEnabled(module) &&
            module.Commands.Any(command => command.ShowInRibbon));

    public static void WriteTree(Editor ed, bool includeDescriptions = false)
    {
        foreach (IGrouping<string, ModuleDefinition> category in Modules.GroupBy(m => m.Category))
        {
            ed.WriteMessage($"\n+ {category.Key}");

            foreach (ModuleDefinition module in category)
            {
                string version = string.IsNullOrWhiteSpace(module.Version)
                    ? string.Empty
                    : $" v{module.Version}";

                if (!ModuleSettings.IsEnabled(module))
                {
                    ed.WriteMessage($"\n  |-- {module.Name}{version}  (desativado em {C3DCommands.Core.Modulos})");
                    continue;
                }

                ed.WriteMessage($"\n  |-- {module.Name}{version}");

                foreach (CommandDefinition command in module.Commands)
                {
                    ed.WriteMessage($"\n  |   |-- {command.Name}");
                    if (includeDescriptions)
                        ed.WriteMessage($" - {command.Description}");
                }
            }
        }
    }
}
