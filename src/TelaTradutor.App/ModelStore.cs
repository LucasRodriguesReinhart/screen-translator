using System.IO;
using System.Reflection;

namespace TelaTradutor.App;

/// <summary>Localiza os modelos de OCR; extrai os embutidos no .exe na primeira execucao.</summary>
public static class ModelStore
{
    /// <summary>Mude so quando os modelos mudarem: cada conjunto ocupa 190 MB no disco.</summary>
    private const string ModelSet = "6.0.0";

    public static string Resolve()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "models");
        if (File.Exists(Path.Combine(beside, "PP-OCRv6_small_det", "inference.onnx"))) return beside;

        var assembly = Assembly.GetExecutingAssembly();
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaTradutor", "models-" + ModelSet);
        var names = assembly.GetManifestResourceNames().Where(n => n.StartsWith("models/", StringComparison.Ordinal)).ToList();
        if (names.Count == 0) throw new InvalidOperationException("Este executavel foi gerado sem os modelos de OCR.");

        foreach (var name in names)
        {
            var target = Path.Combine(root, name["models/".Length..].Replace('/', Path.DirectorySeparatorChar));
            using var source = assembly.GetManifestResourceStream(name)!;
            if (File.Exists(target) && new FileInfo(target).Length == source.Length) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            using (var destination = File.Create(temp)) source.CopyTo(destination);
            File.Move(temp, target, overwrite: true);
        }
        return root;
    }
}
