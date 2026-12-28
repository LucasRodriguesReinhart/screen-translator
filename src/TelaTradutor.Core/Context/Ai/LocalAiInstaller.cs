using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace TelaTradutor.Core.Context.Ai;

public enum AiInstallPhase { Downloading, Copying, Verifying, Extracting }

/// <summary>Andamento. Em Downloading e Copying, Done e Total somam todos os arquivos que faltavam; nas outras fases sao do arquivo.</summary>
public readonly record struct AiInstallProgress(AiInstallPhase Phase, string File, long Done, long Total);

public enum AiInstallError
{
    None,
    /// <summary>A pessoa cancelou; nada ficou no disco.</summary>
    Canceled,
    /// <summary>A ligacao caiu ou nao abriu. O que ja veio fica guardado: chamar de novo continua dali.</summary>
    Network,
    /// <summary>O site recusou o pedido.</summary>
    Http,
    /// <summary>O arquivo veio com outro tamanho ou outra soma e foi apagado.</summary>
    WrongFile,
    /// <summary>O zip esta estragado ou quer escrever fora da pasta.</summary>
    BadArchive,
    DiskFull,
    /// <summary>A pasta nao deixa gravar, ou o disco deu erro.</summary>
    Disk,
    /// <summary>Outra instalacao em andamento, ou o servidor esta rodando com estes arquivos.</summary>
    InUse,
    /// <summary>Importacao: o arquivo nao esta na pasta indicada (nome e tamanho).</summary>
    NotFound,
    /// <summary>A pasta escolhida ja tem uma "servidor" (em File) que nao foi este instalador que criou. Nada foi tocado: escolher outra pasta.</summary>
    FolderTaken,
}

/// <summary>Fim de uma operacao. NeededBytes so vem com DiskFull: o espaco livre que a instalacao pede.</summary>
public sealed record AiInstallResult(AiInstallError Error, string? File = null, string? Detail = null, long NeededBytes = 0)
{
    public bool Ok => Error == AiInstallError.None;

    /// <summary>A remocao tirou o que havia do instalador: a raiz, se ficou vazia, pode ir junto.</summary>
    internal bool RootIsSpent { get; init; }
}

/// <summary>O que esta instalado e conferido. PartialBytes = download interrompido que pode continuar.</summary>
public sealed record AiInstallation(bool Server, IReadOnlyList<LocalAiModel> Models, long PartialBytes)
{
    public bool Ready(LocalAiModel model) => Server && Models.Contains(model);
}

/// <summary>
/// Instala, importa e remove os arquivos da IA local numa pasta. Nada entra em uso sem conferir tamanho e SHA-256;
/// falha esperada volta em AiInstallResult, nunca como excecao. O trabalho roda fora da thread de quem chama.
/// </summary>
public sealed class LocalAiInstaller
{
    public const string ServerExeName = "llama-server.exe";
    private const string PartialSuffix = ".parcial", CheckedSuffix = ".conferido";
    private const long SpaceMargin = 64L << 20;
    private const int ImportDepth = 3;

    private readonly LocalAiCatalog _catalog;
    private readonly HttpClient _http;
    private readonly Func<string, long> _freeSpace;

    /// <summary>Esperas entre tentativas seguidas sem avanco; acabou a lista, a instalacao desiste e guarda o que veio.</summary>
    public IReadOnlyList<TimeSpan> RetryWaits { get; init; } = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

    /// <summary>Tempo sem receber nada que conta como ligacao caida.</summary>
    public TimeSpan StallLimit { get; init; } = TimeSpan.FromSeconds(30);

    public LocalAiInstaller(LocalAiCatalog catalog, HttpClient http, Func<string, long>? freeSpace = null)
    {
        _catalog = catalog;
        _http = http;
        _freeSpace = freeSpace ?? (folder => new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace);
    }

    public static string ServerExe(string root) => Path.Combine(ServerFolder(root), ServerExeName);

    public static string ModelPath(string root, LocalAiModel model) => Path.Combine(ModelsFolder(root), model.File.Name);

    /// <summary>
    /// O que ja esta instalado. Rapido (so tamanhos e o comprovante da conferencia): serve para a tela de ajustes.
    /// Arquivo posto na pasta a mao aparece como nao instalado ate InstallAsync conferi-lo, sem baixar de novo.
    /// </summary>
    public AiInstallation Probe(string root)
    {
        try
        {
            var models = _catalog.Models.Where(m => IsChecked(ModelPath(root, m), m.File)).ToList();
            long partial = _catalog.Models.Select(m => ModelPath(root, m)).Append(PackagePath(root)).Sum(p => LengthOf(p + PartialSuffix) ?? 0);
            return new AiInstallation(ServerIsWhole(root), models, partial);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new AiInstallation(false, [], 0);
        }
    }

    /// <summary>
    /// Baixa o que falta, confere e poe no lugar. Cancelar limpa o que foi baixado pela metade; queda de ligacao (ou o
    /// programa fechado no meio) guarda, e a proxima chamada continua de onde parou.
    /// </summary>
    public Task<AiInstallResult> InstallAsync(string root, LocalAiModel model, IProgress<AiInstallProgress>? progress = null, CancellationToken ct = default) =>
        Task.Run(() => GuardAsync(root, () => RunAsync(root, model, null, progress, ct)));

    /// <summary>
    /// Procura os mesmos arquivos, por nome e tamanho, na pasta indicada (ate 3 niveis), copia e confere. O que nao
    /// estiver la volta como NotFound, com o que estava ja instalado; InstallAsync baixa so o resto.
    /// </summary>
    public Task<AiInstallResult> ImportAsync(string source, string root, LocalAiModel model, IProgress<AiInstallProgress>? progress = null, CancellationToken ct = default) =>
        Task.Run(() => GuardAsync(root, () => RunAsync(root, model, source, progress, ct)));

    /// <summary>
    /// Remove um modelo, ou tudo quando model e null. So apaga o que o instalador pos: uma pasta "servidor" alheia fica
    /// como esta. Pare o servidor antes.
    /// </summary>
    public Task<AiInstallResult> UninstallAsync(string root, LocalAiModel? model = null) => Task.Run(() => GuardAsync(root, () =>
    {
        bool usedBefore = false;
        if (model == null)
        {
            usedBefore = File.Exists(PackagePath(root)) || new[] { ServerFolder(root), OldServerFolder(root), NewServerFolder(root) }.Any(HasOwnerMark);
            DeleteFile(PackagePath(root), withMarks: true);
            foreach (var leftover in new[] { OldServerFolder(root), NewServerFolder(root) })
                if (HasOwnerMark(leftover)) DeleteServer(leftover);
            if (HasOwnerMark(ServerFolder(root)))
            {
                // Primeiro sai do lugar: com o servidor rodando a troca de nome falha e nada fica apagado pela metade.
                RequireOurs(OldServerFolder(root));
                DeleteServer(OldServerFolder(root));
                Directory.Move(ServerFolder(root), OldServerFolder(root));
                DeleteServer(OldServerFolder(root));
            }
        }
        foreach (var m in model == null ? _catalog.Models : [model])
        {
            usedBefore |= File.Exists(ModelPath(root, m)) || File.Exists(ModelPath(root, m) + PartialSuffix);
            DeleteFile(ModelPath(root, m), withMarks: true);
        }
        if (usedBefore) DeleteIfEmpty(ModelsFolder(root));
        return Task.FromResult(new AiInstallResult(AiInstallError.None) { RootIsSpent = usedBefore });
    }, inUse: true));

    // ------------------------------------------------------------------ passos

    private sealed class StopException(AiInstallError error, string? file = null, string? detail = null, long needed = 0) : Exception
    {
        public readonly AiInstallResult Result = new(error, file, detail, needed);
    }

    /// <summary>Uma operacao por vez em cada pasta (tambem entre dois programas abertos), e toda falha vira resultado.</summary>
    private static async Task<AiInstallResult> GuardAsync(string root, Func<Task<AiInstallResult>> work, bool inUse = false)
    {
        string turnPath = Path.Combine(root, "instalando.tmp");
        // Uma pasta vazia que a pessoa criou e escolheu nao some por causa de uma instalacao que nao deu certo.
        bool removeRoot = !Directory.Exists(root);
        try
        {
            Directory.CreateDirectory(root);
            FileStream turn;
            try { turn = new FileStream(turnPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException) when (File.Exists(turnPath)) { return new AiInstallResult(AiInstallError.InUse); }
            try
            {
                using (turn)
                {
                    var result = await work().ConfigureAwait(false);
                    removeRoot |= result.RootIsSpent;
                    return result;
                }
            }
            finally { if (removeRoot) DeleteIfEmpty(root); }
        }
        catch (StopException stop) { return stop.Result; }
        catch (OperationCanceledException) { return new AiInstallResult(AiInstallError.Canceled); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            var error = (ex.HResult & 0xFFFF) is 112 or 39 ? AiInstallError.DiskFull : inUse ? AiInstallError.InUse : AiInstallError.Disk;
            return new AiInstallResult(error, Detail: ex.Message);
        }
    }

    private async Task<AiInstallResult> RunAsync(string root, LocalAiModel model, string? source, IProgress<AiInstallProgress>? progress, CancellationToken ct)
    {
        var before = Probe(root);
        // Sobra de uma troca anterior; se algo ainda segura um arquivo dela, fica para a proxima vez.
        if (HasOwnerMark(OldServerFolder(root))) Quietly(() => DeleteServer(OldServerFolder(root)));
        if (!before.Server)
            foreach (var folder in new[] { ServerFolder(root), NewServerFolder(root), OldServerFolder(root) }) RequireOurs(folder);
        var missing = new List<(AiFile File, string Target)>();
        if (!before.Server) missing.Add((_catalog.ServerPackage, PackagePath(root)));
        if (!before.Models.Contains(model)) missing.Add((model.File, ModelPath(root, model)));
        if (missing.Count == 0) return new AiInstallResult(AiInstallError.None);

        try
        {
            Directory.CreateDirectory(ModelsFolder(root));
            long needed = missing.Sum(m => Math.Max(0, m.File.Bytes - Math.Max(LengthOf(m.Target) ?? 0, LengthOf(m.Target + PartialSuffix) ?? 0)))
                + (before.Server ? 0 : _catalog.ServerExtractedBytes) + SpaceMargin;
            if (_freeSpace(root) < needed) throw new StopException(AiInstallError.DiskFull, needed: needed);

            var meter = new Meter(progress, missing.Sum(m => m.File.Bytes));
            AiInstallResult? notFound = null;
            foreach (var (file, target) in missing)
            {
                if (!await IsGoodAsync(target, file, meter, ct).ConfigureAwait(false))
                {
                    if (source == null) await DownloadAsync(file, target + PartialSuffix, meter, ct).ConfigureAwait(false);
                    else if (Find(source, file, ct) is { } found) await CopyAsync(found, file, target + PartialSuffix, meter, ct).ConfigureAwait(false);
                    else
                    {
                        notFound ??= new AiInstallResult(AiInstallError.NotFound, file.Name);
                        continue;
                    }
                    if (!await IsGoodAsync(target + PartialSuffix, file, meter, ct).ConfigureAwait(false))
                        throw new StopException(AiInstallError.WrongFile, file.Name, "tamanho ou soma SHA-256 diferente do publicado");
                    File.Move(target + PartialSuffix, target, overwrite: true);
                }
                meter.Base += file.Bytes;
                if (ReferenceEquals(file, _catalog.ServerPackage)) await ExtractAsync(root, target, meter, ct).ConfigureAwait(false);
                else File.WriteAllText(target + CheckedSuffix, Mark(target, file));
            }
            return notFound ?? new AiInstallResult(AiInstallError.None);
        }
        catch (OperationCanceledException)
        {
            foreach (var (_, target) in missing) Quietly(() => DeleteFile(target + PartialSuffix));
            Quietly(() => DeleteFile(PackagePath(root)));
            throw;
        }
        finally { Quietly(() => DeleteIfEmpty(ModelsFolder(root))); }
    }

    /// <summary>Confere tamanho e soma de um arquivo que ja esta no disco; o que nao confere e apagado.</summary>
    private static async Task<bool> IsGoodAsync(string path, AiFile file, Meter meter, CancellationToken ct)
    {
        if (LengthOf(path) is not { } length) return false;
        if (length == file.Bytes)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var buffer = new byte[1 << 20];
                long done = 0;
                for (int n; (n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0;)
                {
                    hash.AppendData(buffer, 0, n);
                    meter.Report(AiInstallPhase.Verifying, file.Name, done += n, length);
                }
            }
            if (Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)) return true;
        }
        DeleteFile(path);
        return false;
    }

    private async Task DownloadAsync(AiFile file, string partial, Meter meter, CancellationToken ct)
    {
        long best = LengthOf(partial) ?? 0;
        for (int failures = 0; ;)
        {
            long have = LengthOf(partial) ?? 0;
            if (have > file.Bytes)
            {
                DeleteFile(partial);
                have = 0;
            }
            if (have == file.Bytes) return;

            var (error, detail) = await ReceiveAsync(file, partial, have, meter, ct).ConfigureAwait(false);
            if (error == AiInstallError.None) continue;
            // Passou do ponto mais longe a que ja tinha chegado: a contagem recomeca. Contar so o avanco desta tentativa
            // faria um site que nao continua (e recomeca do zero) baixar os mesmos bytes para sempre.
            if (LengthOf(partial) is { } now && now > best + file.Bytes / 100) (best, failures) = (now, 0);
            if (failures == RetryWaits.Count) throw new StopException(error, file.Name, detail);
            await Task.Delay(RetryWaits[failures++], ct).ConfigureAwait(false);
        }
    }

    /// <summary>Um pedido ao site, a partir de 'have'. Devolve o motivo quando vale tentar de novo; lanca quando nao vale.</summary>
    private async Task<(AiInstallError Error, string? Detail)> ReceiveAsync(AiFile file, string partial, long have, Meter meter, CancellationToken ct)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallLimit);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, file.Url);
            if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);

            int status = (int)response.StatusCode;
            var range = response.Content.Headers.ContentRange;
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable || (response.StatusCode == HttpStatusCode.PartialContent && range?.From != have))
            {
                DeleteFile(partial);
                return (AiInstallError.Network, "o site nao continuou do ponto pedido");
            }
            if (!response.IsSuccessStatusCode)
            {
                if (status is >= 500 or 408 or 429) return (AiInstallError.Http, "resposta " + status);
                throw new StopException(AiInstallError.Http, file.Name, "resposta " + status);
            }
            bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
            long? announced = resumed ? range?.Length : response.Content.Headers.ContentLength;
            // Pedi a continuacao e veio outra coisa por inteiro (pagina de um proxy, por exemplo): o que ja estava guardado vale mais.
            if (have > 0 && !resumed && announced != file.Bytes) return (AiInstallError.Network, "o site respondeu com outra coisa");
            if (announced is { } total && total != file.Bytes)
            {
                DeleteFile(partial);
                throw new StopException(AiInstallError.WrongFile, file.Name, $"o site anunciou {total} bytes, eram {file.Bytes}");
            }
            try { return await SaveAsync(response, file, partial, resumed ? have : 0, meter, stall, ct).ConfigureAwait(false); }
            finally
            {
                // Sem tamanho anunciado nao ha como saber se era mesmo o arquivo: um pedaco disso nao serve de comeco para a proxima vez.
                if (announced == null && !resumed && LengthOf(partial) != file.Bytes) DeleteFile(partial);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return (AiInstallError.Network, "o site parou de responder"); }
        catch (HttpRequestException ex) { return (AiInstallError.Network, ex.Message); }
    }

    /// <summary>Grava o corpo da resposta em 'partial' a partir de 'done'.</summary>
    private async Task<(AiInstallError Error, string? Detail)> SaveAsync(HttpResponseMessage response, AiFile file, string partial, long done, Meter meter,
        CancellationTokenSource stall, CancellationToken ct)
    {
        await using var body = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
        await using var output = new FileStream(partial, done > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
        var buffer = new byte[1 << 17];
        while (true)
        {
            stall.CancelAfter(StallLimit);
            int n;
            try { n = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { return (AiInstallError.Network, ex.Message); }
            if (n == 0) return done == file.Bytes ? (AiInstallError.None, null) : (AiInstallError.Network, "a ligacao fechou antes do fim");
            if (done + n > file.Bytes)
            {
                await output.DisposeAsync().ConfigureAwait(false);
                DeleteFile(partial);
                throw new StopException(AiInstallError.WrongFile, file.Name, "veio mais do que o publicado");
            }
            await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            meter.ReportFile(AiInstallPhase.Downloading, file.Name, done += n);
        }
    }

    private static string? Find(string source, AiFile file, CancellationToken ct)
    {
        if (!Directory.Exists(source)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = ImportDepth, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var path in Directory.EnumerateFiles(source, file.Name, options))
        {
            ct.ThrowIfCancellationRequested();
            if (LengthOf(path) == file.Bytes) return path;
        }
        return null;
    }

    private static async Task CopyAsync(string from, AiFile file, string partial, Meter meter, CancellationToken ct)
    {
        await using var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
        var buffer = new byte[1 << 20];
        long done = 0;
        for (int n; (n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0;)
        {
            await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            meter.ReportFile(AiInstallPhase.Copying, file.Name, done += n);
        }
    }

    /// <summary>Extrai numa pasta nova e so entao troca. Um caminho que sai da pasta recusa o zip inteiro, antes de gravar qualquer coisa.</summary>
    private async Task ExtractAsync(string root, string package, Meter meter, CancellationToken ct)
    {
        string fresh = NewServerFolder(root), old = OldServerFolder(root), name = _catalog.ServerPackage.Name;
        string inside = Path.GetFullPath(fresh) + Path.DirectorySeparatorChar;
        try
        {
            using (var zip = ZipFile.OpenRead(package))
            {
                var files = zip.Entries.Where(e => e.Name.Length > 0).Select(e => (Entry: e, Target: Path.GetFullPath(Path.Combine(fresh, e.FullName)))).ToList();
                if (zip.Entries.Any(e => e.FullName.Contains(':')) || files.Any(f => !f.Target.StartsWith(inside, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("o zip tem um caminho que sai da pasta");
                if (!files.Any(f => f.Target.Equals(inside + ServerExeName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("o zip nao tem o " + ServerExeName);
                long total = files.Sum(f => f.Entry.Length), done = 0;
                var mark = new List<string> { _catalog.ServerPackage.Sha256 };
                // O comprovante entra primeiro, ainda sem a lista: diz que a pasta e nossa mesmo se o programa cair no meio.
                if (Directory.Exists(fresh)) DeleteServer(fresh);
                Directory.CreateDirectory(fresh);
                File.WriteAllText(OwnerMark(fresh), "extraindo");
                foreach (var (entry, target) in files)
                {
                    ct.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: true);
                    mark.Add($"{entry.Length}\t{target[inside.Length..]}");
                    meter.Report(AiInstallPhase.Extracting, name, done += entry.Length, total);
                }
                File.WriteAllLines(OwnerMark(fresh), mark);
            }
        }
        catch (Exception ex)
        {
            Quietly(() => DeleteServer(fresh));
            if (ex is not InvalidDataException) throw;
            DeleteFile(package);
            throw new StopException(AiInstallError.BadArchive, name, ex.Message);
        }

        // O antivirus costuma segurar os arquivos recem-criados por um instante.
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (Directory.Exists(ServerFolder(root)))
                    {
                        if (Directory.Exists(old)) DeleteServer(old);
                        Directory.Move(ServerFolder(root), old);
                    }
                    Directory.Move(fresh, ServerFolder(root));
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 10) throw new StopException(AiInstallError.InUse, name, ex.Message);
                    await Task.Delay(300, ct).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            Quietly(() => DeleteServer(fresh));
            throw;
        }
        // O servidor novo ja esta no lugar: uma sobra que nao sai agora nao e falha da instalacao.
        if (Directory.Exists(old)) Quietly(() => DeleteServer(old));
        Quietly(() => DeleteFile(package));
    }

    // ------------------------------------------------------------------ pastas e comprovantes

    private static string ServerFolder(string root) => Path.Combine(root, "servidor");
    private static string NewServerFolder(string root) => Path.Combine(root, "servidor.novo");
    private static string OldServerFolder(string root) => Path.Combine(root, "servidor.velho");
    private static string ModelsFolder(string root) => Path.Combine(root, "modelos");
    private string PackagePath(string root) => Path.Combine(root, _catalog.ServerPackage.Name);

    // A pasta escolhida pode ter uma "servidor" da pessoa (de outro jogo, por exemplo). As nossas sempre tem o comprovante,
    // do primeiro ao ultimo instante; sem ele, nada la dentro e movido nem apagado.
    private static string OwnerMark(string folder) => Path.Combine(folder, "servidor" + CheckedSuffix);

    private static bool HasOwnerMark(string folder) => File.Exists(OwnerMark(folder));

    private static void RequireOurs(string folder)
    {
        bool free = Directory.Exists(folder) ? HasOwnerMark(folder) || !Directory.EnumerateFileSystemEntries(folder).Any() : !File.Exists(folder);
        if (!free) throw new StopException(AiInstallError.FolderTaken, Path.GetFileName(folder), folder + " ja existe e nao e do instalador");
    }

    /// <summary>Apaga uma pasta de servidor nossa. O comprovante sai por ultimo: se um arquivo estiver preso, a sobra continua reconhecivel.</summary>
    private static void DeleteServer(string folder)
    {
        if (!Directory.Exists(folder)) return;
        string mark = OwnerMark(folder);
        foreach (var inner in Directory.GetDirectories(folder)) Directory.Delete(inner, recursive: true);
        foreach (var file in Directory.GetFiles(folder).Where(f => !f.Equals(mark, StringComparison.OrdinalIgnoreCase))) File.Delete(file);
        DeleteFile(mark);
        Directory.Delete(folder);
    }

    private static void Quietly(Action cleanUp)
    {
        try { cleanUp(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private bool ServerIsWhole(string root)
    {
        string mark = OwnerMark(ServerFolder(root));
        if (!File.Exists(mark)) return false;
        var lines = File.ReadAllLines(mark);
        return lines.Length > 1 && lines[0] == _catalog.ServerPackage.Sha256
            && lines.Skip(1).All(l => l.Split('\t', 2) is [var size, var name] && LengthOf(Path.Combine(ServerFolder(root), name))?.ToString() == size);
    }

    private static bool IsChecked(string path, AiFile file) =>
        LengthOf(path) == file.Bytes && File.Exists(path + CheckedSuffix) && File.ReadAllText(path + CheckedSuffix) == Mark(path, file);

    // A hora de gravacao entra no comprovante: arquivo trocado depois da conferencia e conferido de novo.
    private static string Mark(string path, AiFile file) => $"{file.Sha256} {file.Bytes} {File.GetLastWriteTimeUtc(path).Ticks}";

    private static long? LengthOf(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? info.Length : null;
    }

    private static void DeleteFile(string path, bool withMarks = false)
    {
        // File.Delete reclama quando a pasta nao existe.
        if (File.Exists(path)) File.Delete(path);
        if (!withMarks) return;
        DeleteFile(path + CheckedSuffix);
        DeleteFile(path + PartialSuffix);
    }

    private static void DeleteIfEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
    }

    /// <summary>Avisa no maximo dez vezes por segundo, e sempre no fim de cada fase.</summary>
    private sealed class Meter(IProgress<AiInstallProgress>? progress, long total)
    {
        private readonly Stopwatch _since = Stopwatch.StartNew();
        public long Base;

        public void ReportFile(AiInstallPhase phase, string file, long done) => Report(phase, file, Base + done, total);

        public void Report(AiInstallPhase phase, string file, long done, long of)
        {
            if (progress == null || (_since.ElapsedMilliseconds < 100 && done != of)) return;
            _since.Restart();
            progress.Report(new AiInstallProgress(phase, file, done, of));
        }
    }
}
