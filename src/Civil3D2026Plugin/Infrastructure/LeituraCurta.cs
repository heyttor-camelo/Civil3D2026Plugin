using System;

namespace Civil3D2026Plugin.Infrastructure;

/// <summary>
/// Leitura rapida do desenho, para funcoes que recebem so o Database.
///
/// Com uma transacao ja aberta no desenho, le por ela. Abrir outra a parte (StartOpenCloseTransaction) e sair sem
/// Commit cancela, sem erro nem aviso, o que a primeira ja mudou nos objetos lidos: um registro novo sumia do
/// dicionario ao gravar. Sem transacao aberta, usa uma propria, que termina junto com a leitura.
///
///     using LeituraCurta leitura = new(db);
///     AcadDb.Transaction tr = leitura.Tr;
/// </summary>
internal sealed class LeituraCurta : IDisposable
{
    private readonly AcadDb.Transaction? _propria;

    public LeituraCurta(AcadDb.Database db)
    {
        AcadDb.Transaction? aberta = db.TransactionManager.TopTransaction;
        Tr = aberta ?? (_propria = db.TransactionManager.StartOpenCloseTransaction());
    }

    /// <summary>Transacao por onde ler. Nao grave por ela: quem grava e quem abriu a transacao.</summary>
    public AcadDb.Transaction Tr { get; }

    public void Dispose() => _propria?.Dispose();
}
