using System.Globalization;
using System.Runtime.InteropServices;

namespace TelaTradutor.App;

/// <summary>Le um texto em voz alta.</summary>
internal interface IVoice : IDisposable
{
    /// <summary>Escolhe uma voz desta lingua. False = o computador nao tem nenhuma.</summary>
    bool Choose(string language);

    /// <summary>Comeca a falar e volta na hora; o que estava sendo dito para.</summary>
    void Say(string text);

    bool Busy { get; }
    void Stop();
}

/// <summary>
/// A voz do proprio Windows (SAPI): funciona sem internet e nao pesa no programa. Primeiro as vozes de sempre e depois
/// as que se baixam em Configuracoes, que o SAPI so mostra quando se aponta a lista delas.
/// </summary>
internal sealed class WindowsVoice : IVoice
{
    private const int Async = 1, Purge = 2, NotXml = 16, Done = 1;
    private const string Newer = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices";
    private dynamic? _voice;
    private string? _language;

    private static dynamic Create(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name) ?? throw new COMException("sem " + name))!;

    public bool Choose(string language)
    {
        if (_language == language) return true;
        try
        {
            var voice = _voice ??= Create("SAPI.SpVoice");
            if ((Best(voice.GetVoices(), language) ?? Best(Downloaded(), language)) is not { } found) return false;
            voice.Voice = found;
            _language = language;
            return true;
        }
        catch (COMException) { return false; }
    }

    private static dynamic? Downloaded()
    {
        try
        {
            var list = Create("SAPI.SpObjectTokenCategory");
            list.SetId(Newer, false);
            return list.EnumerateTokens();
        }
        catch (COMException) { return null; }
    }

    /// <summary>Uma voz do mesmo pais ou, sem ela, da mesma lingua. Cada voz diz a sua em hexadecimal: "416", "409;9".</summary>
    private static dynamic? Best(dynamic? voices, string language)
    {
        if (voices == null) return null;
        int wanted = CultureInfo.CreateSpecificCulture(language).LCID;
        dynamic? near = null;
        for (int i = 0; i < (int)voices.Count; i++)
        {
            var voice = voices.Item(i);
            foreach (var code in ((string)voice.GetAttribute("Language")).Split(';'))
            {
                if (!int.TryParse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int own)) continue;
                if (own == wanted) return voice;
                if ((own & 0x3FF) == (wanted & 0x3FF)) near ??= voice;
            }
        }
        return near;
    }

    public void Say(string text)
    {
        try { _voice?.Speak(text, Async | Purge | NotXml); }
        catch (COMException) { }
    }

    public bool Busy
    {
        get
        {
            try { return _voice is { } voice && (int)voice.Status.RunningState != Done; }
            catch (COMException) { return false; }
        }
    }

    public void Stop()
    {
        if (Busy) Say("");
    }

    public void Dispose()
    {
        Stop();
        if (_voice != null) Marshal.FinalReleaseComObject(_voice);
        _voice = null;
    }
}
