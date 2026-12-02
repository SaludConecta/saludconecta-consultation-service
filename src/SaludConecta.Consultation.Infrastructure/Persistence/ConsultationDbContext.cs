using Microsoft.EntityFrameworkCore;
using SaludConecta.Consultation.Domain.Model.Entities;

namespace SaludConecta.Consultation.Infrastructure.Persistence;

public sealed class ConsultationDbContext : DbContext
{
    public ConsultationDbContext(DbContextOptions<ConsultationDbContext> options)
        : base(options)
    {
    }

    public DbSet<ClinicalSummaryView> ClinicalSummaryViews => Set<ClinicalSummaryView>();
    public DbSet<HistoryEntry> HistoryEntries => Set<HistoryEntry>();
    public DbSet<ObservationPoint> ObservationPoints => Set<ObservationPoint>();
    public DbSet<DocumentView> DocumentViews => Set<DocumentView>();
    public DbSet<ContinuityLink> ContinuityLinks => Set<ContinuityLink>();
    public DbSet<GlossaryEntry> GlossaryEntries => Set<GlossaryEntry>();
    public DbSet<AssistantUsage> AssistantUsages => Set<AssistantUsage>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    /// <summary>
    /// Npgsql only writes DateTimeOffset values with offset 0 to timestamptz columns, but FHIR
    /// sources send local offsets (e.g. -05:00). Every DateTimeOffset is normalized to UTC on write.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ClinicalSummaryView>(entity =>
        {
            entity.ToTable("clinical_summary_views");
            entity.HasKey(e => e.PatientId);
            entity.Property(e => e.PatientId).HasColumnName("patient_id");
            entity.Property(e => e.CoverageStatus).HasColumnName("coverage_status").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.LastUpdatedAt).HasColumnName("last_updated_at");
            entity.Property(e => e.SourcesJson).HasColumnName("sources_json").HasColumnType("jsonb");
            entity.Property(e => e.AllergiesJson).HasColumnName("allergies_json").HasColumnType("jsonb");
            entity.Property(e => e.ConditionsJson).HasColumnName("conditions_json").HasColumnType("jsonb");
            entity.Property(e => e.MedicationsJson).HasColumnName("medications_json").HasColumnType("jsonb");
            entity.Property(e => e.LatestObservationsJson).HasColumnName("latest_observations_json").HasColumnType("jsonb");
            entity.Property(e => e.AllergiesUpdatedAt).HasColumnName("allergies_updated_at");
            entity.Property(e => e.ConditionsUpdatedAt).HasColumnName("conditions_updated_at");
            entity.Property(e => e.MedicationsUpdatedAt).HasColumnName("medications_updated_at");
            entity.Property(e => e.ObservationsUpdatedAt).HasColumnName("observations_updated_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<HistoryEntry>(entity =>
        {
            entity.ToTable("history_entries");
            entity.HasKey(e => e.RecordId);
            entity.Property(e => e.RecordId).HasColumnName("record_id");
            entity.Property(e => e.PatientId).HasColumnName("patient_id");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            entity.Property(e => e.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.EstablishmentId).HasColumnName("establishment_id");
            entity.Property(e => e.EstablishmentName).HasColumnName("establishment_name").HasMaxLength(256);
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(512);
            entity.Property(e => e.Practitioner).HasColumnName("practitioner").HasMaxLength(256);
            entity.Property(e => e.SourceId).HasColumnName("source_id").HasMaxLength(128);
            entity.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            entity.Property(e => e.Author).HasColumnName("author").HasMaxLength(256);
            entity.Property(e => e.ValidationStatus).HasColumnName("validation_status").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.SourceVersion).HasColumnName("source_version").HasMaxLength(64);
            entity.Property(e => e.IntegratedAt).HasColumnName("integrated_at");

            entity.HasIndex(e => new { e.PatientId, e.OccurredAt });
            entity.HasIndex(e => new { e.PatientId, e.EstablishmentId });
        });

        modelBuilder.Entity<ObservationPoint>(entity =>
        {
            entity.ToTable("observation_points");
            entity.HasKey(e => e.RecordId);
            entity.Property(e => e.RecordId).HasColumnName("record_id");
            entity.Property(e => e.PatientId).HasColumnName("patient_id");
            entity.Property(e => e.Code).HasColumnName("code").HasMaxLength(64);
            entity.Property(e => e.System).HasColumnName("system").HasMaxLength(256);
            entity.Property(e => e.Display).HasColumnName("display").HasMaxLength(256);
            entity.Property(e => e.Value).HasColumnName("value").HasPrecision(18, 4);
            entity.Property(e => e.ValueText).HasColumnName("value_text").HasMaxLength(512);
            entity.Property(e => e.Unit).HasColumnName("unit").HasMaxLength(64);
            entity.Property(e => e.ReferenceLow).HasColumnName("reference_low").HasPrecision(18, 4);
            entity.Property(e => e.ReferenceHigh).HasColumnName("reference_high").HasPrecision(18, 4);
            entity.Property(e => e.Interpretation).HasColumnName("interpretation").HasMaxLength(32);
            entity.Property(e => e.EffectiveAt).HasColumnName("effective_at");
            entity.Property(e => e.SourceId).HasColumnName("source_id").HasMaxLength(128);
            entity.Property(e => e.EstablishmentId).HasColumnName("establishment_id").HasMaxLength(128);
            entity.Property(e => e.EstablishmentName).HasColumnName("establishment_name").HasMaxLength(256);
            entity.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            entity.Property(e => e.Author).HasColumnName("author").HasMaxLength(256);
            entity.Property(e => e.ValidationStatus).HasColumnName("validation_status").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.SourceVersion).HasColumnName("source_version").HasMaxLength(64);
            entity.Property(e => e.IntegratedAt).HasColumnName("integrated_at");

            entity.HasIndex(e => new { e.PatientId, e.Code, e.EffectiveAt });
        });

        modelBuilder.Entity<DocumentView>(entity =>
        {
            entity.ToTable("document_views");
            entity.HasKey(e => e.DocumentId);
            entity.Property(e => e.DocumentId).HasColumnName("document_id");
            entity.Property(e => e.PatientId).HasColumnName("patient_id");
            entity.Property(e => e.DocumentKey).HasColumnName("document_key").HasMaxLength(256);
            entity.Property(e => e.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.Title).HasColumnName("title").HasMaxLength(512);
            entity.Property(e => e.Date).HasColumnName("date");
            entity.Property(e => e.ContentType).HasColumnName("content_type").HasMaxLength(128);
            entity.Property(e => e.ContentAvailable).HasColumnName("content_available");
            entity.Property(e => e.RelatedDocumentId).HasColumnName("related_document_id");
            entity.Property(e => e.OriginEstablishmentId).HasColumnName("origin_establishment_id");
            entity.Property(e => e.OriginEstablishmentName).HasColumnName("origin_establishment_name").HasMaxLength(256);
            entity.Property(e => e.DestinationEstablishmentId).HasColumnName("destination_establishment_id");
            entity.Property(e => e.DestinationEstablishmentName).HasColumnName("destination_establishment_name").HasMaxLength(256);
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(1024);
            entity.Property(e => e.SourceId).HasColumnName("source_id").HasMaxLength(128);
            entity.Property(e => e.EstablishmentId).HasColumnName("establishment_id").HasMaxLength(128);
            entity.Property(e => e.EstablishmentName).HasColumnName("establishment_name").HasMaxLength(256);
            entity.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            entity.Property(e => e.Author).HasColumnName("author").HasMaxLength(256);
            entity.Property(e => e.ValidationStatus).HasColumnName("validation_status").HasConversion<string>().HasMaxLength(32);
            entity.Property(e => e.SourceVersion).HasColumnName("source_version").HasMaxLength(64);
            entity.Property(e => e.IntegratedAt).HasColumnName("integrated_at");

            entity.HasIndex(e => new { e.PatientId, e.Type, e.Date });
        });

        modelBuilder.Entity<ContinuityLink>(entity =>
        {
            entity.ToTable("continuity_links");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.PatientId).HasColumnName("patient_id");
            entity.Property(e => e.ReferenceDocumentId).HasColumnName("reference_document_id");
            entity.Property(e => e.CounterReferenceDocumentId).HasColumnName("counter_reference_document_id");
            entity.Property(e => e.LinkedAt).HasColumnName("linked_at");

            entity.HasIndex(e => new { e.PatientId, e.ReferenceDocumentId }).IsUnique();
        });

        modelBuilder.Entity<GlossaryEntry>(entity =>
        {
            entity.ToTable("glossary_entries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Term).HasColumnName("term").HasMaxLength(128);
            entity.Property(e => e.NormalizedTerm).HasColumnName("normalized_term").HasMaxLength(128);
            entity.Property(e => e.Definition).HasColumnName("definition").HasMaxLength(2048);
            entity.Property(e => e.SynonymsJson).HasColumnName("synonyms_json").HasColumnType("jsonb");

            entity.HasIndex(e => e.NormalizedTerm).IsUnique();
        });

        modelBuilder.Entity<AssistantUsage>(entity =>
        {
            entity.ToTable("assistant_usage");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.YearMonth).HasColumnName("year_month").HasMaxLength(7);
            entity.Property(e => e.ActorId).HasColumnName("actor_id");
            entity.Property(e => e.RequestCount).HasColumnName("request_count");
            entity.Property(e => e.EstimatedCostUsd).HasColumnName("estimated_cost_usd").HasPrecision(12, 6);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(e => new { e.YearMonth, e.ActorId }).IsUnique();
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.EventId).HasColumnName("event_id");
            entity.Property(e => e.EventType).HasColumnName("event_type").HasMaxLength(128);
            entity.Property(e => e.RoutingKey).HasColumnName("routing_key").HasMaxLength(128);
            entity.Property(e => e.Version).HasColumnName("version");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128);
            entity.Property(e => e.Producer).HasColumnName("producer").HasMaxLength(64);
            entity.Property(e => e.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb");
            entity.Property(e => e.PublishedAt).HasColumnName("published_at");
            entity.Property(e => e.RetryCount).HasColumnName("retry_count");
            entity.Property(e => e.LastError).HasColumnName("last_error").HasMaxLength(1024);

            entity.HasIndex(e => e.PublishedAt);
        });

        modelBuilder.Entity<InboxMessage>(entity =>
        {
            entity.ToTable("inbox_messages");
            entity.HasKey(e => e.EventId);
            entity.Property(e => e.EventId).HasColumnName("event_id");
            entity.Property(e => e.EventType).HasColumnName("event_type").HasMaxLength(128);
            entity.Property(e => e.ReceivedAt).HasColumnName("received_at");
            entity.Property(e => e.ProcessedAt).HasColumnName("processed_at");
        });
    }
}
