using Vortice.DXGI;

namespace TelaTradutor.Core.Ocr;

/// <summary>Quanto o Windows ainda deixa este programa usar da placa de video dos modelos.</summary>
public static class VideoMemory
{
    private static readonly Lazy<IDXGIAdapter3?> Adapter = new(Open);

    /// <summary>
    /// A mesma placa que o DirectML usa (a de indice 0 na ordem do DXGI). Fica aberta ate o
    /// programa fechar: a consulta se repete a cada pausa da tela.
    /// </summary>
    private static IDXGIAdapter3? Open()
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            if (factory.EnumAdapters1(0, out var adapter).Failure) return null;
            using (adapter) return adapter!.QueryInterfaceOrNull<IDXGIAdapter3>();
        }
        catch (SharpGen.Runtime.SharpGenException) { return null; }
    }

    /// <summary>
    /// Orcamento que o Windows da ao programa menos o que ele ja usa, em MB. Negativo quando
    /// passou do orcamento (um jogo pediu memoria); 0 quando nao ha resposta: sem saber da
    /// folga, nada de sessao a mais.
    /// </summary>
    public static long FreeMb()
    {
        try
        {
            if (Adapter.Value is not { } adapter) return 0;
            var info = adapter.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
            return ((long)info.Budget - (long)info.CurrentUsage) >> 20;
        }
        catch (SharpGen.Runtime.SharpGenException) { return 0; }
    }
}
