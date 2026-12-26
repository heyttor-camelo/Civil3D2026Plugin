namespace Civil3D2026Plugin.Infrastructure;

/// <summary>
/// Fonte unica para os nomes publicos dos comandos.
///
/// Para renomear um comando no futuro, altere SOMENTE a constante correspondente
/// neste arquivo. Os CommandMethod e o catalogo de comandos usam estas constantes.
/// </summary>
public static class CommandNames
{
    public static class Core
    {
        public const string Help = "C3DHELP";
        public const string Ribbon = "C3DRIBBON";
        public const string RibbonReset = "C3DRIBBONRESET";
        public const string Modulos = "C3DMODULOS";
        public const string Log = "C3DLOG";
    }

    public static class Drenagem
    {
        public const string Excel = "DRENEXCEL";
        public const string ExcelPreview = "DRENEXCELPREVIEW";
        public const string ExcelHelp = "DRENEXCELHELP";

        public const string Num = "DRENNUM";
        public const string NumPreview = "DRENNUMPREVIEW";
        public const string NumHelp = "DRENNUMHELP";
        public const string NumClassico = "DRENNUMCLASSICO";
    }

    /// <summary>HYDRO: apoio a Pipe Network (painel C3DHYDRO e comandos HY* de edicao no model).</summary>
    public static class Hydro
    {
        public const string Painel = "C3DHYDRO";
        public const string Redes = "C3DHYDROREDES";
        public const string Estruturas = "C3DHYDROESTRUTURAS";
        public const string Tubos = "C3DHYDROTUBOS";
        public const string Bacias = "C3DHYDROBACIAS";
        public const string Calculo = "C3DHYDROCALCULO";
        public const string Verificacao = "C3DHYDROVERIFICAR";
        public const string Saidas = "C3DHYDROSAIDAS";
        public const string Aplicar = "HYAPLICAR";

        public const string Fundo = "HYFUNDO";
        public const string Decliv = "HYDECLIV";
        public const string Tampa = "HYTAMPA";
        public const string Trocar = "HYTROCAR";
        public const string Igualar = "HYIGUALAR";
        public const string Conectar = "HYCONECTAR";
        public const string Mover = "HYMOVER";
        public const string Inserir = "HYINSERIR";
        public const string Remover = "HYREMOVER";
        public const string Caminho = "HYCAMINHO";
        public const string Inverter = "HYINVERTER";

        public const string Bacia = "HYBACIA";
        public const string LigarBacia = "HYLIGARBACIA";
        public const string Tc = "HYTC";

        public const string Calcular = "HYCALCULAR";
        public const string Verificar = "HYVERIFICAR";
        public const string Dimensionar = "HYDIMENSIONAR";
        public const string Tabela = "HYTABELA";

        public const string Lancar = "HYLANCAR";

        public const string Catalogo = "HYCATALOGO";
        public const string Entrar = "HYENTRAR";
        public const string Medidas = "HYMEDIDAS";
        public const string Selecionar = "HYSELECIONAR";

        public const string Regras = "HYREGRAS";
        public const string Regra = "HYREGRA";
        public const string RegrasAuto = "HYREGRASAUTO";
        public const string Dica = "HYDICA";
    }

    public static class Qto
    {
        public const string Painel = "C3DQTO";
        public const string Estudo = "QTOESTUDO";
        public const string Todos = "QTOTODOS";
        public const string GeoTeste = "QTOGEOTESTE";
        public const string Help = "QTOHELP";
        public const string Teste = "TESTEQTO";
    }

    public static class Pavimento
    {
        public const string Painel = "C3DPAVIMENTO";
        public const string Trecho = "C3DPAVTRECHO";
        public const string Numerar = "C3DPAVNUMERAR";
        public const string Unir = "C3DPAVUNIR";
        public const string Apagar = "C3DPAVAPAGAR";
        public const string Hachuras = "C3DPAVHACHURA";
        public const string Reler = "C3DPAVRELER";
        public const string Layer = "C3DPAVLAYER";
        public const string Selecionar = "C3DPAVSELECIONAR";
        public const string Importar = "C3DPAVIMPORTAR";
        public const string Implantar = "C3DPAVIMPLANTAR";
        public const string Solidos = "C3DPAVSOLIDOS";
        public const string Diagrama = "C3DPAVDIAGRAMA";
        public const string TextoFaixas = "C3DPAVTEXTOFAIXAS";
        public const string Legenda = "C3DPAVLEGENDA";
        public const string Zerar = "C3DPAVZERAR";
        public const string DivisaManual = "C3DPAVDIVISA";
        public const string Prolongar = "C3DPAVPROLONGAR";
        public const string Executar = "C3DPAVEXEC";
    }

    public static class Corridor
    {
        public const string Split = "CORRSPLIT";
        public const string MfRebaixo = "MFREBAIXO";
        public const string MfRebaixoCfg = "MFREBAIXOCFG";
        public const string MfRebaixoHelp = "MFREBAIXOHELP";
        public const string MfRebaixoPainel = "MFREBAIXOPAINEL";
        public const string MfRebaixoHachura = "MFREBAIXOHACHURA";
        public const string MfRebaixoLimpar = "MFREBAIXOLIMPAR";
        public const string MfRebaixoApagar = "MFREBAIXOAPAGAR";
        public const string MfRebaixoAcertar = "MFREBAIXOACERTAR";
        public const string MfRebaixoReconstruir = "MFREBAIXORECONSTRUIR";
        public const string MfRebaixoRenumerar = "MFREBAIXORENUMERAR";
        public const string MfRebaixoSemAlvo = "MFREBAIXOSEMALVO";
        public const string MfRebaixoModoRebuild = "MFREBAIXOMODOREBUILD";
        public const string MfTravessia = "MFTRAVESSIA";
        public const string MfTravessiaRefazer = "MFTRAVESSIAREFAZER";
        public const string MfTravessiaUnir = "MFTRAVESSIAUNIR";
        public const string MfTravessiaCruzamento = "MFTRAVESSIACRUZAMENTO";
        public const string MfTravessiaApagar = "MFTRAVESSIAAPAGAR";
        public const string MfTravessiaPlanta = "MFTRAVESSIAPLANTA";
        public const string MfTravessiaSelecionar = "MFTRAVESSIASELECIONAR";
        public const string MfRebaixoSelecionarPainel = "MFREBAIXOSELECIONARPAINEL";

        public const string SolidArray = "C3DSOLIDARRAY";
        public const string SolidCfg = "C3DSOLIDCFG";
        public const string SolidAtualizar = "C3DSOLIDATUALIZAR";
        public const string SolidEditar = "C3DSOLIDEDITAR";
        public const string SolidItem = "C3DSOLIDITEM";
        public const string SolidHelp = "C3DSOLIDHELP";

        public const string SolidLigar = "C3DSOLIDLIGAR";
        public const string SolidLigarEditar = "C3DSOLIDLIGAREDITAR";
        public const string SolidLigarAtualizar = "C3DSOLIDLIGARATUALIZAR";
        public const string SolidLigarHelp = "C3DSOLIDLIGARHELP";
        public const string SolidLigarTooltip = "C3DSOLIDLIGARTOOLTIP";

        public const string OcultarPlanta = "C3DOCULTARPLANTA";
        public const string PlantaAtualizar = "C3DPLANTAATUALIZAR";
        public const string OrdemFill = "C3DORDEMFILL";

        public const string Passagem = "PASSAGEM";
        public const string PassagemCfg = "PASSAGEMCFG";
        public const string PassagemEditar = "PASSAGEMEDITAR";
        public const string PassagemGrupo = "PASSAGEMGRUPO";
        public const string PassagemAtualizar = "PASSAGEMATUALIZAR";
        public const string PassagemHelp = "PASSAGEMHELP";
    }

    /// <summary>So na DLL avulsa C3DPassagemRampa.dll (os demais comandos dela sao os de Corridor).</summary>
    public static class PassagemRampa
    {
        public const string Help = "C3DPASSAGEMRAMPA";
    }

    public static class Quadros
    {
        public const string Ruas = "C3DQUADRORUAS";
    }

    public static class Viario
    {
        public const string Rede = "C3DVIARIO";
        public const string Eixo = "C3DVIARIOEIXO";
        public const string Raio = "C3DVIARIORAIO";
        public const string Modelos = "C3DVIARIOMODELOS";
        public const string Alargar = "C3DVIARIOALARGAR";
        public const string Ponto = "C3DVIARIOPONTO";
        public const string Super = "C3DVIARIOSUPER";
        public const string Gota = "C3DVIARIOGOTA";
        public const string Conversao = "C3DVIARIOCONVERSAO";
        public const string Abertura = "C3DVIARIOABERTURA";
        public const string Livre = "C3DVIARIOLIVRE";
        public const string ElemRemover = "C3DVIARIOELEMREMOVER";
        public const string Civil = "C3DVIARIOCIVIL";
        public const string Teste = "C3DVIARIOTESTE";
        public const string Ilha = "C3DVIARIOILHA";
        public const string Diag = "C3DVIARIODIAG";
        public const string Painel = "C3DVIARIOPAINEL";
        public const string Sinal = "C3DVIARIOSINAL";
        public const string Faixas = "C3DVIARIOFAIXAS";
        public const string Corte = "C3DVIARIOCORTE";
        public const string Vista3D = "C3DVIARIO3D";
        public const string Cotar = "C3DVIARIOCOTAR";
        public const string Hachura = "C3DVIARIOHACHURA";
        public const string Placas = "C3DVIARIOPLACAS";
        public const string Atrativos = "C3DVIARIOATRATIVOS";
        public const string Copiar = "C3DVIARIOCOPIAR";
    }

    public static class FeatureLines
    {
        public const string ZSet = "FLZSET";
        public const string Descarregar = "FLDESCARREGAR";
        public const string SetPv = "FLSETPV";
        public const string RenomearCorte = "FLRENOMEARCORTE";
        public const string CopiarGeometria = "FLCOPIARGEOMETRIA";
        public const string Origem = "FLORIGEM";
        public const string Fechadas = "FLFECHADAS";
        public const string Weed = "C3DWEEDFEATURES";
        public const string ElevPerfil = "C3DELEVPERFIL";
    }

    public static class Superficies
    {
        public const string ColorAuto = "SURFCOLORAUTO";
        public const string ReadScheme = "SURFREADSCHEME";
        public const string SlopeFilter = "SFSLOPEFILTER";
        public const string TrimLines = "TRIMSURFLINES";
        public const string Cortar1Mm = "CORTAR1MM";
    }

    public static class Geometria
    {
        public const string PointNormalDebug = "PTNORMALDBG";
        /// <summary>Copia um perfil para outro alinhamento como perfil de layout editavel.</summary>
        public const string CopiarPerfil = "C3DCOPIARPERFIL";
    }

    public static class Referencias
    {
        /// <summary>Referencias de data shortcut: trocar origem (revisao nova) e remover duplicadas.</summary>
        public const string Painel = "C3DREFERENCIAS";
    }

    /// <summary>Utilitarios convertidos das LISPs: mantem o nome antigo do comando.</summary>
    public static class Utilitarios
    {
        public const string AllToRgb = "ALLTORGB";
        public const string Tlen = "TLEN";
        public const string JobeCount = "JOBECOUNT";
        public const string SmartHatch = "SMARTHATCH";
        public const string LsLayouts = "LSLAYOUTS";
        public const string Moff = "MOFF";
        public const string MoffSet = "MOFFSET";
        public const string SeparaCurvas = "SEPARA_CURVAS_RAIO";
        public const string Kb = "KB";
        public const string Pp = "PP";
        public const string ObjLayers = "C3DOBJLAYERS";
        public const string OrdemDesenho = "C3DORDEMDESENHO";
        public const string CopiarLayers = "C3DCOPIARLAYERS";
        public const string UnirHachuras = "C3DUNIRHACHURAS";
        public const string ByBlock = "C3DBYBLOCK";
    }

    public static class Ifc
    {
        public const string Exportar = "C3DIFC";
        public const string ExportarLinha = "-C3DIFC";
        public const string Relatorio = "C3DIFCRELATORIO";
        public const string CodeSet = "C3DCODESETIFC";
    }

    public static class Secao
    {
        public const string Painel = "C3DSECAO";
        public const string Corte = "C3DSECAOCORTE";
        public const string Desenhar = "C3DSECAODESENHAR";
    }

    public static class Layouts
    {
        public const string Painel = "C3DLAYOUT";
        public const string Viewports = "C3DLAYOUTVP";
        public const string LayerState = "C3DLAYOUTLS";
        public const string Carimbo = "C3DLAYOUTCARIMBO";
        public const string PageSetup = "C3DLAYOUTPS";
        public const string MapaChave = "C3DMAPACHAVE";
        public const string Prancha = "C3DPRANCHA";
        public const string Pranchas = "C3DPRANCHAS";
        public const string Numerar = "NP";
        public const string CodigoPrancha = "C3DPRANCHACODIGO";
        /// <summary>Nome pedido pelo Heyvid (09/12/2026), sem prefixo C3D.</summary>
        public const string Renumerar = "RENUMERARLAYOUT";
        public const string Norte = "C3DNORTE";
        /// <summary>Mesmo nome da LISP ESCALAGRAF_V2 (convertida para C#).</summary>
        public const string EscalaGrafica = "ESCALAGRAF";
        /// <summary>Malha de coordenadas, norte e escala grafica de uma vez, pelo padrao do usuario.</summary>
        public const string Conjunto = "C3DMNE";
        /// <summary>Replicar objetos do layout atual em outras pranchas (mesma posicao ou deslocados).</summary>
        public const string Replicar = "C3DREPLICAR";
        /// <summary>Gira o texto dos leaders do Model para ficar horizontal na viewport (vista girada).</summary>
        public const string GirarLeaders = "C3DGIRARLEADERS";
    }

    public static class Peds
    {
        public const string Importar = "PEDIMPORTAR";
        public const string Atualizar = "PEDATUALIZAR";
        public const string Locar = "PEDLOCAR";
        public const string Ficha = "PEDFICHA";
        public const string Vista = "PEDVISTA";
        public const string Campos = "PEDCAMPOS";
    }

    public static class LispTools
    {
        public const string Painel = "C3DLISP";
        public const string Lista = "C3DLISPLIST";
        public const string Carregar = "C3DLISPCARREGAR";
    }

    public static class Diagnostico
    {
        public const string TesteDll = "TESTEDLL";
    }
}
