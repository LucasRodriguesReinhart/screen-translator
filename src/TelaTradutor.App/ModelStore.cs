using System.IO;
using System.Reflection;
using TelaTradutor.Core;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.App;

/// <summary>Localiza os modelos de leitura e os idiomas que vem com o programa; extrai os embutidos no .exe na primeira execucao.</summary>
public static class ModelStore
{
    /// <summary>Mude so quando os modelos mudarem: cada conjunto ocupa 190 MB no disco.</summary>
    private const string ModelSet = "6.0.0";

    public static string Resolve()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "models");
        if (File.Exists(Path.Combine(beside, "PP-OCRv6_small_det", "inference.onnx"))) return beside;

        var root = Path.Combine(UserFolders.Local, "models-" + ModelSet);
        return Extract("models/", root) ? root : throw new InvalidOperationException("Este executavel foi gerado sem os modelos de OCR.");
    }

    /// <summary>A pasta dos idiomas que vem com o programa, ou null se ele foi gerado sem nenhum: ai todos sao baixados.</summary>
    /// <param name="local">Onde fica o que e so deste computador.</param>
    public static string? ResolveLanguages(string local)
    {
        var root = Path.Combine(local, "idiomas-do-programa");
        try
        {
            if (!Extract("idiomas/", root)) return null;
            foreach (var pack in LanguagePack.All.Where(p => p.Own)) Tidy(Path.Combine(root, pack.Id), pack);
            return root;
        }
        // Sem lugar para gravar: o download explica o problema a pessoa.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>O modelo da versao anterior tem outro nome: ficar com os dois seria guardar 35 MB a toa.</summary>
    private static void Tidy(string folder, LanguagePack pack)
    {
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            if (pack.Files.Any(f => f.FileName == Path.GetFileName(file))) continue;
            // Aberto por outra janela do programa que ainda e a versao antiga: sai na proxima vez.
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Copia para a pasta o que o executavel traz com este prefixo e ainda nao esta la. False = ele nao traz nada.</summary>
    private static bool Extract(string prefix, string root)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var names = assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (var name in names)
        {
            var target = Path.Combine(root, name[prefix.Length..].Replace('/', Path.DirectorySeparatorChar));
            using var source = assembly.GetManifestResourceStream(name)!;
            if (File.Exists(target) && new FileInfo(target).Length == source.Length) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            using (var destination = File.Create(temp)) source.CopyTo(destination);
            File.Move(temp, target, overwrite: true);
        }
        return names.Count > 0;
    }
}
