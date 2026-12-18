using System.Collections.Generic;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>Uma ferramenta nativa (C#) para a lista do C3DLISP.</summary>
public sealed record UtilTool(
    string Titulo,
    string Icone,
    string Descricao,
    string[] Comandos,
    string[] Uso,
    string Origem);

/// <summary>
/// Ferramentas que eram LISP e foram convertidas para C#.
/// Os comandos mantem o nome antigo.
/// </summary>
public static class UtilCatalog
{
    public static IReadOnlyList<UtilTool> Tools { get; } = new[]
    {
        new UtilTool("Cores ACI para RGB", "cor",
            "Converte a cor indice (ACI) para a cor RGB equivalente: dos objetos selecionados, das layers desses objetos ou dos dois. ByLayer e ByBlock ficam como estao.",
            new[] { C3DCommands.Utilitarios.AllToRgb },
            new[] { "Escolha [Objetos/Layers/Ambos] (Enter repete).", "Selecione os objetos; em Layers, as layers deles sao convertidas." },
            "ALL TO RGB.LSP (Lee Mac)"),

        new UtilTool("Comprimento total", "medida",
            "Soma o comprimento de linhas, arcos, circulos, polilinhas 2D/3D, splines, elipses e feature lines selecionados.",
            new[] { C3DCommands.Utilitarios.Tlen },
            new[] { "Selecione os objetos; o total aparece numa janela e na linha de comando." },
            "TLEN.LSP"),

        new UtilTool("Numerar textos em sequencia", "numero",
            "Acrescenta um numero sequencial ao final de textos, MTEXT e definicoes de atributo, na ordem de leitura: de cima para baixo e, na mesma linha, da esquerda para a direita.",
            new[] { C3DCommands.Utilitarios.JobeCount },
            new[] { "Numero inicial e incremento (Enter repete os ultimos).", "Selecione os textos." },
            "jobecount.lsp"),

        new UtilTool("Hachura ignorando gaps", "hachura",
            "Clique dentro de uma area com pequenas aberturas no contorno: o contorno e gerado com tolerancia de gap (HPGAPTOL), vira uma hachura SOLID com as ilhas e o contorno auxiliar e apagado.",
            new[] { C3DCommands.Utilitarios.SmartHatch },
            new[] { "Clique dentro da area.", "[Tolerancia] muda o gap (50 por padrao)." },
            "smart_hatch.lsp"),

        new UtilTool("Layer state em varios layouts", "camadas",
            "Abre o explorador de layouts (C3DLAYOUT) na categoria Layer state: lista dos layer states e miniatura de cada layout com as viewports clicaveis.",
            new[] { C3DCommands.Utilitarios.LsLayouts },
            new[] { "Escolha o layer state na lista.", "Marque as viewports na miniatura; \"repetir nos demais\" marca a mesma posicao nos outros layouts.", "Aplicar." },
            "LSLAYOUTS.lsp"),

        new UtilTool("Varios offsets em polilinhas fechadas", "offset",
            "Faz varios offsets de uma vez em polilinhas fechadas, para dentro ou para fora; o lado e descoberto pela area, sem depender do sentido da polilinha.",
            new[] { C3DCommands.Utilitarios.Moff, C3DCommands.Utilitarios.MoffSet },
            new[] { "Distancia, quantidade e direcao (Dentro/Fora).", "Selecione as polilinhas fechadas." },
            "MOFF_v1.0.lsp"),

        new UtilTool("Separar curvas por raio", "curva",
            "Quebra polilinhas em trechos retos, curvos com raio acima do limite e curvos com raio ate o limite (estes em magenta) e mostra quantidade e comprimento de cada grupo. Util para quantificar meio-fio curvo.",
            new[] { C3DCommands.Utilitarios.SeparaCurvas },
            new[] { "Raio limite.", "Selecione as polilinhas (a original e substituida pelos trechos)." },
            "mf curvo.lsp"),

        new UtilTool("Marcacao de meio-fio", "via",
            "A partir de uma polilinha, desenha a face do meio-fio na largura informada e uma linha central tracejada com espessura, tudo na layer Kerb Line. PP une linhas e polilinhas com PEDIT Join (tolerancia 0,01).",
            new[] { C3DCommands.Utilitarios.Kb, C3DCommands.Utilitarios.Pp },
            new[] { "Largura do meio-fio.", "Clique a polilinha e o lado do offset; Enter sai." },
            "Kerb Line.lsp (Bijoy Manoharan)"),

        new UtilTool("Copiar Object Layers de outro desenho", "camadas",
            "Copia so a aba Object Layers das Drawing Settings de outro DWG ou DWT: layer, modifier, value e locked de cada tipo de objeto e a opcao de controle independente de layer. Layers que faltam sao criadas com as propriedades da origem; as existentes nao mudam. Unidades, zona e demais abas ficam como estao.",
            new[] { C3DCommands.Utilitarios.ObjLayers },
            new[] { "Escolha o DWG/DWT de origem (pode estar aberto).", "Objetos ja desenhados nao mudam de layer; vale para os proximos." },
            "nativo"),

        new UtilTool("Copiar ordem de desenho de outro desenho", "ordenar",
            "Escolha o DWG ou DWT que tem a ordem de desenho (draw order) desejada e ela e aplicada no desenho atual. Por layer: cada layer vai para a posicao que tem na origem, entre quaisquer desenhos com os mesmos nomes de layer. Por objeto: cada objeto vai para a posicao exata do mesmo objeto na origem, so quando um desenho e copia do outro (Save As). Objetos sem correspondencia ficam onde estao.",
            new[] { C3DCommands.Utilitarios.OrdemDesenho },
            new[] { "Escolha o DWG/DWT de origem (pode estar aberto).", "Modo [Layers/Objetos] e espacos [Model/Layouts/Todos] (Enter repete).", "Um UNDO desfaz tudo." },
            "nativo"),

        new UtilTool("Importar propriedades de layer de outro desenho", "camadas",
            "Copia as propriedades globais das layers (On, Freeze, Lock, Plot, Color, Linetype, Lineweight, Transparency) de outro DWG ou DWT, as do Layer Properties Manager; os VP overrides das viewports nao mudam. Na janela de correspondencia, cada xref deste desenho escolhe de qual xref da origem vem a formatacao: o mesmo arquivo e sugerido primeiro, e xrefs de arquivos diferentes servem quando as layers tem o mesmo nome (BASE|EIXO na origem vale para OUTRO|EIXO aqui). A opcao Layers deste desenho copia tambem as layers sem xref, pelo nome. Liga o VISRETAIN para as propriedades nao se perderem ao recarregar.",
            new[] { C3DCommands.Utilitarios.CopiarLayers },
            new[] { "Escolha o DWG/DWT de origem (pode estar aberto).", "Confira a correspondencia dos xrefs.", "Um UNDO desfaz tudo." },
            "nativo"),

        new UtilTool("Unir hachuras picadas (contorno original)", "hachura",
            "Remonta o contorno de hachuras quebradas em varios pedacos encostados, como as filled regions que o Revit exporta para DWG. Le os lacos de cada hachura, cancela as divisas entre pecas (o trim e join feito pelas arestas, com tolerancia) e gera uma polilinha fechada por contorno, com os furos. Em Hachura, troca as pecas por uma hachura associativa com o mesmo padrao, layer e cor (ou ByLayer), mandada para o fundo. Agrupa por layer, cor e padrao, so por layer ou tudo junto. Avisa quando a area do contorno difere da soma das pecas.",
            new[] { C3DCommands.Utilitarios.UnirHachuras },
            new[] { "Opcoes [Tolerancia/Resultado/Agrupar/Cor/Ordem] ou Enter.", "Selecione as hachuras (pode ser por janela: so hachuras entram).", "Um UNDO desfaz tudo." },
            "nativo"),

        new UtilTool("Conteudo do bloco em ByBlock", "bloco",
            "Para blocos colados de outro desenho, com blocos dentro de blocos: passa os objetos da definicao para ByBlock nas propriedades escolhidas (cor, tipo de linha, espessura, transparencia, estilo de plotagem), em todos os niveis. A layer de cada objeto pode ficar, ir para a layer 0 ou para uma layer unica. Opcional: explodir os blocos de dentro (atributos visiveis viram texto) e tirar cores escritas dentro de MTEXT. Todas as insercoes do bloco mudam juntas.",
            new[] { C3DCommands.Utilitarios.ByBlock },
            new[] { "Selecione o bloco (ou varios).", "Na janela, marque as propriedades, a layer e se inclui/explode os blocos de dentro; o resumo mostra o que vai mudar.", "Um UNDO desfaz tudo." },
            "nativo")
    };
}
