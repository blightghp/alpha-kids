namespace AlphaKids.Domain.Legal;

/// <summary>Who is currently accessing or setting up the application.</summary>
public enum AccessRole
{
    Crianca = 0,
    Responsavel = 1,
    Professor = 2,
}

public static class AccessRoleExtensions
{
    public static string DisplayName(this AccessRole role) => role switch
    {
        AccessRole.Crianca => "Criança",
        AccessRole.Responsavel => "Responsável",
        AccessRole.Professor => "Professor(a) / Educador(a)",
        _ => role.ToString(),
    };
}

/// <summary>Structured section of the legal agreement displayed on first access.</summary>
public sealed record LegalSection(string Title, string Body);

/// <summary>
/// Persisted global legal acceptance record linked to Lexikognos Apoio A Educacao LTDA.
/// </summary>
public sealed class LegalConsentRecord
{
    public bool Accepted { get; set; }
    public string TermsVersion { get; set; } = LegalDocuments.CurrentVersion;
    public DateTimeOffset? AcceptedAt { get; set; }
    public AccessRole? InitialAccessRole { get; set; }
    public string CompanyName { get; set; } = LegalDocuments.CompanyName;
    public string CompanyCnpj { get; set; } = LegalDocuments.CompanyCnpj;
}

/// <summary>
/// Parental/guardian authorization data required under Brazilian LGPD (Art. 14) and ECA
/// when a child initiates access.
/// </summary>
public sealed class GuardianAuthorization
{
    public DateOnly ChildBirthDate { get; set; }
    public int ChildAgeYears { get; set; }
    public DateOnly GuardianBirthDate { get; set; }
    public int GuardianAgeYears { get; set; }
    public string Relationship { get; set; } = "";
    public bool ConsentConfirmed { get; set; }
    public DateTimeOffset AuthorizedAt { get; set; }
}

/// <summary>Validation outcome for child + guardian age and consent checks.</summary>
public sealed record GuardianValidationResult(
    bool IsValid,
    string? ErrorMessage,
    GuardianAuthorization? Authorization = null);

/// <summary>
/// Authoritative legal text, reproduction rights terms, intellectual property notice,
/// and LGPD/ECA child-protection terms bound to Lexikognos Apoio A Educacao LTDA.
/// </summary>
public static class LegalDocuments
{
    public const string CompanyName = "Lexikognos Apoio A Educacao LTDA";
    public const string BrandName = "Léxikognos";
    public const string CompanyCnpj = "68.352.391/0001-47";
    public const string FooterCredit = "Desenvolvido por Léxikognos";
    public const string CurrentVersion = "1.0-2026";
    public const string DocumentTitle = "Termo de Autorização de Direitos de Reprodução, Uso Educacional e Privacidade";

    public const string SpokenSummary =
        "Antes de começar, um responsável ou educador deve ler e aceitar o termo legal de direitos de reprodução e privacidade da Léxikognos Apoio à Educação.";

    public static readonly IReadOnlyList<LegalSection> Sections =
    [
        new(
            "1. Identificação da Titular e Objeto",
            $"O software educativo ALPHA KIDS, incluindo seu código-fonte, algoritmos adaptativos, currículo fônico, ilustrações, animações 2D e 3D, síntese sonora, textos e identidade visual, é de titularidade exclusiva da empresa {CompanyName}, inscrita no CNPJ sob o nº {CompanyCnpj} (marca {BrandName}). Este Termo regula a autorização de direitos de reprodução, a licença de uso educacional e a proteção de dados no primeiro acesso e nos usos subsequentes."),
        new(
            "2. Direitos Autorais e Autorização de Reprodução",
            $"Todos os direitos patrimoniais e morais relativos ao software e ao seu conteúdo pedagógico são protegidos pela Lei de Direitos Autorais (Lei nº 9.610/1998) e pela Lei de Programa de Computador (Lei nº 9.609/1998). A {CompanyName} concede ao usuário autorização não exclusiva, intransferível e revogável para reprodução em tela e execução local exclusivamente para fins educacionais, familiares, escolares ou de Atendimento Educacional Especializado (AEE). É expressamente vedada a cópia, redistribuição comercial, modificação, descompilação, engenharia reversa, extração de acervo ou reprodução pública da marca {BrandName} sem autorização prévia e escrita da titular."),
        new(
            "3. Proteção de Dados de Crianças e Adolescentes (LGPD e ECA)",
            "Em estrita observância à Lei Geral de Proteção de Dados Pessoais (Lei nº 13.709/2018, em especial seu Art. 14) e ao Estatuto da Criança e do Adolescente (Lei nº 8.069/1990), o Alpha Kids opera sob o princípio da privacidade desde a concepção: todas as informações de perfil, datas de nascimento, autorização de responsável, triagem pedagógica e progresso de leitura são armazenadas exclusivamente no dispositivo local, sem envio a servidores externos, sem anúncios e sem rastreamento comercial. Quando o acesso for iniciado por criança, exige-se consentimento específico e em destaque de pelo menos um dos pais ou responsável legal maior de 18 anos, com indicação do grau de parentesco."),
        new(
            "4. Natureza de Apoio Educacional",
            "O Alpha Kids é uma ferramenta tecnológica gamificada de apoio à alfabetização baseada em evidências da neurociência da leitura e do método fônico estruturado. Os relatórios de triagem, padrões de erro e níveis de leitura destinam-se ao acompanhamento pedagógico por professores, psicopedagogos e responsáveis, não substituindo avaliação clínica, médica ou fonoaudiológica formal."),
        new(
            "5. Aceite, Registro Local e Vigência",
            $"Ao marcar o aceite abaixo, o usuário (ou o responsável legal/educador que autoriza o uso pela criança) declara ter lido, compreendido e concordado integralmente com este Termo de Autorização de Direitos de Reprodução, Licença de Uso e Privacidade vinculado à {CompanyName} (CNPJ {CompanyCnpj}). Este termo poderá ser revisitado a qualquer momento no Painel do Educador."),
    ];
}

/// <summary>Pure domain validation for birth dates, age calculation, and parental authorization.</summary>
public static class AgeVerification
{
    public const int MinChildAge = 3;
    public const int MaxChildAge = 17;
    public const int MinGuardianAge = 18;
    public const int MaxHumanAge = 120;

    /// <summary>Calculates completed age in whole years as of <paramref name="today"/>.</summary>
    public static int CalculateAge(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        if (birthDate > today.AddYears(-age))
            age--;
        return age;
    }

    /// <summary>Parses a Brazilian date string in DD/MM/AAAA (or DDMMAAAA) format.</summary>
    public static bool TryParseBrazilianDate(string? raw, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length != 8) return false;

        if (!int.TryParse(digits[..2], out var day)
            || !int.TryParse(digits[2..4], out var month)
            || !int.TryParse(digits[4..8], out var year))
        {
            return false;
        }

        if (year < 1900 || year > 2100 || month < 1 || month > 12)
            return false;

        if (day < 1 || day > DateTime.DaysInMonth(year, month))
            return false;

        date = new DateOnly(year, month, day);
        return true;
    }

    /// <summary>Formats raw digits as DD/MM/AAAA for accessible input display.</summary>
    public static string FormatBrazilianDateDigits(string raw)
    {
        var d = new string(raw.Where(char.IsDigit).Take(8).ToArray());
        if (d.Length <= 2) return d;
        if (d.Length <= 4) return $"{d[..2]}/{d[2..]}";
        return $"{d[..2]}/{d[2..4]}/{d[4..]}";
    }

    public static GuardianValidationResult ValidateChildWithGuardian(
        string? childBirthRaw,
        string? guardianBirthRaw,
        string? relationship,
        bool consentConfirmed,
        DateOnly today,
        DateTimeOffset now)
    {
        if (!TryParseBrazilianDate(childBirthRaw, out var childDob))
            return new(false, "Informe a data de nascimento da criança no formato DD/MM/AAAA.");

        var childAge = CalculateAge(childDob, today);
        if (childAge < MinChildAge || childAge > MaxChildAge)
            return new(false, $"A idade da criança deve estar entre {MinChildAge} e {MaxChildAge} anos (idade informada: {childAge}).");

        if (!TryParseBrazilianDate(guardianBirthRaw, out var guardianDob))
            return new(false, "Peça ao responsável para informar a data de nascimento (DD/MM/AAAA).");

        var guardianAge = CalculateAge(guardianDob, today);
        if (guardianAge < MinGuardianAge || guardianAge > MaxHumanAge)
            return new(false, "A autorização precisa ser feita por um responsável legal maior de 18 anos.");

        if (guardianAge - childAge < 12)
            return new(false, "Verifique as datas de nascimento: a diferença de idade com o responsável parece inválida.");

        var rel = (relationship ?? "").Trim();
        if (rel.Length < 2)
            return new(false, "Digite o grau de parentesco do responsável (ex.: Mãe, Pai, Avó, Tio, Tutor).");

        if (!consentConfirmed)
            return new(false, "Marque a caixa de autorização do responsável para liberar o acesso da criança.");

        return new(
            true,
            null,
            new GuardianAuthorization
            {
                ChildBirthDate = childDob,
                ChildAgeYears = childAge,
                GuardianBirthDate = guardianDob,
                GuardianAgeYears = guardianAge,
                Relationship = rel,
                ConsentConfirmed = true,
                AuthorizedAt = now,
            });
    }
}
