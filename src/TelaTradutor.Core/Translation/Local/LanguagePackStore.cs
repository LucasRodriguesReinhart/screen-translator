using System.IO.Compression;
using System.Security.Cryptography;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>Andamento de um idioma que esta sendo baixado.</summary>
public readonly record struct PackProgress(LanguagePack Pack, long Done, long Total)
{
    public double Share => Total == 0 ? 0 : Math.Clamp((double)Done / Total, 0, 1);
}

/// <summary>
/// Os idiomas guardados neste computador. Os que vem com o programa ficam na pasta dele; os outros sao baixados uma vez,
/// do site da Mozilla, na primeira vez em que sao precisos. Baixar nao envia nenhum texto. Nada entra em uso sem conferir
/// tamanho e SHA-256.
/// </summary>
public sealed class LanguagePackStore
{
    private readonly string _folder;
    private readonly Lazy<string?> _bundled;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private readonly Dictionary<string, Task> _running = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PackProgress> _progress = new(StringComparer.Ordinal);

    /// <summary>Tempo sem receber nada que conta como ligacao caida.</summary>
    public TimeSpan StallLimit { get; init; } = TimeSpan.FromSeconds(20);
    public IReadOnlyList<TimeSpan> RetryWaits { get; init; } = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)];

    /// <summary>Um download comecou, andou ou terminou, ou um idioma foi apagado. Chega em qualquer thread.</summary>
    public event Action? Changed;

    /// <param name="bundled">Diz a pasta dos idiomas que vieram com o programa; so leitura. Perguntada uma vez, no primeiro uso.</param>
    public LanguagePackStore(string folder, HttpClient http, Func<string?>? bundled = null)
    {
        _folder = folder;
        _http = http;
        _bundled = new(bundled ?? (() => null));
    }

    private static string? Whole(string? root, LanguagePack pack)
    {
        if (root == null) return null;
        var folder = Path.Combine(root, pack.Id);
        return pack.Files.All(f => new FileInfo(Path.Combine(folder, f.FileName)) is { Exists: true } info && info.Length == f.Bytes) ? folder : null;
    }

    /// <summary>A pasta do idioma, se ele esta inteiro no computador.</summary>
    public string? FolderOf(LanguagePack pack) => Whole(_bundled.Value, pack) ?? Whole(_folder, pack);

    public bool Has(LanguagePack pack) => FolderOf(pack) != null;
    /// <summary>Veio com o programa: nao da para apagar.</summary>
    public bool IsBundled(LanguagePack pack) => Whole(_bundled.Value, pack) != null;

    /// <summary>O que falta baixar para traduzir de uma lingua para a outra; null se o programa nao sabe.</summary>
    public IReadOnlyList<LanguagePack>? Missing(string source, string target) => LanguagePack.Route(source, target)?.Where(p => !Has(p)).ToList();

    /// <summary>O download em andamento, se ha um; com varios, a soma deles.</summary>
    public PackProgress? Downloading
    {
        get
        {
            lock (_gate)
                return _progress.Count == 0 ? null : new PackProgress(_progress.Values.First().Pack, _progress.Values.Sum(p => p.Done), _progress.Values.Sum(p => p.Total));
        }
    }

    public PackProgress? ProgressOf(LanguagePack pack) { lock (_gate) return _progress.TryGetValue(pack.Id, out var p) ? p : null; }

    /// <summary>Baixa o idioma se ele falta. Dois pedidos ao mesmo tempo esperam o mesmo download; falha sai como TranslationException.</summary>
    public Task EnsureAsync(LanguagePack pack, CancellationToken ct = default)
    {
        if (Has(pack)) return Task.CompletedTask;
        // Veio com o programa e mesmo assim nao esta aqui: nao coube no disco, ou alguem apagou.
        if (pack.Own) return Task.FromException(new TranslationException("O tradutor que vem com o programa não pôde ser aberto. Veja se há 40 MB livres no disco e abra o programa de novo.") { JustThese = true });
        lock (_gate)
        {
            if (!_running.TryGetValue(pack.Id, out var task))
            {
                _progress[pack.Id] = new PackProgress(pack, 0, pack.DownloadBytes);
                _running[pack.Id] = task = Task.Run(() => DownloadAsync(pack));
            }
            return task.WaitAsync(ct);
        }
    }

    private async Task DownloadAsync(LanguagePack pack)
    {
        Changed?.Invoke();
        var target = Path.Combine(_folder, pack.Id);
        try
        {
            Directory.CreateDirectory(target);
            long before = 0;
            foreach (var file in pack.Files)
            {
                var path = Path.Combine(target, file.FileName);
                if (new FileInfo(path) is not { Exists: true } info || info.Length != file.Bytes) await FetchAsync(pack, file, path, before).ConfigureAwait(false);
                Report(pack, before += file.Packed);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or OperationCanceledException)
        {
            throw new TranslationException("Não foi possível baixar o idioma. Verifique a internet e tente de novo.", inner: ex) { JustThese = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslationException("Não foi possível guardar o idioma: o disco está cheio ou não deixou gravar.", inner: ex) { JustThese = true };
        }
        finally
        {
            lock (_gate)
            {
                _running.Remove(pack.Id);
                _progress.Remove(pack.Id);
            }
            Changed?.Invoke();
        }
    }

    private async Task FetchAsync(LanguagePack pack, PackFile file, string path, long before)
    {
        for (int attempt = 0; ; attempt++)
        {
            var partial = path + ".parcial";
            try
            {
                await ReceiveAsync(pack, file, partial, before).ConfigureAwait(false);
                File.Move(partial, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < RetryWaits.Count && ex is HttpRequestException or InvalidDataException or OperationCanceledException)
            {
                await Task.Delay(RetryWaits[attempt]).ConfigureAwait(false);
            }
            finally { try { File.Delete(partial); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
    }

    private async Task ReceiveAsync(LanguagePack pack, PackFile file, string partial, long before)
    {
        using var stall = new CancellationTokenSource(StallLimit);
        using var response = await _http.GetAsync(pack.Url(file), HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var body = new Counted(await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false), done => Report(pack, before + done));
        await using var plain = new GZipStream(body, CompressionMode.Decompress);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous))
        {
            var buffer = new byte[1 << 17];
            long total = 0;
            while (true)
            {
                stall.CancelAfter(StallLimit);
                int n = await plain.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                if (n == 0) break;
                // Arquivo que se abre em mais do que o publicado nao e o nosso: para antes de encher o disco.
                if ((total += n) > file.Bytes) throw new InvalidDataException("veio mais do que o publicado");
                hash.AppendData(buffer, 0, n);
                await output.WriteAsync(buffer.AsMemory(0, n), stall.Token).ConfigureAwait(false);
            }
            if (total != file.Bytes) throw new InvalidDataException("veio menos do que o publicado");
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("a soma SHA-256 nao confere");
    }

    private void Report(LanguagePack pack, long done)
    {
        lock (_gate)
        {
            if (!_progress.TryGetValue(pack.Id, out var last)) return;
            // De um em um por cento: mais que isso so faria a janela trabalhar.
            if (done < last.Total && done - last.Done < last.Total / 100) return;
            _progress[pack.Id] = last with { Done = Math.Min(done, last.Total) };
        }
        Changed?.Invoke();
    }

    /// <summary>Apaga um idioma baixado. False se ele esta em uso ou veio com o programa.</summary>
    public bool Remove(LanguagePack pack)
    {
        lock (_gate) if (_running.ContainsKey(pack.Id)) return false;
        try
        {
            var folder = Path.Combine(_folder, pack.Id);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Changed?.Invoke();
            return !Has(pack);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>O que os idiomas baixados ocupam no disco.</summary>
    public long DownloadedBytes => LanguagePack.All.Where(p => Whole(_folder, p) != null).Sum(p => p.Files.Sum(f => f.Bytes));

    /// <summary>Conta o que passa, para o andamento.</summary>
    private sealed class Counted(Stream inner, Action<long> report) : Stream
    {
        private long _done;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _done; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            // Uma ligacao que cai no meio chega como erro de leitura, igual a um disco com defeito: aqui se sabe que foi a internet.
            try { return Count(await inner.ReadAsync(buffer, ct).ConfigureAwait(false)); }
            catch (IOException ex) { throw new HttpRequestException("a ligacao caiu", ex); }
        }
        private int Count(int n)
        {
            report(_done += n);
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
