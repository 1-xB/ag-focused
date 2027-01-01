using AgFocused.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgFocused.Api.Data;

public sealed class AgFocusedDbContext(DbContextOptions<AgFocusedDbContext> options)
    : DbContext(options)
{
    public DbSet<AppSettings> Settings => Set<AppSettings>();
    public DbSet<ClientProfile> ClientProfiles => Set<ClientProfile>();
    public DbSet<ExtensionClientToken> ExtensionClientTokens => Set<ExtensionClientToken>();
    public DbSet<FocusSession> Sessions => Set<FocusSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppSettings>(entity =>
        {
            entity.ToTable("settings");
            entity.HasKey(settings => settings.Id);
            entity.Property(settings => settings.Id).ValueGeneratedNever();
            entity.Property(settings => settings.AdGuardUrl).HasColumnName("adguard_url");
            entity.Property(settings => settings.AdGuardUsername).HasColumnName("adguard_username");
            entity.Property(settings => settings.AdGuardPasswordEncrypted)
                .HasColumnName("adguard_password_encrypted");
            entity.Property(settings => settings.UnlockDelaySeconds)
                .HasColumnName("unlock_delay_sec")
                .HasDefaultValue(AppSettings.DefaultUnlockDelaySeconds);
            entity.Property(settings => settings.UnlockPromptText)
                .HasColumnName("unlock_prompt_text")
                .HasDefaultValue(AppSettings.DefaultUnlockPromptText)
                .IsRequired();
            entity.Property(settings => settings.AdminPasswordHash)
                .HasColumnName("admin_password_hash");
        });

        modelBuilder.Entity<ClientProfile>(entity =>
        {
            entity.ToTable("client_profiles");
            entity.HasKey(profile => profile.ClientName);
            entity.Property(profile => profile.ClientName)
                .HasColumnName("client_name")
                .HasMaxLength(256);
            entity.Property(profile => profile.ServicesJson)
                .HasColumnName("services")
                .HasColumnType("TEXT")
                .HasDefaultValue("[]")
                .IsRequired();
            entity.Property(profile => profile.CustomDomainsJson)
                .HasColumnName("custom_domains")
                .HasColumnType("TEXT")
                .HasDefaultValue("[]")
                .IsRequired();
            entity.Property(profile => profile.YoutubeNoFeed)
                .HasColumnName("youtube_no_feed")
                .HasDefaultValue(false)
                .IsRequired();
        });

        modelBuilder.Entity<ExtensionClientToken>(entity =>
        {
            entity.ToTable("extension_client_tokens");
            entity.HasKey(token => token.ClientName);
            entity.Property(token => token.ClientName)
                .HasColumnName("client_name")
                .HasMaxLength(256);
            entity.Property(token => token.TokenHash)
                .HasColumnName("token_hash")
                .IsRequired();
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.Property(token => token.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();
        });

        modelBuilder.Entity<FocusSession>(entity =>
        {
            entity.ToTable("sessions");
            entity.HasKey(session => session.Id);
            entity.Property(session => session.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(session => session.StartedAt)
                .HasColumnName("started_at")
                .IsRequired();
            entity.Property(session => session.EndsAt)
                .HasColumnName("ends_at")
                .IsRequired();
            entity.Property(session => session.ClientNamesJson)
                .HasColumnName("clients")
                .HasColumnType("TEXT")
                .HasDefaultValue("[]")
                .IsRequired();
            entity.Property(session => session.SnapshotsJson)
                .HasColumnName("snapshots_json")
                .HasColumnType("TEXT")
                .HasDefaultValue("{}")
                .IsRequired();
            entity.Property(session => session.AppliedChangesJson)
                .HasColumnName("applied_changes_json")
                .HasColumnType("TEXT")
                .HasDefaultValue("{}")
                .IsRequired();
            entity.Property(session => session.Status)
                .HasColumnName("status")
                .HasDefaultValue("starting")
                .IsRequired();
            entity.Property(session => session.ActiveSlot).HasColumnName("active_slot");
            entity.HasIndex(session => session.ActiveSlot).IsUnique();
            entity.Property(session => session.EndReason).HasColumnName("end_reason");
            entity.Property(session => session.StopRequestedAt).HasColumnName("stop_requested_at");
        });
    }
}
