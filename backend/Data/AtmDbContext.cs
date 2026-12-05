using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Data;

public sealed class AtmDbContext(DbContextOptions<AtmDbContext> options) : DbContext(options)
{
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<ServiceZoneEntity> ServiceZones => Set<ServiceZoneEntity>();
    public DbSet<AtmEntity> Atms => Set<AtmEntity>();
    public DbSet<RequestTypeEntity> RequestTypes => Set<RequestTypeEntity>();
    public DbSet<FaultTypeEntity> FaultTypes => Set<FaultTypeEntity>();
    public DbSet<ServiceRequestEntity> ServiceRequests => Set<ServiceRequestEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserEntity>(e => {
            e.ToTable("users"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Login).HasColumnName("login").HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Login).IsUnique(); e.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(100);
            e.Property(x => x.Role).HasColumnName("role").HasMaxLength(20);
            e.Property(x => x.PasswordHash).HasColumnName("password_hash");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.IsActive).HasColumnName("is_active");
        });
        modelBuilder.Entity<ServiceZoneEntity>(e => {
            e.ToTable("service_zones"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(100); e.Property(x => x.City).HasColumnName("city").HasMaxLength(100);
            e.HasIndex(x => new { x.City, x.Name }).IsUnique();
        });
        modelBuilder.Entity<AtmEntity>(e => {
            e.ToTable("atms"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Number).HasColumnName("number").HasMaxLength(50); e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Model).HasColumnName("model").HasMaxLength(100); e.Property(x => x.Address).HasColumnName("address").HasMaxLength(255);
            e.Property(x => x.ZoneId).HasColumnName("zone_id"); e.Property(x => x.Latitude).HasColumnName("latitude"); e.Property(x => x.Longitude).HasColumnName("longitude");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(30); e.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.OutOfServiceSince).HasColumnName("out_of_service_since").HasColumnType("timestamp with time zone");
            e.Property(x => x.LastMaintenanceDate).HasColumnName("last_maintenance_date").HasColumnType("timestamp with time zone");
            e.Property(x => x.NextMaintenanceDate).HasColumnName("next_maintenance_date").HasColumnType("timestamp with time zone");
            e.Property(x => x.MaintenanceIntervalDays).HasColumnName("maintenance_interval_days");
            e.HasOne<ServiceZoneEntity>().WithMany().HasForeignKey(x => x.ZoneId);
        });
        modelBuilder.Entity<RequestTypeEntity>(e => {
            e.ToTable("request_types"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(30); e.Property(x => x.Name).HasColumnName("name").HasMaxLength(100);
            e.HasIndex(x => x.Code).IsUnique();
        });
        modelBuilder.Entity<FaultTypeEntity>(e => {
            e.ToTable("fault_types"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Code).HasColumnName("code").HasMaxLength(40); e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(120); e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.RequestTypeId).HasColumnName("request_type_id");
            e.Property(x => x.StandardRepairMinutes).HasColumnName("standard_repair_minutes");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            e.HasOne<RequestTypeEntity>().WithMany().HasForeignKey(x => x.RequestTypeId);
        });
        modelBuilder.Entity<ServiceRequestEntity>(e => {
            e.ToTable("service_requests"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Number).HasColumnName("number").HasMaxLength(50); e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Title).HasColumnName("title").HasMaxLength(80); e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20); e.Property(x => x.AtmId).HasColumnName("atm_id");
            e.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id"); e.Property(x => x.AssigneeUserId).HasColumnName("assignee_user_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.AssignedAt).HasColumnName("assigned_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.CompletedByUserId).HasColumnName("completed_by_user_id");
            e.Property(x => x.TypeId).HasColumnName("type_id"); e.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("timestamp with time zone");
            e.Property(x => x.FaultTypeId).HasColumnName("fault_type_id"); e.Property(x => x.RepairMinutes).HasColumnName("repair_minutes");
            e.HasOne<AtmEntity>().WithMany().HasForeignKey(x => x.AtmId);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RequestTypeEntity>().WithMany().HasForeignKey(x => x.TypeId);
            e.HasOne<FaultTypeEntity>().WithMany().HasForeignKey(x => x.FaultTypeId);
            e.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.CompletedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.AssigneeUserId, x.Status, x.CreatedAt });
        });
    }
}

public sealed class UserEntity { public int Id {get;set;} public string Login {get;set;} = ""; public string FullName {get;set;} = ""; public string Role {get;set;} = ""; public string? PasswordHash {get;set;} public DateTime CreatedAt {get;set;} public bool IsActive {get;set;} = true; }
public sealed class ServiceZoneEntity { public int Id {get;set;} public string Name {get;set;} = ""; public string City {get;set;} = ""; }
public sealed class AtmEntity { public int Id {get;set;} public string Number {get;set;} = ""; public string Model {get;set;} = ""; public string Address {get;set;} = ""; public int ZoneId {get;set;} public double? Latitude {get;set;} public double? Longitude {get;set;} public string Status {get;set;} = DomainValue.Text(AtmStatus.Operational); public DateTime? DeletedAt {get;set;} public DateTime? OutOfServiceSince {get;set;} public DateTime? LastMaintenanceDate {get;set;} public DateTime? NextMaintenanceDate {get;set;} public int MaintenanceIntervalDays {get;set;} = 30; }
public sealed class RequestTypeEntity { public short Id {get;set;} public string Code {get;set;} = ""; public string Name {get;set;} = ""; }
public sealed class FaultTypeEntity { public int Id {get;set;} public string Code {get;set;} = ""; public string Name {get;set;} = ""; public short RequestTypeId {get;set;} public int StandardRepairMinutes {get;set;} public bool IsActive {get;set;} = true; public DateTime CreatedAt {get;set;} }
public sealed class ServiceRequestEntity { public int Id {get;set;} public string Number {get;set;} = ""; public string Title {get;set;} = ""; public string Description {get;set;} = ""; public string Status {get;set;} = DomainValue.Text(TicketStatus.New); public int AtmId {get;set;} public int CreatedByUserId {get;set;} public int? AssigneeUserId {get;set;} public DateTime CreatedAt {get;set;} public DateTime? AssignedAt {get;set;} public DateTime? CompletedAt {get;set;} public int? CompletedByUserId {get;set;} public short TypeId {get;set;} public int FaultTypeId {get;set;} public int RepairMinutes {get;set;} public DateTime? DueDate {get;set;} }
