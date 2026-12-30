namespace TelaTradutor.Core.Reading;

/// <summary>
/// Traduz um livro na ordem em que ele e lido: primeiro o que esta na tela, depois um trecho a frente, para a rolagem e a
/// voz nunca esperarem. O livro inteiro nao: seriam minutos de processador para paginas que talvez ninguem abra.
/// Tudo acontece na thread de quem criou.
/// </summary>
/// <param name="translate">Varios textos, na lingua do livro, para as traducoes na mesma ordem.</param>
public sealed class ReadingFeed(IReadOnlyList<Piece> pieces, Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<string>>> translate) : IDisposable
{
    /// <summary>Uma ida ao tradutor: pequena, para o que acabou de aparecer nao esperar o que esta longe.</summary>
    private const int BatchPieces = 8, BatchChars = 2400;
    /// <summary>Quanto fica pronto depois da ultima linha a vista (umas cinco telas) e antes da primeira.</summary>
    private const int AheadChars = 9000, BehindChars = 2500;

    private readonly string?[] _done = new string?[pieces.Count];
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<int> _asked = new();
    private int _first, _last = -1;
    private bool _running;

    /// <summary>A traducao de um trecho, ou null se ainda nao chegou.</summary>
    public string? this[int index] => _done[index];

    /// <summary>Chegaram as traducoes destes trechos.</summary>
    public event Action<IReadOnlyList<int>>? Arrived;

    /// <summary>O tradutor falhou. Ele tenta de novo no proximo Look.</summary>
    public event Action<Exception>? Failed;

    public bool Working => _running;

    /// <summary>O que esta a vista agora.</summary>
    public void Look(int first, int last)
    {
        (_first, _last) = (Math.Clamp(first, 0, Math.Max(0, pieces.Count - 1)), Math.Clamp(last, -1, pieces.Count - 1));
        if (!_running) _ = Run();
    }

    /// <summary>Trechos fora da tela que a pessoa vai ver em outra parte (a lista de capitulos): vem depois do que esta a vista.</summary>
    public void Ask(IEnumerable<int> indexes)
    {
        foreach (int index in indexes) _asked.Enqueue(index);
        if (!_running) _ = Run();
    }

    private async Task Run()
    {
        _running = true;
        try
        {
            while (!_stop.IsCancellationRequested && Next() is { Count: > 0 } batch)
            {
                var texts = await translate(batch.Select(i => pieces[i].Text).ToList(), _stop.Token);
                if (_stop.IsCancellationRequested) return;
                for (int k = 0; k < batch.Count; k++) _done[batch[k]] = texts[k].Trim() is { Length: > 0 } text ? text : pieces[batch[k]].Text;
                Arrived?.Invoke(batch);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_stop.IsCancellationRequested) Failed?.Invoke(ex); }
        finally { _running = false; }
    }

    /// <summary>Os proximos trechos: os da tela, os da frente e por fim os de tras.</summary>
    internal List<int> Next()
    {
        var batch = new List<int>();
        int chars = 0;
        // O que esta na tela passa na frente dos capitulos pedidos, e eles, do que ainda vai aparecer.
        bool shown = true;
        for (int i = _first; shown && i <= _last; i++) shown = _done[i] != null || pieces[i].Kind == PieceKind.Break;
        while (shown && batch.Count < BatchPieces && _asked.TryDequeue(out int asked))
            if (_done[asked] == null && !batch.Contains(asked)) batch.Add(asked);
        if (batch.Count > 0) return batch;
        if (Walk(_first, 1, _last, AheadChars)) Walk(_first - 1, -1, _first, BehindChars);
        return batch;

        // Anda enquanto cabe na ida e ate "far" letras depois do que esta a vista. False = a ida encheu.
        bool Walk(int from, int step, int seen, int far)
        {
            for (int i = from; i >= 0 && i < pieces.Count && far > 0; i += step)
            {
                if ((i - seen) * step > 0) far -= pieces[i].Text.Length + 40;
                if (_done[i] != null || pieces[i].Kind == PieceKind.Break) continue;
                if (batch.Count > 0 && chars + pieces[i].Text.Length > BatchChars) return false;
                batch.Add(i);
                chars += pieces[i].Text.Length;
                if (batch.Count == BatchPieces) return false;
            }
            return true;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        Arrived = null;
        Failed = null;
    }
}
