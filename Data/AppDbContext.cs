using Microsoft.EntityFrameworkCore;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<ResearchSession> ResearchSessions => Set<ResearchSession>();

    public DbSet<ResearchSource> ResearchSources => Set<ResearchSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ResearchSession>(entity =>
        {
            entity.ToTable("research_sessions", table =>
            {
                table.HasCheckConstraint(
                    "ck_research_sessions_progress_range",
                    "progress_percentage >= 0 AND progress_percentage <= 100");
            });

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id");

            entity.Property(e => e.ClientId)
                .HasColumnName("client_id")
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(e => e.Topic)
                .HasColumnName("topic")
                .HasMaxLength(300)
                .IsRequired();

            entity.Property(e => e.Status)
                .HasColumnName("status")
                .HasDefaultValue(ResearchStatus.Pending)
                .IsRequired();

            entity.Property(e => e.CurrentStage)
                .HasColumnName("current_stage")
                .HasDefaultValue(ResearchStage.NotStarted)
                .IsRequired();

            entity.Property(e => e.ProgressPercentage)
                .HasColumnName("progress_percentage")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(e => e.ReportMarkdown)
                .HasColumnName("report_markdown")
                .HasColumnType("text");

            entity.Property(e => e.ErrorMessage)
                .HasColumnName("error_message")
                .HasMaxLength(1000);

            entity.Property(e => e.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(e => e.CompletedAt)
                .HasColumnName("completed_at");

            entity.HasIndex(e => e.CreatedAt)
                .IsDescending()
                .HasDatabaseName("ix_research_sessions_created_at");

            entity.HasIndex(e => new { e.ClientId, e.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_research_sessions_client_id_created_at");
        });

        modelBuilder.Entity<ResearchSource>(entity =>
        {
            entity.ToTable("research_sources");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Id)
                .HasColumnName("id");

            entity.Property(e => e.ResearchSessionId)
                .HasColumnName("research_session_id")
                .IsRequired();

            entity.Property(e => e.SourceType)
                .HasColumnName("source_type")
                .IsRequired();

            entity.Property(e => e.Title)
                .HasColumnName("title")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(e => e.Url)
                .HasColumnName("url")
                .HasMaxLength(2048)
                .IsRequired();

            entity.Property(e => e.PublishedAt)
                .HasColumnName("published_at");

            entity.Property(e => e.FetchStatus)
                .HasColumnName("fetch_status")
                .IsRequired();

            entity.Property(e => e.Credibility)
                .HasColumnName("credibility")
                .HasDefaultValue(CredibilityLevel.Unassessed)
                .IsRequired();

            entity.Property(e => e.IsDuplicate)
                .HasColumnName("is_duplicate")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(e => e.Summary)
                .HasColumnName("summary")
                .HasColumnType("text");

            entity.HasIndex(e => e.ResearchSessionId)
                .HasDatabaseName("ix_research_sources_research_session_id");

            entity.HasOne(e => e.ResearchSession)
                .WithMany(s => s.Sources)
                .HasForeignKey(e => e.ResearchSessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
