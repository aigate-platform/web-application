using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class AccessGateConfiguration : IEntityTypeConfiguration<AccessGate>
{
    public void Configure(EntityTypeBuilder<AccessGate> entity)
    {
        entity.ToTable("access_gate", table => table.HasCheckConstraint("access_gate_singleton_check", "singleton"));
        entity.HasKey(gate => gate.Singleton);
        entity.Property(gate => gate.Singleton).HasDefaultValueSql("true").ValueGeneratedNever();
        entity.HasData(new AccessGate());
    }
}
