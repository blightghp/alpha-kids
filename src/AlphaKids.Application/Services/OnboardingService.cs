using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Services;

/// <summary>Orchestrates legal consent acceptance, parental authorization, and intelligent intake triage.</summary>
public sealed class OnboardingService(
    ILegalConsentRepository consentRepository,
    IProfileRepository profileRepository,
    IClock clock) : IOnboardingService
{
    private readonly ILegalConsentRepository _consentRepository = consentRepository ?? throw new ArgumentNullException(nameof(consentRepository));
    private readonly IProfileRepository _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    public LegalConsentRecord GetLegalConsent() => _consentRepository.Load();

    public bool HasAcceptedCurrentTerms()
    {
        var consent = _consentRepository.Load();
        return consent.Accepted
            && string.Equals(consent.TermsVersion, LegalDocuments.CurrentVersion, StringComparison.Ordinal);
    }

    public LegalConsentRecord AcceptLegalTerms(AccessRole? initialRole = null)
    {
        var current = _consentRepository.Load();
        var record = new LegalConsentRecord
        {
            Accepted = true,
            TermsVersion = LegalDocuments.CurrentVersion,
            AcceptedAt = _clock.Now,
            InitialAccessRole = initialRole ?? current.InitialAccessRole,
            CompanyName = LegalDocuments.CompanyName,
            CompanyCnpj = LegalDocuments.CompanyCnpj,
        };
        _consentRepository.Save(record);
        return record;
    }

    public GuardianValidationResult ValidateGuardianAuthorization(
        string? childBirthRaw,
        string? guardianBirthRaw,
        string? relationship,
        bool consentConfirmed)
    {
        var now = _clock.Now;
        var today = DateOnly.FromDateTime(now.Date);
        return AgeVerification.ValidateChildWithGuardian(
            childBirthRaw,
            guardianBirthRaw,
            relationship,
            consentConfirmed,
            today,
            now);
    }

    public TriageEvaluation EvaluateTriage(
        IReadOnlyDictionary<string, string> answers,
        int? childAgeYears)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return IntakeTriageEngine.Evaluate(answers, childAgeYears, _clock.Now);
    }

    public void ApplyTriage(ChildProfile profile, TriageEvaluation evaluation, bool markPlacementDone = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(evaluation);

        IntakeTriageEngine.ApplyToProfile(profile, evaluation, markPlacementDone);
        _profileRepository.Save(profile);
    }
}

/// <summary>In-memory legal consent repository used as default fallback in unit tests and dev sessions.</summary>
public sealed class InMemoryLegalConsentRepository(bool initiallyAccepted = false) : ILegalConsentRepository
{
    private LegalConsentRecord _record = new()
    {
        Accepted = initiallyAccepted,
        TermsVersion = LegalDocuments.CurrentVersion,
        AcceptedAt = initiallyAccepted ? DateTimeOffset.Now : null,
    };

    public LegalConsentRecord Load() => _record;

    public void Save(LegalConsentRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _record = record;
    }
}
