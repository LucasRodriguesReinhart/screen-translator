using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

public static partial class AiTests
{
    /// <summary>Site de mentira com um zip e um modelo pequenos, e uma pasta temporaria para instalar.</summary>
    private sealed class FakeSite : IDisposable
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public readonly LocalAiCatalog Catalog;
        public readonly AiFakeServer Server;
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "tt-ia-" + Guid.NewGuid().ToString("N"));
        public Func<FakeRequest, FakeReply, FakeReply> Change = (_, reply) => reply;
        public bool IgnoreRange;

        public string Root => Path.Combine(Folder, "ia");
        public LocalAiModel Model => Catalog.Default;

        public FakeSite(params (string Path, string Content)[] zipFiles)
        {
            Server = new AiFakeServer(Serve);
            Files["servidor.zip"] = Zip(zipFiles.Length > 0 ? zipFiles : [("llama-server.exe", "exe de mentira"), ("ggml.dll", "dll"), ("extra/leia.txt", "oi")]);
            var model = new byte[400_000];
            new Random(7).NextBytes(model);
            Files["modelo.gguf"] = model;
            Catalog = new LocalAiCatalog(Entry("servidor.zip"), 1000, [new("m", "Modelo", Entry("modelo.gguf"), 1000)]);
        }

        public LocalAiInstaller Installer(int tries = 0, Func<string, long>? freeSpace = null) => new(Catalog, Http, freeSpace)
        {
            RetryWaits = Enumerable.Repeat(TimeSpan.FromMilliseconds(20), tries).ToArray(),
            StallLimit = TimeSpan.FromSeconds(1),
        };

        public AiInstallResult Install(int tries = 0) => Installer(tries).InstallAsync(Root, Model).GetAwaiter().GetResult();

        public string[] Left() => Directory.Exists(Root) ? Directory.GetFileSystemEntries(Root, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(Root, p)).Order().ToArray() : [];

        public void Dispose()
        {
            Server.Dispose();
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private AiFile Entry(string name) => new(name, Files[name].Length, Convert.ToHexString(SHA256.HashData(Files[name])).ToLowerInvariant(), $"{Server.Url}/{name}");

        private FakeReply Serve(FakeRequest request)
        {
            if (!Files.TryGetValue(request.Path.TrimStart('/'), out var bytes)) return new FakeReply { Status = 404 };
            var reply = new FakeReply { Body = bytes };
            if (!IgnoreRange && request.Headers.TryGetValue("Range", out var range))
            {
                int from = int.Parse(range["bytes=".Length..].TrimEnd('-'));
                reply = new FakeReply { Status = 206, Body = bytes[from..], Headers = { ["Content-Range"] = $"bytes {from}-{bytes.Length - 1}/{bytes.Length}" } };
            }
            return Change(request, reply);
        }

        private static byte[] Zip((string Path, string Content)[] files)
        {
            using var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
                foreach (var (path, content) in files)
                {
                    using var entry = zip.CreateEntry(path).Open();
                    entry.Write(Encoding.UTF8.GetBytes(content));
                }
            return memory.ToArray();
        }
    }

    private sealed class Log<T> : IProgress<T>
    {
        public readonly List<T> Items = new();
        public Action<T>? On;
        public void Report(T value) { lock (Items) Items.Add(value); On?.Invoke(value); }
    }

    private static void Installer()
    {
        Test("ia instalador: catalogo oficial como foi conferido", () =>
        {
            var official = LocalAiCatalog.Official;
            Equal("hy-mt3-1.8b", official.Default.Id);
            Equal(1_348_432_160L + 31_199_912L, official.Default.File.Bytes + official.ServerPackage.Bytes);
            foreach (var file in official.Models.Select(m => m.File).Append(official.ServerPackage))
                Assert(file.Sha256.Length == 64 && file.Url.StartsWith("https://") && file.Url.EndsWith("/" + file.Name), file.Name);
            foreach (var model in official.Models) Assert(ChatProtocols.For(model.File.Name) != ChatProtocols.General, "forma de pedido de " + model.Id);
        });

        Test("ia instalador: baixa, confere, extrai, nao repete e remove tudo", () =>
        {
            using var site = new FakeSite();
            var installer = site.Installer();
            var log = new Log<AiInstallProgress>();
            Assert(!installer.Probe(site.Root).Ready(site.Model), "pasta vazia dada como pronta");
            var result = installer.InstallAsync(site.Root, site.Model, log).GetAwaiter().GetResult();
            Assert(result.Ok, result.ToString());
            Assert(installer.Probe(site.Root).Ready(site.Model), "nao ficou pronto");
            Equal("exe de mentira", File.ReadAllText(LocalAiInstaller.ServerExe(site.Root)));
            Assert(File.ReadAllBytes(LocalAiInstaller.ModelPath(site.Root, site.Model)).SequenceEqual(site.Files["modelo.gguf"]), "modelo diferente");
            Equal("modelos|modelos\\modelo.gguf|modelos\\modelo.gguf.conferido|servidor|servidor\\extra|servidor\\extra\\leia.txt|servidor\\ggml.dll|servidor\\llama-server.exe|servidor\\servidor.conferido",
                string.Join("|", site.Left()));
            var downloads = log.Items.Where(p => p.Phase == AiInstallPhase.Downloading).ToList();
            Assert(downloads.Zip(downloads.Skip(1)).All(p => p.First.Done <= p.Second.Done) && downloads.All(p => p.Done <= p.Total), "andamento voltou atras");

            Assert(installer.InstallAsync(site.Root, site.Model).GetAwaiter().GetResult().Ok, "segunda vez");
            Equal(2, site.Server.Requests.Count, "pedidos ao site");
            Assert(installer.UninstallAsync(site.Root).GetAwaiter().GetResult().Ok, "remover");
            Assert(!Directory.Exists(site.Root), "sobrou: " + string.Join(", ", site.Left()));
        });

        Test("ia instalador: queda no meio guarda o que veio e continua dali", () =>
        {
            using var site = new FakeSite();
            int cuts = 0;
            site.Change = (request, reply) =>
            {
                if (request.Path == "/modelo.gguf" && cuts++ == 0) reply.CutAfter = 150_000;
                return reply;
            };
            var first = site.Install();
            Equal(AiInstallError.Network, first.Error);
            long partial = site.Installer().Probe(site.Root).PartialBytes;
            Assert(partial is > 0 and <= 150_000, "parcial: " + partial);
            Assert(!site.Installer().Probe(site.Root).Ready(site.Model), "parcial dado como pronto");
            Assert(site.Install().Ok, "continuacao");
            Equal($"bytes={partial}-", site.Server.Requests.Last().Headers["Range"]);
            Equal(0L, site.Installer().Probe(site.Root).PartialBytes);
        });

        Test("ia instalador: varias quedas na mesma instalacao, e site que nao sabe continuar", () =>
        {
            using var site = new FakeSite();
            int calls = 0;
            site.Change = (request, reply) =>
            {
                if (request.Path == "/modelo.gguf" && ++calls <= 4) reply.CutAfter = 60_000;
                return reply;
            };
            Assert(site.Install(tries: 1).Ok, "quatro quedas com avanco");

            using var plain = new FakeSite { IgnoreRange = true };
            int cut = 0;
            plain.Change = (request, reply) =>
            {
                if (request.Path == "/modelo.gguf" && cut++ == 0) reply.CutAfter = 100_000;
                return reply;
            };
            Assert(plain.Install(tries: 1).Ok, "recomeco do zero");
        });

        Test("ia instalador: arquivo que nao confere e apagado", () =>
        {
            using var site = new FakeSite();
            var good = site.Files["modelo.gguf"];
            var bad = good.ToArray();
            bad[1234] ^= 1;
            site.Files["modelo.gguf"] = bad;
            Equal((AiInstallError.WrongFile, "modelo.gguf"), (site.Install().Error, site.Install().File!));
            Assert(!site.Left().Any(p => p.Contains("modelo.gguf")), string.Join(", ", site.Left()));
            site.Files["modelo.gguf"] = bad[..1000];
            Equal(AiInstallError.WrongFile, site.Install().Error);
            Assert(!site.Left().Any(p => p.Contains("modelo.gguf")), string.Join(", ", site.Left()));
            site.Files["modelo.gguf"] = good;
            Assert(site.Install().Ok, "depois do arquivo certo");
        });

        Test("ia instalador: zip que quer sair da pasta e recusado sem gravar nada", () =>
        {
            foreach (var path in new[] { "../fora.txt", "..\\..\\fora.txt", "C:/Windows/Temp/fora.txt", "/fora.txt" })
            {
                using var site = new FakeSite(("llama-server.exe", "x"), (path, "mal"));
                Equal(AiInstallError.BadArchive, site.Install().Error, path);
                Assert(!Directory.GetFiles(site.Folder, "*", SearchOption.AllDirectories).Any(), path + ": " + string.Join(", ", site.Left()));
            }
            using var empty = new FakeSite(("leia.txt", "sem servidor"));
            Equal(AiInstallError.BadArchive, empty.Install().Error, "zip sem o servidor");
        });

        Test("ia instalador: cancelar no meio nao deixa nada", () =>
        {
            using var site = new FakeSite();
            site.Change = (request, reply) => { reply.PauseMs = 60; return reply; };
            using var cancel = new CancellationTokenSource();
            var log = new Log<AiInstallProgress> { On = p => { if (p.File == "modelo.gguf") cancel.Cancel(); } };
            Equal(AiInstallError.Canceled, site.Installer().InstallAsync(site.Root, site.Model, log, cancel.Token).GetAwaiter().GetResult().Error);
            Assert(!site.Left().Any(p => p.Contains("modelo") || p.EndsWith(".zip") || p.EndsWith(".tmp")), string.Join(", ", site.Left()));
            using var early = new FakeSite();
            Equal(AiInstallError.Canceled, early.Installer().InstallAsync(early.Root, early.Model, null, new CancellationToken(true)).GetAwaiter().GetResult().Error);
            Assert(!Directory.Exists(early.Root), "pasta criada a toa");
        });

        Test("ia instalador: sem espaco nem comeca; site com erro e site mudo", () =>
        {
            using var site = new FakeSite();
            var full = site.Installer(freeSpace: _ => 1_000_000).InstallAsync(site.Root, site.Model).GetAwaiter().GetResult();
            Equal(AiInstallError.DiskFull, full.Error);
            Assert(full.NeededBytes > 64_000_000 && site.Server.Requests.IsEmpty, full.ToString());

            site.Change = (_, reply) => { reply.Status = 404; return reply; };
            Equal(AiInstallError.Http, site.Install(tries: 3).Error);
            Equal(1, site.Server.Requests.Count, "404 nao se repete");
            site.Change = (_, reply) => { reply.DelayMs = 4000; return reply; };
            Equal(AiInstallError.Network, site.Install().Error, "site mudo");
        });

        Test("ia instalador: duas instalacoes na mesma pasta nao se atropelam", () =>
        {
            using var site = new FakeSite();
            site.Change = (_, reply) => { reply.DelayMs = 400; return reply; };
            var first = site.Installer().InstallAsync(site.Root, site.Model);
            Thread.Sleep(150);
            Equal(AiInstallError.InUse, site.Install().Error);
            Assert(first.GetAwaiter().GetResult().Ok, "a primeira");
        });

        Test("ia instalador: arquivo mexido depois aparece como nao instalado e e refeito", () =>
        {
            using var site = new FakeSite();
            Assert(site.Install().Ok, "instalar");
            File.Delete(Path.Combine(site.Root, "servidor", "ggml.dll"));
            Assert(!site.Installer().Probe(site.Root).Server, "servidor sem uma dll");
            string model = LocalAiInstaller.ModelPath(site.Root, site.Model);
            File.SetLastWriteTimeUtc(model, DateTime.UtcNow.AddMinutes(-5));
            Assert(site.Installer().Probe(site.Root).Models.Count == 0, "modelo mexido");
            int before = site.Server.Requests.Count;
            Assert(site.Install().Ok, "refazer");
            Equal(before + 1, site.Server.Requests.Count, "so o zip e baixado; o modelo esta inteiro e so e conferido");
        });

        Test("ia instalador: importa de uma pasta, ate 3 niveis, conferindo", () =>
        {
            using var site = new FakeSite();
            string source = Path.Combine(site.Folder, "baixados"), deep = Path.Combine(source, "a", "b", "c");
            Directory.CreateDirectory(Path.Combine(deep, "d"));
            File.WriteAllBytes(Path.Combine(source, "servidor.zip"), site.Files["servidor.zip"]);
            File.WriteAllBytes(Path.Combine(deep, "d", "modelo.gguf"), site.Files["modelo.gguf"]);
            AiInstallResult Import() => site.Installer().ImportAsync(source, site.Root, site.Model).GetAwaiter().GetResult();

            Equal((AiInstallError.NotFound, "modelo.gguf"), (Import().Error, Import().File!));
            Assert(site.Installer().Probe(site.Root).Server, "o servidor achado ja fica instalado");
            File.WriteAllBytes(Path.Combine(source, "modelo.gguf"), new byte[site.Files["modelo.gguf"].Length]);
            Equal(AiInstallError.WrongFile, Import().Error);
            Assert(File.Exists(Path.Combine(source, "modelo.gguf")), "o arquivo da pessoa nao se apaga");
            File.Delete(Path.Combine(source, "modelo.gguf"));
            File.WriteAllBytes(Path.Combine(deep, "modelo.gguf"), site.Files["modelo.gguf"]);
            Assert(Import().Ok && site.Installer().Probe(site.Root).Ready(site.Model), "importar");
            Assert(site.Server.Requests.IsEmpty, "importar nao usa a rede");
        });

        Test("ia instalador: remover com o servidor em uso nao apaga pela metade", () =>
        {
            using var site = new FakeSite();
            Assert(site.Install().Ok, "instalar");
            using (new FileStream(LocalAiInstaller.ServerExe(site.Root), FileMode.Open, FileAccess.Read, FileShare.Read))
                Equal(AiInstallError.InUse, site.Installer().UninstallAsync(site.Root).GetAwaiter().GetResult().Error);
            Assert(site.Installer().Probe(site.Root).Server, "servidor ficou pela metade");
            Assert(site.Installer().UninstallAsync(site.Root).GetAwaiter().GetResult().Ok && !Directory.Exists(site.Root), "remover depois");
        });
    }
}
