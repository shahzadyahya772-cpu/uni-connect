using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;

namespace UniConnect.Infrastructure.Data;

/// <summary>
/// EF Core context for Identity and the UniConnect collaboration graph.
/// </summary>
public class ApplicationDbContext : IdentityDbContext<Student>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Interest> Interests => Set<Interest>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<StudentSkill> StudentSkills => Set<StudentSkill>();
    public DbSet<StudySubject> StudySubjects => Set<StudySubject>();
    public DbSet<Availability> Availabilities => Set<Availability>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<SportsGroup> SportsGroups => Set<SportsGroup>();
    public DbSet<StudyGroup> StudyGroups => Set<StudyGroup>();
    public DbSet<GroupMembership> GroupMemberships => Set<GroupMembership>();
    public DbSet<ConnectionRequest> ConnectionRequests => Set<ConnectionRequest>();
    public DbSet<AdminReviewItem> AdminReviewItems => Set<AdminReviewItem>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Student>(entity =>
        {
            entity.Property(s => s.FullName).IsRequired().HasMaxLength(100);
            entity.Property(s => s.RegistrationNo).IsRequired().HasMaxLength(30);
            entity.HasIndex(s => s.RegistrationNo).IsUnique();
            entity.Property(s => s.Bio).HasMaxLength(600);
            entity.Property(s => s.ProfilePhotoUrl).HasMaxLength(500);

            entity.HasMany(s => s.Interests)
                .WithMany(i => i.Students)
                .UsingEntity("StudentInterests");

            entity.HasMany(s => s.StudySubjects)
                .WithMany(sub => sub.Students)
                .UsingEntity("StudentStudySubjects");

            entity.HasMany(s => s.SentConnectionRequests)
                .WithOne(c => c.FromStudent)
                .HasForeignKey(c => c.FromStudentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(s => s.ReceivedConnectionRequests)
                .WithOne(c => c.ToStudent)
                .HasForeignKey(c => c.ToStudentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(s => s.CreatedGroups)
                .WithOne(g => g.CreatedByStudent)
                .HasForeignKey(g => g.CreatedByStudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Interest>(entity =>
        {
            entity.Property(i => i.Name).IsRequired().HasMaxLength(80);
            entity.Property(i => i.Category).IsRequired().HasMaxLength(50);
            entity.HasIndex(i => i.Name).IsUnique();
        });

        builder.Entity<Skill>(entity =>
        {
            entity.Property(s => s.Name).IsRequired().HasMaxLength(80);
            entity.HasIndex(s => s.Name).IsUnique();
        });

        builder.Entity<StudentSkill>(entity =>
        {
            entity.Property(s => s.Direction).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(s => new { s.StudentId, s.SkillId, s.Direction }).IsUnique();

            entity.HasOne(s => s.Student)
                .WithMany(st => st.StudentSkills)
                .HasForeignKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.Skill)
                .WithMany(sk => sk.StudentSkills)
                .HasForeignKey(s => s.SkillId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<StudySubject>(entity =>
        {
            entity.Property(s => s.Name).IsRequired().HasMaxLength(100);
            entity.Property(s => s.Level).IsRequired().HasMaxLength(30);
            entity.HasIndex(s => new { s.Name, s.Level }).IsUnique();
        });

        builder.Entity<Availability>(entity =>
        {
            entity.Property(a => a.DayOfWeek).HasConversion<string>().HasMaxLength(12);
            entity.Property(a => a.TimeSlot).HasConversion<string>().HasMaxLength(12);
            entity.HasIndex(a => new { a.StudentId, a.DayOfWeek, a.TimeSlot }).IsUnique();

            entity.HasOne(a => a.Student)
                .WithMany(s => s.Availabilities)
                .HasForeignKey(a => a.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Group>(entity =>
        {
            entity.ToTable("Groups");
            entity.Property(g => g.Name).IsRequired().HasMaxLength(100);
            entity.Property(g => g.Description).IsRequired().HasMaxLength(1000);
            entity.Property(g => g.CreatedByStudentId).IsRequired();

            entity.HasDiscriminator<string>("GroupType")
                .HasValue<SportsGroup>("Sports")
                .HasValue<StudyGroup>("Study");

            entity.HasMany(g => g.Memberships)
                .WithOne(m => m.Group)
                .HasForeignKey(m => m.GroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SportsGroup>(entity =>
        {
            entity.Property(g => g.SportType).IsRequired().HasMaxLength(60);
            entity.Property(g => g.Schedule).IsRequired().HasMaxLength(150);
            entity.Property(g => g.Location).IsRequired().HasMaxLength(150);
            entity.Property(g => g.NeededRoles).HasMaxLength(250);
        });

        builder.Entity<StudyGroup>(entity =>
        {
            entity.Property(g => g.Level).IsRequired().HasMaxLength(30);
            entity.HasOne(g => g.Subject)
                .WithMany(s => s.StudyGroups)
                .HasForeignKey(g => g.SubjectId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GroupMembership>(entity =>
        {
            entity.Property(m => m.Role).IsRequired().HasMaxLength(40);
            entity.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(m => new { m.GroupId, m.StudentId }).IsUnique();

            entity.HasOne(m => m.Student)
                .WithMany(s => s.GroupMemberships)
                .HasForeignKey(m => m.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ConnectionRequest>(entity =>
        {
            entity.Property(c => c.Type).HasConversion<string>().HasMaxLength(30);
            entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(c => c.MatchReason).IsRequired().HasMaxLength(500);
            entity.HasIndex(c => new { c.FromStudentId, c.ToStudentId }).IsUnique();
        });

        builder.Entity<AdminReviewItem>(entity =>
        {
            entity.Property(a => a.TargetType).HasConversion<string>().HasMaxLength(30);
            entity.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(a => a.Reason).IsRequired().HasMaxLength(600);

            entity.HasOne(a => a.ReportedByStudent)
                .WithMany()
                .HasForeignKey(a => a.ReportedByStudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
