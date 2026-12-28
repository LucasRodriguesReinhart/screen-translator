namespace TelaTradutor.Core.Context.Ai;

/// <summary>Arquivo publicado: so vale com este tamanho e esta soma SHA-256.</summary>
public sealed record AiFile(string Name, long Bytes, string Sha256, string Url);

/// <summary>Modelo de traducao. VideoMemory e o que ele ocupa na placa em uso, medido no caminho do programa.</summary>
public sealed record LocalAiModel(string Id, string Title, AiFile File, long VideoMemory);

/// <summary>O que a IA local instala: o servidor (um zip, extraido na pasta) e um dos modelos. O primeiro modelo e o padrao.</summary>
public sealed record LocalAiCatalog(AiFile ServerPackage, long ServerExtractedBytes, IReadOnlyList<LocalAiModel> Models)
{
    public LocalAiModel Default => Models[0];

    public static readonly LocalAiCatalog Official = new(
        new AiFile("llama-b13741-bin-win-vulkan-x64.zip", 31_199_912,
            "8e1d647036d8b755c55bcba6d0fd826a0cfed07acfe918573f5dd42f0866b615",
            "https://github.com/ggml-org/llama.cpp/releases/download/b13741/llama-b13741-bin-win-vulkan-x64.zip"),
        82_000_000,
        [
            new("hy-mt3-1.8b", "Hy-MT3 1.8B", new AiFile("Hy-MT3-1.8B-Q4_K_M.gguf", 1_348_432_160,
                "bae6e591103654ff43ef0de7d1492f6e6df1f955505f6bb2cc52e86fc399a942",
                "https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF/resolve/02969629feae5b30a9c084179517a5de188f8862/Hy-MT3-1.8B-Q4_K_M.gguf"),
                1_580_000_000),
            new("index-translate-2b", "Index-Translate 2B", new AiFile("Index-Translate-2B.Q4_K_M.gguf", 1_312_164_352,
                "044b313d29342bd3b2c77cbb64023ca0d209bd9b3247763f9d162767ef2d746a",
                "https://huggingface.co/IndexTeam/Index-Translate-2B-GGUF/resolve/3a0eca6ce931d88d00614d427ab3ed8ff0743902/Index-Translate-2B.Q4_K_M.gguf"),
                1_390_000_000),
        ]);
}
