namespace SaludConecta.Consultation.Domain.Model.Enums;

public enum DocumentType
{
    DNI,
    CE,
    PASSPORT
}

public enum ClinicalCategory
{
    ALLERGIES,
    CONDITIONS,
    MEDICATIONS,
    OBSERVATIONS,
    ENCOUNTERS,
    DOCUMENTS
}

public enum ClinicalInformationStatus
{
    AVAILABLE,
    PARTIAL,
    NOT_AVAILABLE,
    NOT_AUTHORIZED
}

public enum ValidationStatus
{
    VALIDATED,
    NOT_VALIDATED,
    UNKNOWN
}

public enum CoverageStatus
{
    COMPLETE,
    PARTIAL,
    NONE
}

public enum SourceStatus
{
    RESPONDED,
    UNAVAILABLE,
    ERROR,
    UPDATING
}

public enum AuthorizationStatus
{
    AUTHORIZED,
    PENDING,
    NONE,
    EMERGENCY_ACTIVE
}

public enum EncounterType
{
    OUTPATIENT,
    EMERGENCY,
    INPATIENT,
    OTHER
}

public enum ClinicalDocumentType
{
    DISCHARGE_SUMMARY,
    REFERRAL,
    COUNTER_REFERRAL
}

public enum AssistantAnswerStatus
{
    ANSWERED,
    INSUFFICIENT_DATA,
    OUT_OF_SCOPE
}

public enum QuestionIntent
{
    LOCATE_DATA,
    EXPLAIN_TERM,
    OUT_OF_SCOPE
}
