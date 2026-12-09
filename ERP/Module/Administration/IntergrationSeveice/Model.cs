using System.ComponentModel.DataAnnotations;

namespace KamnttraApi.Modules.Administration.IntegrationServices;

public class IntegrationServiceResponse
{
    public int       Id                { get; set; }
    public string    Code              { get; set; } = null!;
    public string    Name              { get; set; } = null!;
    public string?   Provider          { get; set; }
    public string    ServiceType       { get; set; } = null!;
    public string    Direction         { get; set; } = null!;
    public string?   EndpointUrl       { get; set; }
    public string    AuthType          { get; set; } = null!;
    public string?   CredentialSetting { get; set; }
    public string    SyncMode          { get; set; } = null!;
    public int?      SyncIntervalMinutes { get; set; }
    public DateTime? LastSyncAt        { get; set; }
    public string?   LastSyncStatus    { get; set; }
    public string?   LastSyncMessage   { get; set; }
    public bool      IsActive          { get; set; }
    public string?   Description       { get; set; }
    public string?   Remarks           { get; set; }
    public DateTime  CreatedAt         { get; set; }
    public DateTime? UpdatedAt         { get; set; }
}

public class IntegrationServiceRequest
{
    [Required, StringLength(50)]  public string  Code              { get; set; } = null!;
    [Required, StringLength(200)] public string  Name              { get; set; } = null!;
    [StringLength(100)]           public string? Provider          { get; set; }
    [Required, StringLength(20)]  public string  ServiceType       { get; set; } = "RestApi";
    [Required, StringLength(10)]  public string  Direction         { get; set; } = "Outbound";
    [StringLength(500)]           public string? EndpointUrl       { get; set; }
    [Required, StringLength(10)]  public string  AuthType          { get; set; } = "None";
    /// <summary>Name of the setting (environment variable or user-secret key) that holds the credential, never the credential.</summary>
    [StringLength(100)]           public string? CredentialSetting { get; set; }
    [Required, StringLength(10)]  public string  SyncMode          { get; set; } = "Manual";
    public int?                                  SyncIntervalMinutes { get; set; }
    public bool                                  IsActive          { get; set; } = true;
    [StringLength(500)]           public string? Description       { get; set; }
    [StringLength(500)]           public string? Remarks           { get; set; }
}

// What an integration reports after a sync attempt.
public class SyncResultRequest
{
    public bool Success { get; set; }
    [StringLength(500)] public string? Message { get; set; }
}

public class IntegrationServiceSummary
{
    public int Total    { get; set; }
    public int Active   { get; set; }
    public int Failing  { get; set; }   // active services whose last sync failed
    public int NeverRun { get; set; }   // active services that have never synced
}
