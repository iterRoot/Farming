using KamnttraApi.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KamnttraApi.Modules.Administration.IntegrationServices;

// ═══════════════════════════════════════════════════════════════
// INTEGRATION SERVICE  (KIGS)
// SAP B1 equivalent: Integration Service
// One row per connection to an outside system (online store, bank, tax authority, EDI hub…): where it is, which way
// data flows and how often it syncs. The register only describes the connection and keeps the outcome of the
// last sync; no credential is ever stored here, only the NAME of the setting that holds it.
// ═══════════════════════════════════════════════════════════════
public class IntegrationService : AuditableEntity
{
    public string    Code              { get; set; } = null!;          // "STORE-WEBHOOK"
    public string    Name              { get; set; } = null!;
    public string?   Provider          { get; set; }                   // who runs the other side
    public string    ServiceType       { get; set; } = "RestApi";      // Webhook / RestApi / Sftp / Email / Database / Other
    public string    Direction         { get; set; } = "Outbound";     // Inbound / Outbound / Both
    public string?   EndpointUrl       { get; set; }
    public string    AuthType          { get; set; } = "None";         // None / ApiKey / Bearer / Basic / OAuth2
    public string?   CredentialSetting { get; set; }                   // e.g. "StoreWebhook__Secret" (environment variable or user-secret key)
    public string    SyncMode          { get; set; } = "Manual";       // Manual / Scheduled / Realtime
    public int?      SyncIntervalMinutes { get; set; }                 // required when Scheduled
    public DateTime? LastSyncAt        { get; set; }
    public string?   LastSyncStatus    { get; set; }                   // Success / Failed
    public string?   LastSyncMessage   { get; set; }
    public bool      IsActive          { get; set; } = true;
    public string?   Description       { get; set; }
    public string?   Remarks           { get; set; }
}

public class IntegrationServiceConfig : IEntityTypeConfiguration<IntegrationService>
{
    public void Configure(EntityTypeBuilder<IntegrationService> b)
    {
        b.ToTable("KIGS");
        b.HasKey(x => x.Id);

        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Provider).HasMaxLength(100);
        b.Property(x => x.ServiceType).HasMaxLength(20).IsRequired();
        b.Property(x => x.Direction).HasMaxLength(10).IsRequired();
        b.Property(x => x.EndpointUrl).HasMaxLength(500);
        b.Property(x => x.AuthType).HasMaxLength(10).IsRequired();
        b.Property(x => x.CredentialSetting).HasMaxLength(100);
        b.Property(x => x.SyncMode).HasMaxLength(10).IsRequired();
        b.Property(x => x.LastSyncStatus).HasMaxLength(10);
        b.Property(x => x.LastSyncMessage).HasMaxLength(500);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Remarks).HasMaxLength(500);

        b.HasIndex(x => x.Code).IsUnique();
    }
}
