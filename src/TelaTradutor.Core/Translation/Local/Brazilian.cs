using System.Globalization;
using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Os modelos aprenderam com o portugues dos dois lados do Atlantico, e a resposta mistura "voce fez" com "fizeste". Para
/// quem escolheu o do Brasil, as formas de Portugal perdem pontos na hora de escolher a palavra, e o que ainda passar e
/// trocado pela forma daqui.
/// </summary>
internal sealed partial class Brazilian : Accent
{
    public static readonly Brazilian Instance = new();

    public override string Subject => "você";

    /// <summary>Quanto a palavra perde: o bastante para "voce" ganhar de "tu", sem inventar outra frase.</summary>
    private const float Loss = 4f;

    /// <summary>Formas de "tu" e palavras de Portugal que o vocabulario tem inteiras.</summary>
    private static readonly HashSet<string> Avoided = new(StringComparer.OrdinalIgnoreCase)
    {
        "tu", "ti", "teu", "tua", "teus", "tuas", "contigo", "és", "tens", "estás", "podes", "queres", "vais", "sabes", "fazes", "deves", "vês", "dizes", "achas",
        "precisas", "gostas", "pensas", "consegues", "foste", "fizeste", "disseste", "viste", "tiveste", "estiveste", "eras", "tinhas", "estavas",
        "vós", "vosso", "vossa", "vossos", "vossas", "convosco", "connosco",
        "facto", "factos", "equipa", "equipas", "telemóvel", "telemóveis", "autocarro", "comboio", "comboios", "ecrã", "ecrãs", "ficheiro", "ficheiros", "utilizador", "utilizadores",
        "registo", "registos", "registar", "rapariga", "raparigas", "miúdo", "miúdos", "miúda", "controlo", "planear", "partilhar", "partilha", "contacto", "contactos",
        "acção", "actual", "projecto", "direcção", "óptimo", "eléctrico",
    };

    public override float Cost(string piece) => piece.Length < 2 || piece[0] != '\u2581' ? 0
        : Avoided.Contains(piece[1..]) ? Loss
        // "te" tambem se usa aqui ("eu te amo"), mas puxa o resto da frase para o "tu" ("nao te preocupes").
        : piece.Equals("\u2581te", StringComparison.OrdinalIgnoreCase) ? Loss / 2 : 0;

    /// <summary>"comeste", "encontraras" (com acento), "pensavas": terminacoes que quase so o "tu" tem.</summary>
    [GeneratedRegex(@"^(?:\p{L}{2,}(?:[aeií]stes?|[aei]rás)|\p{L}{3,}avas)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Past();

    /// <summary>As outras palavras que acabam assim.</summary>
    private static readonly HashSet<string> NotPast = new(StringComparer.OrdinalIgnoreCase)
    {
        "deste", "neste", "leste", "oeste", "nordeste", "sudeste", "noroeste", "sudoeste", "faroeste", "teste", "peste", "veste", "agreste", "celeste", "budapeste", "triste", "existe", "coexiste",
        "insiste", "consiste", "resiste", "persiste", "desiste", "assiste", "subsiste", "reveste", "contraste", "desgaste", "haste", "traste", "campestre", "alpiste", "chiste", "riste", "despiste",
        "preste", "empreste", "conteste", "proteste", "ateste", "manifeste", "gaste", "afaste", "arraste", "baste", "desgaste", "deteste", "infeste", "moleste", "liste", "aliste", "conquiste", "reste",
        "destes", "nestes", "testes", "pestes", "vestes", "celestes", "tristes", "contrastes", "desgastes", "hastes", "trastes", "prestes", "registe", "visite", "agrestes", "cipreste", "ciprestes",
        "oitavas", "escravas", "eslavas", "iugoslavas", "moldavas", "escandinavas", "côncavas", "balaclavas", "conclavas",
    };

    /// <summary>Outros tempos do "tu", das palavras mais usadas: a terminacao sozinha tambem e de plural ("precisas", "eras").</summary>
    private static readonly HashSet<string> Present = new(StringComparer.OrdinalIgnoreCase)
    {
        "és", "estás", "tens", "podes", "queres", "vais", "sabes", "fazes", "deves", "vês", "dizes", "achas", "gostas", "pensas", "consegues", "lembras", "acreditas", "entendes", "percebes", "conheces",
        "vens", "dás", "ouves", "falas", "andas", "ficas", "chamas-te", "chegas", "vives", "moras", "olhas", "sentes", "esperas", "tentas", "morres", "comes", "bebes", "lês", "escreves", "trazes", "pões",
        "devias", "podias", "querias", "sabias", "tinhas", "estavas", "farias", "serias", "irias", "terias", "estarias", "gostarias", "deverias", "poderias", "ias",
        "serás", "terás", "irás", "farás", "poderás", "verás", "estarás", "dirás", "saberás", "morrerás", "deverás", "conseguirás",
        "fores", "tiveres", "quiseres", "puderes", "fizeres", "estiveres", "vieres", "disseres", "souberes", "vires", "sejas", "estejas", "tenhas", "possas", "queiras", "saibas", "faças", "vás", "digas", "deixes", "preocupes",
        "carregas", "ganhas", "pareces", "mereces", "perdes", "encontras", "recebes", "procuras", "trabalhas", "jogas", "usas", "deixas", "sofres", "choras", "cheiras", "amas",
        "odeias", "finges", "confias", "duvidas", "atreves", "aguentas", "pedes", "vendes", "acabas", "começas", "continuas", "paras", "corres", "dormes", "acordas", "entras",
        "estudas", "pretendes", "prometes", "desejas", "escolhes", "possuis", "brincas", "convences", "sonhas", "vences", "enganas", "importas", "suportas", "resolves", "mandas", "cuidas",
        "aprendes", "apareces", "desapareces", "esqueces", "ofereces", "segues", "escondes", "mexes", "insistes", "existes", "respondes", "explicas", "proteges", "amavas", "ficavas", "davas",
        "usavas", "dirias", "verias", "ficarias", "dizias", "fazias", "sentias", "pareças", "percas", "penses", "esqueças", "sintas", "ficares", "fazeres", "saíres", "morreres", "venceres", "perderes", "ajudares", "falares", "voltares",
    };

    private static string Letters(string word)
    {
        int start = 0, end = word.Length;
        while (start < end && !char.IsLetter(word[start])) start++;
        while (end > start && !char.IsLetter(word[end - 1])) end--;
        return word[start..end];
    }

    public override Fault Judge(string word, string before)
    {
        word = Letters(word);
        before = Letters(before);
        int hyphen = word.IndexOf('-');
        var verb = hyphen > 0 ? word[..hyphen] : word;
        // Depois de "me", "te" ou "lhe" so vem verbo: "nunca me derrotas", "o livro que me deste".
        if (before.ToLowerInvariant() is "me" or "te" or "lhe")
        {
            if (verb.Length > 3 && (verb.EndsWith("as", StringComparison.OrdinalIgnoreCase) || verb.EndsWith("es", StringComparison.OrdinalIgnoreCase) || verb.EndsWith("este", StringComparison.OrdinalIgnoreCase))) return Fault.Person;
        }
        return Present.Contains(verb) || Past().IsMatch(verb) && !NotPast.Contains(verb) ? Fault.Person : Fault.None;
    }

    private static readonly HashSet<string> Between = new(StringComparer.OrdinalIgnoreCase)
    {
        "já", "não", "nunca", "ainda", "sempre", "também", "só", "me", "te", "se", "nos", "o", "a", "os", "as", "lhe", "lhes", "lo", "la", "mal", "quase", "realmente", "nem",
    };

    public override bool ComesAfterSubject(string word) => Between.Contains(Letters(word));

    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["connosco"] = "conosco", ["facto"] = "fato", ["factos"] = "fatos", ["equipa"] = "equipe", ["equipas"] = "equipes",
        ["telemóvel"] = "celular", ["telemóveis"] = "celulares", ["autocarro"] = "ônibus", ["autocarros"] = "ônibus", ["comboio"] = "trem", ["comboios"] = "trens",
        ["ecrã"] = "tela", ["ecrãs"] = "telas", ["ficheiro"] = "arquivo", ["ficheiros"] = "arquivos", ["utilizador"] = "usuário", ["utilizadores"] = "usuários",
        ["registo"] = "registro", ["registos"] = "registros", ["registar"] = "registrar", ["registado"] = "registrado", ["registada"] = "registrada",
        ["rapariga"] = "garota", ["raparigas"] = "garotas", ["miúdo"] = "garoto", ["miúdos"] = "garotos", ["miúda"] = "garota", ["miúdas"] = "garotas",
        ["controlo"] = "controle", ["controlos"] = "controles", ["planear"] = "planejar", ["planeado"] = "planejado", ["planeada"] = "planejada", ["planeamento"] = "planejamento",
        ["partilhar"] = "compartilhar", ["partilhe"] = "compartilhe", ["partilhado"] = "compartilhado", ["partilhada"] = "compartilhada",
        ["contacto"] = "contato", ["contactos"] = "contatos", ["contactar"] = "contatar", ["contacte"] = "contate",
        ["descarregar"] = "baixar", ["pequeno-almoço"] = "café da manhã", ["frigorífico"] = "geladeira", ["autoclismo"] = "descarga", ["chávena"] = "xícara",
        ["desporto"] = "esporte", ["desportos"] = "esportes", ["desportivo"] = "esportivo", ["desportiva"] = "esportiva", ["ténis"] = "tênis", ["bebé"] = "bebê", ["bebés"] = "bebês",
        ["dezasseis"] = "dezesseis", ["dezassete"] = "dezessete", ["dezanove"] = "dezenove", ["catorze"] = "quatorze", ["quilómetro"] = "quilômetro", ["quilómetros"] = "quilômetros",
        ["quotidiano"] = "cotidiano", ["electrónico"] = "eletrônico", ["acção"] = "ação", ["acções"] = "ações", ["actual"] = "atual", ["projecto"] = "projeto", ["direcção"] = "direção",
        ["óptimo"] = "ótimo", ["óptima"] = "ótima", ["eléctrico"] = "elétrico", ["subtil"] = "sutil", ["húmido"] = "úmido", ["maquilhagem"] = "maquiagem", ["camião"] = "caminhão",
        ["camiões"] = "caminhões", ["gelado de"] = "sorvete de", ["casa de banho"] = "banheiro", ["portagem"] = "pedágio", ["ementa"] = "cardápio", ["gajo"] = "cara", ["gajos"] = "caras",
        ["prémio"] = "prêmio", ["prémios"] = "prêmios", ["fenómeno"] = "fenômeno", ["fenómenos"] = "fenômenos", ["abdómen"] = "abdômen", ["matrimónio"] = "matrimônio", ["património"] = "patrimônio",
        ["demónio"] = "demônio", ["demónios"] = "demônios", ["polícia judiciária"] = "polícia federal", ["bónus"] = "bônus", ["sénior"] = "sênior", ["júnior"] = "júnior",
        ["cala-te"] = "cale a boca", ["lembra-te"] = "lembre-se", ["senta-te"] = "sente-se", ["levanta-te"] = "levante-se", ["acalma-te"] = "acalme-se", ["despacha-te"] = "ande logo",
        ["apressa-te"] = "apresse-se", ["prepara-te"] = "prepare-se", ["mexe-te"] = "mexa-se", ["diverte-te"] = "divirta-se", ["afasta-te"] = "afaste-se", ["rende-te"] = "renda-se", ["cuida-te"] = "cuide-se",
        ["estás"] = "está", ["fizeste"] = "você fez", ["foste"] = "você foi", ["disseste"] = "você disse", ["tiveste"] = "você teve", ["estiveste"] = "você esteve", ["és"] = "você é",
        ["tens"] = "você tem", ["podes"] = "você pode", ["queres"] = "você quer", ["vais"] = "você vai", ["sabes"] = "você sabe", ["fazes"] = "você faz",
        // A escrita de antes do acordo de 2009, que as legendas antigas do treino tem.
        ["idéia"] = "ideia", ["idéias"] = "ideias", ["jóia"] = "joia", ["jóias"] = "joias", ["platéia"] = "plateia", ["assembléia"] = "assembleia",
        ["européia"] = "europeia", ["coréia"] = "coreia", ["geléia"] = "geleia", ["paranóia"] = "paranoia", ["heróico"] = "heroico", ["heróica"] = "heroica",
        ["vôo"] = "voo", ["vôos"] = "voos", ["enjôo"] = "enjoo", ["tranqüilo"] = "tranquilo", ["tranqüila"] = "tranquila", ["freqüência"] = "frequência",
        ["freqüente"] = "frequente", ["freqüentemente"] = "frequentemente", ["conseqüência"] = "consequência", ["conseqüências"] = "consequências", ["agüentar"] = "aguentar", ["agüenta"] = "aguenta",
        ["agüento"] = "aguento", ["cinqüenta"] = "cinquenta", ["seqüestro"] = "sequestro", ["seqüestrado"] = "sequestrado", ["seqüência"] = "sequência", ["vêem"] = "veem",
        ["lêem"] = "leem", ["crêem"] = "creem", ["vocês os dois"] = "vocês dois", ["vocês as duas"] = "vocês duas",
        ["traz-me"] = "me traga", ["dá-me"] = "me dê", ["diz-me"] = "me diga", ["deixa-me"] = "me deixe", ["ajuda-me"] = "me ajude", ["perdoa-me"] = "me perdoe",
        ["mostra-me"] = "me mostre", ["conta-me"] = "me conte", ["segue-me"] = "me siga", ["espera-me"] = "me espere", ["ouve-me"] = "me ouça", ["escuta-me"] = "me escute",
        ["solta-me"] = "me solte", ["larga-me"] = "me largue", ["responde-me"] = "me responda", ["desculpa-me"] = "me desculpe", ["salva-me"] = "me salve", ["mata-me"] = "me mate",
        ["beija-me"] = "me beije", ["leva-me"] = "me leve", ["abraça-me"] = "me abrace", ["promete-me"] = "me prometa", ["empresta-me"] = "me empreste", ["deixa-nos"] = "nos deixe",
        ["ajuda-nos"] = "nos ajude", ["diz-nos"] = "nos diga", ["dá-nos"] = "nos dê",
        ["segura-te"] = "segure-se", ["concentra-te"] = "concentre-se", ["esconde-te"] = "esconda-se", ["controla-te"] = "controle-se", ["esforça-te"] = "esforce-se", ["deita-te"] = "deite-se",
        ["veste-te"] = "vista-se", ["casa-te"] = "case-se", ["mantém-te"] = "mantenha-se", ["junta-te"] = "junte-se", ["aproxima-te"] = "aproxime-se", ["vira-te"] = "vire-se",
        ["defende-te"] = "defenda-se", ["põe-te"] = "ponha-se", ["comporta-te"] = "comporte-se", ["decide-te"] = "decida-se", ["acostuma-te"] = "acostume-se", ["liberta-te"] = "liberte-se",
        ["livra-te"] = "livre-se", ["recompõe-te"] = "recomponha-se", ["aguenta-te"] = "aguente firme", ["ajoelha-te"] = "ajoelhe-se", ["curva-te"] = "curve-se", ["entrega-te"] = "entregue-se",
        ["arrepende-te"] = "arrependa-se", ["alegra-te"] = "alegre-se", ["baixa-te"] = "abaixe-se", ["abaixa-te"] = "abaixe-se", ["agacha-te"] = "agache-se", ["desculpa-te"] = "peça desculpas",
        ["agarra-te"] = "segure-se", ["vai-te embora"] = "vá embora", ["vai-te"] = "vá", ["o que raio se passa"] = "que diabos está acontecendo", ["o que raio"] = "que diabos", ["que raio"] = "que diabos",
        ["o que se passa"] = "o que está acontecendo",
        ["falhado"] = "fracassado", ["falhada"] = "fracassada", ["falhados"] = "fracassados", ["falhadas"] = "fracassadas", ["inicia sessão"] = "faça login", ["inicie sessão"] = "faça login", ["iniciar sessão"] = "fazer login", ["pára"] = "para",
        // Estas trocam de genero, e levam junto a palavra de antes.
        ["o ecrã"] = "a tela", ["no ecrã"] = "na tela", ["do ecrã"] = "da tela", ["ao ecrã"] = "à tela", ["um ecrã"] = "uma tela",
        ["num ecrã"] = "numa tela", ["pelo ecrã"] = "pela tela", ["este ecrã"] = "esta tela", ["esse ecrã"] = "essa tela", ["deste ecrã"] = "desta tela",
        ["neste ecrã"] = "nesta tela", ["meu ecrã"] = "minha tela", ["seu ecrã"] = "sua tela", ["o frigorífico"] = "a geladeira", ["no frigorífico"] = "na geladeira",
        ["do frigorífico"] = "da geladeira", ["ao frigorífico"] = "à geladeira", ["um frigorífico"] = "uma geladeira", ["num frigorífico"] = "numa geladeira", ["pelo frigorífico"] = "pela geladeira",
        ["este frigorífico"] = "esta geladeira", ["esse frigorífico"] = "essa geladeira", ["deste frigorífico"] = "desta geladeira", ["neste frigorífico"] = "nesta geladeira", ["meu frigorífico"] = "minha geladeira",
        ["seu frigorífico"] = "sua geladeira", ["o autoclismo"] = "a descarga", ["no autoclismo"] = "na descarga", ["do autoclismo"] = "da descarga", ["ao autoclismo"] = "à descarga",
        ["um autoclismo"] = "uma descarga", ["num autoclismo"] = "numa descarga", ["pelo autoclismo"] = "pela descarga", ["este autoclismo"] = "esta descarga", ["esse autoclismo"] = "essa descarga",
        ["deste autoclismo"] = "desta descarga", ["neste autoclismo"] = "nesta descarga", ["meu autoclismo"] = "minha descarga", ["seu autoclismo"] = "sua descarga", ["a casa de banho"] = "o banheiro",
        ["na casa de banho"] = "no banheiro", ["da casa de banho"] = "do banheiro", ["à casa de banho"] = "ao banheiro", ["uma casa de banho"] = "um banheiro", ["numa casa de banho"] = "num banheiro",
        ["pela casa de banho"] = "pelo banheiro", ["esta casa de banho"] = "este banheiro", ["essa casa de banho"] = "esse banheiro", ["desta casa de banho"] = "deste banheiro", ["nesta casa de banho"] = "neste banheiro",
        ["minha casa de banho"] = "meu banheiro", ["sua casa de banho"] = "seu banheiro", ["a portagem"] = "o pedágio", ["na portagem"] = "no pedágio", ["da portagem"] = "do pedágio",
        ["à portagem"] = "ao pedágio", ["uma portagem"] = "um pedágio", ["numa portagem"] = "num pedágio", ["pela portagem"] = "pelo pedágio", ["esta portagem"] = "este pedágio",
        ["essa portagem"] = "esse pedágio", ["desta portagem"] = "deste pedágio", ["nesta portagem"] = "neste pedágio", ["minha portagem"] = "meu pedágio", ["sua portagem"] = "seu pedágio",
        ["a ementa"] = "o cardápio", ["na ementa"] = "no cardápio", ["da ementa"] = "do cardápio", ["à ementa"] = "ao cardápio", ["uma ementa"] = "um cardápio",
        ["numa ementa"] = "num cardápio", ["pela ementa"] = "pelo cardápio", ["esta ementa"] = "este cardápio", ["essa ementa"] = "esse cardápio", ["desta ementa"] = "deste cardápio",
        ["nesta ementa"] = "neste cardápio", ["minha ementa"] = "meu cardápio", ["sua ementa"] = "seu cardápio", ["casas de banho"] = "banheiros", ["as casas de banho"] = "os banheiros",
        ["nas casas de banho"] = "nos banheiros", ["os ecrãs"] = "as telas", ["nos ecrãs"] = "nas telas", ["dos ecrãs"] = "das telas",
    };

    /// <summary>"-ónico", "-émico"...: antes de m e n o Brasil fecha a vogal.</summary>
    [GeneratedRegex(@"(?<=\p{L})(ó|é)(?=(?:mi|ni)(?:c[oa]s?|cas?mente|o|a|os|as)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Open();

    /// <summary>"Escapámos": aqui, sem o acento.</summary>
    [GeneratedRegex(@"(?<=\p{L})ámos(?![\p{L}\d_-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Spoken();

    /// <summary>"esta a fazer" -> "esta fazendo". So depois de "estar": "comecou a fazer" e igual nos dois lugares.</summary>
    [GeneratedRegex(@"\b(estou|está|estás|estamos|estão|estava|estavam|estávamos|esteve|estiveram|estive|estar|estaria|estariam|estará|estarão|esteja|estejam|estivesse|estivessem|estiver|estiverem|fico|fica|ficam|ficamos|ficou|ficaram|fiquei|ficava|ficavam|ficar|ficará|fique|morreu|morreram|anda|andam|andei|andou|andava|andavam)( não| ainda| sempre| só| já| apenas| agora| também)? a (?!(?:mulher|colher|par|líder|repórter|qualquer|caráter|militar|titular|popular|familiar|suéter|chanceler|pôster|bar)\b)(?=\p{L}+(?:[aei]r|p[oô]r)\b)([\p{L}]+)(ar|er|ir|or|ôr)(-se|-me|-lo|-la|-los|-las|-lhe|-nos)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Doing();

    /// <summary>"vou-te mostrar" -> "vou te mostrar": o pronome fica junto do segundo verbo.</summary>
    [GeneratedRegex(@"\b(vou|vai|vamos|vão|ia|iam|quero|quer|queremos|querem|queria|queriam|posso|pode|podemos|podem|podia|podiam|poderia|poderiam|devo|deve|devemos|devem|devia|deveria|deveriam|tento|tentou|tentei|estou|está|estamos|estão|estava|estavam|venho|veio|vim)-(me|te|se|lhe|lhes|nos)(?= \p{L}+(?:ar|er|ir|or|ôr|ndo)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Helped();

    /// <summary>
    /// "o meu pai deu-me" -> "o meu pai me deu". No comeco da frase o portugues escrito mantem ("Chama-me"), menos com "te":
    /// "Amo-te", "Procurei-te".
    /// </summary>
    [GeneratedRegex(@"(?<=(?<before>[\p{L}]+) )(?<verb>[\p{L}]{2,})-(?<who>me|te|se|lhe|lhes|nos)\b|(?<![\p{L}\-])(?<verb>[\p{L}]+(?:o|i|u|am|em|ia|ava|amos|emos|imos))-(?<who>te)\b|(?<![\p{L}\-])(?!v(?:ou|ai)-)(?<verb>[\p{L}]+[oiu])-(?<who>me)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex After();

    /// <summary>Depois destas a frase recomeca, e o pronome fica onde esta.</summary>
    private static readonly HashSet<string> Restart = new(StringComparer.OrdinalIgnoreCase) { "e", "ou", "mas", "então", "depois", "agora", "hoje", "portanto", "assim", "por", "favor" };

    /// <summary>Frases curtas que sozinhas nao dizem o que querem dizer; o arquivo e o mesmo do app de celular.</summary>
    private static readonly Dictionary<string, string> Phrases = ReadPhrases();

    private static Dictionary<string, string> ReadPhrases()
    {
        var phrases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in System.Text.Encoding.UTF8.GetString(Tongues.Resource("frases.txt")).Split('\n'))
            if (line.IndexOf('=') is > 0 and var at && line[0] != '#') phrases[line[..at]] = line[(at + 1)..].TrimEnd('\r');
        return phrases;
    }

    private static readonly Dictionary<string, string> Counted = new(StringComparer.OrdinalIgnoreCase)
    {
        ["view"] = "visualização visualizações", ["subscriber"] = "inscrito inscritos", ["follower"] = "seguidor seguidores", ["like"] = "curtida curtidas", ["comment"] = "comentário comentários",
        ["post"] = "publicação publicações", ["share"] = "compartilhamento compartilhamentos", ["review"] = "avaliação avaliações", ["rating"] = "avaliação avaliações", ["member"] = "membro membros",
        ["vote"] = "voto votos", ["upvote"] = "voto votos", ["chapter"] = "capítulo capítulos", ["episode"] = "episódio episódios", ["read"] = "leitura leituras", ["repost"] = "republicação republicações", ["download"] = "download downloads",
    };
    private static readonly Dictionary<string, string> Times = new(StringComparer.OrdinalIgnoreCase)
    {
        ["second"] = "segundo segundos", ["minute"] = "minuto minutos", ["hour"] = "hora horas", ["day"] = "dia dias", ["week"] = "semana semanas", ["month"] = "mês meses", ["year"] = "ano anos",
    };
    private const string Dot = @"\s*[·•|]\s*|\s+";

    /// <summary>"Max Rivera · 3.2M views · 2 days ago": o canal, quanta gente viu e quando. O leitor de texto as vezes perde os pontos do meio.</summary>
    private static readonly Regex Tallied = new(@"^(?:(.{1,40}?)(" + Dot + @"))??(?:(\d[\d.,]*)\s?([KMB])?\s(" + string.Join('|', Counted.Keys) + @")s?)?(?:(" + Dot + @")?(\d{1,3}|an?|one)\s(" + string.Join('|', Times.Keys) + @")s?\sago)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static string? Tally(string english)
    {
        if (english.Length > 90 || !english.Any(char.IsAsciiDigit) && !english.EndsWith("ago", StringComparison.OrdinalIgnoreCase)) return null;
        var found = Tallied.Match(english);
        string Of(int group) => found.Groups[group].Value;
        var (name, first, number, scale, noun, second, age, unit) = (Of(1), Of(2), Of(3), Of(4), Of(5), Of(6), Of(7), Of(8));
        if (!found.Success || noun.Length == 0 && unit.Length == 0) return null;
        static bool Dotted(string gap) => !string.IsNullOrWhiteSpace(gap);
        static string Form(string pair, bool one) => pair.Split(' ')[one ? 0 : 1];
        // "I have 3 comments" e uma frase: um nome sem ponto depois precisa parecer nome, e vir com as duas contas.
        if (name.Length > 0 && !Dotted(first) && (noun.Length == 0 || unit.Length == 0 || name.Split(' ').Any(w => w.Length > 0 && char.IsLower(w[0])))) return null;
        var text = new System.Text.StringBuilder(name);
        // O leitor de texto as vezes perde o espaco em volta deles tambem.
        static string Between(string gap) => $" {(Dotted(gap) ? gap.Trim() : "·")} ";
        if (name.Length > 0) text.Append(Between(first));
        if (noun.Length > 0)
        {
            // Em ingles a virgula separa os milhares, e o ponto a parte menor que um.
            foreach (char c in number) text.Append(c == ',' ? '.' : c == '.' ? ',' : c);
            text.Append(scale.ToUpperInvariant() switch { "K" => " mil ", "M" => " mi de ", "B" => " bi de ", _ => " " });
            text.Append(Form(Counted[noun], number == "1" && scale.Length == 0));
            if (unit.Length > 0) text.Append(Between(second));
        }
        if (unit.Length > 0)
        {
            bool counted = char.IsAsciiDigit(age[0]), feminine = unit.ToLowerInvariant() is "hour" or "week";
            text.Append("há ").Append(counted ? age : feminine ? "uma" : "um").Append(' ').Append(Form(Times[unit], !counted || age == "1"));
        }
        return text.ToString();
    }

    /// <summary>"HP: 120/500", "LV. 45", "ATK +12, DEF +5": as siglas do jogo continuam como estao, que quem joga conhece.</summary>
    [GeneratedRegex(@"^[^\p{L}]*(?:(?:HP|MP|SP|EP|XP|EXP|Exp|ATK|DEF|STR|AGI|INT|VIT|DEX|LUK|WIS|LV|Lv|LVL|Lvl|DPS|CP|BP|FPS|PVP|PvP)(?!\p{L})[^\p{L}]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Gauge();

    public override string? Phrase(string english)
    {
        if (Tally(english) is { } tally) return tally;
        if (Gauge().IsMatch(english)) return english;
        int start = 0, end = english.Length;
        while (start < end && !char.IsLetterOrDigit(english[start])) start++;
        while (end > start && !char.IsLetterOrDigit(english[end - 1])) end--;
        // "Hã? O quê" ja traz a sua pergunta: so a do fim vem do original.
        return Phrases.TryGetValue(english[start..end].Replace('’', '\''), out var phrase) ? english[..start] + phrase + english[end..] : null;
    }

    private static readonly Regex Known = new(@"(?<![\p{L}-])(?:" + string.Join('|', Words.Keys.OrderByDescending(w => w.Length).Select(Regex.Escape)) + @")(?![\p{L}-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>"Porque nao me ligou?" -> "Por que": aqui a pergunta se escreve separado.</summary>
    [GeneratedRegex(@"(?<=^|[.!?…]\s+|[""“‘(¿-]\s*|\b(?:e|mas|então),?\s+)(P|p)orque\b(?=[^.!?…]*\?)|(?<=^|[.!?…]\s+|[""“‘(-]\s*)PORQUE\b(?=[^.!?…]*\?)", RegexOptions.CultureInvariant)]
    private static partial Regex Why();

    /// <summary>"letter" que nao fala de escrita e a do correio, e o tradutor as vezes escolhe a do alfabeto ("Onde esta a letra?").</summary>
    [GeneratedRegex(@"\bletters?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mail();

    /// <summary>Com uma destas na frase, vale a escolha do tradutor.</summary>
    [GeneratedRegex(@"\b(?:alphabet|capitals?|uppercase|lowercase|small|block|big|huge|tall|first|last|initials?|spell\w*|words?|lyrics?|fonts?|print\w*|typ(?:e|ed|es|ing)|characters?|vowels?|consonants?|handwriting|numbers?|digits?|passwords?|codes?|names?|symbols?|carved|engraved|gold|golden|neon|signs?)\b|to the letter|(?-i:etters? [""“'‘]?[A-HJ-Z]\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Writing();

    [GeneratedRegex(@"\bletra(s?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Letra();

    /// <summary>
    /// Palavras que so o ingles diz se servem: o que ele tem de ter, o que nao pode ter, e a troca. "This guy" vira "este tipo" em Portugal,
    /// e "behind you", "atras de si".
    /// </summary>
    private static readonly (Regex Has, Regex? Not, Regex From, string To)[] Meant =
    [
        (Rx(@"\bguys?\b"), Rx(@"\b(?:types?|kinds?|sorts?)\b"), Rx(@"\btipo(s?)\b"), "cara$1"),
        (Rx(@"\b(?:behind|for|to|by|about|with|near|against|from|of|on|in|before|around|at|without|than) you\b"), Rx(@"sel(?:f|ves)\b"), Rx(@"\b(atrás de|diante de|perto de|longe de|em volta de|dentro de|para|por|contra|sobre|em|de|entre|sem) (?:si|ti)\b"), "$1 você"),
        (Rx(@"\byours?\b"), null, Rx(@"\bt(eus?|uas?)\b"), "s$1"),
        (Rx(@"\b(?:places?|spots?|sites?|\w*where)\b"), Rx(@"\b(?:farms?|ranch|country)\b"), Rx(@"\bsítio\b"), "lugar"),
        (Rx(@"\blaptops?\b"), null, Rx(@"\b(?:computador )?portátil\b"), "notebook"),
        (Rx(@"\bwith you\b"), Rx(@"\b(?:can|could|manage|able)\b"), Rx(@"\bconsigo\b"), "com você"),
        (Rx(@"\byou"), null, Rx(@"\bé melhor (\p{L}+[aeiô]r)es\b"), "é melhor você $1"),
        (Rx(@"\b(?:god)?damn"), Rx("fuck"), Rx(@"\bporra\b"), "droga"),
        (Rx(@"\byou\b"), Rx(@"\byou(?:'re| are)\b"), Rx(@"(?<=^|[.!?…] |, )você (idiota|imbecil|estúpido|bastardo|desgraçado|maldito|canalha|covarde|tolo|monstro|verme|miserável|cretino|otário|babaca|traidor|mentiroso|pirralho|demônio|lixo|patife|inútil)(?=\s*[!.…,?]|$)"), "seu $1"),
        (Rx(@"\bsongs?\b"), null, Rx(@"(?<![\p{L}\d_])(?:canção)(?![\p{L}\d_])"), "música"),
        (Rx(@"\bsongs?\b"), null, Rx(@"(?<![\p{L}\d_])(?:canções)(?![\p{L}\d_])"), "músicas"),
        (Rx(@"\bconcerts?\b"), Rx(@"\b(?:orchestra|symphon\w*|classical|philharmonic|piano|violin|opera|compos\w*|conduct\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:concerto(s?))(?![\p{L}\d_])"), "show$1"),
        (Rx(@"\bcute"), null, Rx(@"(?<![\p{L}\d_])(?:gir([oa]s?))(?![\p{L}\d_])"), "fof$1"),
        (Rx(@"\b(?:screwed|doomed|trouble)\b"), null, Rx(@"(?<![\p{L}\d_])(?:tramad([oa]s?))(?![\p{L}\d_])"), "ferrad$1"),
        (Rx(@"\bdark fantas"), null, Rx(@"(?<![\p{L}\d_])(?:fantasia(s?) escuras?)(?![\p{L}\d_])"), "fantasia$1 sombria$1"),
        (Rx(@"\b(?:catch|catching|caught|got|get|took|picked)\b"), Rx(@"\b(?:beat|beaten|hit|slap\w*|punch\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:apanh(ei|e|em|es|emos))(?![\p{L}\d_])"), "pegu$1"),
        (Rx(@"\b(?:catch|catching|caught|got|get|took|picked)\b"), Rx(@"\b(?:beat|beaten|hit|slap\w*|punch\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:apanh(ou|ar|aram|a|am|o|ando|ava|avam|amos))(?![\p{L}\d_])"), "peg$1"),
        (Rx(@"\b(?:catch|catching|caught|got|get|took|picked)\b"), Rx(@"\b(?:beat|beaten|hit|slap\w*|punch\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:apanhad([oa]s?))(?![\p{L}\d_])"), "peg$1"),
        (Rx(@"\bold times"), null, Rx(@"(?<![\p{L}\d_])(?:para (?:o bem d)?os velhos tempos)(?![\p{L}\d_])"), "pelos velhos tempos"),
        (Rx(@"\battributes\b"), null, Rx(@"(?<![\p{L}\d_])(?:estatutos)(?![\p{L}\d_])"), "atributos"),
        (Rx(@"(?-i:\bGOAT\b)"), null, Rx(@"(?<![\p{L}\d_])(?:(?:bode|cabra))(?![\p{L}\d_])"), "melhor de todos"),
        (Rx(@"\bas far as i know\b"), null, Rx(@"(?<![\p{L}\d_])(?:tanto quanto (?:eu )?sei,?)(?![\p{L}\d_])"), "até onde eu sei,"),
        (Rx(@"^\W*come on\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?<=^|[.!?…] )vá lá(?=[,!.]))(?![\p{L}\d_])"), "vamos"),
        (Rx(@"\bi(?:'ve| have| was)(?: been)? reborn\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?:eu )?renascido)(?![\p{L}\d_])"), "renasci"),
        (Rx(@"^\W*apologi[sz]e\b"), null, Rx(@"(?<![\p{L}\d_])(?:peço desculpas)(?![\p{L}\d_])"), "peça desculpas"),
        (Rx(@"\babout to\b"), null, Rx(@"(?<![\p{L}\d_])quase para(?= \p{L}+r\b)"), "prestes a"),
        (Rx(@"\b(?:art|artwork|animation|graphics|drawings?|colou?rs|skills?|view|song|soundtrack|fights?|plot)\b.*\binsane\b"), null, Rx(@"(?<![\p{L}\d_])louc[oa](?![\p{L}\d_])"), "incrível"),
        (Rx(@"\b(?:art|artwork|animation|graphics|drawings?|colou?rs|skills?|view|song|soundtrack|fights?|plot)\b.*\binsane\b"), null, Rx(@"(?<![\p{L}\d_])louc[oa]s(?![\p{L}\d_])"), "incríveis"),
        (Rx(@"\bdriver.?s? licen[cs]e"), null, Rx(@"(?<![\p{L}\d_])(?:carta de condução)(?![\p{L}\d_])"), "carteira de motorista"),
        (Rx(@"\bdriver.?s? licen[cs]es"), null, Rx(@"(?<![\p{L}\d_])(?:cartas de condução)(?![\p{L}\d_])"), "carteiras de motorista"),
        (Rx(@"\blandlord\b"), null, Rx(@"(?<![\p{L}\d_])(?:senhorio)(?![\p{L}\d_])"), "proprietário"),
        (Rx(@"\blandlords\b"), null, Rx(@"(?<![\p{L}\d_])(?:senhorios)(?![\p{L}\d_])"), "proprietários"),
        (Rx(@"\brent\b"), null, Rx(@"(?<![\p{L}\d_])(?:a renda)(?![\p{L}\d_])"), "o aluguel"),
        (Rx(@"\brent\b"), null, Rx(@"(?<![\p{L}\d_])(?:da renda)(?![\p{L}\d_])"), "do aluguel"),
        (Rx(@"\brent\b"), null, Rx(@"(?<![\p{L}\d_])(?:na renda)(?![\p{L}\d_])"), "no aluguel"),
        (Rx(@"\brent\b"), null, Rx(@"(?<![\p{L}\d_])(?:renda)(?![\p{L}\d_])"), "aluguel"),
        (Rx(@"\b(?:breach\w*|castle|city|town|fortress|siege|enem(?:y|ies)|army|gates?)\b.*\bwalls\b|\bwalls of the (?:castle|city|town|fortress)\b"), null, Rx(@"(?<![\p{L}\d_])(?:(as|das|nas|pelas) paredes)(?![\p{L}\d_])"), "$1 muralhas"),
        (Rx(@"^\W*kneel\b"), null, Rx(@"(?<![\p{L}\d_])(?:ajoelha-se)(?![\p{L}\d_])"), "ajoelhe-se"),
        (Rx(@"\b(?:handle|handling|deal|dealing|take care|taking care|leave)\b"), null, Rx(@"(?<![\p{L}\d_])(?:trat((?:o|a|e|ar|arei|amos|aremos) d(?:isso|isto|ele|ela|eles|elas|o resto)))(?![\p{L}\d_])"), "cuid$1"),
        (Rx(@"\bdad jokes?\b"), null, Rx(@"(?<![\p{L}\d_])(?:piada(s?) d[eo] pa(?:i|pai))(?![\p{L}\d_])"), "piada$1 de tiozão"),
        (Rx(@"(?-i:\bHP\b)"), Rx(@"\b(?:engine|motor|car|truck|horse\w*|torque|turbo)\b"), Rx(@"(?<![\p{L}\d_])CVs?(?![\p{L}\d_])"), "HP"),
        (Rx(@"(?-i:\bMP\b)"), Rx(@"\b(?:parliament|minister|elect\w*|vot\w*|labour|tory|constituency)\b"), Rx(@"(?<![\p{L}\d_])deputad[oa](?![\p{L}\d_])"), "MP"),
        (Rx(@"\b(?:choose|select|pick|change|changed|hidden|rare|unique|legendary|combat|magic|job|starting|secret)\b.*\bclass\b"), Rx(@"\b(?:students?|teachers?|school|homeroom|transfer\w*)\b"), Rx(@"(?<![\p{L}\d_])turma(?![\p{L}\d_])"), "classe"),
        (Rx(@"\bforg[eo]t\w* that\b"), null, Rx(@"(?<![\p{L}\d_])(?:(esquec\p{L}+) naquele)(?![\p{L}\d_])"), "$1 aquele"),
        (Rx(@"\bforg[eo]t\w* that\b"), null, Rx(@"(?<![\p{L}\d_])(?:(esquec\p{L}+) naquela)(?![\p{L}\d_])"), "$1 aquela"),
        (Rx(@"\bturn(?:s|ed)? (?:slowly|around and around)\b"), null, Rx(@"(?<![\p{L}\d_])(?:vir(ou|a|am|aram)(?= (?:lentamente|devagar)))(?![\p{L}\d_])"), "gir$1"),
        (Rx(@"\b(?:bridge|building|roof|wall|tower|house|ceiling|tunnel|cave|floor|mine|stage|dam|scaffolding|castle|gate|stairs|economy|market)s? (?:has |have |had |just |suddenly |finally )*collapsed\b"), null, Rx(@"(?<![\p{L}\d_])(?:desmai(ou|aram))(?![\p{L}\d_])"), "desab$1"),
        (Rx(@"\buntil smooth\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?<=até (?:ficar|que fique) )suave)(?![\p{L}\d_])"), "homogêneo"),
        (Rx(@"\banswer(?:s|ed)? (?:him|her)\b"), null, Rx(@"(?<![\p{L}\d_])(?:[oa] (respond\p{L}+))(?![\p{L}\d_])"), "lhe $1"),
        (Rx(@"\bcall me (?-i:[A-Z]\p{L})"), null, Rx(@"(?<![\p{L}\d_])(?:(?:me cham[ae]|cham[ae]-me|chama)(?: de)?(?= \p{L}))(?![\p{L}\d_])"), "me chame de"),
        (Rx(@"\bcall me (?:the |(?-i:[A-Z]\p{L}))"), null, Rx(@"(?<![\p{L}\d_])(?:(?:me chamam|chamam-me)(?: de)?(?= \p{L}))(?![\p{L}\d_])"), "me chamam de"),
        (Rx(@"\bsunset|\bdusk\b"), null, Rx(@"(?<![\p{L}\d_])(?:pôr-do-sol)(?![\p{L}\d_])"), "pôr do sol"),
        // "Porquê patins?" e de Portugal: aqui se separa.
        (Rx(@"\bwhy\b"), null, Rx(@"(?<![\p{L}\d_])(?:por ?que é que)(?![\p{L}\d_])"), "por que"),
        (Rx(@"\bwhy\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?<!(?<!\p{L})(?:o|um|do|no|ao|meu|seu|pelo) )porquê(?= \p{L}))(?![\p{L}\d_])"), "por que"),
        (Rx(@"\bwhy\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?<!(?<!\p{L})(?:o|um|do|no|ao|meu|seu|pelo) )porquê)(?![\p{L}\d_])"), "por quê"),
        // No Brasil, quem se fere se machuca; magoar e com palavras.
        (Rx(@"\b(?:hurts?|injured)\b"), Rx(@"\b(?:feelings?|hearts?|words?|love[ds]?|sorry|upset|betray\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:mago(ou|ar|am|aram|ei|ado|ada|ados|adas|a))(?![\p{L}\d_])"), "machuc$1"),
        (Rx(@"\b(?:hurts?|injured)\b"), Rx(@"\b(?:feelings?|hearts?|words?|love[ds]?|sorry|upset|betray\w*)\b"), Rx(@"(?<![\p{L}\d_])(?:mago(em?))(?![\p{L}\d_])"), "machuqu$1"),
        (Rx(@"\bshrug"), null, Rx(@"(?<![\p{L}\d_])(?:encolheu (?:as mãos|os ombros))(?![\p{L}\d_])"), "deu de ombros"),
        (Rx(@"\bshrug"), null, Rx(@"(?<![\p{L}\d_])(?:encolhi (?:as mãos|os ombros))(?![\p{L}\d_])"), "dei de ombros"),
        (Rx(@"\bgrit"), null, Rx(@"(?<![\p{L}\d_])(?:(?:arrastou|apertou|rangeu) os dentes)(?![\p{L}\d_])"), "cerrou os dentes"),
        (Rx(@"\bheart sank\b"), null, Rx(@"(?<![\p{L}\d_])(?:coração afundou)(?![\p{L}\d_])"), "coração apertou"),
        (Rx(@"^\W*edited (?:about )?\w+ \w+ ago"), null, Rx(@"(?<![\p{L}\d_])(?:edição de (\d+ \p{L}+) atrás)(?![\p{L}\d_])"), "editado há $1"),
        (Rx(@"\bupvotes?\b"), null, Rx(@"(?<![\p{L}\d_])(?:voto ascendente)(?![\p{L}\d_])"), "voto positivo"),
        (Rx(@"\bupvotes?\b"), null, Rx(@"(?<![\p{L}\d_])(?:votos ascendentes)(?![\p{L}\d_])"), "votos positivos"),
        (Rx(@"\b(?:all over|everywhere|anywhere)\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?:por|em) todo o lado)(?![\p{L}\d_])"), "em toda parte"),
        (Rx(@"\bcameras?\b"), null, Rx(@"(?<![\p{L}\d_])(?:câmara(s?))(?![\p{L}\d_])"), "câmera$1"),
        (Rx(@"\bcosts (?:an?|too|so|over|about|more|less|[$€£\d])"), null, Rx(@"(?<![\p{L}\d_])(?:custou|custo(?= muito| um))(?![\p{L}\d_])"), "custa"),
        (Rx(@"\bkidnap"), null, Rx(@"(?<![\p{L}\d_])(?:rapt(ad[oa]s?|ar|aram|aria|ou|o|ando|em|e))(?![\p{L}\d_])"), "sequestr$1"),
        (Rx(@"\b(?:an?|that|this) (?:\p{L}+ )?slime\b|\bslimes\b"), null, Rx(@"(?<![\p{L}\d_])(?:lodo(s?))(?![\p{L}\d_])"), "slime$1"),
        (Rx(@"^\W*hold to \p{L}"), null, Rx(@"(?<![\p{L}\d_])(?:segura para)(?![\p{L}\d_])"), "segure para"),
        (Rx(@"^\W*(?:the )?whispering \p{L}+\W*$|\bthe whispering \p{L}"), null, Rx(@"(?<![\p{L}\d_])(?:(?<=s )sussurrando)(?![\p{L}\d_])"), "sussurrantes"),
        (Rx(@"^\W*(?:the )?whispering \p{L}+\W*$|\bthe whispering \p{L}"), null, Rx(@"(?<![\p{L}\d_])(?:sussurrando)(?![\p{L}\d_])"), "sussurrante"),
        (Rx(@"\bburning (?:village|city|town|house|building|forest|castle|palace|ship)"), null, Rx(@"(?<![\p{L}\d_])(?:(vila|aldeia|cidade|casa|floresta) queimada)(?![\p{L}\d_])"), "$1 em chamas"),
        (Rx(@"\bburning (?:village|city|town|house|building|forest|castle|palace|ship)"), null, Rx(@"(?<![\p{L}\d_])(?:(vilarejo|prédio|edifício|castelo|palácio|navio) queimado)(?![\p{L}\d_])"), "$1 em chamas"),
        (Rx(@"\bsix[- ]figures?\b"), null, Rx(@"(?<![\p{L}\d_])(?:seis figuras)(?![\p{L}\d_])"), "seis dígitos"),
        (Rx(@"\bred flag\b"), Rx(@"\b(?:wav|hoist|rais|fly)"), Rx(@"(?<![\p{L}\d_])(?:uma bandeira vermelha)(?![\p{L}\d_])"), "um sinal de alerta"),
        (Rx(@"\bred flags\b"), Rx(@"\b(?:wav|hoist|rais|fly)"), Rx(@"(?<![\p{L}\d_])(?:(tant|muit|quant|vári)as bandeiras vermelhas)(?![\p{L}\d_])"), "$1os sinais de alerta"),
        (Rx(@"\bred flags\b"), Rx(@"\b(?:wav|hoist|rais|fly)"), Rx(@"(?<![\p{L}\d_])(?:as bandeiras vermelhas)(?![\p{L}\d_])"), "os sinais de alerta"),
        (Rx(@"\bred flags\b"), Rx(@"\b(?:wav|hoist|rais|fly)"), Rx(@"(?<![\p{L}\d_])(?:bandeiras vermelhas)(?![\p{L}\d_])"), "sinais de alerta"),
        (Rx(@"\bdeserve[sd]? better\W*$"), null, Rx(@"(?<![\p{L}\d_])(?:(merec\p{L}+) melhor)(?![\p{L}\d_])"), "$1 coisa melhor"),
        // Prosa de livro.
        (Rx(@"\bcreak"), null, Rx(@"(?<![\p{L}\d_])(?:rabuginho|rangido alto|estalido)(?![\p{L}\d_])"), "rangido"),
        (Rx(@"\bstomach (?:growl|rumbl)"), null, Rx(@"(?<![\p{L}\d_])(?:murmurou|cresceu|rosnou|resmungou|trovejou|rugiu|retumbou)(?![\p{L}\d_])"), "roncou"),
        (Rx(@"\bwhistl(?:ed|es|ing)\b"), Rx(@"\b(?:referee|train|kettle|ref|cop|police)"), Rx(@"(?<![\p{L}\d_])(?:apitou)(?![\p{L}\d_])"), "assobiou"),
        (Rx(@"\braining\b"), null, Rx(@"(?<![\p{L}\d_])(?:chovendo (muito )?(?:duro|difícil))(?![\p{L}\d_])"), "chovendo $1forte"),
        (Rx(@"\bheld? back an? "), null, Rx(@"(?<![\p{L}\d_])(?:prendeu uma? (sorriso|riso|risada|grito|resposta))(?![\p{L}\d_])"), "segurou o $1"),
        (Rx(@"\bcold sweat\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?:com|em|de) um suor frio|num suor frio|com suor frio|em suor frio)(?![\p{L}\d_])"), "suando frio"),
        (Rx(@"\bclock (?:struck|strikes|strike)\b"), null, Rx(@"(?<![\p{L}\d_])(?:atingiu (?:a|à) meia-noite)(?![\p{L}\d_])"), "bateu meia-noite"),
        (Rx(@"\bclock (?:struck|strikes|strike)\b"), null, Rx(@"(?<![\p{L}\d_])(?:atingiu)(?![\p{L}\d_])"), "bateu"),
        (Rx(@"\blook(?:ed|s|ing)? up from\b"), null, Rx(@"(?<![\p{L}\d_])(?:olhou para cima(?= d\p{L}))(?![\p{L}\d_])"), "levantou os olhos"),
        (Rx(@"\blook(?:ed|s|ing)? up from\b"), null, Rx(@"(?<![\p{L}\d_])(?:olhei para cima(?= d\p{L}))(?![\p{L}\d_])"), "levantei os olhos"),
        (Rx(@"\blook(?:ed|s|ing)? up from\b"), null, Rx(@"(?<![\p{L}\d_])(?:olhando para cima(?= d\p{L}))(?![\p{L}\d_])"), "levantando os olhos"),
        (Rx(@"\bran (?:a|his|her|my|your|their) (?:hand|fingers|hands) through\b"), null, Rx(@"(?<![\p{L}\d_])(?:(corr(?:eu|i)) (?:uma mão|a mão|as mãos|os dedos|uma das mãos))(?![\p{L}\d_])"), "passou a mão"),
        (Rx(@"\bl(?:ean|ay|ie)\p{L}* against\b"), null, Rx(@"(?<![\p{L}\d_])(?:inclin(\p{L}+)(?= contra [ao]s? ))(?![\p{L}\d_])"), "encost$1"),
        (Rx(@"\bl(?:ean|ay|ie)\p{L}* against\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?<=encost\p{L}{1,5} )contra ([ao]s?))(?![\p{L}\d_])"), "n$1"),
        (Rx(@"\bsmirk(?:ed|s|ing)?\b"), null, Rx(@"(?<![\p{L}\d_])(?:(sorri(?:u|a|ndo|)|sorriso)(?! de lado| irônic\p{L}+| malicios\p{L}+))(?![\p{L}\d_])"), "$1 de lado"),
        (Rx(@"[""”'’,] (?:\p{L}+ )?snapped\b"), null, Rx(@"(?<![\p{L}\d_])(?:quebr(?:ou|ei)|estalou|estalei)(?![\p{L}\d_])"), "retrucou"),
        (Rx(@"\bnodded\b"), null, Rx(@"(?<![\p{L}\d_])(?:acen(?:ou|ava)(?! com| para))(?![\p{L}\d_])"), "assentiu"),
        (Rx(@"\bnothing (?:would|will|is|was) (?:ever )?(?:be|going to be) the same\b"), null, Rx(@"(?<![\p{L}\d_])(?:nada (seria|será|vai ser) o mesmo(?: de novo| novamente| outra vez| nunca mais)?)(?![\p{L}\d_])"), "nada mais $1 como antes"),
        (Rx(@"\b(?:down|across|over|in|into|on) (?:my|your|his|her) face\b"), null, Rx(@"(?<![\p{L}\d_])(?:pela cara)(?![\p{L}\d_])"), "pelo rosto"),
        (Rx(@"\b(?:down|across|over|in|into|on) (?:my|your|his|her) face\b"), null, Rx(@"(?<![\p{L}\d_])(?:pela (minha|sua) cara)(?![\p{L}\d_])"), "pelo rosto"),
        (Rx(@"\bfist\b|\bteeth\b|\bjaw\b"), null, Rx(@"(?<![\p{L}\d_])(?:se apertou)(?![\p{L}\d_])"), "se contraiu"),
        (Rx(@"[!?][""”'’] (?:\p{L}+ ){1,2}cried\b"), null, Rx(@"(?<![\p{L}\d_])(?:chorou)(?![\p{L}\d_])"), "gritou"),
        (Rx(@"[!?][""”'’] (?:\p{L}+ ){1,2}cried\b"), null, Rx(@"(?<![\p{L}\d_])(?:chorei)(?![\p{L}\d_])"), "gritei"),
        (Rx(@"^\W*get out\b"), null, Rx(@"(?<![\p{L}\d_])(?:saca)(?![\p{L}\d_])"), "sai daqui"),
        (Rx(@"\blights? (?:\p{L}+ )?flicker"), null, Rx(@"(?<![\p{L}\d_])(?:cintil(ou|ava|avam|aram|ando))(?![\p{L}\d_])"), "pisc$1"),
        (Rx(@"\bshut up\b"), null, Rx(@"(?<![\p{L}\d_])(?:calha a boca)(?![\p{L}\d_])"), "cala a boca"),
        (Rx(@"\bnod"), null, Rx(@"(?<![\p{L}\d_])(?:acenau)(?![\p{L}\d_])"), "acenou"),
        (Rx(@"\bkn(?:elt|eel)"), null, Rx(@"(?<![\p{L}\d_])(?:ajoelh(?:eu|iu))(?![\p{L}\d_])"), "ajoelhou"),
        (Rx(@"^\W*liar\b"), null, Rx(@"(?<![\p{L}\d_])(?:mentiro|liar)(?![\p{L}\d_])"), "mentiroso"),
        (Rx(@"\bdisgrace\b"), null, Rx(@"(?<![\p{L}\d_])(?:desgraça)(?![\p{L}\d_])"), "vergonha"),
        (Rx(@"\bmana stones?\b"), null, Rx(@"(?<![\p{L}\d_])(?:pedra(s?) mana)(?![\p{L}\d_])"), "pedra$1 de mana"),
        (Rx(@"\bi underestimated\b"), null, Rx(@"(?<![\p{L}\d_])(?:subestimo)(?![\p{L}\d_])"), "subestimei"),
        (Rx(@"(?:\bis|['’]s) losing\b"), null, Rx(@"(?<![\p{L}\d_])(?:perde)(?![\p{L}\d_])"), "está perdendo"),
        (Rx(@"\bon (?:my|your|his|her) face\b"), null, Rx(@"(?<![\p{L}\d_])(?:na cara)(?![\p{L}\d_])"), "no rosto"),
        (Rx(@"\brelief\b"), null, Rx(@"(?<![\p{L}\d_])(?:(suspir\p{L}+) com alívio)(?![\p{L}\d_])"), "$1 de alívio"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obter(em|mos|ei|á|ão|ia|iam|íamos)?)(?![\p{L}\d_])"), "conseguir$1"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtém)(?![\p{L}\d_])"), "consegue"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtêm)(?![\p{L}\d_])"), "conseguem"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtenho)(?![\p{L}\d_])"), "consigo"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtemos)(?![\p{L}\d_])"), "conseguimos"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtenha(m|mos)?)(?![\p{L}\d_])"), "consiga$1"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtiver(em|mos)?)(?![\p{L}\d_])"), "conseguir$1"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obteve)(?![\p{L}\d_])"), "conseguiu"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtive)(?![\p{L}\d_])"), "consegui"),
        (Rx(@"\bg[eo]t(?:s|ting)?\b"), Rx(@"\b(?:obtain|acquir|gain|earn)"), Rx(@"(?<![\p{L}\d_])(?:obtê(?=-l))(?![\p{L}\d_])"), "consegui"),
        (Rx(@"\b(?:over|right) there\b"), Rx(@"\b(?:arriv|c[ao]me|g[eo]t|made it|reach)"), Rx(@"(?<![\p{L}\d_])(?:chegou(?: lá| mesmo| ali)?)(?![\p{L}\d_])"), "está ali"),
        (Rx(@"\b(?:over|right) there\b"), Rx(@"\b(?:arriv|c[ao]me|g[eo]t|made it|reach)"), Rx(@"(?<![\p{L}\d_])(?:chegaram(?: lá| mesmo| ali)?)(?![\p{L}\d_])"), "estão ali"),
        (Rx(@"\b(?:thousands?|hundreds?|dozens?|two|three|four|five|six|ten|many|several|both|everyone|everything)\b[^.!?]*\bat once\b"), null, Rx(@"(?<![\p{L}\d_])(?:imediatamente)(?![\p{L}\d_])"), "de uma vez"),
        // O "nao" que se perdeu no caminho: "I don't think declining is an option" saia "Acho que diminuir e uma opcao".
        (Rx(@"\bi (?:don['’]?t|do not) (?:think|believe|suppose)\b"), null, Rx(@"(?<![\p{L}\d_])(?<!não )acho que(?![\p{L}\d_])(?![^.!?]*(?<!\p{L})(?:não|nunca|jamais|nada|ninguém|nem|nenhum|nenhuma)(?!\p{L}))"), "não acho que"),
        (Rx(@"\bi (?:don['’]?t|do not) think \p{L}+ing is\b"), null, Rx(@"(?<![\p{L}\d_])acho que não (\p{L}+[aei]r) é(?![\p{L}\d_])"), "acho que $1 não é"),
        (Rx(@"\b(?:any|no)where\b"), null, Rx(@"(?<![\p{L}\d_])lado (nenhum|algum)(?![\p{L}\d_])"), "lugar $1"),
        (Rx(@"(?:is|['’]s) not right\b|\b(?:is|ai)n['’]t right\b"), null, Rx(@"(?<![\p{L}\d_])não é correto(?![\p{L}\d_])"), "não está certo"),
        (Rx(@"\bhighness\b"), null, Rx(@"(?<![\p{L}\d_])(?:(?:a )?(?:sua|vossa) alta)(?![\p{L}\d_])"), "Alteza"),
        (Rx(@"\byou\b"), Rx(@"\b(?:you (?:all|two|guys|both|people|three)|(?:all|both|one|some|each|none|most) of you|everyone|everybody|guys|people|folks|boys|girls|kids|children|gentlemen|ladies|unto|ye)\b"), Rx(@"(?<![\p{L}\d_])(?:(\p{L}+)-vos)(?![\p{L}\d_])"), "$1-te"),
        (Rx(@"\byou\b"), Rx(@"\b(?:you (?:all|two|guys|both|people|three)|(?:all|both|one|some|each|none|most) of you|everyone|everybody|guys|people|folks|boys|girls|kids|children|gentlemen|ladies|unto|ye)\b"), Rx(@"(?<![\p{L}\d_])(?:vos)(?![\p{L}\d_])"), "te"),
    ];
    // Sem RegexOptions.Compiled: montar as mais de cem levava 200 ms na primeira traducao (agora 11), e cada frase custa o mesmo, uns 45 us.
    private static Regex Rx(string text) => new(text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"proteger-te-ei" -> "vou te proteger", "encontra-lo-emos" -> "vamos encontra-lo", "dar-lhe-ia" -> "lhe daria".</summary>
    [GeneratedRegex(@"\b(\p{L}+)-(me|te|se|lhe|lhes|nos|lo|la|los|las)-(ei|ás|á|emos|ão|ia|ias|íamos|iam)(?![\p{L}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Middle();

    /// <summary>"me consigo" -> "consigo me".</summary>
    private static string Swap(string pair)
    {
        int gap = pair.IndexOf(' ');
        return Cased(pair, (pair[(gap + 1)..] + " " + pair[..gap]).ToLowerInvariant());
    }

    private static string Straight(string verb, string who, string end)
    {
        bool object_ = who[0] is 'l' or 'L' && who.Length < 4 && !who.StartsWith("lhe", StringComparison.OrdinalIgnoreCase);
        end = end.ToLowerInvariant();
        if (end[0] is 'i' or 'í')
        {
            // "encontra-lo-ia": sem o verbo inteiro, fica "ia encontra-lo".
            string helper = end switch { "íamos" => "íamos", "iam" => "iam", _ => "ia" };
            return object_ ? $"{helper} {verb}-{who}" : $"{who} {verb}{(end == "ias" ? "ia" : end)}";
        }
        string will = end switch { "ei" => "vou", "emos" => "vamos", "ão" => "vão", _ => "vai" };
        return object_ ? $"{will} {verb}-{who}" : $"{will} {who} {verb}";
    }

    /// <summary>"nao me consigo dar bem" -> "nao consigo me dar bem", "que me estou apaixonando" -> "que estou me apaixonando".</summary>
    [GeneratedRegex(@"(?<![\p{L}-])(me|te|lhe|nos) (?:(estou|está|estamos|estão|estava|estavam|estive|esteve)(?= \p{L}+ndo\b)|(vou|vai|vamos|vão|consigo|consegue|conseguimos|conseguem|conseguia|conseguiu|consegui|quero|quer|queremos|querem|queria)(?= \p{L}+[aeiô]r\b)|(tem|têm|tenho|temos|tinha|tinham)(?= (?:\p{L}+[aiíu]do|visto|dito|feito|posto|escrito|aberto)\b))|(?<![\p{L}-])(me|te|lhe|nos) (posso|pode|podemos|podem|podia|podiam|poderia|devo|deve|devemos|devem|devia|deveria)(?= \p{L}+[aeiô]r\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Early();

    /// <summary>"Nao me deixes!" -> "Nao me deixe!", "Nao te mexas" -> "Nao se mexa". So quando o ingles tambem e uma ordem.</summary>
    [GeneratedRegex(@"^\W*(?:\w+, |(?:please|hey|no|oh|now|so|and|but|well|then|just|or),? )*(?:don['’]?t|do not|never)(?! (?:i|we|you|they|he|she)\b)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Forbidding();

    [GeneratedRegex(@"\b((?:não|nunca)(?: mais)?) (?:(me|te|se|lhe|nos|o|a) )?(?!(?:apenas|antes|mas|nas|das|as|elas|essas|estas|outras|todas|pessoas|coisas|minhas|suas|nossas|esses|estes|eles)\b)(\p{L}*[aeáê])s(?![\p{L}\d_-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Forbidden();

    public override bool Forbids(string english) => Forbidding().IsMatch(english);
    public override bool IsForbidding(string answer) => Forbidden().IsMatch(answer);
    private static string Politely(Match m)
    {
        var who = m.Groups[2].Value;
        if (who.Equals("te", StringComparison.OrdinalIgnoreCase)) who = Cased(who, "se");
        return m.Groups[1].Value + " " + (who.Length > 0 ? who + " " : "") + m.Groups[3].Value;
    }

    /// <summary>"tenho de ir" -> "tenho que ir"; "preciso de lhe dizer" -> "preciso lhe dizer".</summary>
    [GeneratedRegex(@"\b(tenho|tens|tem|temos|têm|tinha|tinham|tínhamos|tive|teve|tiveram|terei|terá|teremos|terão|teria|teriam|tenha|tenham) de (?=(?:(?:me|te|se|lhe|lhes|nos|o|a) )?\p{L}+[aeiô]r(?:-\p{L}+)?\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Must();

    [GeneratedRegex(@"\b(precis(?:o|a|amos|am|ava|avam|ei|ou|aria|ariam|ar)) de (?=(?:(?:me|te|se|lhe|lhes|nos|o|a) )?\p{L}{2,}[aeiô]r(?:-\p{L}+)?\b)(?!\p{L}*(?:lugar|mulher|colher|dólar|açúcar|celular|lazer|prazer|poder|líder|par|lar|ar|bar|mar)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Need();
    // "maneira de o preparar" -> "de prepara-lo". Com um nome depois seria "do mar", "do jantar".
    [GeneratedRegex(@"(?<![\p{L}\d_])(de|por|em) (o|a|os|as) (?!(?:mar|ar|lar|par|bar|ser|jantar|lugar|olhar|colar|celular|açúcar|militar|luar|pilar|altar|exemplar|mulher|colher|poder|prazer|dever|amanhecer|anoitecer|entardecer|líder|repórter|popular|familiar|titular|qualquer|caráter|chanceler|radar|hambúrguer|dólar)(?!\p{L}))(\p{L}+)(ar|er|ir)(?![\p{L}\d_-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Before();

    /// <summary>"um cacador de S-rank": aqui se diz "de rank S".</summary>
    [GeneratedRegex(@"(?<![\p{L}\d-])([A-FS]{1,3}\+?)-(rank|class)(?![\p{L}\d-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Rank();

    /// <summary>"O herói mais fraca": as duas palavras ficam longe demais para o modelo pequeno.</summary>
    private const string Adjectives = "frac|rápid|lent|bonit|lind|fei|ric|poderos|perigos|famos|corajos|velh|nov|antig|temid|odiad|procurad|sortud|estranh|patétic";

    [GeneratedRegex(@"(?<!\p{L})((?:herói|homem|rapaz|menino|garoto|rei|príncipe|caçador|jogador|mago|guerreiro|cavaleiro|lutador|soldado|mestre|aluno|vilão|monstro|demônio|dragão|personagem|cara|filho|irmão) mais (?:" + Adjectives + @"))a(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Weakest();

    [GeneratedRegex(@"(?<!\p{L})((?:heroína|mulher|moça|menina|garota|rainha|princesa|caçadora|jogadora|maga|guerreira|lutadora|mestra|aluna|vilã|filha|irmã) mais (?:" + Adjectives + @"))o(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeakestShe();

    /// <summary>Em Portugal, "a sanduíche"; no Brasil, "o".</summary>
    [GeneratedRegex(@"(?<!\p{L})(uma|a|da|na|pela|esta|essa|aquela|desta|dessa|nesta|nessa|minha|sua|nossa|outra|umas|as|das|nas|minhas|suas)((?: (?:minha|sua|nossa|outra|boa|bela|pequena|nova|última|primeira))*) (sanduíches?)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sandwich();

    private static readonly Dictionary<string, string> Masculine = new(StringComparer.OrdinalIgnoreCase)
    {
        ["uma"] = "um", ["a"] = "o", ["da"] = "do", ["na"] = "no", ["pela"] = "pelo", ["esta"] = "este", ["essa"] = "esse", ["aquela"] = "aquele", ["desta"] = "deste", ["dessa"] = "desse",
        ["nesta"] = "neste", ["nessa"] = "nesse", ["minha"] = "meu", ["sua"] = "seu", ["nossa"] = "nosso", ["outra"] = "outro", ["umas"] = "uns", ["as"] = "os", ["das"] = "dos", ["nas"] = "nos",
        ["minhas"] = "meus", ["suas"] = "seus", ["boa"] = "bom", ["bela"] = "belo", ["pequena"] = "pequeno", ["nova"] = "novo", ["última"] = "último", ["primeira"] = "primeiro",
    };

    /// <summary>O vocabulario do tradutor nao tem "ª" nem "º": "2a temporada".</summary>
    [GeneratedRegex(@"(?<![\p{L}\d.,:-])(\d{1,3})([aoAO])(?= \p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex Ordinal();

    /// <summary>"the best decision ever": em Portugal, "a melhor de sempre".</summary>
    [GeneratedRegex(@"\bever\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ever();

    /// <summary>"Best day ever!" e da vida de quem fala; um filme, um jogo, um recorde sao mesmo de todos os tempos.</summary>
    [GeneratedRegex(@"\b(?:best|worst|happiest|scariest|craziest|weirdest) (?:decision|day|night|week|weekend|birthday|christmas|date|trip|vacation|holiday|gift|present|idea|mistake|feeling|surprise|purchase|meal|dinner|breakfast|lunch|nap|sleep|hug|kiss|summer|winter|party|coffee|investment)s? ever\b(?! (?:in|of) (?:history|the world|all time)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lived();

    [GeneratedRegex(@"\bde sempre\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Always();

    public override string Fix(string text, string english = "")
    {
        if (Mail().IsMatch(english) && !Writing().IsMatch(english)) text = Letra().Replace(text, m => Cased(m.Value, "carta" + m.Groups[1].Value.ToLowerInvariant()));
        // "...And that": o tradutor afastava as reticencias da palavra.
        if (text.StartsWith("... ") && english.StartsWith("...") && !english.StartsWith("... ")) text = "..." + text[4..];
        foreach (var (has, not, from, to) in Meant)
            if (has.IsMatch(english) && not?.IsMatch(english) != true) text = from.Replace(text, m => Cased(m.Value, m.Result(to)));
        text = Middle().Replace(text, m => Cased(m.Value, Straight(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value.ToLowerInvariant(), m.Groups[3].Value)));
        if (Forbids(english)) text = Forbidden().Replace(text, Politely);
        text = Why().Replace(text, m => m.Value == "PORQUE" ? "POR QUE" : m.Value[0] + "or que");
        text = Known.Replace(text, m => Cased(m.Value, Words[m.Value]));
        text = Rank().Replace(text, m => Cased(m.Groups[2].Value, m.Groups[2].Value.Equals("class", StringComparison.OrdinalIgnoreCase) ? "classe" : "rank") + " " + m.Groups[1].Value);
        if (Ever().IsMatch(english)) text = Always().Replace(text, m => Cased(m.Value, Lived().IsMatch(english) ? "da vida" : "de todos os tempos"));
        text = Spoken().Replace(text, m => Cased(m.Value, "amos"));
        text = Open().Replace(text, m => m.Value switch { "ó" => "ô", "é" => "ê", "Ó" => "Ô", _ => "Ê" });
        text = Doing().Replace(text, m =>
        {
            var (verb, end) = (m.Groups[3].Value, m.Groups[4].Value.ToLowerInvariant());
            var gerund = end[0] switch { 'a' => "ando", 'e' => "endo", 'i' => "indo", _ => "ondo" };
            var pronoun = m.Groups[5].Value;
            // "a ve-lo" ja perdeu o r e nao casa; "a chamar-se" vira "se chamando".
            var before = pronoun is "-se" or "-me" or "-lhe" or "-nos" ? pronoun[1..] + " " : "";
            return m.Groups[1].Value + m.Groups[2].Value + " " + before + verb + (char.IsUpper(verb[^1]) ? gerund.ToUpperInvariant() : gerund) + (before.Length > 0 ? "" : pronoun);
        });
        text = Helped().Replace(text, "$1 $2");
        text = Early().Replace(text, m => Swap(m.Value));
        text = Must().Replace(text, m => m.Groups[1].Value + (m.Groups[1].Value.Any(char.IsLower) ? " que " : " QUE "));
        text = Weakest().Replace(text, m => m.Groups[1].Value + (char.IsUpper(m.Groups[1].Value[^1]) ? "O" : "o"));
        text = WeakestShe().Replace(text, m => m.Groups[1].Value + (char.IsUpper(m.Groups[1].Value[^1]) ? "A" : "a"));
        text = Sandwich().Replace(text, m => string.Join(' ', (m.Groups[1].Value + m.Groups[2].Value).Split(' ').Select(word => Masculine.TryGetValue(word, out var he) ? Cased(word, he) : word)) + " " + m.Groups[3].Value);
        text = Need().Replace(text, "$1 ");
        text = Before().Replace(text, m =>
        {
            var (verb, end) = (m.Groups[3].Value, m.Groups[4].Value);
            var open = end.ToLowerInvariant() switch { "ar" => "á", "er" => "ê", _ => char.ToLowerInvariant(verb[^1]) is 'u' or 'a' ? "í" : "i" };
            var tail = open + "-l" + m.Groups[2].Value.ToLowerInvariant();
            return m.Groups[1].Value + " " + verb + (char.IsUpper(end[0]) ? tail.ToUpperInvariant() : tail);
        });
        text = text.Replace("US $ ", "US$ ");
        if (!english.Contains("[ ")) text = text.Replace("[ ", "[");
        if (!english.Contains("  ")) text = text.Replace("  ", " ");
        text = Ordinal().Replace(text, m => m.Groups[1].Value + (m.Groups[2].Value is "a" or "A" ? "ª" : "º"));
        return After().Replace(text, m =>
        {
            if (Restart.Contains(m.Groups["before"].Value)) return m.Value;
            var (verb, who) = (m.Groups["verb"].Value, m.Groups["who"].Value);
            bool title = char.IsUpper(verb[0]) && !(verb.Length > 1 && char.IsUpper(verb[1]));
            return title ? char.ToUpper(who[0], CultureInfo.InvariantCulture) + who[1..] + " " + char.ToLower(verb[0], CultureInfo.InvariantCulture) + verb[1..] : who + " " + verb;
        });
    }

    private static string Cased(string old, string text) =>
        old.Length > 1 && old.All(c => !char.IsLower(c)) ? text.ToUpper(CultureInfo.InvariantCulture)
        : char.IsUpper(old[0]) ? char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..] : text;
}
